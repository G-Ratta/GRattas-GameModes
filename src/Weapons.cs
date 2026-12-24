// Handing out weapons: the built-in catalog, loading, spares in the belt, and match feedback.
using System;
using System.Collections;
using System.Collections.Generic;
using Footlong;
using Footlong.Content;
using Newtonsoft.Json.Linq;
using TubeKit;
using UnityEngine;

namespace Gratta.GameModes
{
    internal static class WeaponCatalog
    {
        static WeaponSpec W(string gun, string magazine, string ammo, string sight = null, int loose = 0)
        {
            return new WeaponSpec { Gun = gun, Magazine = magazine, Ammo = ammo, Sight = sight, LooseRounds = loose };
        }

        // pistols to sniper; this order is the default Gun Game ladder
        static readonly WeaponSpec[] Known =
        {
            W("G17Gen3", "GPistol_9mm_17rd_Magazine", "Round_9x19mm_FMJ_115gr"),
            W("M1911A1", "M1911A1_7rd_Magazine", "Round_45ACP_FMJ_M1911"),
            W("Model442Revolver", null, "Round_38Special_FMJ_130gr", null, 5),
            W("PythonRevolver", "Speedloader_HKS_357_38_6round", "Round_357Magnum_JSP_158gr"),
            W("Vz61Skorpion", "Vz61Skorpion_Magazine_20rd", "Round_32ACP_FMJ_71gr"),
            W("P90_Tactical", "Item/P90Magazine", "Round_57x28_FMJ_SS192"),
            W("SterlingMk4", "SterlingStandardMagazine", "Round_9x19mm_FMJ_115gr"),
            W("HPoint380Tactical", "HPoint380_Magazine_10rd", "Round_380ACP_FMJ_95gr"),
            W("R1022Tactical", "R1022_Magazine_10rd", "Round_22LR_CPRN_40gr"),
            W("M4A1", "Magazine_PMWindow_30rd", "Round_556x45mm_FMJ_M193", "IronSight_A4CarryHandle"),
            W("AK74", "AK74Magazine_545x39_Bakelite30rd", "Round_545x39mm_FMJ_7N6_PS"),
            W("SCARL", "Magazine_PMWindow_30rd", "Round_556x45mm_FMJ_M193", "IronSight_SCAR"),
            W("SCARH", "SCARH_Magazine20rd", "Round_762x51mm_FMJTracer_M62", "IronSight_SCAR"),
            W("Model37", null, "Round_12GA_1_75_LeadRoundSlug"),
            W("USAS12", "USAS12_DrumMagazine", "Round_12GA_1_75_LeadRoundSlug"),
            W("M24A2", "Magazine_M24A2", "Round_762x51mm_FMJTracer_M62"),
        };

        public static List<WeaponSpec> DefaultLadder()
        {
            return new List<WeaponSpec>(Known);
        }

        public static WeaponSpec Get(string gun)
        {
            var bare = gun.Substring(gun.LastIndexOf('/') + 1);
            foreach (var w in Known)
                if (string.Equals(w.Gun, bare, StringComparison.OrdinalIgnoreCase))
                    return W(gun, w.Magazine, w.Ammo, w.Sight, w.LooseRounds);
            return W(gun, null, null);
        }

        /// <summary>A map file's weapon: "AK74", or an object that overrides any part.</summary>
        public static WeaponSpec Parse(JToken token)
        {
            if (token == null)
                return null;
            if (token.Type == JTokenType.String)
                return Get((string)token);
            var data = token as JObject;
            if (data == null || data["gun"] == null)
                return null;
            var spec = Get((string)data["gun"]);
            if (data["magazine"] != null) spec.Magazine = (string)data["magazine"];
            if (data["ammo"] != null) spec.Ammo = (string)data["ammo"];
            if (data["sight"] != null) spec.Sight = (string)data["sight"];
            if (data["looseRounds"] != null) spec.LooseRounds = (int)data["looseRounds"];
            return spec;
        }
    }

