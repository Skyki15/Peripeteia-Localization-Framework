using System;
using System.Collections.Generic;

namespace LocalizationFramework;

internal static class Util
{
    private static readonly Dictionary<string, long> NextWarning = new();

    /// <summary>Logs a warning at most once every 30 seconds per key (the hooks run very often).</summary>
    public static void Warn(string key, Exception e)
    {
        long now = Environment.TickCount64;
        if (NextWarning.TryGetValue(key, out var next) && now < next) return;
        NextWarning[key] = now + 30000;
        Plugin.L.LogWarning($"[{key}] {e.GetType().Name}: {e.Message}");
    }
}
