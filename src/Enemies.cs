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
            public object Profile;
            public string Team;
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
                var harmony = new Harmony(ModInfo.Guid);
                harmony.Patch(AccessTools.Method(runType, "Tick"),
                    transpiler: new HarmonyMethod(typeof(Enemies), nameof(UseOurDistance)));
                // the level's spawn starter is a one-shot: take its spawn run while it lives, so a
                // match can start the spawns that wait for a level signal
                starterType = AccessTools.TypeByName("TubeKit.Backend.SpawnStarter");
                if (starterType != null)
                    harmony.Patch(AccessTools.Method(starterType, "Start"),
                        postfix: new HarmonyMethod(typeof(Enemies), nameof(StarterStarted)));
                // the level's spawn run, taken as it is built: a match starts the spawns that wait
                // for a level signal through it
                var spawnRunType = AccessTools.TypeByName("TubeKit.Backend.SpawnRun");
                if (spawnRunType != null)
                {
                    var ctors = AccessTools.GetDeclaredConstructors(spawnRunType);
                    if (ctors != null && ctors.Count > 0)
                        harmony.Patch(ctors[0], postfix: new HarmonyMethod(typeof(Enemies), nameof(SpawnRunMade)));
                }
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
            if (unavailable || runType == null)
                yield break;
            var standing = AccessTools.Field(runType, "Standing").GetValue(null) as IEnumerable;
            if (standing == null)
                yield break;
            foreach (var run in standing)
            {
                var list = Traverse.Create(run).Field("groups").GetValue() as IEnumerable;
                if (list == null)
                    continue;
                foreach (var group in list)
                    if (group != null)
                        yield return Traverse.Create(group);
            }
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
                Original original;
                bool first = !originals.TryGetValue(group.GetValue(), out original);
                if (first)
                {
                    original = Capture(group);
                    originals[group.GetValue()] = original;
                }
                MixProfile(match, group);
                var enemy = group.Field("Enemy");
                int wanted = count >= 0 ? count : original.Count;
                if (wanted <= 0)
                {
                    // none wanted: a hold, not a count of zero - TubeKit retires a spawn whose
                    // count reaches zero
                    HoldGroup(group);
                    original.Applied = 0;
                }
                else
                {
                    enemy.Field<float>("Respawn").Value = respawn >= 0 ? respawn : original.Respawn;
                    enemy.Field<int>("Count").Value = wanted;

                    // a new match starts with its enemies walking in; a raised count arrives at once
                    if (first || wanted != original.Applied)
                    {
                        var due = group.Field<List<float>>("Due").Value;
                        due.Clear();
                        int standing = Standing(group);
                        for (int i = standing; i < wanted; i++)
                            due.Add(Time.time);
                        original.Applied = wanted;
                    }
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

        /// <summary>Keeps the map quiet between matches: the spawns wait a very long time anyway and
        /// their standing enemies are taken away. Counts are left alone, because TubeKit retires a
        /// spawn whose count is zero.</summary>
        public static void Hold()
        {
            if (unavailable || runType == null)
                return;
            foreach (var group in Groups())
            {
                Original original;
                if (!originals.TryGetValue(group.GetValue(), out original))
                {
                    original = Capture(group);
                    originals[group.GetValue()] = original;
                }
                HoldGroup(group);
            }
        }

        /// <summary>One spawn spot made quiet: a very long wait before any respawn, nothing due,
        /// and the enemies standing there taken away.</summary>
        static void HoldGroup(Traverse group)
        {
            group.Field("Enemy").Field<float>("Respawn").Value = 9999f;
            var due = group.Field<List<float>>("Due").Value;
            if (due.Count > 0)
                due.Clear();
            var doomed = new List<Sosig>();
            foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                if (c is Sosig sosig && sosig != null && !sosig.Dead)
                    doomed.Add(sosig);
            foreach (var sosig in doomed)
                Singleton<AIManager>.I.DestroySosig(sosig);
        }

        /// <summary>How many enemies stand at this spot, or are on their way.</summary>
        static int Standing(Traverse group)
        {
            int standing = group.Field<int>("Coming").Value;
            foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                if (c is Sosig sosig && sosig != null && !sosig.Dead)
                    standing++;
            return standing;
        }

        static Type starterType;
        static object spawnRun;

        static void SpawnRunMade(object __instance)
        {
            try { spawnRun = __instance; }
            catch { }
        }

        static void StarterStarted(object __instance)
        {
            try
            {
                if (spawnRun == null)
                    spawnRun = Traverse.Create(__instance).Field("run").GetValue();
            }
            catch
            {
            }
        }

        /// <summary>Starts the map's spawns that wait for a level signal, as a fired node would: a
        /// match begins with its enemies even when the map gates them behind signals.</summary>
        public static void Wake()
        {
            try
            {
                WakeInner();
            }
            catch (Exception e)
            {
                GameModesPlugin.Warn("GameModes: starting the map's waiting spawns failed: " + e);
            }
        }

        static void WakeInner()
        {
            if (unavailable)
                return;
            var run = spawnRun;
            if (run == null)
            {
                GameModesPlugin.Warn("GameModes: no level spawn run found to start the waiting spawns.");
                return;
            }
            var states = Traverse.Create(run).Field("States").GetValue() as IEnumerable;
            if (states == null)
                return;
            var nodes = new List<int>();
            int seen = 0, waiting = 0;
            foreach (var state in states)
            {
                seen++;
                var spawn = Traverse.Create(state).Field("Spawn").GetValue();
                if (spawn == null)
                    continue;
                var node = Traverse.Create(spawn).Field("Node").GetValue();
                if (node != null)
                {
                    waiting++;
                    int value = (int)node;
                    if (!nodes.Contains(value))
                        nodes.Add(value);
                }
            }
            var start = AccessTools.Method(run.GetType(), "Start", new[] { typeof(int) });
            int started = 0;
            if (start != null)
                foreach (var node in nodes)
                {
                    try
                    {
                        start.Invoke(run, new object[] { node });
                        started++;
                    }
                    catch (Exception e)
                    {
                        GameModesPlugin.Warn("GameModes: starting the spawn of signal " + node + " failed: " + e.Message);
                    }
                }
            GameModesPlugin.Info("GameModes: waking spawns: " + seen + " state(s), " + waiting +
                " waiting for a signal, " + started + " signal(s) fired.");
        }

        /// <summary>Puts the match's first enemies on the field, at the spawn points: the shortfall
        /// between what should stand and what is standing (or on its way) is due at once.</summary>
        public static int SpawnNow(Match match)
        {
            if (unavailable || runType == null)
                return 0;
            int option = match.Number("enemiesPerSpawn");
            int queued = 0;
            foreach (var group in Groups())
            {
                int wanted = option;
                if (wanted < 0)
                {
                    Original original;
                    wanted = originals.TryGetValue(group.GetValue(), out original) ? original.Count : 0;
                }
                MixProfile(match, group);
                var due = group.Field<List<float>>("Due").Value;
                int standing = Standing(group) + due.Count;
                for (int i = standing; i < wanted; i++)
                {
                    due.Add(Time.time);
                    queued++;
                }
            }
            return queued;
        }

        /// <summary>How many of the level's spawns' enemies stand now.</summary>
        public static int Alive()
        {
            int alive = 0;
            foreach (var group in Groups())
                foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                    if (c is Sosig sosig && sosig != null && !sosig.Dead)
                        alive++;
            return alive;
        }

        /// <summary>How many of the level's spawns' enemies are on their way in.</summary>
        public static int Coming()
        {
            int coming = 0;
            foreach (var group in Groups())
                coming += group.Field<int>("Coming").Value;
            return coming;
        }


        static Original Capture(Traverse group)
        {
            var enemy = group.Field("Enemy");
            return new Original
            {
                Respawn = enemy.Field<float>("Respawn").Value,
                Count = enemy.Field<int>("Count").Value,
                Applied = enemy.Field<int>("Count").Value,
                Profile = group.Field("Profile").GetValue(),
                Team = enemy.Field<string>("Team").Value,
            };
        }

        public static void Restore()
        {
            foreach (var pair in originals)
            {
                var group = Traverse.Create(pair.Key);
                var enemy = group.Field("Enemy");
                enemy.Field<float>("Respawn").Value = pair.Value.Respawn;
                enemy.Field<int>("Count").Value = pair.Value.Count;
                enemy.Field<string>("Team").Value = pair.Value.Team;
                group.Field("Profile").SetValue(pair.Value.Profile);
            }
            originals.Clear();
            bodies.Clear();
            mix = null;
            mixFor = null;
            distance = TubeKitDistance;
        }

        // a built-in mix of the game's combat sosigs: each spawn point picks one at random when a
        // match starts, and again whenever its wave is wiped out
        static readonly string[] DefaultMix =
        {
            "SProfile_AlertResponse_Officer",
            "SProfile_AlertResponse_Rifler",
            "SProfile_AlertResponse_Medic",
            "SProfile_AlertResponse_Scout",
            "SProfile_SoSecGuard_T1",
        };

        static Type enemiesGameType;
        static List<object> mix;
        static string mixFor;
        static string[] mixOverride;

        /// <summary>A mode's own enemy types, such as Survival's rounds getting harder. Null puts
        /// the map's list (or the built-in mix) back.</summary>
        public static void SetMix(string[] ids)
        {
            mixOverride = ids != null && ids.Length > 0 ? ids : null;
            mix = null;
            mixFor = null;
        }

        /// <summary>For the self-test: the names of the enemy types being mixed in.</summary>
        internal static List<string> MixedNames
        {
            get
            {
                var names = new List<string>();
                if (mix != null)
                    foreach (var profile in mix)
                    {
                        var asset = profile as UnityEngine.Object;
                        if (asset != null)
                            names.Add(asset.name);
                    }
                return names;
            }
        }

        static List<object> Mix(Match match)
        {
            if (mix != null && mixFor == match.Map.Level)
                return mix;
            mixFor = match.Map.Level;
            mix = new List<object>();
            if (enemiesGameType == null)
                enemiesGameType = AccessTools.TypeByName("TubeKit.Backend.EnemiesGame");
            var find = enemiesGameType != null
                ? AccessTools.Method(enemiesGameType, "Profile", new[] { typeof(string) })
                : null;
            if (find == null)
                return mix;
            var ids = new List<string>();
            var list = match.Map.Data["enemyProfiles"] as Newtonsoft.Json.Linq.JArray;
            if (mixOverride != null)
                ids.AddRange(mixOverride);
            else if (list != null && list.Count > 0)
                foreach (var id in list)
                    ids.Add((string)id);
            else
                ids.AddRange(DefaultMix);
            foreach (var id in ids)
            {
                var url = id.StartsWith("extref://", StringComparison.OrdinalIgnoreCase)
                    ? id
                    : "extref://footlong.base/SosigProfile/" + id;
                try
                {
                    var asset = find.Invoke(null, new object[] { url });
                    if (asset != null)
                        mix.Add(asset);
                    else
                        GameModesPlugin.Warn("GameModes: the game has no enemy profile '" + id + "'.");
                }
                catch (Exception e)
                {
                    GameModesPlugin.Warn("GameModes: enemy profile '" + id + "': " + e.Message);
                }
            }
            return mix;
        }

        /// <summary>Splits the spawn points between teams, so the sosigs of one side fight the
        /// other (and the player). The map's own teams come back when the match ends.</summary>
        public static void SplitTeams(string[] teams)
        {
            if (unavailable || runType == null || teams == null || teams.Length == 0)
                return;
            int i = 0;
            foreach (var group in Groups())
            {
                Original original;
                if (!originals.TryGetValue(group.GetValue(), out original))
                {
                    original = Capture(group);
                    originals[group.GetValue()] = original;
                }
                group.Field("Enemy").Field<string>("Team").Value = teams[i % teams.Length];
                i++;
            }
            GameModesPlugin.Info("GameModes: the " + i + " spawn point(s) take " + teams.Length + " side(s) this match.");
        }

        /// <summary>Picks this spawn point's enemy type: a fresh one when its wave is wiped out.</summary>
        static void MixProfile(Match match, Traverse group)
        {
            if (mixOverride == null && !match.Switch("enemyMix"))
                return;
            var pool = Mix(match);
            if (pool.Count == 0)
                return;
            if (group.Field("Profile").GetValue() != null && Standing(group) > 0)
                return;   // its wave still stands: keep the type
            group.Field("Profile").SetValue(pool[UnityEngine.Random.Range(0, pool.Count)]);
        }
    }
}
