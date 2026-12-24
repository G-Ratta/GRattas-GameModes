// The GAME MODES app screen: our own vendo app, opened by the GAME MODES tile instead of the
// ConfiguR page. The page stays as the full settings list, reached from this screen's SETTINGS
// button (and as the fallback when the screen cannot be built).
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

        static VendoApp instance;
        static VendoButtonPress lastPress;

        internal App App;
        readonly Dictionary<string, Image> modeTint = new Dictionary<string, Image>();
        TextMeshProUGUI status;
        Button end;
        Image endImage;

        public static void Forget() { instance = null; }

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

        /// <summary>The SETTINGS button, and the fallback: the ConfiguR page with every tweak.</summary>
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
            // the game's UI pointer follows the app's own raycaster list: without this the hand's
            // beam has nothing to point at over this screen and disappears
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
            var rect = (RectTransform)App.transform;
            float width = rect.rect.width > 1f ? rect.rect.width : 512f;
            var font = Font(vendos);

            Background();
            Label(font, "GAME MODES", 18f, -10f, 300f, 36f, 26f, Accent);
            Button(font, "HOME", width - 98f, -14f, 80f, 26f, Plain, () => vendos.NavigateHome());

            // a button per registered mode, so another mod's mode shows up by itself
            var modes = Modes.All;
            float gap = 8f;
            float modeWidth = (width - 32f - gap * (modes.Count - 1)) / Mathf.Max(1, modes.Count);
            for (int i = 0; i < modes.Count; i++)
            {
                var mode = modes[i];
                modeTint[mode.Id] = Button(font, mode.Name.ToUpperInvariant(), 16f + i * (modeWidth + gap), -56f,
                    modeWidth, 34f, Plain, () => GameModesPlugin.I.ChooseMode(mode.Id));
            }

            Button(font, "START MATCH", 16f, -100f, 240f, 38f, Accent, () => GameModesPlugin.I.StartMatch());
            endImage = Button(font, "END MATCH", 264f, -100f, 130f, 38f, Plain, () => GameModesPlugin.I.EndMatch());
            end = endImage.GetComponent<Button>();
            Button(font, "SETTINGS", 402f, -100f, 94f, 38f, Plain, OpenPage);

            status = Label(font, "", 18f, -146f, width - 36f, 56f, 15f, new Color(0.85f, 0.87f, 0.92f));
            Label(font, "The map's own enemies do the fighting.", 18f, -206f, width - 36f, 20f, 12f,
                new Color(0.6f, 0.63f, 0.7f));
        }

        void Background()
        {
            var go = new GameObject("background", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(App.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = new Color(0.05f, 0.06f, 0.09f, 0.97f);
        }

        Image Button(TMP_FontAsset font, string label, float x, float y, float width, float height, Color color, Action onClick)
        {
            var go = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
            var rect = (RectTransform)go.transform;
            rect.SetParent(App.transform, false);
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
            Label(font, label, 0f, 0f, width, height, 17f, Color.white, rect, TextAlignmentOptions.Center);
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
            Color color, RectTransform parent = null, TextAlignmentOptions align = TextAlignmentOptions.TopLeft)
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
