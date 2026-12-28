using System;
using System.Collections.Generic;
using System.Text.Json;
using SPTushonka.Common.Http;

namespace Ledger.Client;

/// <summary>Everything the plugin reads from the server, fetched in one request.</summary>
public class ServerState
{
    private const string Route = "/ledger/state";

    public ClientConfig Settings { get; set; } = new();
    public List<Quote> Quotes { get; set; } = new();
    public Sale LastSale { get; set; } = new();

    /// <summary>Fetches the state and applies its settings and quotes, returning null when that fails.</summary>
    public static ServerState FetchAndApply()
    {
        try
        {
            var json = RequestHandler.GetJson(Route);
            var state = JsonSerializer.Deserialize<ServerState>(json, ClientConfig.JsonOptions) ?? new ServerState();

            ClientConfig.Apply(state.Settings);
            Ledger.Client.Quotes.Apply(state.Quotes);

            return state;
        }
        catch (Exception ex)
        {
            LedgerPlugin.LogSource.LogWarning($"Could not load the Ledger state from the server: {ex.Message}");
            return null;
        }
    }
}
