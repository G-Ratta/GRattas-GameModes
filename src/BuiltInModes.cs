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
            match.Log("first to " + match.Number("killTarget") + " kills wins.");
            Arm(match);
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

        public override void OnRespawn(Match match) { Arm(match); }

        static void Arm(Match match)
        {
            var weapon = match.Loadout();
            if (weapon != null)
                match.GiveWeapon(weapon);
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
        int wave, lives;

        public override string Id { get { return "survival"; } }
        public override string Name { get { return "Survival"; } }

        public override void Declare(OptionList options)
        {
            options.Number("waves", "Survival: waves", 5, 20);
            options.Number("waveSeconds", "Survival: seconds per wave", 45, 120);
            options.Number("lives", "Survival: lives", 3, 10);
        }

        public override void OnStart(Match match)
        {
            wave = 1;
            lives = Mathf.Max(1, match.Number("lives"));
            match.Log("survive " + Waves(match) + " waves of " + Seconds(match) + " seconds; the enemies grow each wave.");
            Arm(match);
            Ramp(match);
        }

        public override void OnTick(Match match)
        {
            int waveLength = Seconds(match);
            int waves = Waves(match);
            int wanted = 1 + (int)(match.Elapsed / waveLength);
            if (wanted > wave && wanted <= waves)
            {
                wave = wanted;
                match.UpSound();
                match.Log("wave " + wave + " of " + waves + ".");
                Ramp(match);
            }
            if (match.Elapsed >= waves * waveLength)
                match.Win("survived all " + waves + " waves.");
        }

        public override void OnDeath(Match match)
        {
            lives--;
            if (lives <= 0)
            {
                match.Lose("overrun on wave " + wave + " of " + Waves(match) + ".");
                return;
            }
            match.Log("killed - " + lives + (lives == 1 ? " life" : " lives") + " left.");
            match.DownSound();
        }

        public override void OnRespawn(Match match) { Arm(match); }

        public override string Status(Match match)
        {
            if (match.StartedAt <= 0f)
                return null;
            int waveLength = Seconds(match);
            float left = Mathf.Max(0f, waveLength - (match.Elapsed - (wave - 1) * waveLength));
            return "Wave " + wave + " / " + Waves(match) + "   " + (int)left + "s left\nLives " + lives;
        }

        int Waves(Match match) { return Mathf.Max(1, match.Number("waves")); }
        int Seconds(Match match) { return Mathf.Max(5, match.Number("waveSeconds")); }

        static void Arm(Match match)
        {
            var weapon = match.Loadout();
            if (weapon != null)
                match.GiveWeapon(weapon);
        }

        /// <summary>Every wave: one more enemy per spawn point, coming back faster, and respawning
        /// even when the player stands on the spawn.</summary>
        void Ramp(Match match)
        {
            match.Override("enemiesPerSpawn", Mathf.Min(8, wave));
            match.Override("enemyRespawn", Mathf.Max(3, 30 - wave * 4));
            match.Override("respawnDistance", 0);
            if (match.Number("removeBodies") < 0)
                match.Override("removeBodies", 10);
        }
    }
}
