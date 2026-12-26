// Desktop self-test. Needs a map with a map file: run it with --also <Nuketown's plugin folder>.
using System.Collections;
using System.Collections.Generic;
using TubeKit;
using Footlong;
using UnityEngine;

namespace Gratta.GameModes
{
    public partial class GameModesPlugin
    {
        void AddSelfTests()
        {
            Mod.SelfTest.Suite("main", Main, new SelfTestOptions { TimeLimitSeconds = 600 });
        }

        static int Living()
        {
            int living = 0;
            foreach (var group in Enemies.Groups())
                foreach (UnityEngine.Component c in (IEnumerable)group.Field("Alive").GetValue())
                    if (c != null && !((Footlong.Sosig)c).Dead)
                        living++;
            return living;
        }

        static Transform VendoObject()
        {
            var go = GameObject.Find("Functional Items/VendoMK1/VendOS");
            if (go != null)
                return go.transform;
            foreach (var t in UnityEngine.Object.FindObjectsOfType<Transform>())
                if (t.name == "VendOS")
                    return t;
            return null;
        }

        IEnumerator Main(SelfTestRun run)
        {
            run.Stage("a map with a map file loads", 240);
            run.Check("a map file was found", maps.Count > 0, "no *.gamemodes.json");
            yield return run.Guard("loading", run.LoadLevel("extref://gratta.nuketo/Scene/Nuketown"));
            yield return run.WaitGame(2.5f);
            run.Check("the map waits quietly before a match", Living() == 0, Living() + " enem(ies) already out");
            if (!run.Check("the level is matched to its map file", current != null, "no match for the scene"))
                yield break;

            run.Stage("every weapon", 120);
            var problems = new List<string>();
            var weapons = WeaponsFor(current);
            foreach (var w in weapons)
            {
                var problem = Handout.Problem(w);
                if (problem != null)
                    problems.Add(w.Gun + ": " + problem);
            }
            run.Check("every weapon loads", weapons.Count > 0 && problems.Count == 0,
                weapons.Count + " weapon(s) " + string.Join("; ", problems.ToArray()));

            run.Stage("the app and a Gun Game", 180);
            // clear the wandering enemies and stop respawns: a stray bullet would demote the gun
            // mid-test (the game doing its job, but not what this stage checks)
            numbers["enemiesPerSpawn"].Value = 0;
            var doomed = new List<Sosig>();
            foreach (var group in Enemies.Groups())
                foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                    if (c is Sosig sosig && sosig != null && !sosig.Dead)
                        doomed.Add(sosig);
            foreach (var sosig in doomed)
                Singleton<AIManager>.I.DestroySosig(sosig);
            yield return run.WaitGame(1f);
            var vendo = VendoObject();
            Transform face = null;
            if (vendo != null)
                foreach (var t in vendo.GetComponentsInChildren<Transform>(true))
                    if (t.name == "VendOS3DToUICollider")
                        face = t;
            var head = Singleton<Player>.I.Head;
            var eye = head.position;
            var look = head.position + head.forward;
            if (vendo != null && face != null)
            {
                var toPlayer = head.position - face.position;
                toPlayer.y = 0f;
                toPlayer.Normalize();
                eye = face.position + toPlayer * 0.9f + Vector3.up * 0.9f;
                look = face.position;
                yield return run.WaitGame(0.5f);
                yield return run.Picture("vendo_main", eye, look, 60f);
            }
            yield return run.PressVendoButton(button);
            modeChoice.Value = "gungame";
            if (vendo != null)
            {
                yield return run.WaitGame(0.5f);
                yield return run.Picture("vendo_app", eye, look, 60f);
            }
            run.Check("the button opens the GameModes app", run.VendoCurrentApp() == "GameModes",
                "the VendO shows '" + (run.VendoCurrentApp() ?? "nothing") + "'");
            VendoApp.ShowTweaks(true);
            yield return run.WaitGame(0.5f);
            run.Check("the app shows its settings", VendoApp.TweaksOpen, "the settings are not up");
            if (vendo != null)
                yield return run.Picture("vendo_tweaks", eye, look, 60f);
            if (vendo != null)
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null)
                {
                    var modules = new List<string>();
                    foreach (var module in es.GetComponents<UnityEngine.EventSystems.BaseInputModule>())
                        modules.Add(module.GetType().Name);
                    run.Log("EventSystem modules: " + string.Join(" ", modules.ToArray()));
                }
                foreach (var app in vendo.GetComponentsInChildren<Footlong.VendOS.App>(true))
                {
                    var raycasters = new List<string>();
                    foreach (var r in app.GetComponents<UnityEngine.EventSystems.BaseRaycaster>())
                        raycasters.Add(r.GetType().Name + (r.enabled ? "" : "(off)"));
                    var kept = new List<string>();
                    var list = HarmonyLib.Traverse.Create(app).Field("_raycasters").GetValue() as System.Collections.IEnumerable;
                    if (list != null)
                        foreach (var x in list)
                            kept.Add(x != null ? x.GetType().Name : "null");
                    run.Log("app '" + app.AppName + "': raycasters [" + string.Join(" ", raycasters.ToArray()) +
                        "] kept [" + string.Join(" ", kept.ToArray()) + "]");
                }
            }
            int before = numbers["countdown"].Value;
            VendoApp.Step("countdown", 1);
            run.Check("a setting steps up in the app", numbers["countdown"].Value != before,
                "was " + before + ", now " + numbers["countdown"].Value);
            VendoApp.Step("countdown", -1);
            run.Check("and steps back down", numbers["countdown"].Value == before,
                "was " + before + ", now " + numbers["countdown"].Value);
            VendoApp.ShowTweaks(false);
            yield return run.WaitGame(0.3f);
            GameModesPlugin.I.StartMatch();
            run.Check("START MATCH works", match != null);
            for (int w = 0; w < 30 && (match == null || !match.Running); w++) yield return run.WaitGame(1f);
            run.Check("the match runs after the countdown", match != null && match.Running);
            var gun = (GunGame)Modes.Find("gungame");
            for (int i = 0; i < 3; i++)
            {
                CountKill();
                yield return run.WaitGame(0.5f);
            }
            run.Check("three kills promote", gun.Step == 1, "step " + gun.Step);
            var board = Scoreboard.Panel;
            run.Check("the scoreboard shows the match", board.CurrentText.Contains("Gun 2 / 16") &&
                board.CurrentText.Contains("Kills  3"), board.CurrentText);
            board.Show = "always";
            yield return run.WaitGame(1f);
            run.Check("the scoreboard is on the wrist", board.IsVisible, "hidden");
            if (board.IsVisible)
                yield return run.Picture("scoreboard", board.Transform.position - board.Transform.forward * 0.45f,
                    board.Transform.position, 45f);
            board.Show = "look";
            match.Mode.OnDeath(match);
            run.Check("a death demotes", gun.Step == 0, "step " + gun.Step);
            match.Mode.OnRespawn(match);
            yield return run.WaitGame(0.5f);
            GameModesPlugin.I.EndMatch();
            run.Check("END MATCH works", match == null);
            numbers["enemiesPerSpawn"].Value = -1;
            // the old page stays as the fallback when the screen cannot be built
            VendoApp.OpenPage();
            yield return run.WaitGame(0.8f);
            run.Check("the config page still opens as the fallback", run.VendoCurrentApp() == "ConfiguR",
                "the VendO shows '" + (run.VendoCurrentApp() ?? "nothing") + "'");
            var countdownRow = optionRows["countdown"];
            bool moved = run.SetSetting(countdownRow, "5");
            yield return run.WaitGame(1.5f);
            string shown = run.SettingShown(countdownRow);
            run.Check("a config page slider keeps its value", moved && numbers["countdown"].Value == 5 && shown == "5",
                "set=" + moved + ", entry=" + numbers["countdown"].Value + ", shows '" + shown + "'");
            numbers["countdown"].Value = -1;
            if (vendo != null)
            {
                var vendos = vendo.GetComponentInChildren<Footlong.VendOS.VendOS>(true);
                Footlong.VendOS.App ours = null;
                foreach (var app in vendo.GetComponentsInChildren<Footlong.VendOS.App>(true))
                    if (app.AppName == "GameModes")
                        ours = app;
                run.Check("the vendo carries the GameModes app", ours != null, "no app object");
                if (vendos != null && ours != null)
                {
                    vendos.NavigateAppState(ours, null);
                    yield return run.WaitGame(1.5f);
                    run.Check("the app opens from the vendo's app list", vendos.CurrentApp == ours,
                        "current=" + (vendos.CurrentApp != null ? vendos.CurrentApp.AppName : "none"));
                    yield return run.Picture("vendo_ourapp", eye, look, 60f);
                    vendos.NavigateHome();
                    yield return run.WaitGame(1.5f);
                    run.Check("home leaves the app", vendos.CurrentApp != null && vendos.CurrentApp.AppName == "VendOS",
                        "current=" + (vendos.CurrentApp != null ? vendos.CurrentApp.AppName : "none"));
                }
            }

