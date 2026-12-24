// The wrist scoreboard: a panel of Configurable Wrist Menus. Without that mod there is no
// scoreboard and everything else works.
using UnityEngine;

namespace Gratta.GameModes
{
    internal static class Scoreboard
    {
        internal static WristMenuApi Panel;

        public static void Setup()
        {
            Panel = WristMenuApi.Add("gamemodes.scoreboard", "Scoreboard");
            if (!Panel.Installed)
            {
                GameModesPlugin.Info("GameModes: install Configurable Wrist Menus for the wrist scoreboard.");
                return;
            }
            var keep = Panel.Toggle("result", "Result after a match", true);
            Panel.ShowWhen(() => Shown != null && (GameModesPlugin.I.Playing || keep()));
            Line("mode", "Mode", m => m.Mode.Name + (m.StartedAt <= 0f ? "\nGet ready..." : ""));
            Line("result", "Result", m => m.Result == null ? null : "<color=" + Panel.Accent + ">" + m.Result + "</color>");
            Line("objective", "Mode progress", m => m.StartedAt <= 0f ? null : m.Mode.Status(m));
            Line("kills", "Kills", m => "Kills  " + m.Kills);
            Line("deaths", "Deaths", m => "Deaths  " + m.Deaths);
            Line("ratio", "Kills per death", m => "K/D  " + (m.Kills / (float)Mathf.Max(1, m.Deaths)).ToString("0.0"), false);
            Line("streak", "Streak", m => "Streak  " + m.Streak + "   best " + m.BestStreak);
            Line("time", "Time", Clock);
            Line("records", "Records", m => Records.Text(m));
        }

        static Match Shown { get { return GameModesPlugin.I.Shown; } }

        static void Line(string key, string label, System.Func<Match, string> text, bool on = true)
        {
            Panel.Line(key, label, () => Shown == null ? null : text(Shown), on);
        }

        static string Clock(Match match)
        {
            float limit = match.Number("timeLimit") * 60f;
            float seconds = limit > 0f ? Mathf.Max(0f, limit - match.Elapsed) : match.Elapsed;
            return (limit > 0f ? "Time left  " : "Time  ") + (int)seconds / 60 + ":" + ((int)seconds % 60).ToString("00");
        }
    }
}
