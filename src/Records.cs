// Records: the best streak, the most kills, and the fastest win, for each level and mode. Kept in
// the mod's config and shown on the wrist scoreboard.
namespace Gratta.GameModes
{
    internal static class Records
    {
        /// <summary>Keeps this match's numbers if they beat the old ones.</summary>
        public static void Submit(Match match)
        {
            if (match.Kills <= 0 && match.BestStreak <= 0 && !match.Victory)
                return;
            string who = match.Map.Level + "|" + match.Mode.Id;
            Keep(who, "bestStreak", match.BestStreak);
            Keep(who, "mostKills", match.Kills);
            if (match.Victory)
                Fastest(who, match.Elapsed);
        }

        /// <summary>The records of this match's level and mode, for the scoreboard, or null.</summary>
        public static string Text(Match match)
        {
            if (match == null)
                return null;
            string who = match.Map.Level + "|" + match.Mode.Id;
            int streak = Get(who, "bestStreak", 0), kills = Get(who, "mostKills", 0);
            float fastest = Get(who, "fastestWin", 0f);
            if (streak <= 0 && kills <= 0 && fastest <= 0f)
                return null;
            string text = "Best  streak " + streak + "   kills " + kills;
            if (fastest > 0f)
                text += "\nFastest win  " + (int)fastest / 60 + ":" + ((int)fastest % 60).ToString("00");
            return text;
        }

        static void Keep(string who, string kind, int value)
        {
            if (value <= 0)
                return;
            var entry = GameModesPlugin.I.Config.Bind("Records", who + "|" + kind, 0,
                "Set by GameModes: the best " + kind + " on " + who + ".");
            if (value > entry.Value)
            {
                entry.Value = value;
                GameModesPlugin.Info("GameModes: a new record on " + who + ": " + kind + " " + value + ".");
            }
        }

        static void Fastest(string who, float seconds)
        {
            if (seconds <= 0f)
                return;
            var entry = GameModesPlugin.I.Config.Bind("Records", who + "|fastestWin", 0f,
                "Set by GameModes: the fastest win on " + who + ", in seconds.");
            if (entry.Value <= 0f || seconds < entry.Value)
            {
                entry.Value = seconds;
                GameModesPlugin.Info("GameModes: a new record on " + who + ": fastest win in " + seconds.ToString("0.0") + " s.");
            }
        }

        static T Get<T>(string who, string kind, T empty)
        {
            return GameModesPlugin.I.Config.Bind("Records", who + "|" + kind, empty, "").Value;
        }
    }
}