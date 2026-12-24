// Copy this file into your mod to put a panel on the player's wrist with Configurable Wrist Menus.
// No DLL reference is needed. Without Configurable Wrist Menus installed, every call does nothing.
//
// In your plugin class:
//   [BepInDependency("gratta.wristmenus", BepInDependency.DependencyFlags.SoftDependency)]
//   var panel = WristMenuApi.Add("yourname.ammo", "My Panel");
//   panel.Line("hello", "Greeting", () => "Hello!");
using System;
using BepInEx.Bootstrap;
using UnityEngine;

internal sealed class WristMenuApi
{
    readonly object panel;

    WristMenuApi(object panel) { this.panel = panel; }

    /// <summary>True when Configurable Wrist Menus is there.</summary>
    public bool Installed { get { return panel != null; } }

    public static WristMenuApi Add(string id, string title)
    {
        BepInEx.PluginInfo info;
        if (!Chainloader.PluginInfos.TryGetValue("gratta.wristmenus", out info) || info.Instance == null)
            return new WristMenuApi(null);
        var type = info.Instance.GetType().Assembly.GetType("Gratta.WristMenus.WristMenus");
        return new WristMenuApi(type.GetMethod("Add").Invoke(null, new object[] { id, title }));
    }

    public void Line(string key, string label, Func<string> text, bool shownByDefault = true)
    {
        Call("Line", key, label, text, shownByDefault);
    }

    /// <summary>A switch of your own on the panel's settings page.</summary>
    public Func<bool> Toggle(string key, string label, bool defaultValue)
    {
        return Call("Toggle", key, label, defaultValue) as Func<bool> ?? (() => defaultValue);
    }

    public void ShowWhen(Func<bool> condition) { Call("ShowWhen", condition); }
    public void Preview(float seconds) { Call("Preview", seconds); }

    /// <summary>"look", "always", or "off".</summary>
    public string Show
    {
        get { return Get("Show") as string ?? "off"; }
        set { if (panel != null) panel.GetType().GetProperty("Show").SetValue(panel, value); }
    }

    public string Accent { get { return Get("Accent") as string ?? "#ffffff"; } }
    public string CurrentText { get { return Get("CurrentText") as string ?? ""; } }
    public bool IsVisible { get { return Get("IsVisible") is bool visible && visible; } }
    public Transform Transform { get { return Get("Transform") as Transform; } }

    object Call(string method, params object[] args)
    {
        return panel == null ? null : panel.GetType().GetMethod(method).Invoke(panel, args);
    }

    object Get(string property)
    {
        return panel == null ? null : panel.GetType().GetProperty(property).GetValue(panel);
    }
}
