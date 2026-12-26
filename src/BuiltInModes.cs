// Free For All and Gun Game. Also the example to copy for a mode of your own.
using System.Collections.Generic;
using UnityEngine;

namespace Gratta.GameModes
{
    sealed class FreeForAll : GameMode
    {
        int score;

        public override string Id { get { return "ffa"; } }
        public override string Name { get { return "Free For All"; } }

        public override void Declare(OptionList options)
        {
            options.Number("killTarget", "FFA: kills to win", 25, 200);
            options.Number("deathPenalty", "FFA: kills lost on death", 0, 10);
            options.Switch("ffaFactions", "FFA: sosigs fight each other", true);
        }

        public override string Status(Match match)
        {
            return "Score  " + score + " / " + Mathf.Max(1, match.Number("killTarget"));
        }

        public override void OnStart(Match match)
        {
            score = 0;
            if (match.Switch("ffaFactions"))
                Enemies.SplitTeams(new[] { "hostile", "infected" });
            match.Log("first to " + match.Number("killTarget") + " kills wins - bring your own kit.");
        }

        public override void OnKill(Match match)
        {
            score++;
            int target = Mathf.Max(1, match.Number("killTarget"));
            if (score >= target)
            {
                match.Win("target of " + target + " kills reached - you win!");
                return;
            }
            match.Log("kill " + score + " of " + target + ".");
            match.KillSound();
        }

        public override void OnDeath(Match match)
        {
            score = Mathf.Max(0, score - match.Number("deathPenalty"));
            match.DownSound();
        }

    }

    sealed class GunGame : GameMode
    {
        List<WeaponSpec> ladder = new List<WeaponSpec>();
        internal int Step { get; private set; }
        int stepKills;

        public override string Id { get { return "gungame"; } }
        public override string Name { get { return "Gun Game"; } }

        public override void Declare(OptionList options)
        {
            options.Number("killsPerPromotion", "Gun Game: kills per gun", 3, 10);
            options.Number("levelsLostOnDeath", "Gun Game: guns lost on death", 1, 5);
            options.Switch("randomOrder", "Gun Game: random order", false);
        }

        public override string Status(Match match)
        {
            if (ladder.Count == 0)
                return null;
            var text = "Gun " + (Step + 1) + " / " + ladder.Count + "   " + stepKills + " / " +
                       Mathf.Max(1, match.Number("killsPerPromotion")) + " kills\n" + Short(ladder[Step]);
            return Step + 1 < ladder.Count ? text + "\nnext: " + Short(ladder[Step + 1]) : text + "\nlast gun!";
        }

        static string Short(WeaponSpec weapon)
        {
            return weapon.Gun.Substring(weapon.Gun.LastIndexOf('/') + 1).Replace('_', ' ');
        }

        public override void OnStart(Match match)
        {
            Step = 0;
            stepKills = 0;
            ladder = match.Weapons();
            if (match.Switch("randomOrder"))
                for (int i = ladder.Count - 1; i > 0; i--)
                {
                    int j = Random.Range(0, i + 1);
                    var swap = ladder[i];
                    ladder[i] = ladder[j];
                    ladder[j] = swap;
                }
            if (ladder.Count == 0)
            {
                match.Log("the weapon list is empty.");
                return;
            }
            match.GiveWeapon(ladder[0]);
        }

        public override void OnKill(Match match)
        {
            if (ladder.Count == 0)
                return;
            int need = Mathf.Max(1, match.Number("killsPerPromotion"));
            if (++stepKills < need)
            {
                match.Log("kill " + stepKills + " of " + need + " with gun " + (Step + 1) + " of " + ladder.Count + ".");
                match.KillSound();
                return;
            }
            stepKills = 0;
            if (Step + 1 >= ladder.Count)
            {
                match.Win("all " + ladder.Count + " weapons done - you win!");
                return;
            }
            Step++;
            match.UpSound();
            match.GiveWeapon(ladder[Step]);
        }

        public override void OnDeath(Match match)
        {
            int lost = match.Number("levelsLostOnDeath");
            Step = Mathf.Max(0, Step - lost);
            if (lost > 0)
                stepKills = 0;
            match.Log("you were killed - gun " + (Step + 1) + " of " + ladder.Count + " when you respawn.");
            match.DownSound();
        }

        // handed out here, not at death: the game drops whatever a dying player holds
        public override void OnRespawn(Match match)
        {
            if (Step < ladder.Count)
                match.GiveWeapon(ladder[Step]);
        }
    }