    internal static class Handout
    {
        static GameObject weaponInUse;
        static readonly List<GameObject> extras = new List<GameObject>();

        public static void Forget()
        {
            weaponInUse = null;
            extras.Clear();
        }

        static ItemDef Item(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;
            try
            {
                if (id.StartsWith("extref://", StringComparison.OrdinalIgnoreCase))
                    return ExternalReference<ItemDef>.Create(id).GetAsset();
                var def = ExternalReference<ItemDef>.Create("extref://footlong.base/" + id).GetAsset();
                if (def == null)
                    def = ExternalReference<ItemDef>.Create("extref://footlong.base/Item/" + id).GetAsset();
                return def;
            }
            catch
            {
                return null;
            }
        }

        static GameObject Spawn(string id, Vector3 at, Quaternion rotation)
        {
            var def = Item(id);
            var go = def != null ? Items.SpawnItem(def, at, rotation) : null;
            if (go == null)
                GameModesPlugin.Warn("GameModes: the game could not spawn '" + id + "'.");
            return go;
        }

        public static void Give(WeaponSpec spec, Match match)
        {
            var player = Singleton<Player>.I;
            if (player == null || spec == null)
                return;
            var hand = match.Switch("leftHanded") ? player.LeftInteractionHand : player.RightInteractionHand;
            if (hand == null)
                return;
            try
            {
                if (weaponInUse != null)
                {
                    var old = weaponInUse.GetComponentInChildren<Interactable>();
                    if (old != null)
                        old.ForceDrop();
                    UnityEngine.Object.Destroy(weaponInUse);
                }
                ClearExtras();
                if (match.Switch("clearBelt"))
                    EmptyBelt(player);

                var gun = Spawn(spec.Gun, hand.transform.position, Quaternion.identity);
                if (gun == null)
                    return;
                weaponInUse = gun;

                // loaded while it stands still: a magazine seated on a moving gun can be thrown out
                var problem = Load(gun, spec);
                if (problem != null)
                    GameModesPlugin.Warn("GameModes: " + spec.Gun + ": " + problem);
                if (spec.Sight != null)
                    Mount(gun, spec.Sight);
                GameModesPlugin.I.StartCoroutine(Grab(gun, hand));
                Spares(player, hand.transform.position, spec, match);
            }
            catch (Exception e)
            {
                GameModesPlugin.Warn("GameModes: handing out " + spec.Gun + " failed: " + e);
            }
        }

        static IEnumerator Grab(GameObject gun, InteractionHand hand)
        {
            yield return null;
            yield return null;
            if (gun == null || hand == null)
                yield break;
            if (hand.IsHoldingSomething)
                hand.ForceDrop();
            var interactable = gun.GetComponentInChildren<Interactable>();
            var firearm = gun.GetComponentInChildren<FirearmBase>();
            if (interactable != null)
                hand.ForceGrab(interactable, firearm != null ? firearm.mainGrip : null);
        }

        /// <summary>Loads the gun. Null when it came out loaded, else what went wrong.</summary>
        static string Load(GameObject gun, WeaponSpec spec)
        {
            var well = gun.GetComponentInChildren<MagazineWell>();
            if (well != null && spec.Magazine != null)
            {
                var magGo = Spawn(spec.Magazine, well.transform.position, well.transform.rotation);
                var mag = magGo != null ? magGo.GetComponentInChildren<Magazine>() : null;
                if (mag == null)
                    return "no magazine";
                Fill(magGo, spec);
                if (!well.TryInsertMagazine(mag, 0.001f))
                    return "the magazine does not seat";
                return null;
            }
            var round = Item(spec.Ammo);
            if (round == null)
                return "no ammo is named for it";
            var revolver = gun.GetComponentInChildren<Revolver>();
            if (revolver != null && revolver.Cylinder != null)
            {
                // a round of its own per chamber: a shared one marks them all fired at once
                foreach (var chamber in revolver.Cylinder.chambers)
                    if (chamber != null)
                        chamber.LoadRound(new RoundData(round), skipAudio: true);
                return null;
            }
            var firearm = gun.GetComponentInChildren<FirearmBase>();
            if (firearm == null)
                return "it is not a firearm";
            firearm.LoadInternalMagazine(round);
            return null;
        }