            run.Stage("enemy respawning", 90);
            // one side only: this stage counts heads, and two factions shooting each other would
            // change the count while it watches
            switches["ffaFactions"].Value = "off";
            numbers["enemiesPerSpawn"].Value = 2;
            numbers["enemyRespawn"].Value = 1;
            numbers["respawnDistance"].Value = 0;
            numbers["removeBodies"].Value = 1;
            modeChoice.Value = "ffa";
            GameModesPlugin.I.StartMatch();
            for (int w = 0; w < 30 && (match == null || !match.Running); w++) yield return run.WaitGame(1f);
            yield return run.WaitGame(6f);
            int spawns = 0;
            foreach (var group in Enemies.Groups())
                spawns++;
            run.Check("the level has enemy spawns", spawns > 0, spawns + " spawn(s)");
            for (int w = 0; w < 20 && Living() < spawns * 2; w++) yield return run.WaitGame(1f);
            run.Check("the match spawns two enemies per spawn point", Living() == spawns * 2, Living() + " living");
            var mixNames = Enemies.MixedNames;
            var used = new List<string>();
            foreach (var group in Enemies.Groups())
            {
                var profile = group.Field("Profile").GetValue() as UnityEngine.Object;
                if (profile != null && !used.Contains(profile.name))
                    used.Add(profile.name);
            }
            bool fromMix = used.Count > 0;
            foreach (var name in used)
                if (!mixNames.Contains(name))
                    fromMix = false;
            run.Check("the spawns mix enemy types", fromMix,
                used.Count + " type(s) used: " + string.Join(", ", used.ToArray()));
            foreach (var group in Enemies.Groups())
            {
                var alive = group.Field("Alive").GetValue() as List<UnityEngine.Component>;
                if (alive != null && alive.Count > 0)
                {
                    Footlong.Singleton<Footlong.AIManager>.I.DestroySosig((Footlong.Sosig)alive[0]);
                    break;
                }
            }
            yield return run.WaitGame(0.3f);
            run.Check("one is gone", Living() == spawns * 2 - 1, Living() + " living");
            for (int w = 0; w < 30 && Living() < spawns * 2; w++) yield return run.WaitGame(1f);
            run.Check("it respawns", Living() == spawns * 2, Living() + " living");
            GameModesPlugin.I.EndMatch();
            float restored = 0;
            foreach (var group in Enemies.Groups())
                restored = group.Field("Enemy").Field<float>("Respawn").Value;
            run.Check("END MATCH puts the map's respawn time back", restored == 30f, restored + " s");
            for (int w = 0; w < 20 && Living() > 0; w++) yield return run.WaitGame(1f);
            run.Check("ending a match clears the field", Living() == 0, Living() + " living");
            foreach (var key in new[] { "enemiesPerSpawn", "enemyRespawn", "respawnDistance", "removeBodies" })
                numbers[key].Value = -1;
            switches["ffaFactions"].Value = MapDefault;

