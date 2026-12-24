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
        try
        {
            BepInEx.PluginInfo info;
            if (!Chainloader.PluginInfos.TryGetValue("gratta.wristmenus", out info) || info.Instance == null)
                return new WristMenuApi(null);
            var type = info.Instance.GetType().Assembly.GetType("Gratta.WristMenus.WristMenus");
            var method = type != null ? type.GetMethod("Add", new[] { typeof(string), typeof(string) }) : null;
            if (method == null)
                return new WristMenuApi(null);
            return new WristMenuApi(method.Invoke(null, new object[] { id, title }));
        }
        catch (Exception e)
        {
            // a wrist menus mod that changed shape must not take this mod down with it
            Debug.LogWarning("WristMenuApi: cannot reach Configurable Wrist Menus: " + e.Message);
            return new WristMenuApi(null);
        }
    }

    public void Line(string key, string label, Func<string> text, bool shownByDefault = true)
    {
        Call("Line", new[] { typeof(string), typeof(string), typeof(Func<string>), typeof(bool) },
            key, label, text, shownByDefault);
    }

    /// <summary>A switch of your own on the panel's settings page.</summary>
    public Func<bool> Toggle(string key, string label, bool defaultValue)
    {
        return Call("Toggle", new[] { typeof(string), typeof(string), typeof(bool) }, key, label, defaultValue)
            as Func<bool> ?? (() => defaultValue);
    }

    public void ShowWhen(Func<bool> condition) { Call("ShowWhen", new[] { typeof(Func<bool>) }, condition); }
    public void Preview(float seconds) { Call("Preview", new[] { typeof(float) }, seconds); }

    /// <summary>"look", "always", or "off".</summary>
    public string Show
    {
        get { return Get("Show") as string ?? "off"; }
        set { Set("Show", value); }
    }

    public string Accent { get { return Get("Accent") as string ?? "#ffffff"; } }
    public string CurrentText { get { return Get("CurrentText") as string ?? ""; } }
    public bool IsVisible { get { return Get("IsVisible") is bool visible && visible; } }
    public Transform Transform { get { return Get("Transform") as Transform; } }

    object Call(string method, Type[] types, params object[] args)
    {
        try { return panel == null ? null : panel.GetType().GetMethod(method, types).Invoke(panel, args); }
        catch (Exception e)
        {
            Debug.LogWarning("WristMenuApi: " + method + " failed: " + e.Message);
            return null;
        }
    }

    object Get(string property)
    {
        try { return panel == null ? null : panel.GetType().GetProperty(property).GetValue(panel); }
        catch { return null; }
    }

    void Set(string property, object value)
    {
        try { if (panel != null) panel.GetType().GetProperty(property).SetValue(panel, value); }
        catch { }
    }
}
