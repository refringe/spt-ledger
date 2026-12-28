using System.Reflection;
using Ledger.Services;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Controllers;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.ItemEvent;
using SPTarkov.Server.Core.Models.Eft.Trade;

namespace Ledger.Patches;

/// <summary>Routes sales made to Ledger and passes purchases from his stock to the offer's real trader.</summary>
public class ConfirmTradingPatch : AbstractPatch
{
    private const string SellType = "sell_to_trader";
    private const string BuyType = "buy_from_trader";

    private static ConfigService? _configService;
    private static LedgerTrader? _ledgerTrader;
    private static SaleProcessor? _saleProcessor;
    private static ISptLogger<LedgerPlugin>? _logger;

    public ConfirmTradingPatch(
        ConfigService configService,
        LedgerTrader ledgerTrader,
        SaleProcessor saleProcessor,
        ISptLogger<LedgerPlugin> logger
    )
    {
        _configService = configService;
        _ledgerTrader = ledgerTrader;
        _saleProcessor = saleProcessor;
        _logger = logger;
    }

    protected override MethodBase GetTargetMethod()
    {
        return typeof(TradeController).GetMethod(nameof(TradeController.ConfirmTrading))!;
    }

    [PatchPrefix]
    public static bool Prefix(
        PmcData pmcData,
        ProcessBaseTradeRequestData request,
        MongoId sessionID,
        ref ItemEventRouterResponse __result
    )
    {
        if (request.TransactionId != LedgerTrader.Id || _configService?.Config.General.Enabled != true)
        {
            return true;
        }

        if (
            request.Type == SellType
            && request is ProcessSellTradeRequestData sellRequest
            && _saleProcessor is not null
        )
        {
            __result = _saleProcessor.Sell(pmcData, sellRequest, sessionID);
            return false;
        }

        if (
            request.Type == BuyType
            && request is ProcessBuyTradeRequestData buyRequest
            && _ledgerTrader is not null
            && _ledgerTrader.CurrencyOfferOwners.TryGetValue(buyRequest.ItemId, out var ownerId)
        )
        {
            request.TransactionId = ownerId;
            if (_configService.Config.General.Debug)
            {
                _logger?.Info($"[Ledger] Purchase of offer {buyRequest.ItemId} passed to trader {ownerId}.");
            }
        }

        return true;
    }
}