            run.Stage("a Free For All", 60);
            modeChoice.Value = "ffa";
            GameModesPlugin.I.StartMatch();
            for (int w = 0; w < 30 && (match == null || !match.Running); w++) yield return run.WaitGame(1f);
            int sideA = 0, sideB = 0;
            foreach (var group in Enemies.Groups())
            {
                var team = group.Field("Enemy").Field<string>("Team").Value;
                if (team == "hostile")
                    sideA++;
                else if (team == "infected")
                    sideB++;
            }
            run.Check("the FFA spawn points take sides", sideA > 0 && sideB > 0, sideA + " hostile, " + sideB + " infected");
            int target = match != null ? match.Number("killTarget") : 0;
            for (int i = 0; i < target; i++)
                CountKill();
            run.Check("reaching the target wins and ends the match", target > 0 && match == null, "target " + target);
            int infected = 0;
            foreach (var group in Enemies.Groups())
                if (group.Field("Enemy").Field<string>("Team").Value == "infected")
                    infected++;
            run.Check("ending the match puts the spawn teams back", infected == 0, infected + " still infected");
            var record = Records.Text(GameModesPlugin.I.Shown);
            run.Check("the win is kept as a record", record != null && record.Contains("streak") && record.Contains("Fastest"),
                record ?? "no record");
            run.Check("the scoreboard shows the record", Scoreboard.Panel.CurrentText.Contains("streak"), Scoreboard.Panel.CurrentText);

