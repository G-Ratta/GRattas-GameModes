// The GAME MODES app screen: our own vendo app, opened by the GAME MODES tile. It holds the modes,
// START/END and every tweak, stepped with - and + buttons instead of ConfiguR's sliders. The
// ConfiguR page stays as the fallback when the screen cannot be built.
using System;
using System.Collections.Generic;
using Footlong.VendOS;
using HarmonyLib;
using TMPro;
using TubeKit;
using UnityEngine;
using UnityEngine.UI;

namespace Gratta.GameModes
{
    internal sealed class VendoApp
    {
        static readonly Color Accent = new Color(0.86f, 0.42f, 0.16f);
        static readonly Color Plain = new Color(0.17f, 0.19f, 0.25f);
        static readonly Color Dim = new Color(0.12f, 0.13f, 0.17f);

        const int RowsPerPage = 6;

        static VendoApp instance;
        static VendoButtonPress lastPress;

        internal App App;
        readonly Dictionary<string, Image> modeTint = new Dictionary<string, Image>();
        readonly List<Row> rows = new List<Row>();
        TMP_FontAsset font;
        Transform mainPanel, tweaksPanel;
        TextMeshProUGUI status, pageText;
        Button end;
        Image endImage;
        bool tweaksOpen;
        int page;

        sealed class Row
        {
            public string Key;                  // null for a heading
            public GameObject Object;
            public TextMeshProUGUI Value;
        }

        public static void Forget() { instance = null; }

        internal static bool TweaksOpen { get { return instance != null && instance.tweaksOpen; } }

        internal static void ShowTweaks(bool open)
        {
            if (instance != null)
                instance.SetTweaks(open);
        }

        /// <summary>Steps a setting, as the app's - and + buttons do. Numbers wrap at the ends of
        /// their range through "Map"; a switch cycles Map, On, Off.</summary>
        internal static void Step(string key, int delta)
        {
            var plugin = GameModesPlugin.I;
            var entry = plugin.Number(key);
            if (entry != null)
            {
                var option = plugin.OptionOf(key);
                int max = option != null ? option.Max : entry.Value + 1;
                int value = entry.Value + delta;
                if (value < -1)
                    value = max;
                else if (value > max)
                    value = -1;
                entry.Value = value;
                return;
            }
            var flag = plugin.Switch(key);
            if (flag != null)
            {
                int state = flag.Value == "on" ? 1 : flag.Value == "off" ? 2 : 0;
                state = (state + 1) % 3;
                flag.Value = state == 0 ? GameModesPlugin.MapName : state == 1 ? "on" : "off";
            }
        }

        /// <summary>What a setting shows: "Map" for the map's own, else the number or the switch.</summary>
        internal static string Shown(string key)
        {
            var plugin = GameModesPlugin.I;
            var entry = plugin.Number(key);
            if (entry != null)
                return entry.Value < 0 ? "Map" : entry.Value.ToString();
            var flag = plugin.Switch(key);
            if (flag != null)
                return flag.Value == "on" ? "On" : flag.Value == "off" ? "Off" : "Map";
            return "";
        }

        /// <summary>The GAME MODES button: opens our screen; the settings page when it cannot.</summary>
        public static void Press(VendoButtonPress press)
        {
            lastPress = press;
            try
            {
                var vendos = press.Vendo != null ? press.Vendo.GetComponentInChildren<VendOS>(true) : null;
                if (vendos != null && Show(press.Vendo, vendos))
                    return;
            }
            catch (Exception e)
            {
                GameModesPlugin.Warn("GameModes: the app screen failed: " + e.Message);
            }
            OpenPage();
        }

        /// <summary>The fallback, when the screen cannot be built: the ConfiguR page with every tweak.</summary>
        public static void OpenPage()
        {
            try
            {
                if (lastPress != null)
                    lastPress.OpenSettings(GameModesPlugin.I.Page);
            }
            catch (Exception e)
            {
                GameModesPlugin.Warn("GameModes: the settings page failed: " + e.Message);
            }
        }

