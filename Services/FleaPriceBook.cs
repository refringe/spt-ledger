using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Commerce;
using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Helpers.Ragfair;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Ragfair;
using SPTarkov.Server.Core.Services.Ragfair;
using SPTarkov.Server.Core.Utils;

namespace Ledger.Services;

/// <summary>Prices an item on the flea market from the middle band of the offers currently listed for it.</summary>
[Injectable(InjectionType.Singleton)]
public class FleaPriceBook(
    ConfigService configService,
    RagfairOfferService ragfairOfferService,
    RagfairPriceService ragfairPriceService,
    RagfairServerHelper ragfairServerHelper,
    PaymentHelper paymentHelper,
    ItemHelper itemHelper,
    TimeUtil timeUtil
)
{
    private const string CartridgeSlot = "cartridges";
    private const long CacheSeconds = 300;

    private readonly Dictionary<MongoId, (double Price, long Expires)> _cache = [];
    private readonly Lock _cacheLock = new();

    /// <summary>Get the flea market price of one unit of an item in full condition.</summary>
    public double GetUnitPrice(MongoId tpl)
    {
        var now = timeUtil.GetTimeStamp();
        lock (_cacheLock)
        {
            if (_cache.TryGetValue(tpl, out var cached) && cached.Expires > now)
            {
                return cached.Price;
            }
        }

        var price = GetPercentileBandPrice(tpl) ?? ragfairPriceService.GetFleaPriceForItem(tpl);
        lock (_cacheLock)
        {
            _cache[tpl] = (price, now + CacheSeconds);
        }

        return price;
    }

    public void Clear()
    {
        lock (_cacheLock)
        {
            _cache.Clear();
        }
    }

    private double? GetPercentileBandPrice(MongoId tpl)
    {
        List<double> prices =
        [
            .. (ragfairOfferService.GetOffersOfType(tpl) ?? [])
                .Where(offer => IsComparable(offer, tpl))
                .Select(offer => offer.RequirementsCost!.Value / itemHelper.GetSafeQuality(offer.Items![0]))
                .Where(double.IsFinite)
                .Order(),
        ];
        if (prices.Count == 0)
        {
            return null;
        }

        var config = configService.Config.Flea;
        var start = Math.Min((int)Math.Floor(prices.Count * config.PercentileLow / 100d), prices.Count - 1);
        var end = Math.Clamp((int)Math.Ceiling(prices.Count * config.PercentileHigh / 100d), start + 1, prices.Count);

        return prices.Skip(start).Take(end - start).Average();
    }

    private bool IsComparable(RagfairOffer offer, MongoId tpl)
    {
        if (offer.Items is null || offer.Items.Count == 0 || offer.Items[0].Template != tpl)
        {
            return false;
        }

        if (offer.RequirementsCost is null or <= 0 || ragfairServerHelper.IsTrader(offer.User.Id))
        {
            return false;
        }

        if (offer.Items.Count(item => item.SlotId != CartridgeSlot) != 1)
        {
            return false;
        }

        return offer.Requirements is not null
            && offer.Requirements.All(requirement => paymentHelper.IsMoneyTpl(requirement.TemplateId));
    }
}