            run.Stage("a Survival", 180);
            modeChoice.Value = "survival";
            numbers["rounds"].Value = 2;
            numbers["breakSeconds"].Value = 3;
            numbers["lives"].Value = 10;
            GameModesPlugin.I.StartMatch();
            for (int w = 0; w < 30 && (match == null || !match.Running); w++) yield return run.WaitGame(1f);
            run.Check("survival begins", match != null && match.Running);
            run.Check("the survival shop opens with 200 Scrap",
                VendoApi.Installed && VendoApi.Balance(VendoEconomy.Scrap) == 200,
                VendoApi.Installed ? "Scrap " + VendoApi.Balance(VendoEconomy.Scrap) : "the vendo framework is not installed");
            run.Check("round one unlocks only the pistols",
                VendoEconomy.UnlockAt(1) && !VendoEconomy.UnlockAt(4) && VendoEconomy.RuleAttached("M4A1"),
                "round 1 " + VendoEconomy.UnlockAt(1) + ", round 4 " + VendoEconomy.UnlockAt(4) +
                ", rule " + VendoEconomy.RuleAttached("M4A1"));
            run.Check("a locked gun keeps its price", VendoEconomy.PriceOf("M4A1") == 550,
                "M4A1 " + VendoEconomy.PriceOf("M4A1") + " Scrap");
            int points = 0;
            foreach (var group in Enemies.Groups())
                points++;
            for (int w = 0; w < 20 && Enemies.Alive() < points; w++) yield return run.WaitGame(1f);
            run.Check("round one sends one enemy per spawn point", points > 0 && Enemies.Alive() == points,
                Enemies.Alive() + " of " + points + " standing");
            run.Check("round one sends the simple officers",
                Enemies.MixedNames.Count == 1 && Enemies.MixedNames[0] == "SProfile_AlertResponse_Officer",
                string.Join(", ", Enemies.MixedNames.ToArray()));
            int scrapBefore = VendoApi.Balance(VendoEconomy.Scrap);
            CountKill();
            run.Check("a kill pays scrap", VendoApi.Balance(VendoEconomy.Scrap) == scrapBefore + 25,
                scrapBefore + " -> " + VendoApi.Balance(VendoEconomy.Scrap));
            foreach (var group in Enemies.Groups())
            {
                var alive = group.Field("Alive").GetValue() as List<UnityEngine.Component>;
                if (alive != null && alive.Count > 0)
                {
                    Singleton<AIManager>.I.DestroySosig((Sosig)alive[0]);
                    break;
                }
            }
            yield return run.WaitGame(3f);
            run.Check("no reinforcements mid-round", Enemies.Alive() == points - 1, Enemies.Alive() + " standing");
            var doomedNow = new List<Sosig>();
            foreach (var group in Enemies.Groups())
                foreach (Component c in (IEnumerable)group.Field("Alive").GetValue())
                    if (c is Sosig sosig && sosig != null && !sosig.Dead)
                        doomedNow.Add(sosig);
            foreach (var sosig in doomedNow)
                Singleton<AIManager>.I.DestroySosig(sosig);
            for (int w = 0; w < 30 && Enemies.Alive() < points * 2; w++) yield return run.WaitGame(1f);
            run.Check("the next round brings a bigger wave", Enemies.Alive() == points * 2, Enemies.Alive() + " standing");
            run.Check("and tougher enemies", Enemies.MixedNames.Count > 1, string.Join(", ", Enemies.MixedNames.ToArray()));
            run.Check("clearing a round pays out", VendoApi.Balance(VendoEconomy.Scrap) == scrapBefore + 25 + 75,
                "Scrap " + VendoApi.Balance(VendoEconomy.Scrap));
            run.Check("round two unlocks the SMGs", VendoEconomy.UnlockAt(2) && !VendoEconomy.UnlockAt(4),
                "round 2 " + VendoEconomy.UnlockAt(2) + ", round 4 " + VendoEconomy.UnlockAt(4));
            for (int d = 0; match != null && d < 20; d++)
                match.Mode.OnDeath(match);
            yield return run.WaitGame(0.5f);
            string ending = GameModesPlugin.I.Shown != null ? GameModesPlugin.I.Shown.Result : null;
            run.Check("running out of lives ends it", match == null && ending != null && ending.Contains("overrun"),
                match == null ? (ending ?? "no result") : "still running");
            run.Check("the shop closes outside survival",
                VendoEconomy.UnlockAt(4) && VendoEconomy.PriceOf("M4A1") == 0,
                "round 4 open " + VendoEconomy.UnlockAt(4) + ", price " + VendoEconomy.PriceOf("M4A1"));
            numbers["rounds"].Value = -1;
            numbers["breakSeconds"].Value = -1;
            numbers["lives"].Value = -1;
            modeChoice.Value = MapDefault;
            run.Stage("back to the Hub", 180);
            yield return run.Guard("returning", run.ReturnToHub());
            yield return run.WaitGame(1f);
            run.Check("the app is gone outside the map", current == null);
        }
    }
}