        /// <summary>Fills a magazine or speedloader; returns the rounds in it.</summary>
        static int Fill(GameObject go, WeaponSpec spec)
        {
            var round = Item(spec.Ammo);
            var mag = go.GetComponentInChildren<Magazine>();
            if (mag != null && mag.RoundHolder != null)
            {
                for (int i = 0; round != null && i < 200; i++)
                    if (!mag.RoundHolder.TryLoadRound(new RoundData(round)))
                        break;
                return mag.RoundHolder.RoundCount();
            }
            var loader = go.GetComponentInChildren<RevolverSpeedloader>();
            int loaded = 0;
            if (loader != null && round != null && loader.RoundSlots != null)
                foreach (var slot in loader.RoundSlots)
                {
                    var data = new RoundData(round);
                    if (slot != null && slot.CanLoadRound(data))
                    {
                        slot.LoadRound(data, locked: true, playSound: false);
                        loaded++;
                    }
                }
            return loaded;
        }

        static void Spares(Player player, Vector3 at, WeaponSpec spec, Match match)
        {
            int count = match.Number("spareAmmo");
            bool loose = spec.Magazine == null;
            int items = count * (loose ? spec.LooseRounds : 1);
            var locked = new List<Pocket>();
            Pocket pocket = null;
            for (int i = 0; i < items; i++)
            {
                var go = Spawn(loose ? spec.Ammo : spec.Magazine, at, Quaternion.identity);
                if (go == null)
                    return;
                extras.Add(go);
                if (!loose)
                    Fill(go, spec);
                var storable = go.GetComponentInChildren<Storable>();
                if (storable == null)
                    continue;
                // loose rounds keep to one pocket and stack; magazines take a free pocket each
                if (!loose || pocket == null || !pocket.CanStore(storable, true))
                    pocket = null;
                if (pocket == null)
                    foreach (var p in Belt(player))
                        if ((loose || !p.Occupied) && p.CanStore(storable, true))
                        {
                            pocket = p;
                            break;
                        }
                if (pocket == null)
                    continue;   // no room: it lies at the player's feet
                pocket.Store(storable, false, true);
                if (!locked.Contains(pocket))
                    locked.Add(pocket);
            }
            if (match.Switch("spawnLock"))
                foreach (var p in locked)
                    p.SetSpawnLocked(true, true);
        }

        static void Mount(GameObject gun, string sightId)
        {
            var sight = Spawn(sightId, gun.transform.position, gun.transform.rotation);
            var attachment = sight != null ? sight.GetComponentInChildren<Attachment>() : null;
            if (attachment == null)
                return;
            extras.Add(sight);
            var mounts = new List<AttachmentMount>(gun.GetComponentsInChildren<AttachmentMount>(true));
            mounts.Sort((a, b) => Rear(b).CompareTo(Rear(a)));
            foreach (var mount in mounts)
                if (attachment.TryAttach(mount))
                    return;
            GameModesPlugin.Warn("GameModes: no mount takes " + sightId + ".");
        }

        static int Rear(AttachmentMount mount)
        {
            for (var t = mount.transform; t != null; t = t.parent)
            {
                var name = t.name.ToLowerInvariant();
                if (name.Contains("rear") || name.Contains("back"))
                    return 1;
            }
            return 0;
        }

        static void Take(Storable storable)
        {
            var pocket = storable.inStorage as Pocket;
            if (pocket != null)
                pocket.SetSpawnLocked(false);
            if (storable.inStorage != null)
                storable.inStorage.Remove(storable);
        }

        static void ClearExtras()
        {
            foreach (var go in extras)
            {
                if (go == null)
                    continue;
                var storable = go.GetComponentInChildren<Storable>();
                if (storable != null)
                    Take(storable);
                UnityEngine.Object.Destroy(go);
            }
            extras.Clear();
        }

