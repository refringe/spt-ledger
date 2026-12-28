using Ledger.Models;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Trade;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Services.Commerce;
using SPTarkov.Server.Core.Utils;

namespace Ledger.Services;

/// <summary>Carries out a sale to Ledger by passing each item on to its best paying destination.</summary>
[Injectable(InjectionType.Singleton)]
public class SaleProcessor(
    ISptLogger<SaleProcessor> logger,
    ConfigService configService,
    SaleQuoter saleQuoter,
    TradeHelper tradeHelper,
    TraderHelper traderHelper,
    PaymentService paymentService,
    InventoryHelper inventoryHelper,
    ProfileHelper profileHelper,
    RagfairOfferHelper ragfairOfferHelper,
    EventOutputHolder eventOutputHolder,
    HttpResponseUtil httpResponseUtil
)
{
    private const double MaxPayout = 1_000_000_000;

    private readonly Dictionary<MongoId, (long SaleId, List<SaleRoute> Routes)> _lastSales = [];
    private long _saleCounter;
    private readonly Lock _lastSalesLock = new();

    /// <summary>Get the routes of the most recent sale a player made to Ledger.</summary>
    public (long SaleId, List<SaleRoute> Routes) GetLastSale(MongoId sessionId)
    {
        lock (_lastSalesLock)
        {
            return _lastSales.TryGetValue(sessionId, out var sale) ? sale : (0, []);
        }
    }

    public ItemEventRouterResponse Sell(PmcData pmcData, ProcessSellTradeRequestData request, MongoId sessionId)
    {
        var output = eventOutputHolder.GetOutput(sessionId);
        var routes = QuoteAll(pmcData, request, out var refusal);
        if (routes is null)
        {
            return httpResponseUtil.AppendErrorToOutput(output, refusal, BackendErrorCodes.ItemsMissingFromStash);
        }

        foreach (
            var traderSale in routes
                .Where(route => route.Destination == SaleDestination.Trader)
                .GroupBy(route => route.TraderId!.Value)
        )
        {
            var traderRequest = request with
            {
                TransactionId = traderSale.Key,
                Price = traderSale.Sum(route => route.Amount),
                Items = [.. traderSale.Select(route => ToSoldItem(request, route))],
            };
            tradeHelper.SellItem(pmcData, pmcData, traderRequest, sessionId, output);
            CreditFeeToTrader(pmcData, traderSale.Key, traderSale.Sum(route => route.Fee));
        }

        var directSales = routes.Where(route => route.Destination != SaleDestination.Trader).ToList();
        if (directSales.Count > 0)
        {
            PayDirectSales(pmcData, request, sessionId, output, directSales);
        }

        lock (_lastSalesLock)
        {
            _lastSales[sessionId] = (++_saleCounter, routes);
        }

        if (configService.Config.General.Debug)
        {
            LogRoutes(routes);
        }

        return output;
    }

    private List<SaleRoute>? QuoteAll(PmcData pmcData, ProcessSellTradeRequestData request, out string refusal)
    {
        refusal = "Attempted transaction with items missing from the stash";
        List<SaleRoute> routes = [];
        HashSet<MongoId> soldItemIds = [];
        var inventoryItems = pmcData.Inventory?.Items ?? [];

        foreach (var soldItem in request.Items ?? [])
        {
            if (SaleQuoter.HoldsStoredItems(pmcData, soldItem.Id))
            {
                logger.Warning($"[Ledger] Unable to sell item {soldItem.Id}, it still holds other items.");
                refusal = "Ledger does not buy containers that still hold items. Empty the container first.";
                return null;
            }

            var route = saleQuoter.Quote(pmcData, soldItem.Id);
            if (route is null)
            {
                logger.Warning($"[Ledger] Unable to sell item {soldItem.Id}, it is not in the player's inventory.");
                return null;
            }

            if (!double.IsFinite(route.Amount) || route.Amount < 0 || route.Amount > MaxPayout)
            {
                logger.Error($"[Ledger] Unable to sell item {soldItem.Id}, its payout of {route.Amount} is not valid.");
                return null;
            }

            if (inventoryItems.GetItemWithChildren(soldItem.Id).Any(item => !soldItemIds.Add(item.Id)))
            {
                logger.Warning(
                    $"[Ledger] Unable to sell item {soldItem.Id}, it is part of another item in the same sale."
                );
                return null;
            }

            routes.Add(route);
        }

        return routes;
    }

    private void CreditFeeToTrader(PmcData pmcData, MongoId traderId, double fee)
    {
        if (fee <= 0 || pmcData.TradersInfo is null || !pmcData.TradersInfo.TryGetValue(traderId, out var traderInfo))
        {
            return;
        }

        traderInfo.SalesSum = (traderInfo.SalesSum ?? 0) + (long)Math.Round(fee);
        traderHelper.LevelUp(traderId, pmcData);
    }

    private static SoldItem ToSoldItem(ProcessSellTradeRequestData request, SaleRoute route)
    {
        return request.Items!.First(item => item.Id == route.ItemId);
    }

    private void PayDirectSales(
        PmcData pmcData,
        ProcessSellTradeRequestData request,
        MongoId sessionId,
        ItemEventRouterResponse output,
        List<SaleRoute> directSales
    )
    {
        foreach (var route in directSales)
        {
            inventoryHelper.RemoveItem(pmcData, route.ItemId, sessionId, output);
        }

        if (pmcData.TradersInfo is null || !pmcData.TradersInfo.ContainsKey(LedgerTrader.Id))
        {
            traderHelper.ResetTrader(sessionId, LedgerTrader.Id);
        }

        var roubles = directSales.Sum(route => route.Amount);
        var ledgerRequest = request with
        {
            TransactionId = LedgerTrader.Id,
            Price = roubles,
            Items = [.. directSales.Select(route => ToSoldItem(request, route))],
        };
        paymentService.GiveProfileMoney(pmcData, roubles, ledgerRequest, output, sessionId);

        var fleaTurnover = directSales
            .Where(route => route.Destination == SaleDestination.Flea)
            .Sum(route => route.FleaPrice);
        if (fleaTurnover > 0 && configService.Config.Flea.AddReputation)
        {
            ragfairOfferHelper.IncreaseProfileRagfairRating(profileHelper.GetFullProfile(sessionId), fleaTurnover);
        }
    }

    private void LogRoutes(List<SaleRoute> routes)
    {
        foreach (var route in routes)
        {
            var destination =
                route.Destination == SaleDestination.Trader ? $"trader {route.TraderId}" : route.Destination.ToString();
            logger.Info(
                $"[Ledger] Sold {route.TemplateId} to {destination} for {route.Amount} of {route.CurrencyTpl} "
                    + $"(worth {route.RoubleValue} roubles, fee {route.Fee}, flea price {route.FleaPrice}, tax {route.Tax})."
            );
        }
    }
}
