// Copy this file into your mod to charge prices and lock items with GRatta's Configable Vendo Framework.
// No DLL reference is needed. Without the framework installed, every call does nothing and every query
// answers the neutral thing (a balance of 0, an item unlocked), so your mod still works alone.
//
// Give it a soft dependency so load order is right when both are installed:
//
//   [BepInDependency("gratta.vendoframework", BepInDependency.DependencyFlags.SoftDependency)]
//   public class MyMod : BaseUnityPlugin
//   {
//       void Awake()
//       {
//           VendoApi.Currency("mymod:caps", "Caps", "C", 250);
//           VendoApi.PayToSpawn("M4A1", "mymod:caps", 150);              // 150 Caps every spawn
//           VendoApi.BuyToUnlock("Laser_Nstar", "mymod:caps", 250);      // hidden until bought once
//           VendoApi.Lock("GoldenGun", "Find the access card first.");   // hidden until your mod unlocks it
//           VendoApi.Bank("mymod:caps", 100, "an arrival bonus");        // your gameplay can pay out
//           VendoApi.WatchPurchases(line => Logger.LogInfo("paid: " + line));
//       }
//   }
//
// Items are named by the game's item ID ("M4A1"), the full content ID ("extref://footlong.base/M4A1"),
// or a mod item's content ID ("extref://yourname.mymod/Item/ThingFlinger"). A folder can be named by its
// ID or the name the VendO shows, for a default price over a whole folder.
using System;
using BepInEx.Bootstrap;
using UnityEngine;

/// <summary>The no-reference copy of the Configable Vendo Framework's API. Works through reflection and
/// does nothing when the framework is not installed.</summary>
public static class VendoApi
{
    const string Guid = "gratta.vendoframework";
    const string FacadeName = "Gratta.VendoFramework.ConfigableVendo";

    static Type facade;
    static bool searched;

    /// <summary>True when the framework is installed and loaded.</summary>
    public static bool Installed
    {
        get { return Facade() != null; }
    }

    static Type Facade()
    {
        if (searched)
            return facade;
        searched = true;
        try
        {
            BepInEx.PluginInfo info;
            if (Chainloader.PluginInfos.TryGetValue(Guid, out info) && info.Instance != null)
                facade = info.Instance.GetType().Assembly.GetType(FacadeName);
        }
        catch (Exception e)
        {
            Debug.LogWarning("VendoApi: cannot reach the Configable Vendo Framework: " + e.Message);
        }
        return facade;
    }

    static object Call(string method, Type[] types, params object[] args)
    {
        try
        {
            var type = Facade();
            if (type == null)
                return null;
            var info = type.GetMethod(method, types);
            if (info == null)
                return null;
            return info.Invoke(null, args);
        }
        catch (Exception e)
        {
            Debug.LogWarning("VendoApi: " + method + " failed: " + e.Message);
            return null;
        }
    }

    static bool Bool(string method, Type[] types, params object[] args)
    {
        var result = Call(method, types, args);
        return result is bool && (bool)result;
    }

    // ---------------------------------------------------------------- currencies

    /// <summary>Registers a currency. Use an ID that holds your mod's name, such as "yourname.mymod:caps".
    /// The player starts with start of it this session.</summary>
    public static bool Currency(string id, string name, string abbr = null, int start = 0)
    {
        var result = Call("RegisterCurrency", new[] { typeof(string), typeof(string), typeof(string), typeof(int) },
            id, name, abbr ?? name, start);
        return result != null;
    }

    /// <summary>The player's balance this session, 0 without the framework or before anything pays out.</summary>
    public static int Balance(string currency)
    {
        var result = Call("Balance", new[] { typeof(string) }, currency);
        return result is int ? (int)result : 0;
    }

    /// <summary>Sets a balance. It is kept between the starting amount and the currency's maximum.</summary>
    public static int SetBalance(string currency, int amount)
    {
        var result = Call("SetBalance", new[] { typeof(string), typeof(int) }, currency, amount);
        return result is int ? (int)result : 0;
    }

    /// <summary>Pays the player, from your own gameplay. The reason goes to the log.</summary>
    public static void Bank(string currency, int amount, string reason = "a mod")
    {
        Call("Bank", new[] { typeof(string), typeof(int), typeof(string) }, currency, amount, reason);
    }

    /// <summary>Takes a payment outside a VendO spawn, such as a toll. False and nothing taken when the
    /// balance is short.</summary>
    public static bool Charge(string currency, int amount)
    {
        return Bool("Charge", new[] { typeof(string), typeof(int) }, currency, amount);
    }

    public static bool CanAfford(string currency, int amount)
    {
        return Bool("CanAfford", new[] { typeof(string), typeof(int) }, currency, amount);
    }

    // ---------------------------------------------------------------- prices and locks