        static void EmptyBelt(Player player)
        {
            foreach (var pocket in new List<Pocket>(Belt(player)))
            {
                if (!pocket.Occupied)
                    continue;
                foreach (var storable in new List<Storable>(pocket.GetStored()))
                {
                    if (storable == null)
                        continue;
                    Take(storable);
                    CompoundRigidbody compound;
                    if (storable.TryGetComponent(out compound))
                        foreach (var child in compound.childBodies)
                            if (child != null)
                                UnityEngine.Object.Destroy(child.gameObject);
                    UnityEngine.Object.Destroy(storable.gameObject);
                }
            }
        }

        /// <summary>The pockets of every worn rig, then the body's own.</summary>
        static IEnumerable<Pocket> Belt(Player player)
        {
            foreach (var slot in player.wearableSlots.AllSlots())
                if (slot != null && slot.Occupied)
                    foreach (var pocket in slot.GetComponentsInChildren<Pocket>(true))
                        if (pocket != null)
                            yield return pocket;
            foreach (var pocket in player.pockets.AllPockets())
                if (pocket != null)
                    yield return pocket;
        }

#if !RELEASE
        /// <summary>For the self-test: loads one weapon and its spare, then cleans up.</summary>
        internal static string Problem(WeaponSpec spec)
        {
            var player = Singleton<Player>.I;
            var at = player.Head.position + player.Head.forward * 1.2f;
            var gun = Spawn(spec.Gun, at, Quaternion.identity);
            if (gun == null)
                return "does not spawn";
            var problem = Load(gun, spec);
            if (problem == null && spec.Magazine != null)
            {
                var spare = Spawn(spec.Magazine, at, Quaternion.identity);
                if (spare == null || Fill(spare, spec) < 1)
                    problem = "its spare is empty";
                if (spare != null)
                    UnityEngine.Object.Destroy(spare);
            }
            UnityEngine.Object.Destroy(gun);
            return problem;
        }
#endif
    }

    /// <summary>Haptics and short chimes made in code, so there are no sound files.</summary>
    internal static class Feedback
    {
        static readonly Dictionary<int, AudioClip> clips = new Dictionary<int, AudioClip>();

        public static void Kill(Match m) { Play(m, 1320, 0.09f, 0.25f); }
        public static void Up(Match m) { Play(m, 880, 0.16f, 0.3f); }
        public static void Down(Match m) { Play(m, 330, 0.35f, 0.6f); }
        public static void Win(Match m) { Play(m, 523, 0.6f, 0.8f); }

        static void Play(Match match, int freq, float seconds, float buzz)
        {
            try
            {
                var haptic = Singleton<Haptic>.I;
                if (haptic != null && match.Switch("haptics"))
                    haptic.PlayHaptic(buzz, 0f, Player.Handedness.Both);
                var player = Singleton<Player>.I;
                if (player == null || !match.Switch("sounds"))
                    return;
                AudioClip clip;
                if (!clips.TryGetValue(freq, out clip) || clip == null)
                    clips[freq] = clip = GameModesPlugin.Mod.Items.LoadWav(Wav(freq, seconds), "gamemodes " + freq);
                if (clip != null)
                    GameModesPlugin.Mod.Items.PlayAt(clip, player.Head.position);
            }
            catch (Exception e)
            {
                GameModesPlugin.Warn("GameModes: no feedback: " + e.Message);
            }
        }

        static byte[] Wav(int freq, float seconds)
        {
            const int rate = 22050;
            int n = (int)(rate * seconds);
            var stream = new System.IO.MemoryStream();
            var w = new System.IO.BinaryWriter(stream);
            w.Write("RIFF".ToCharArray()); w.Write(36 + n * 2); w.Write("WAVEfmt ".ToCharArray());
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2);
            w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(n * 2);
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                w.Write((short)(Mathf.Sin(2f * Mathf.PI * freq * t) * Mathf.Exp(-5f * t / seconds) * 18000f));
            }
            return stream.ToArray();
        }
    }
}