    sealed class Survival : GameMode
    {
        // the round's enemy types: simple officers first, then harder as the rounds go on
        static readonly string[][] Tiers =
        {
            new[] { "SProfile_AlertResponse_Officer" },
            new[] { "SProfile_AlertResponse_Officer", "SProfile_AlertResponse_Rifler", "SProfile_AlertResponse_Scout" },
            new[] { "SProfile_AlertResponse_Officer", "SProfile_AlertResponse_Rifler", "SProfile_AlertResponse_Scout",
                "SProfile_AlertResponse_Medic" },
            new[] { "SProfile_AlertResponse_Rifler", "SProfile_AlertResponse_Scout", "SProfile_AlertResponse_Medic",
                "SProfile_SoSecGuard_T1" },
            new[] { "SProfile_AlertResponse_Rifler", "SProfile_AlertResponse_Scout", "SProfile_AlertResponse_Medic",
                "SProfile_SoSecGuard_T1", "SProfile_SoSecSergeant", "SProfile_SoSecGuard_Sweeper" },
        };

        int round, lives;
        bool sawAny, waiting;
        float nextAt;

        public override string Id { get { return "survival"; } }
        public override string Name { get { return "Survival"; } }

        public override void Declare(OptionList options)
        {
            options.Number("rounds", "Survival: rounds", 5, 30);
            options.Number("breakSeconds", "Survival: break between rounds (seconds)", 8, 30);
            options.Number("lives", "Survival: lives", 3, 10);
            options.Number("scrapStart", "Survival: scrap to start", 200, 1000);
            options.Number("scrapPerKill", "Survival: scrap per kill", 25, 200);
            options.Number("scrapPerRound", "Survival: scrap per round cleared", 75, 500);
        }

        public override void OnStart(Match match)
        {
            round = 0;
            lives = Mathf.Max(1, match.Number("lives"));
            // a round never refills: its enemies are the round
            match.Override("enemyRespawn", 99999);
            VendoEconomy.FreshRun(Mathf.Max(0, match.Number("scrapStart")));
            StartRound(match, 1);
        }

        void StartRound(Match match, int wanted)
        {
            round = wanted;
            waiting = false;
            sawAny = false;
            Enemies.SetMix(Tiers[Mathf.Min(round - 1, Tiers.Length - 1)]);
            match.Override("enemiesPerSpawn", Mathf.Min(8, round));
            Enemies.SpawnNow(match);
            match.UpSound();
            match.Log("round " + round + " of " + Rounds(match) + " - " + Mathf.Min(8, round) +
                " enem(ies) per spawn point.");
        }

        public override void OnTick(Match match)
        {
            if (waiting)
            {
                if (Time.time >= nextAt)
                    StartRound(match, round + 1);
                return;
            }
            int alive = Enemies.Alive();
            if (!sawAny)
            {
                if (alive > 0)
                    sawAny = true;
                return;
            }
            if (alive > 0 || Enemies.Coming() > 0)
                return;
            if (round >= Rounds(match))
            {
                match.Win("cleared all " + round + " rounds.");
                return;
            }
            waiting = true;
            nextAt = Time.time + Break(match);
            VendoEconomy.Bank(match.Number("scrapPerRound") * round, "round " + round + " cleared");
            match.UpSound();
            match.Log("round " + round + " cleared - next round in " + Break(match) + " second(s).");
        }

        public override void OnKill(Match match)
        {
            VendoEconomy.Bank(match.Number("scrapPerKill"), "a survival kill");
        }

        public override void OnDeath(Match match)
        {
            lives--;
            if (lives <= 0)
            {
                match.Lose("overrun on round " + round + " of " + Rounds(match) + ".");
                return;
            }
            match.Log("killed - " + lives + (lives == 1 ? " life" : " lives") + " left.");
            match.DownSound();
        }

        public override void OnEnd(Match match)
        {
            Enemies.SetMix(null);
            VendoEconomy.Close();
        }

        /// <summary>The round now, 0 while no match runs.</summary>
        internal int Round { get { return round; } }

        public override string Status(Match match)
        {
            if (match.StartedAt <= 0f)
                return null;
            if (waiting)
                return "Round " + round + " / " + Rounds(match) + " cleared\nNext round in " +
                    Mathf.Max(0, (int)(nextAt - Time.time)) + "s\nLives " + lives +
                    "   Scrap " + VendoApi.Balance(VendoEconomy.Scrap);
            return "Round " + round + " / " + Rounds(match) + "   enemies left " + Enemies.Alive() +
                "\nLives " + lives + "   Scrap " + VendoApi.Balance(VendoEconomy.Scrap);
        }

        int Rounds(Match match) { return Mathf.Max(1, match.Number("rounds")); }
        int Break(Match match) { return Mathf.Max(0, match.Number("breakSeconds")); }
    }
}