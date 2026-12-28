using Ledger.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Services.Ragfair;

namespace Ledger.Services;

/// <summary>Works out the best paying destination for an item a player sells to Ledger.</summary>
[Injectable(InjectionType.Singleton)]
public class SaleQuoter(
    ConfigService configService,
    LedgerTrader ledgerTrader,
    TraderHelper traderHelper,
    ItemHelper itemHelper,
    HandbookHelper handbookHelper,
    PaymentHelper paymentHelper,
    FleaPriceBook fleaPriceBook,
    RagfairTaxService ragfairTaxService,
    RagfairServerHelper ragfairServerHelper,
    RagfairConfig ragfairConfig,
    GlobalTable globalTable
)
{
    private const string CartridgeSlot = "cartridges";
    private const double MaxFleaFeePercent = 95;

    /// <summary>Get the destination and payout for an inventory item, or null when it is missing or holds items.</summary>
    public SaleRoute? Quote(PmcData pmcData, MongoId itemId)
    {
        var items = pmcData.Inventory?.Items?.GetItemWithChildren(itemId) ?? [];
        if (items.Count == 0 || HoldsStoredItems(pmcData, items[0], items))
        {
            return null;
        }

        var root = items[0];
        if (paymentHelper.IsMoneyTpl(root.Template) && root.Template != Money.GP)
        {
            return QuoteCurrency(root);
        }

        var handbookValue = items.Sum(item =>
            handbookHelper.GetTemplatePrice(item.Template) * StackCount(item) * GetQuality(item)
        );

        var best = QuoteBestTrader(pmcData, root, handbookValue);
        var fleaFeePercent = GetFleaFeePercent(best);
        var flea = IsReservedForTrader(root, best) ? null : QuoteFlea(pmcData, root, items, fleaFeePercent);
        var fleaMargin = 1 + configService.Config.Flea.RequiredMarginPercent / 100d;
        if (flea is not null && (best is null || flea.RoubleValue > best.Preference * fleaMargin))
        {
            best = flea;
        }

        return best ?? QuoteLedger(pmcData, root, handbookValue);
    }

    /// <summary>Get the rouble worth of one unit of a currency under the configured valuation.</summary>
    public double GetCurrencyValue(MongoId currencyTpl)
    {
        if (currencyTpl == Money.ROUBLES)
        {
            return 1;
        }

        if (
            configService.Config.Currency.Valuation == CurrencyValuation.PurchasePrice
            && ledgerTrader.CurrencyPurchasePrices.TryGetValue(currencyTpl, out var purchasePrice)
        )
        {
            return purchasePrice;
        }

        return GetGameRate(currencyTpl);
    }

    private double GetGameRate(MongoId currencyTpl)
    {
        return currencyTpl == Money.ROUBLES ? 1 : Math.Max(handbookHelper.GetTemplatePrice(currencyTpl), 1);
    }

    private double GetQuality(Item item)
    {
        return itemHelper.GetSafeQuality(item);
    }

    private double DeductFee(double amount)
    {
        return DeductFee(amount, configService.Config.Fee.Percent);
    }

    private static double DeductFee(double amount, double feePercent)
    {
        return Math.Floor(amount * (100 - feePercent) / 100);
    }

    /// <summary>Get Ledger's fee on a flea sale, raised when a trader other than Fence would buy the item.</summary>
    private double GetFleaFeePercent(SaleRoute? bestTrader)
    {
        var fee = configService.Config.Fee;
        if (bestTrader is null || bestTrader.TraderId == Traders.FENCE)
        {
            return fee.Percent;
        }

        var surcharge = fee.FleaSurchargePercent + bestTrader.LevelsToGain * fee.FleaSurchargePercentPerLevel;

        return Math.Min(fee.Percent + surcharge, MaxFleaFeePercent);
    }

    /// <summary>Check whether an item is held back from the flea for the trader that would buy it.</summary>
    private bool IsReservedForTrader(Item root, SaleRoute? bestTrader)
    {
        if (bestTrader is null)
        {
            return false;
        }

        var reservedPercent = bestTrader.LevelsToGain * configService.Config.Traders.ReservedPercentPerLevel;

        return GetStableRoll(root.Id) < reservedPercent;
    }

    /// <summary>Get a number from 0 to 99 that is always the same for a given item id.</summary>
    private static uint GetStableRoll(MongoId itemId)
    {
        var hash = 2166136261;
        foreach (var character in itemId.ToString())
        {
            hash = (hash ^ character) * 16777619;
        }

        return hash % 100;
    }

    private static double StackCount(Item item)
    {
        return Math.Max(item.Upd?.StackObjectsCount ?? 1, 1);
    }

    private SaleRoute QuoteCurrency(Item root)
    {
        var count = StackCount(root);
        var rate =
            root.Template == Money.ROUBLES
                ? 1
                : GetGameRate(root.Template) * configService.Config.Exchange.BuyRatePercent / 100d;
        var roubles = Math.Floor(count * rate);

        return new SaleRoute
        {
            ItemId = root.Id,
            TemplateId = root.Template,
            Destination = SaleDestination.Exchange,
            CurrencyTpl = Money.ROUBLES,
            Amount = roubles,
            RoubleValue = roubles,
        };
    }

    private SaleRoute? QuoteBestTrader(PmcData pmcData, Item root, double handbookValue)
    {
        SaleRoute? best = null;
        foreach (var buyer in ledgerTrader.Buyers)
        {
            var traderId = buyer.Base.Id;
            if (!IsUnlocked(pmcData, traderId) || !traderHelper.TraderBuysItem(buyer.Base, root.Template))
            {
                continue;
            }

            var coefficient = traderHelper.GetLoyaltyLevel(traderId, pmcData).BuyPriceCoefficient;
            var currencyTpl = (buyer.Base.Currency ?? CurrencyType.RUB).GetCurrencyTpl();
            var gross = Math.Floor(handbookValue * (100 - coefficient) / 100 / GetGameRate(currencyTpl));
            var amount = DeductFee(gross);
            if (amount < 1)
            {
                continue;
            }

            var roubleValue = amount * GetCurrencyValue(currencyTpl);
            var levelsToGain = GetLevelsToGain(pmcData, buyer);
            var loyaltyBonus = configService.Config.Traders.LoyaltyBonusPercentPerLevel;
            var preference = roubleValue * (1 + levelsToGain * loyaltyBonus / 100d);
            if (best is not null && preference <= best.Preference)
            {
                continue;
            }

            best = new SaleRoute
            {
                ItemId = root.Id,
                TemplateId = root.Template,
                Destination = SaleDestination.Trader,
                TraderId = traderId,
                CurrencyTpl = currencyTpl,
                Amount = amount,
                RoubleValue = roubleValue,
                Preference = preference,
                LevelsToGain = levelsToGain,
                Fee = gross - amount,
            };
        }

        return best;
    }

    private static int GetLevelsToGain(PmcData pmcData, Trader buyer)
    {
        if (buyer.Base.Id == Traders.FENCE)
        {
            return 0;
        }

        var maxLevel = buyer.Base.LoyaltyLevels?.Count ?? 1;
        var level = 1;
        if (pmcData.TradersInfo is not null && pmcData.TradersInfo.TryGetValue(buyer.Base.Id, out var traderInfo))
        {
            level = traderInfo.LoyaltyLevel ?? 1;
        }

        return Math.Max(maxLevel - level, 0);
    }

    private bool IsUnlocked(PmcData pmcData, MongoId traderId)
    {
        if (configService.Config.Traders.IgnoreLocked)
        {
            return true;
        }

        return pmcData.TradersInfo is not null
            && pmcData.TradersInfo.TryGetValue(traderId, out var traderInfo)
            && traderInfo.Unlocked == true;
    }

    private SaleRoute? QuoteFlea(PmcData pmcData, Item root, List<Item> items, double feePercent)
    {
        var config = configService.Config.Flea;
        if (!config.Enabled || !CanUseFlea(pmcData) || !CanSellOnFlea(root, items))
        {
            return null;
        }

        var skipInserts = !ragfairConfig.Dynamic.GenerateBaseFleaPrices.UseHandbookPrice;
        var price = 0d;
        foreach (var item in items)
        {
            if (skipInserts && itemHelper.IsOfBaseclass(item.Template, BaseClasses.BUILT_IN_INSERTS))
            {
                continue;
            }

            price += fleaPriceBook.GetUnitPrice(item.Template) * StackCount(item) * GetQuality(item);
        }

        price = Math.Round(price * config.PricePercent / 100d);
        if (price < 1)
        {
            return null;
        }

        var tax = 0d;
        if (config.ApplyTax && ragfairConfig.Sell.Fees)
        {
            var stackCount = (int)StackCount(root);
            tax = ragfairTaxService.CalculateTax(root, pmcData, price / stackCount, stackCount, false);
            tax = double.IsFinite(tax) ? Math.Max(Math.Round(tax), 0) : 0;
        }

        var payout = DeductFee(price - tax, feePercent);
        if (payout < 1)
        {
            return null;
        }

        return new SaleRoute
        {
            ItemId = root.Id,
            TemplateId = root.Template,
            Destination = SaleDestination.Flea,
            CurrencyTpl = Money.ROUBLES,
            Amount = payout,
            RoubleValue = payout,
            Fee = price - tax - payout,
            FleaPrice = price,
            Tax = tax,
        };
    }

    /// <summary>Check whether an inventory item holds items other than its own attachments and loaded rounds.</summary>
    public static bool HoldsStoredItems(PmcData pmcData, MongoId itemId)
    {
        var items = pmcData.Inventory?.Items?.GetItemWithChildren(itemId) ?? [];

        return items.Count > 0 && HoldsStoredItems(pmcData, items[0], items);
    }

    private static bool HoldsStoredItems(PmcData pmcData, Item root, List<Item> items)
    {
        HashSet<MongoId> attachedIds =
        [
            .. pmcData.Inventory!.Items!.GetItemWithChildren(root.Id, true).Select(item => item.Id),
        ];

        return items.Any(item => !attachedIds.Contains(item.Id) && item.SlotId != CartridgeSlot);
    }

    private bool CanUseFlea(PmcData pmcData)
    {
        var fleaGlobals = globalTable.Configuration.RagFair;
        if (!fleaGlobals.Enabled)
        {
            return false;
        }

        return configService.Config.Flea.IgnoreLevelRequirement
            || (pmcData.Info?.Level ?? 0) >= fleaGlobals.MinUserLevel;
    }

    private bool CanSellOnFlea(Item root, List<Item> items)
    {
        if (globalTable.Configuration.RagFair.IsOnlyFoundInRaidAllowed && root.Upd?.SpawnedInSession != true)
        {
            return false;
        }

        foreach (var item in items)
        {
            if (itemHelper.IsOfBaseclass(item.Template, BaseClasses.BUILT_IN_INSERTS))
            {
                continue;
            }

            if (!ragfairServerHelper.IsItemValidRagfairItem(itemHelper.GetItem(item.Template)))
            {
                return false;
            }
        }

        return true;
    }

    private SaleRoute QuoteLedger(PmcData pmcData, Item root, double handbookValue)
    {
        var coefficient = traderHelper.GetLoyaltyLevel(Traders.FENCE, pmcData).BuyPriceCoefficient;
        var gross = Math.Max(Math.Floor(handbookValue * (100 - coefficient) / 100), 1);
        var roubles = Math.Max(DeductFee(gross), 1);

        return new SaleRoute
        {
            ItemId = root.Id,
            TemplateId = root.Template,
            Destination = SaleDestination.Ledger,
            CurrencyTpl = Money.ROUBLES,
            Amount = roubles,
            RoubleValue = roubles,
            Fee = gross - roubles,
        };
    }
}
