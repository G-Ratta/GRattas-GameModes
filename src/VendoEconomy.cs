// The survival shop: Scrap, earned in Survival and spent on guns at the VendO, with the heavier guns
// locked until their round. Uses GRatta's Configable Vendo Framework through the copy-in API; without
// the framework, survival plays on with no economy and the guns stay free.
using System;

namespace Gratta.GameModes
{
    internal static class VendoEconomy
    {
        internal const string Scrap = "gamemodes:scrap";

        sealed class Gate
        {
            public string Gun;
            public int Price, MinRound;
            public object Policy;
        }

        // pistols first, then heavier gear as the rounds go on
        static readonly Gate[] Gates =
        {
            new Gate { Gun = "G17Gen3", Price = 100, MinRound = 1 },
            new Gate { Gun = "M1911A1", Price = 120, MinRound = 1 },
            new Gate { Gun = "Model442Revolver", Price = 150, MinRound = 1 },
            new Gate { Gun = "PythonRevolver", Price = 180, MinRound = 1 },
            new Gate { Gun = "HPoint380Tactical", Price = 200, MinRound = 2 },
            new Gate { Gun = "Vz61Skorpion", Price = 250, MinRound = 2 },
            new Gate { Gun = "Model37", Price = 275, MinRound = 2 },
            new Gate { Gun = "SterlingMk4", Price = 300, MinRound = 2 },
            new Gate { Gun = "R1022Tactical", Price = 350, MinRound = 3 },
            new Gate { Gun = "P90_Tactical", Price = 450, MinRound = 3 },
            new Gate { Gun = "M4A1", Price = 550, MinRound = 4 },
            new Gate { Gun = "AK74", Price = 550, MinRound = 4 },
            new Gate { Gun = "SCARL", Price = 600, MinRound = 4 },
            new Gate { Gun = "SCARH", Price = 700, MinRound = 5 },
            new Gate { Gun = "M24A2", Price = 750, MinRound = 5 },
            new Gate { Gun = "USAS12", Price = 800, MinRound = 5 },
        };

        /// <summary>Awake: the currency and a policy per gun. The guns stay free and unlocked until a
        /// survival match runs, so the map plays as a normal sandbox otherwise.</summary>
        public static void Setup()
        {
            if (!VendoApi.Installed)
            {
                GameModesPlugin.Info("GameModes: install Configable Vendo Framework for the survival shop.");
                return;
            }
            VendoApi.Currency(Scrap, "Scrap", "S", 200);
            foreach (var gate in Gates)
            {
                var g = gate;
                gate.Policy = VendoApi.BuyToUnlockPolicy(g.Gun, Scrap, g.Price,
                    "Unlocks at round " + g.MinRound + ".", false, () => UnlockAt(g.MinRound));
            }
            GameModesPlugin.Info("GameModes: the survival shop is ready (" + Gates.Length + " gun(s)).");
        }

        /// <summary>True outside a survival match, or once its round reaches the gun's.</summary>
        internal static bool UnlockAt(int minRound)
        {
            int round = GameModesPlugin.I.SurvivalRound;
            return round == 0 || round >= minRound;
        }

        /// <summary>Starts a run: a fresh balance, every gun locked again, prices on.</summary>
        public static void FreshRun(int start)
        {
            if (!VendoApi.Installed)
                return;
            VendoApi.SetBalance(Scrap, start);
            foreach (var gate in Gates)
            {
                VendoApi.Relock(gate.Gun);
                VendoApi.SetCost(gate.Policy, Scrap, gate.Price);
            }
            VendoApi.Refresh();
        }

        /// <summary>The match ended: no prices outside survival, and the locks wait for the next run.</summary>
        public static void Close()
        {
            if (!VendoApi.Installed)
                return;
            foreach (var gate in Gates)
            {
                VendoApi.Relock(gate.Gun);
                VendoApi.SetCost(gate.Policy, null, 0);
            }
            VendoApi.Refresh();
        }

        public static void Bank(int amount, string reason)
        {
            if (amount > 0)
                VendoApi.Bank(Scrap, amount, reason);
        }

        /// <summary>For the self-test: the gun's price while a run is on, 0 when the shop is closed.</summary>
        internal static int PriceOf(string gun)
        {
            foreach (var gate in Gates)
                if (gate.Gun == gun)
                    return PriceLive(gate);
            return 0;
        }

        /// <summary>For the self-test: whether the round rule is attached to the gun's policy.</summary>
        internal static bool RuleAttached(string gun)
        {
            foreach (var gate in Gates)
                if (gate.Gun == gun)
                    return gate.Policy != null &&
                        gate.Policy.GetType().GetProperty("Rule").GetValue(gate.Policy) != null;
            return false;
        }

        static int PriceLive(Gate gate)
        {
            if (gate.Policy == null)
                return 0;
            var costs = gate.Policy.GetType().GetProperty("Costs").GetValue(gate.Policy) as System.Collections.IList;
            if (costs == null || costs.Count == 0)
                return 0;
            var amount = costs[0].GetType().GetField("Amount").GetValue(costs[0]);
            return amount is int ? (int)amount : 0;
        }
    }
}
