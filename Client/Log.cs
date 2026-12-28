using System;
using System.Collections.Generic;

namespace Ledger.Client;

internal static class Log
{
    private static readonly HashSet<string> Reported = new();

    /// <summary>Writes to the BepInEx log when debug logging is enabled in the server mod's settings.</summary>
    public static void Debug(string message)
    {
        if (ClientConfig.Current.Debug)
        {
            LedgerPlugin.LogSource.LogInfo($"[debug] {message}");
        }
    }

    /// <summary>Writes a debug message the first time its key is seen.</summary>
    public static void DebugOnce(string key, string message)
    {
        if (ClientConfig.Current.Debug && Reported.Add(key))
        {
            LedgerPlugin.LogSource.LogInfo($"[debug] {message}");
        }
    }

    /// <summary>Writes an error the first time its context fails.</summary>
    public static void Error(string context, Exception exception)
    {
        if (Reported.Add($"error:{context}"))
        {
            LedgerPlugin.LogSource.LogError($"{context} failed: {exception}");
        }
    }
}
