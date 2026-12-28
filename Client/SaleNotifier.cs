using System.Collections.Generic;
using System.Linq;
using EFT.Communications;
using UnityEngine;

namespace Ledger.Client;

public class Sale
{
    public long SaleId { get; set; }
    public List<Quote> Routes { get; set; } = new();
}

/// <summary>Tells the player where Ledger sold their items once a sale has gone through.</summary>
internal static class SaleNotifier
{
    private const float PollIntervalSeconds = 0.5f;
    private const int MaxPolls = 12;
    private const string RoubleTpl = "5449016a4bdc2d6f028b456f";
    private const string DollarTpl = "5696686a4bdc2da3298b456a";
    private const string EuroTpl = "569668774bdc2da2298b4568";

    private static long _lastSeenSaleId;
    private static int _pollsLeft;
    private static float _nextPoll;

    /// <summary>Records the latest sale as already seen, so only later sales are announced.</summary>
    public static void SetBaseline(Sale sale)
    {
        if (sale != null)
        {
            _lastSeenSaleId = sale.SaleId;
        }
    }

    /// <summary>Starts watching for the sale the player has just confirmed.</summary>
    public static void Arm()
    {
        _pollsLeft = MaxPolls;
        _nextPoll = Time.realtimeSinceStartup + PollIntervalSeconds;
    }

    /// <summary>Checks for a new sale when one is awaited and its next check is due.</summary>
    public static void Tick()
    {
        if (_pollsLeft <= 0 || Time.realtimeSinceStartup < _nextPoll)
        {
            return;
        }

        _pollsLeft--;
        _nextPoll = Time.realtimeSinceStartup + PollIntervalSeconds;

        var sale = ServerState.FetchAndApply()?.LastSale;
        if (sale == null || sale.SaleId == _lastSeenSaleId)
        {
            return;
        }

        _lastSeenSaleId = sale.SaleId;
        _pollsLeft = 0;

        if (sale.Routes.Count > 0)
        {
            var message = Describe(sale);
            Log.Debug($"Notification: {message}");
            NotificationManager.DisplayMessageNotification(message, ENotificationDurationType.Long);
        }
    }

    private static string Describe(Sale sale)
    {
        var parts = sale
            .Routes.GroupBy(route => (route.Buyer, route.CurrencyTpl))
            .OrderByDescending(group => group.Sum(route => route.RoubleValue))
            .Select(group =>
                $"{group.Key.Buyer} {FormatMoney(group.Sum(route => route.Amount), group.Key.CurrencyTpl)}"
            );
        var message =
            $"Ledger sold {sale.Routes.Count} {(sale.Routes.Count == 1 ? "item" : "items")}: {string.Join(", ", parts)}.";

        var roubleFee = sale.Routes.Where(route => route.CurrencyTpl == RoubleTpl).Sum(route => route.Fee);

        return roubleFee > 0 ? $"{message} His fee: {FormatMoney(roubleFee, RoubleTpl)}." : message;
    }

    private static string FormatMoney(double amount, string currencyTpl)
    {
        var symbol = currencyTpl switch
        {
            DollarTpl => "$",
            EuroTpl => "\u20AC",
            _ => "\u20BD",
        };

        return $"{symbol}{amount:N0}";
    }
}
