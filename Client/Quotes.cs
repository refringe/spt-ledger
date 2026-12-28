using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ledger.Client;

public class Quote
{
    public string ItemId { get; set; } = string.Empty;
    public string Destination { get; set; } = string.Empty;
    public string TraderId { get; set; }
    public string Buyer { get; set; } = string.Empty;
    public string CurrencyTpl { get; set; } = string.Empty;
    public double Amount { get; set; }
    public double RoubleValue { get; set; }
    public double Fee { get; set; }
    public double FleaPrice { get; set; }
    public double Tax { get; set; }
}

/// <summary>Holds the server's payout quote for each item in the stash.</summary>
internal static class Quotes
{
    private const float MinRefreshIntervalSeconds = 2f;

    private static readonly Dictionary<string, Quote> ByItemId = new();
    private static readonly HashSet<string> Unquoted = new();

    private static float _fetchedAt = float.NegativeInfinity;

    /// <summary>The id of the item whose sale price the game is working out for Ledger, if any.</summary>
    public static string PricingItemId { get; set; }

    /// <summary>The id of the item the game last priced for Ledger, if any.</summary>
    public static string LastPricedItemId { get; set; }

    /// <summary>Finds the buyer behind a shown price: the last priced item's, else the one all matching quotes share.</summary>
    public static bool TryFindBuyer(int shownPrice, out string buyer)
    {
        buyer = null;
        if (
            LastPricedItemId != null
            && ByItemId.TryGetValue(LastPricedItemId, out var last)
            && MatchesPrice(last, shownPrice)
        )
        {
            buyer = last.Buyer;
            return !string.IsNullOrEmpty(buyer);
        }

        foreach (var quote in ByItemId.Values)
        {
            if (!MatchesPrice(quote, shownPrice))
            {
                continue;
            }

            if (buyer != null && buyer != quote.Buyer)
            {
                buyer = null;
                return false;
            }

            buyer = quote.Buyer;
        }

        return !string.IsNullOrEmpty(buyer);
    }

    private static bool MatchesPrice(Quote quote, int shownPrice)
    {
        return Math.Abs(quote.RoubleValue - shownPrice) <= 1d;
    }

    /// <summary>Get the quote for an item, asking the server again only for an item it has not seen.</summary>
    public static bool TryGet(string itemId, out Quote quote)
    {
        if (ByItemId.TryGetValue(itemId, out quote))
        {
            return true;
        }

        var age = Time.realtimeSinceStartup - _fetchedAt;
        if (Unquoted.Contains(itemId) || age < MinRefreshIntervalSeconds)
        {
            return false;
        }

        Refresh();
        if (ByItemId.TryGetValue(itemId, out quote))
        {
            return true;
        }

        Unquoted.Add(itemId);
        return false;
    }

    /// <summary>Replaces every quote with a set received from the server.</summary>
    public static void Apply(List<Quote> quotes)
    {
        _fetchedAt = Time.realtimeSinceStartup;
        ByItemId.Clear();
        Unquoted.Clear();
        foreach (var quote in quotes ?? new List<Quote>())
        {
            ByItemId[quote.ItemId] = quote;
        }

        Log.Debug($"Received {ByItemId.Count} quotes from the server.");
    }

    private static void Refresh()
    {
        _fetchedAt = Time.realtimeSinceStartup;
        ServerState.FetchAndApply();
    }
}
