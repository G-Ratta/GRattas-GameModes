// The public side of GameModes: what another mod uses to add a mode of its own.
// Free For All and Gun Game are written against exactly these classes.
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Gratta.GameModes
{
    /// <summary>One game mode. Derive from it, override what you need, and register it from your
    /// plugin's Awake with <see cref="Modes.Register"/>.</summary>
    public abstract class GameMode
    {
        /// <summary>Short ID used in map files, such as "ffa". Keep it the same between releases.</summary>
        public abstract string Id { get; }
        /// <summary>The name shown at the VendO.</summary>
        public abstract string Name { get; }

        /// <summary>Declare your tweaks here: each becomes a row at the VendO and a key maps can set.</summary>
        public virtual void Declare(OptionList options) { }
        public virtual void OnStart(Match match) { }
        public virtual void OnKill(Match match) { }
        public virtual void OnDeath(Match match) { }
        public virtual void OnRespawn(Match match) { }
        public virtual void OnEnd(Match match) { }
        /// <summary>Runs a few times a second while the match is on, for a mode with a clock of its
        /// own (a wave timer, for example).</summary>
        public virtual void OnTick(Match match) { }
        /// <summary>This mode's progress lines on the wrist scoreboard, or null.</summary>
        public virtual string Status(Match match) { return null; }
    }

    public static class Modes
    {
        internal static readonly List<GameMode> All = new List<GameMode>();
        internal static bool Closed;

        /// <summary>Adds a mode. Call from Awake, with [BepInDependency("gratta.gamemodes")] on your plugin.</summary>
        public static bool Register(GameMode mode)
        {
            if (Closed || mode == null || Find(mode.Id) != null)
            {
                GameModesPlugin.Warn("a mode was not added (registered after Awake, or its ID is taken): " +
                    (mode != null ? mode.Id : "null"));
                return false;
            }
            All.Add(mode);
            return true;
        }

        internal static GameMode Find(string id)
        {
            return All.Find(m => string.Equals(m.Id, id, System.StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>The tweaks a mode declares. Keys are shared: one key means one setting.</summary>
    public sealed class OptionList
    {
        internal sealed class Option
        {
            public string Key, Label;
            public bool IsSwitch;
            public int Default, Max;
        }

        internal readonly List<Option> Items = new List<Option>();

        public void Number(string key, string label, int defaultValue, int max)
        {
            Add(new Option { Key = key, Label = label, Default = defaultValue, Max = max });
        }

        public void Switch(string key, string label, bool defaultValue)
        {
            Add(new Option { Key = key, Label = label, Default = defaultValue ? 1 : 0, Max = 1, IsSwitch = true });
        }

        void Add(Option option)
        {
            if (!Items.Exists(o => o.Key == option.Key))
                Items.Add(option);
        }
    }

    /// <summary>One weapon: the gun and what feeds it. IDs are the game's content IDs.</summary>
    public sealed class WeaponSpec
    {
        public string Gun;
        /// <summary>Magazine or speedloader. Null for guns loaded in place.</summary>
        public string Magazine;
        public string Ammo;
        /// <summary>A sight mounted on the gun when it is handed out.</summary>
        public string Sight;
        /// <summary>Loose rounds put in the belt, for a gun with no magazine or speedloader.</summary>
        public int LooseRounds;
    }

    /// <summary>The running match, handed to every mode callback.</summary>
    public sealed class Match
    {
        internal Match(MapConfig map, GameMode mode)
        {
            Map = map;
            Mode = mode;
        }

        internal MapConfig Map;
        public GameMode Mode { get; private set; }
        public bool Running { get; internal set; }
        /// <summary>The player's kills and deaths since the match began.</summary>
        public int Kills { get; internal set; }
        public int Deaths { get; internal set; }
        /// <summary>Kills since the last death, and the most there were.</summary>
        public int Streak { get; internal set; }
        public int BestStreak { get; internal set; }
        /// <summary>Seconds the match has run.</summary>
        public float Elapsed { get { return StartedAt <= 0f ? 0f : (Running ? UnityEngine.Time.time : EndedAt) - StartedAt; } }
        /// <summary>How it was decided, or null.</summary>
        public string Result { get; internal set; }
        /// <summary>True when the player won, false when they lost or the match was ended.</summary>
        public bool Victory { get; internal set; }
        internal float StartedAt, EndedAt;
        internal readonly Dictionary<string, int> Overrides = new Dictionary<string, int>();

        /// <summary>Sets a tweak's value for this match only: the mode's call beats the player's
        /// setting. Used to drive things like enemy respawning as a match goes on.</summary>
        public void Override(string key, int value) { Overrides[key] = value; }

        /// <summary>A tweak's value: the mode's override, else the player's setting, else the map
        /// file's, else the default.</summary>
        public int Number(string key)
        {
            int value;
            if (Overrides.TryGetValue(key, out value))
                return value;
            return GameModesPlugin.I.Resolve(Map, key);
        }
        public bool Switch(string key) { return Number(key) != 0; }

        /// <summary>The whole map file, for keys of your own mode.</summary>
        public JObject MapData { get { return Map.Data; } }

        /// <summary>The map's weapon list (or the built-in one).</summary>
        public List<WeaponSpec> Weapons() { return GameModesPlugin.I.WeaponsFor(Map); }
        /// <summary>The map's "loadout" weapon, or null.</summary>
        public WeaponSpec Loadout() { return WeaponCatalog.Parse(Map.Data["loadout"]); }

        /// <summary>Puts this weapon in the player's hand, loaded, with spare ammo in the belt.</summary>
        public void GiveWeapon(WeaponSpec weapon) { Handout.Give(weapon, this); }

        public void KillSound() { Feedback.Kill(this); }
        public void UpSound() { Feedback.Up(this); }
        public void DownSound() { Feedback.Down(this); }
        public void Log(string text) { GameModesPlugin.Info(Mode.Name + ": " + text); }

        public void Win(string why)
        {
            Log(why);
            Result = why;
            Victory = true;
            Feedback.Win(this);
            GameModesPlugin.I.EndMatch();
        }

        /// <summary>Ends the match as a loss, with the reason.</summary>
        public void Lose(string why)
        {
            Log(why);
            Result = why;
            Feedback.Down(this);
            GameModesPlugin.I.EndMatch();
        }
    }
}