        static bool Show(Transform vendo, VendOS vendos)
        {
            if (instance == null || instance.App == null)
                instance = Build(vendo, vendos);
            if (instance == null)
                return false;
            vendos.NavigateAppState(instance.App, null);
            return true;
        }

        static VendoApp Build(Transform vendo, VendOS vendos)
        {
            // TubeKit's own app for our button sits in the screen container; ours fills the same one
            Transform container = null;
            App tubeKitApp = null;
            foreach (var existing in vendo.GetComponentsInChildren<App>(true))
                if (existing.AppName != null && existing.AppName.StartsWith("tubekit:gratta.gamemodes"))
                {
                    container = existing.transform.parent;
                    tubeKitApp = existing;
                }
            if (container == null)
            {
                GameModesPlugin.Warn("GameModes: no screen container to build the app in.");
                return null;
            }

            var go = new GameObject("GameModes screen", typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            go.layer = container.gameObject.layer;
            rect.SetParent(container, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var app = go.AddComponent<App>();               // brings its Canvas and GraphicRaycaster
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 0;
            // the game's apps carry the XR raycaster too (the hand's beam hits that one); copy the
            // raycaster set of a game app, or the beam has nothing to point at over this screen
            foreach (var reference in vendo.GetComponentsInChildren<App>(true))
            {
                if (reference.AppName == null || reference.AppName.StartsWith("tubekit:"))
                    continue;
                foreach (var raycaster in reference.GetComponents<UnityEngine.EventSystems.BaseRaycaster>())
                    if (go.GetComponent(raycaster.GetType()) == null)
                        go.AddComponent(raycaster.GetType());
                break;
            }
            AccessTools.Field(typeof(App), "_appName").SetValue(app, "GameModes");
            AccessTools.Field(typeof(App), "_appColor").SetValue(app, Accent);
            // the picture TubeKit drew for the button, so any app tile of ours looks right
            if (tubeKitApp != null)
                AccessTools.Field(typeof(App), "_appIcon").SetValue(app,
                    AccessTools.Field(typeof(App), "_appIcon").GetValue(tubeKitApp));
            Traverse.Create(app).Property("VendOS").SetValue(vendos);
            Register(vendos, app);
            // the game's UI pointer follows the app's own raycaster list
            var kept = AccessTools.Field(typeof(App), "_raycasters").GetValue(app) as System.Collections.IList;
            if (kept != null)
                foreach (var raycaster in go.GetComponents<UnityEngine.EventSystems.BaseRaycaster>())
                    if (!kept.Contains(raycaster))
                        kept.Add(raycaster);

            var screen = go.AddComponent<GameModesScreen>();
            var vendoApp = new VendoApp { App = app };
            screen.Owner = vendoApp;
            vendoApp.BuildUi(vendos);
            GameModesPlugin.Info("GameModes: the app screen is built.");
            return vendoApp;
        }

        /// <summary>Puts the app in the vendo's own list, as its ScrapeApps would have.</summary>
        static void Register(VendOS vendos, App app)
        {
            var all = Traverse.Create(vendos).Field("_allApps").GetValue() as System.Collections.IList;
            if (all != null && !all.Contains(app))
                all.Add(app);
            var unlocked = Traverse.Create(vendos).Field("_unlockedApps").GetValue();
            if (unlocked != null)
            {
                var add = unlocked.GetType().GetMethod("Add", new[] { typeof(App) });
                if (add != null)
                    add.Invoke(unlocked, new object[] { app });
            }
        }

        void BuildUi(VendOS vendos)
        {
            font = Font(vendos);
            mainPanel = Panel("main");
            Background(mainPanel);
            Label(font, "GAME MODES", 18f, -10f, 300f, 36f, 26f, Accent, mainPanel);
            Button(font, mainPanel, "HOME", 512f - 98f, -14f, 80f, 26f, Plain, () => vendos.NavigateHome());

            // a button per registered mode, so another mod's mode shows up by itself
            var modes = Modes.All;
            float gap = 8f;
            float modeWidth = (512f - 32f - gap * (modes.Count - 1)) / Mathf.Max(1, modes.Count);
            for (int i = 0; i < modes.Count; i++)
            {
                var mode = modes[i];
                modeTint[mode.Id] = Button(font, mainPanel, mode.Name.ToUpperInvariant(),
                    16f + i * (modeWidth + gap), -56f, modeWidth, 34f, Plain,
                    () => GameModesPlugin.I.ChooseMode(mode.Id));
            }

            Button(font, mainPanel, "START MATCH", 16f, -100f, 240f, 38f, Accent,
                () => GameModesPlugin.I.StartMatch());
            endImage = Button(font, mainPanel, "END MATCH", 264f, -100f, 130f, 38f, Plain,
                () => GameModesPlugin.I.EndMatch());
            end = endImage.GetComponent<Button>();
            Button(font, mainPanel, "SETTINGS", 402f, -100f, 94f, 38f, Plain, () => SetTweaks(true));

            status = Label(font, "", 18f, -146f, 476f, 56f, 15f, new Color(0.85f, 0.87f, 0.92f), mainPanel);
            Label(font, "The map's own enemies do the fighting.", 18f, -206f, 476f, 20f, 12f,
                new Color(0.6f, 0.63f, 0.7f), mainPanel);

            BuildTweaks(vendos);
        }

        void BuildTweaks(VendOS vendos)
        {
            tweaksPanel = Panel("settings");
            Background(tweaksPanel);
            Label(font, "SETTINGS", 18f, -10f, 300f, 30f, 22f, Accent, tweaksPanel);
            Button(font, tweaksPanel, "BACK", 512f - 98f, -14f, 80f, 26f, Plain, () => SetTweaks(false));
            foreach (var group in GameModesPlugin.I.OptionGroups())
            {
                AddRow(null, group.Key, false, 0);
                foreach (var option in group.Value)
                    AddRow(option.Key, option.Label, option.IsSwitch, option.Max);
            }
            Button(font, tweaksPanel, "<", 16f, -204f, 40f, 24f, Plain, () => ShowPage(page - 1));
            pageText = Label(font, "", 100f, -204f, 90f, 24f, 14f, Color.white, tweaksPanel,
                TextAlignmentOptions.Center);
            Button(font, tweaksPanel, ">", 160f, -204f, 40f, 24f, Plain, () => ShowPage(page + 1));
            ShowPage(0);
            tweaksPanel.gameObject.SetActive(false);
        }

        void AddRow(string key, string label, bool isSwitch, int max)
        {
            var rowGO = new GameObject("row", typeof(RectTransform));
            var rect = (RectTransform)rowGO.transform;
            rect.SetParent(tweaksPanel, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -44f - rows.Count % RowsPerPage * 26f);
            rect.sizeDelta = new Vector2(512f, 25f);
            var row = new Row { Key = key, Object = rowGO };
            if (key == null)
            {
                Label(font, label, 16f, -1f, 420f, 24f, 15f, Accent, rect);
            }
            else if (isSwitch)
            {
                Label(font, label, 16f, 1f, 250f, 20f, 13f, new Color(0.85f, 0.87f, 0.92f), rect);
                var state = Button(font, rect, "", 330f, 1f, 166f, 23f, Plain, () => Step(key, 1));
                row.Value = state.GetComponentInChildren<TextMeshProUGUI>();
            }
            else
            {
                Label(font, label, 16f, 1f, 214f, 20f, 13f, new Color(0.85f, 0.87f, 0.92f), rect);
                row.Value = Label(font, "", 234f, 1f, 80f, 20f, 13f, Color.white, rect, TextAlignmentOptions.Right);
                Button(font, rect, "-", 322f, 1f, 32f, 23f, Plain, () => Step(key, -1));
                Button(font, rect, "+", 358f, 1f, 32f, 23f, Plain, () => Step(key, 1));
            }
            rows.Add(row);
        }

        void ShowPage(int wanted)
        {
            int pages = Mathf.Max(1, (rows.Count + RowsPerPage - 1) / RowsPerPage);
            page = (wanted % pages + pages) % pages;
            for (int i = 0; i < rows.Count; i++)
                rows[i].Object.SetActive(i / RowsPerPage == page);
            if (pageText != null)
                pageText.text = (page + 1) + " / " + pages;
        }

        void SetTweaks(bool open)
        {
            tweaksOpen = open;
            if (mainPanel != null)
                mainPanel.gameObject.SetActive(!open);
            if (tweaksPanel != null)
                tweaksPanel.gameObject.SetActive(open);
        }

        Transform Panel(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(App.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return go.transform;
        }

        void Background(Transform parent)
        {
            var go = new GameObject("background", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.97f);
        }

        Image Button(TMP_FontAsset font, Transform parent, string label, float x, float y, float width, float height,
            Color color, Action onClick)
        {
            var go = new GameObject(label.Length > 0 ? label : "button", typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            var image = go.GetComponent<Image>();
            image.color = color;
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() =>
            {
                try { onClick(); }
                catch (Exception e) { GameModesPlugin.Warn("GameModes: " + e.Message); }
            });
            if (label.Length > 0)
                Label(font, label, 0f, 0f, width, height, 15f, Color.white, rect, TextAlignmentOptions.Center);
            return image;
        }

        static TMP_FontAsset Font(VendOS vendos)
        {
            var text = vendos.GetComponentInChildren<TMP_Text>(true);
            if (text != null && text.font != null)
                return text.font;
            var fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
            return fonts.Length > 0 ? fonts[0] : null;
        }

        TextMeshProUGUI Label(TMP_FontAsset font, string text, float x, float y, float width, float height, float size,
            Color color, Transform parent, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
        {
            var go = new GameObject("label", typeof(RectTransform), typeof(TextMeshProUGUI));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent != null ? parent : App.transform, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, height);
            var label = go.GetComponent<TextMeshProUGUI>();
            if (font != null)
                label.font = font;
            label.text = text;
            label.fontSize = size;
            label.color = color;
            label.alignment = align;
            label.raycastTarget = false;
            return label;
        }

        /// <summary>Kept current by the screen component while the vendo shows the app.</summary>
        internal void Refresh()
        {
            var plugin = GameModesPlugin.I;
            string chosen = plugin.ChosenMode;
            foreach (var pair in modeTint)
                pair.Value.color = pair.Key == chosen ? Accent : Plain;
            if (end != null)
            {
                end.interactable = plugin.Playing;
                endImage.color = plugin.Playing ? Plain : Dim;
            }
            if (tweaksOpen)
                foreach (var row in rows)
                {
                    if (row.Key != null && row.Value != null && row.Object.activeSelf)
                        row.Value.text = Shown(row.Key);
                }
            if (status == null)
                return;
            var match = plugin.Shown;
            if (match == null)
                status.text = "No match yet. Pick a mode, then START MATCH.";
            else if (match.StartedAt <= 0f)
                status.text = match.Mode.Name + ": starting...";
            else
                status.text = match.Mode.Name + "   kills " + match.Kills + "   deaths " + match.Deaths +
                    (match.Result != null ? "\n" + match.Result : "");
        }
    }

    /// <summary>Runs on the app object, so it only ticks while the vendo shows the app.</summary>
    internal sealed class GameModesScreen : MonoBehaviour
    {
        internal VendoApp Owner;

        void Update()
        {
            if (Owner != null)
                Owner.Refresh();
        }
    }
}
