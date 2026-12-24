using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;

namespace LocalizationFramework;

internal static class Util
{
    private static readonly Dictionary<string, long> NextWarning = new();

    /// <summary>True if this object of the game still exists.</summary>
    public static bool Alive(Il2CppObjectBase o)
    {
        try { return o is not null && !o.WasCollected && (o is not UnityEngine.Object u || u != null); }
        catch { return false; }
    }

    /// <summary>Logs a warning at most once every 30 seconds per key (the hooks run very often).</summary>
    public static void Warn(string key, Exception e)
    {
        long now = Environment.TickCount64;
        if (NextWarning.TryGetValue(key, out var next) && now < next) return;
        NextWarning[key] = now + 30000;
        Plugin.L.LogWarning($"[{key}] {e.GetType().Name}: {e.Message}");
    }
}
