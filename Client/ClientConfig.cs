using System;
using System.Text.Json;
using SPTushonka.Common.Http;
using UnityEngine;

namespace Ledger.Client;

/// <summary>The client settings served by the Ledger server mod.</summary>
public class ClientConfig
{
    private const string Route = "/ledger/client-config";
    private const float RetrySeconds = 10f;

    internal static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private static bool _loaded;
    private static float _nextAttempt;

    public static ClientConfig Current { get; private set; } = new();

    public bool Enabled { get; set; }
    public bool Debug { get; set; }
    public string TraderId { get; set; } = string.Empty;

    /// <summary>Check whether a trader id is Ledger's and the mod is enabled, loading the settings on first use.</summary>
    public static bool IsLedger(string traderId)
    {
        EnsureLoaded();

        return Current.Enabled && !string.IsNullOrEmpty(traderId) && traderId == Current.TraderId;
    }

    /// <summary>Check whether a trader id is Ledger's, whether or not the mod is enabled.</summary>
    public static bool IsLedgerTrader(string traderId)
    {
        EnsureLoaded();

        return !string.IsNullOrEmpty(traderId) && traderId == Current.TraderId;
    }

    /// <summary>Replaces the current settings with a set received from the server.</summary>
    public static void Apply(ClientConfig settings)
    {
        if (settings == null || string.IsNullOrEmpty(settings.TraderId))
        {
            return;
        }

        Current = settings;
        _loaded = true;
    }

    private static void Reload()
    {
        try
        {
            var json = RequestHandler.GetJson(Route);
            Apply(JsonSerializer.Deserialize<ClientConfig>(json, JsonOptions));
            Log.Debug($"Settings from the server: enabled={Current.Enabled}, traderId={Current.TraderId}");
        }
        catch (Exception ex)
        {
            _nextAttempt = Time.realtimeSinceStartup + RetrySeconds;
            LedgerPlugin.LogSource.LogWarning($"Could not load the client settings: {ex.Message}");
        }
    }

    private static void EnsureLoaded()
    {
        if (_loaded || Time.realtimeSinceStartup < _nextAttempt)
        {
            return;
        }

        Reload();
    }
}
