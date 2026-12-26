// GameModes: finds the map files, shows the VendO app in levels that have one, and runs matches.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using Footlong;
using Footlong.Content;
using Footlong.Damage;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using TubeKit;
using UnityEngine;

namespace Gratta.GameModes
{
    internal sealed class MapConfig
    {
        public string Level, File;
        public JObject Data;
    }

    [BepInPlugin(ModInfo.Guid, ModInfo.Name, ModInfo.Version)]
    [BepInDependency(TubeKitInfo.Guid, ModInfo.TubeKit)]
    [BepInDependency("gratta.vendoframework", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("gratta.wristmenus", BepInDependency.DependencyFlags.SoftDependency)]
    public partial class GameModesPlugin : BaseUnityPlugin
    {
        const string MapDefault = "map";

        internal static GameModesPlugin I;
        internal static TubeMod Mod;

        readonly List<MapConfig> maps = new List<MapConfig>();
        readonly OptionList options = new OptionList();
        readonly Dictionary<string, ConfigEntry<int>> numbers = new Dictionary<string, ConfigEntry<int>>();
        readonly Dictionary<string, ConfigEntry<string>> switches = new Dictionary<string, ConfigEntry<string>>();
        readonly Dictionary<string, SettingsRow> optionRows = new Dictionary<string, SettingsRow>();
        readonly List<OptionList.Option> commonOptions = new List<OptionList.Option>();
        readonly List<OptionList.Option> enemyOptions = new List<OptionList.Option>();
        readonly Dictionary<GameMode, List<OptionList.Option>> modeOptions = new Dictionary<GameMode, List<OptionList.Option>>();
        ConfigEntry<string> modeChoice, weaponOverride;
        ConfigEntry<bool> anyMap;

        SettingsPage page;
        SettingsRow rowStart, rowEnd;
        VendoButton button;

        MapConfig current;
        object currentScene;
        Match match, last;

        /// <summary>The match on the scoreboard: the one playing, else the one that just ended.</summary>
        internal Match Shown { get { return match ?? last; } }
        internal bool Playing { get { return match != null; } }
        internal const string MapName = MapDefault;
        internal SettingsPage Page { get { return page; } }

        /// <summary>The settings the app shows: a group title, then its options, in order.</summary>
        internal IEnumerable<KeyValuePair<string, List<OptionList.Option>>> OptionGroups()
        {
            yield return new KeyValuePair<string, List<OptionList.Option>>("SETTINGS", commonOptions);
            yield return new KeyValuePair<string, List<OptionList.Option>>("ENEMIES", enemyOptions);
            foreach (var mode in Modes.All)
            {
                var list = modeOptions[mode];
                if (list.Count > 0)
                    yield return new KeyValuePair<string, List<OptionList.Option>>(mode.Name.ToUpperInvariant(), list);
            }
        }

        internal ConfigEntry<int> Number(string key)
        {
            ConfigEntry<int> entry;
            return numbers.TryGetValue(key, out entry) ? entry : null;
        }

        internal ConfigEntry<string> Switch(string key)
        {
            ConfigEntry<string> entry;
            return switches.TryGetValue(key, out entry) ? entry : null;
        }

        internal OptionList.Option OptionOf(string key)
        {
            return options.Items.Find(o => o.Key == key);
        }
        /// <summary>True when the map (or the player) wants the enemies held until a match runs.</summary>
        internal bool MatchOnlyEnemies { get { return current != null && Resolve(current, "spawnInMatch") != 0; } }

        /// <summary>The survival round now, or 0 when no survival match runs.</summary>
        internal int SurvivalRound
        {
            get
            {
                var survival = Modes.Find("survival") as Survival;
                return survival != null && match != null && match.Mode == survival && match.Running ? survival.Round : 0;
            }
        }
        internal string ChosenMode { get { return modeChoice.Value; } }
        internal void ChooseMode(string id) { modeChoice.Value = id; }
        Coroutine starting;
        bool deathSeen;
        EventTracker hooked;

        internal static void Info(string text) { Mod.Log.Info(text); }
        internal static void Warn(string text)
        {
            if (Mod != null)
                Mod.Log.Warning(text);
        }

        void Awake()
        {
            I = this;
            Mod = TubeMod.Register(this);
            Modes.Register(new FreeForAll());
            Modes.Register(new GunGame());
            Modes.Register(new Survival());
            VendoEconomy.Setup();
        }

        // Start runs after every plugin's Awake, so other mods' modes are all registered by now
        void Start()
        {
            try
            {
                Modes.Closed = true;
                // the suite first: whatever else fails below, the tests still run and say why
#if !RELEASE
                AddSelfTests();
#endif
                ReadMaps();
                Enemies.Setup();
                BuildApp();
                try { Scoreboard.Setup(); }
                catch (Exception e) { Mod.Log.Warning("GameModes: the scoreboard is off: " + e.Message); }
                StartCoroutine(Watch());
                Info("GameModes ready: " + Modes.All.Count + " mode(s), " + maps.Count + " map file(s).");
            }
            catch (Exception e)
            {
                Logger.LogError("GameModes failed to start: " + e);
            }
        }

        void ReadMaps()
        {
            foreach (var file in Directory.GetFiles(Paths.PluginPath, "*.gamemodes.json", SearchOption.AllDirectories))
            {
                try
                {
                    var data = JObject.Parse(File.ReadAllText(file));
                    var level = (string)data["level"];
                    if (string.IsNullOrEmpty(level))
                        Warn("map file without a \"level\": " + file);
                    else
                        maps.Add(new MapConfig { Level = level, File = file, Data = data });
                }
                catch (Exception e)
                {
                    Warn("cannot read " + file + ": " + e.Message);
                }
            }
        }

        void BuildApp()
        {
            commonOptions.AddRange(CommonOptions());
            enemyOptions.AddRange(EnemyOptions());
            options.Items.AddRange(commonOptions);
            options.Items.AddRange(enemyOptions);
            foreach (var mode in Modes.All)
            {
                int before = options.Items.Count;
                mode.Declare(options);
                modeOptions[mode] = options.Items.GetRange(before, options.Items.Count - before);
            }

            var ids = new List<string> { MapDefault };
            var names = new List<string> { "Map default" };
            foreach (var mode in Modes.All)
            {
                ids.Add(mode.Id);
                names.Add(mode.Name);
            }
            modeChoice = Config.Bind("Match", "Mode", MapDefault, "The mode START MATCH plays.");
            weaponOverride = Config.Bind("Match", "Weapons", "",
                "Your own weapon list for every map: game item IDs separated by ';'. Empty = the map's list.");
            anyMap = Config.Bind("Match", "AllowOnAnyLevel", false,
                "Show the app in levels that have no map file too.");

            page = Mod.Settings.AddPage("Game Modes", new SettingsPageOptions { OnWristMenu = false, Key = "GameModes" });
            page.Label("MATCH");
            page.Choice(modeChoice, "Mode", ids, names);
            rowStart = page.Button("START MATCH", () => StartMatch());
            rowEnd = page.Button("END MATCH", () => EndMatch());
            rowStart.EnabledWhen = () => current != null;
            rowEnd.EnabledWhen = () => match != null;
            page.Label("START MATCH begins a match; nothing starts on its own.");
            page.Label("SETTINGS (-1 or Map = the map's own)");
            AddOptionRows(commonOptions);
            page.Label("ENEMIES");
            AddOptionRows(enemyOptions);
            foreach (var mode in Modes.All)
            {
                var list = modeOptions[mode];
                if (list.Count == 0)
                    continue;
                page.Label(mode.Name.ToUpperInvariant());
                AddOptionRows(list);
            }

            button = Mod.Vendo.AddButton(new VendoButtonDefinition
            {
                Id = "GameModes",
                Name = "GAME MODES",
                Order = 10,
                Color = new Color(0.86f, 0.42f, 0.16f),
                AvailableWhen = () => current != null,
                Press = VendoButtonAction.Run(VendoApp.Press),
            });
        }

        void AddOptionRows(List<OptionList.Option> list)
        {
            foreach (var option in list)
            {
                if (option.IsSwitch)
                {
                    var entry = Config.Bind("Tweaks", option.Key, MapDefault, new ConfigDescription(
                        option.Label, new AcceptableValueList<string>(MapDefault, "on", "off")));
                    switches[option.Key] = entry;
                    optionRows[option.Key] = page.Choice(entry, option.Label, new List<string> { MapDefault, "on", "off" },
                        new List<string> { "Map", "On", "Off" });
                }
                else
                {
                    var entry = Config.Bind("Tweaks", option.Key, -1, new ConfigDescription(
                        option.Label + " (-1 = the map's)", new AcceptableValueRange<int>(-1, option.Max)));
                    numbers[option.Key] = entry;
                    optionRows[option.Key] = page.Slider(entry, option.Label);
                }
            }
        }

        static IEnumerable<OptionList.Option> CommonOptions()
        {
            var common = new OptionList();
            common.Number("countdown", "Countdown (seconds)", 3, 10);
            common.Number("timeLimit", "Time limit (minutes, 0 = none)", 0, 60);
            common.Number("healOnKill", "Heal per kill (% health)", 0, 100);
            common.Number("spareAmmo", "Spare magazines", 1, 4);
            common.Switch("spawnLock", "Spawn lock spare ammo", true);
            common.Switch("clearBelt", "Empty belt on a new gun", true);
            common.Switch("leftHanded", "Gun in left hand", false);
            common.Switch("sounds", "Match sounds", true);
            common.Switch("haptics", "Match haptics", true);
            return common.Items;
        }

        static IEnumerable<OptionList.Option> EnemyOptions()
        {
            var enemies = new OptionList();
            enemies.Switch("spawnInMatch", "Enemies only during a match", true);
            enemies.Switch("enemyMix", "Mix enemy types", true);
            enemies.Number("enemyRespawn", "Enemy respawn (seconds, 0 = never)", -1, 120);
            enemies.Number("enemiesPerSpawn", "Enemies per spawn point", -1, 8);
            enemies.Number("respawnDistance", "No respawn within (metres)", -1, 50);
            enemies.Number("removeBodies", "Remove bodies after (seconds)", -1, 120);
            return enemies.Items;
        }

        /// <summary>The player's setting, else the map file's "options", else the default.</summary>
        internal int Resolve(MapConfig map, string key)
        {
            var option = options.Items.Find(o => o.Key == key);
            if (option == null)
                return 0;
            ConfigEntry<string> flag;
            if (switches.TryGetValue(key, out flag) && flag.Value != MapDefault)
                return flag.Value == "on" ? 1 : 0;
            ConfigEntry<int> number;
            if (numbers.TryGetValue(key, out number) && number.Value >= 0)
                return number.Value;
            var set = map.Data["options"] as JObject;
            var token = set != null ? set[key] : null;
            if (token != null && (token.Type == JTokenType.Integer || token.Type == JTokenType.Boolean))
                return (int)token;
            return option.Default;
        }

        internal List<WeaponSpec> WeaponsFor(MapConfig map)
        {
            var list = new List<WeaponSpec>();
            if (!string.IsNullOrEmpty(weaponOverride.Value))
            {
                foreach (var part in weaponOverride.Value.Split(';'))
                    if (part.Trim().Length > 0)
                        list.Add(WeaponCatalog.Get(part.Trim()));
                return list;
            }
            var array = map.Data["weapons"] as JArray;
            if (array == null)
                return WeaponCatalog.DefaultLadder();
            foreach (var token in array)
            {
                var weapon = WeaponCatalog.Parse(token);
                if (weapon != null)
                    list.Add(weapon);
            }
            return list;
        }

        /// <summary>Follows the loaded scene, the player's death, and the clock.</summary>
        IEnumerator Watch()
        {
            var field = AccessTools.Field(typeof(FLSceneManager), "_currentScene");
            float endAt = 0f;
            Match timed = null, spawned = null;
            while (true)
            {
                yield return new WaitForSeconds(0.2f);
                try
                {
                    var scene = field.GetValue(null) as SceneDef;
                    if (!ReferenceEquals(scene, currentScene))
                        EnterScene(scene);

                    if (match == null || !match.Running)
                    {
                        // no match (or the countdown): the map waits quietly, no enemies out
                        if (MatchOnlyEnemies)
                            Enemies.Hold();
                        continue;
                    }
                    try { match.Mode.OnTick(match); }
                    catch (Exception e) { Mod.Log.Error("GameModes: " + match.Mode.Id + " tick: " + e); }
                    if (match == null)
                        continue;   // a mode can end its match while it ticks
                    Enemies.Tick(match);
                    if (!ReferenceEquals(spawned, match))
                    {
                        // a round begins with its enemies walking in from the spawn points, and it
                        // starts the map's own spawns even when they wait for a level signal
                        spawned = match;
                        Enemies.Wake();
                        Enemies.SpawnNow(match);
                    }
                    if (timed != match)
                    {
                        timed = match;
                        int minutes = match.Number("timeLimit");
                        endAt = minutes > 0 ? Time.time + minutes * 60f : float.MaxValue;
                    }
                    if (Time.time >= endAt)
                    {
                        match.Result = "Time is up";
                        match.Log("time is up: " + match.Kills + " kill(s), " + match.Deaths + " death(s).");
                        Feedback.Win(match);
                        EndMatch();
                        continue;
                    }
                    var player = Singleton<Player>.I;
                    if (player == null || player.IsDead == deathSeen)
                        continue;
                    deathSeen = player.IsDead;
                    if (deathSeen)
                    {
                        match.Deaths++;
                        match.Streak = 0;
                        match.Mode.OnDeath(match);
                    }
                    else
                        match.Mode.OnRespawn(match);
                }
                catch (Exception e)
                {
                    Mod.Log.Error("GameModes: " + e);
                }
            }
        }

        void EnterScene(SceneDef scene)
        {
            EndMatch();
            last = null;
            VendoApp.Forget();
            Handout.Forget();
            currentScene = scene;
            current = null;
            if (scene != null)
            {
                current = maps.Find(m => string.Equals(m.Level, SceneName(scene), StringComparison.OrdinalIgnoreCase) ||
                                         string.Equals(m.Level, scene.name, StringComparison.OrdinalIgnoreCase));
                if (current == null && anyMap.Value)
                    current = new MapConfig { Level = SceneName(scene), Data = new JObject() };
                Info("GameModes: in level '" + SceneName(scene) + "' - " +
                     (current == null ? "no map file names it." : "game modes are at the VendO."));
            }
            RefreshUi();
        }

        static string SceneName(SceneDef scene)
        {
            return AccessTools.Field(typeof(SceneDef), "_name").GetValue(scene) as string ?? scene.name;
        }

        void RefreshUi()
        {
            Mod.Vendo.Refresh();
            page.Refresh();
        }

        internal void StartMatch()
        {
            if (current == null)
                return;
            EndMatch();
            var allowed = current.Data["modes"] as JArray;
            var id = modeChoice.Value;
            if (id == MapDefault)
                id = (string)current.Data["defaultMode"] ?? (allowed != null && allowed.Count > 0 ? (string)allowed[0] : "ffa");
            var mode = Modes.Find(id);
            if (mode != null && allowed != null &&
                !new List<JToken>(allowed).Exists(t => string.Equals((string)t, mode.Id, StringComparison.OrdinalIgnoreCase)))
            {
                Info("GameModes: this map does not offer " + mode.Name + ".");
                Feedback.Down(new Match(current, mode));
                return;
            }
            if (mode == null)
            {
                Warn("GameModes: there is no mode '" + id + "'.");
                return;
            }
            HookKills();
            last = null;
            match = new Match(current, mode);
            starting = StartCoroutine(Countdown(match));
            RefreshUi();
        }

        IEnumerator Countdown(Match starts)
        {
            for (int left = starts.Number("countdown"); left > 0; left--)
            {
                Feedback.Kill(starts);
                yield return new WaitForSeconds(1f);
            }
            starting = null;
            var player = Singleton<Player>.I;
            deathSeen = player != null && player.IsDead;
            starts.Running = true;
            starts.StartedAt = Time.time;
            try
            {
                Info("GameModes: " + starts.Mode.Name + " begins.");
                Feedback.Up(starts);
                starts.Mode.OnStart(starts);
            }
            catch (Exception e)
            {
                Mod.Log.Error("GameModes: starting " + starts.Mode.Id + ": " + e);
            }
        }

        internal void EndMatch()
        {
            if (match == null)
                return;
            var ended = match;
            match = null;
            Enemies.Restore();
            if (starting != null)
            {
                StopCoroutine(starting);
                starting = null;
            }
            if (ended.Running)
            {
                ended.EndedAt = Time.time;
                ended.Running = false;
                last = ended;
                try { ended.Mode.OnEnd(ended); }
                catch (Exception e) { Mod.Log.Error("GameModes: ending " + ended.Mode.Id + ": " + e); }
                Records.Submit(ended);
            }
            Info("GameModes: match over.");
            RefreshUi();
        }

        void HookKills()
        {
            var tracker = Singleton<EventTracker>.I;
            if (tracker == null || tracker == hooked)
                return;
            tracker.OnEventTracked.AddListener(OnGameEvent);
            hooked = tracker;
        }

        void OnGameEvent(EventTracker.EventType type, object source, object[] args)
        {
            try
            {
                var player = Singleton<Player>.I;
                if (type != EventTracker.EventType.Kill || player == null || args == null || args.Length < 2 ||
                    !(args[1] is DamageSource damage) || damage.entity != player.AIEntity)
                    return;
                CountKill();
            }
            catch (Exception e)
            {
                Mod.Log.Error("GameModes: " + e);
            }
        }

        void CountKill()
        {
            if (match == null || !match.Running)
                return;
            match.Kills++;
            match.BestStreak = Mathf.Max(match.BestStreak, ++match.Streak);
            var player = Singleton<Player>.I;
            int heal = match.Number("healOnKill");
            if (heal > 0 && player != null && !player.IsDead)
                player.Heal(player.MaxHealth * heal / 100f);
            match.Mode.OnKill(match);
        }
    }
}