    /// <summary>Charges for every VendO spawn of an item. Returns false when the framework is not there.</summary>
    public static bool PayToSpawn(string item, string currency, int amount, string reason = null)
    {
        var result = Call("PayToSpawn", new[] { typeof(string), typeof(string), typeof(int), typeof(string) },
            item, currency, amount, reason);
        return result != null;
    }

    /// <summary>Charges once, by pressing SPAWN on the item; it is then owned for the session. Hidden until
    /// owned unless hideUntilOwned is false.</summary>
    public static bool BuyToUnlock(string item, string currency, int amount, string reason = null, bool hideUntilOwned = true)
    {
        var result = Call("BuyToUnlock",
            new[] { typeof(string), typeof(string), typeof(int), typeof(string), typeof(bool) },
            item, currency, amount, reason, hideUntilOwned);
        return result != null;
    }

    /// <summary>Locks an item away: not spawnable until Unlock, or until its rule passes. Hidden from the
    /// lists while locked unless hide is false.</summary>
    public static bool Lock(string item, string reason = null, bool hide = true)
    {
        var result = Call("LockItem", new[] { typeof(string), typeof(string), typeof(bool) },
            item, reason, hide);
        return result != null;
    }

    /// <summary>As Lock, locked while a condition of yours returns false.</summary>
    public static bool LockWhile(string item, Func<bool> rule, string reason = null, bool hide = true)
    {
        var result = Call("LockItemWhile",
            new[] { typeof(string), typeof(Func<bool>), typeof(string), typeof(bool) },
            item, rule, reason, hide);
        return result != null;
    }

    /// <summary>A default price for every item of a VendO folder with no policy of its own.</summary>
    public static bool PriceFolder(string folder, string currency, int amount)
    {
        var result = Call("PriceFolder", new[] { typeof(string), typeof(string), typeof(int) },
            folder, currency, amount);
        return result != null;
    }

    /// <summary>The default price for every item no other policy matched. Opt-in.</summary>
    public static bool PriceEverything(string currency, int amount)
    {
        var result = Call("PriceEverything", new[] { typeof(string), typeof(int) }, currency, amount);
        return result != null;
    }

    /// <summary>Frees an item, after your quest or find. The VendO's lists redraw.</summary>
    public static bool Unlock(string item)
    {
        return Bool("Unlock", new[] { typeof(string) }, item);
    }

    /// <summary>Locks a bought or unlocked item again.</summary>
    public static bool Relock(string item)
    {
        return Bool("Relock", new[] { typeof(string) }, item);
    }

    /// <summary>True when nothing locks the item - without the framework, always true.</summary>
    public static bool IsUnlocked(string item)
    {
        var result = Call("IsUnlocked", new[] { typeof(string) }, item);
        return !(result is bool) || (bool)result;
    }

    /// <summary>Asks the VendO's lists to redraw, after a rule changed.</summary>
    public static void Refresh()
    {
        Call("Refresh", Type.EmptyTypes);
    }

    /// <summary>Restarts every balance at its starting amount and locks every bought item.</summary>
    public static void Reset()
    {
        Call("ResetWallet", Type.EmptyTypes);
    }

    // ---------------------------------------------------------------- hearing about it

    /// <summary>One callback per purchase, as a line such as "M4A1 x1 (150 C)".</summary>
    public static void WatchPurchases(Action<string> watcher)
    {
        Call("WatchPurchases", new[] { typeof(Action<string>) }, watcher);
    }

    /// <summary>One callback per denial, as a line such as "M4A1: Need 90 C.".</summary>
    public static void WatchDenials(Action<string> watcher)
    {
        Call("WatchDenials", new[] { typeof(Action<string>) }, watcher);
    }

    // ---------------------------------------------------------------- added for GameModes

    /// <summary>As BuyToUnlock, with a rule the framework reads on demand (locked while it returns
    /// false), and the policy object back so its prices can be toggled later.</summary>
    public static object BuyToUnlockPolicy(string item, string currency, int amount, string reason,
        bool hideUntilOwned, Func<bool> rule)
    {
        var policy = Call("BuyToUnlock",
            new[] { typeof(string), typeof(string), typeof(int), typeof(string), typeof(bool) },
            item, currency, amount, reason, hideUntilOwned);
        if (policy != null && rule != null)
            policy.GetType().GetProperty("Rule").SetValue(policy, rule);
        return policy;
    }

    /// <summary>Sets a policy's price, or clears it with amount 0. The framework reads the list at
    /// every spawn.</summary>
    public static void SetCost(object policy, string currency, int amount)
    {
        if (policy == null)
            return;
        var costs = policy.GetType().GetProperty("Costs").GetValue(policy) as System.Collections.IList;
        if (costs == null)
            return;
        costs.Clear();
        if (amount > 0)
        {
            var costType = policy.GetType().Assembly.GetType("Gratta.VendoFramework.Cost");
            if (costType != null)
                costs.Add(Activator.CreateInstance(costType, new object[] { currency, amount }));
        }
    }
}
