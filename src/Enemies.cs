// Enemy respawning during a match: tunes the level's own enemy spawns (TubeKit runs them) and puts
// them back as they were when the match ends.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection.Emit;
using Footlong;
using HarmonyLib;
using UnityEngine;

namespace Gratta.GameModes
{
    internal static class Enemies
    {
        const float TubeKitDistance = 15f;

        sealed class Original
        {
            public float Respawn;
            public int Count, Applied;
        }

        static readonly Dictionary<object, Original> originals = new Dictionary<object, Original>();
        static readonly Dictionary<Sosig, float> bodies = new Dictionary<Sosig, float>();
        static float distance = TubeKitDistance;
        static Type runType;
        static bool unavailable;

        /// <summary>TubeKit has no public way to change these, so this reaches into it. If a new
        /// TubeKit moves things, respawn tweaks switch off and the rest of the match still works.</summary>
        public static void Setup()
        {
            try
            {
                runType = AccessTools.TypeByName("TubeKit.Backend.EnemyRun");
                new Harmony(ModInfo.Guid).Patch(AccessTools.Method(runType, "Tick"),
                    transpiler: new HarmonyMethod(typeof(Enemies), nameof(UseOurDistance)));
            }
            catch (Exception e)
            {
                unavailable = true;
                GameModesPlugin.Warn("GameModes: enemy respawn tweaks are off with this TubeKit: " + e.Message);
            }
        }

        static IEnumerable<CodeInstruction> UseOurDistance(IEnumerable<CodeInstruction> code)
        {
            foreach (var line in code)
            {
                if (line.opcode == OpCodes.Ldc_R4 && (float)line.operand == TubeKitDistance)
                {
                    line.opcode = OpCodes.Call;
                    line.operand = AccessTools.Method(typeof(Enemies), nameof(Distance));
                }
                yield return line;
            }
        }

        static float Distance() { return distance; }

        /// <summary>Every enemy spawn of the level that is running.</summary>
        internal static IEnumerable<Traverse> Groups()
        {
            if (unavailable)
                yield break;
            foreach (var run in (IEnumerable)AccessTools.Field(runType, "Standing").GetValue(null))
                foreach (var group in (IEnumerable)Traverse.Create(run).Field("groups").GetValue())
                    yield return Traverse.Create(group);
        }

        /// <summary>Called all through a match, so a setting changed mid-match applies at once.</summary>
        public static void Tick(Match match)
        {
            int respawn = match.Number("enemyRespawn");
            int count = match.Number("enemiesPerSpawn");
            int away = match.Number("respawnDistance");
            int cleanup = match.Number("removeBodies");
            distance = away >= 0 ? away : TubeKitDistance;

            foreach (var group in Groups())
            {
                var enemy = group.Field("Enemy");
                Original original;
                bool first = !originals.TryGetValue(enemy.GetValue(), out original);
                if (first)
                {
                    original = new Original
                    {
                        Respawn = enemy.Field<float>("Respawn").Value,
                        Count = enemy.Field<int>("Count").Value,
                    };
                    original.Applied = original.Count;
                    originals[enemy.GetValue()] = original;
                }
                enemy.Field<float>("Respawn").Value = respawn >= 0 ? respawn : original.Respawn;
                int wanted = count >= 0 ? count : original.Count;
                enemy.Field<int>("Count").Value = wanted;

                // a new match starts with everyone standing; a raised count arrives at once
                if (first || wanted != original.Applied)
                {
                    var due = group.Field<List<float>>("Due").Value;
                    due.Clear();
                    int living = group.Field<int>("Coming").Value;
                    foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                        if (c is Sosig sosig && sosig != null && !sosig.Dead)
                            living++;
                    for (int i = living; i < wanted; i++)
                        due.Add(Time.time);
                    original.Applied = wanted;
                }

                if (cleanup >= 0)
                    foreach (Component c in (IEnumerable)group.Field("All").GetValue())
                        if (c is Sosig sosig && sosig != null && sosig.Dead && !bodies.ContainsKey(sosig))
                            bodies[sosig] = Time.time + cleanup;
            }

            foreach (var body in new List<KeyValuePair<Sosig, float>>(bodies))
            {
                if (body.Key != null && Time.time < body.Value)
                    continue;
                bodies.Remove(body.Key);
                if (body.Key != null)
                    Singleton<AIManager>.I.DestroySosig(body.Key);
            }
        }

        public static void Restore()
        {
            foreach (var pair in originals)
            {
                var enemy = Traverse.Create(pair.Key);
                enemy.Field<float>("Respawn").Value = pair.Value.Respawn;
                enemy.Field<int>("Count").Value = pair.Value.Count;
            }
            originals.Clear();
            bodies.Clear();
            distance = TubeKitDistance;
        }
    }
}
