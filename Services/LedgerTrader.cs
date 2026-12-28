using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Traders;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Routers;
using SPTarkov.Server.Core.Utils.Cloners;

namespace Ledger.Services;

/// <summary>Adds the Ledger trader to the database and keeps what he buys and sells in step with the config.</summary>
[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.TraderRegistration + 1)]
public class LedgerTrader(
    ISptLogger<LedgerTrader> logger,
    ConfigService configService,
    TradersTable tradersTable,
    LocaleTable localeTable,
    TraderConfig traderConfig,
    TraderHelper traderHelper,
    ImageRouter imageRouter,
    ICloner cloner
) : IOnLoad
{
    public static readonly MongoId Id = new("568389ec653f55b616d44d76");

    private const string AvatarRoute = "/files/trader/avatar/ledger";
    private const string FullName = "Anton Reznik";
    private const string FirstName = "Anton";
    private const string Nickname = "Ledger";
    private const string Location = "Norvinsk river port";
    private const string Description =
        "A former freight forwarder and customs agent at the Norvinsk river port. He keeps no stock of his own. "
        + "Hand him anything and he finds whoever pays the most for it, be it another trader "
        + "or a buyer on the flea market.";
    private const int RefreshSeconds = 3600;

    public static readonly IReadOnlyDictionary<MongoId, string> VanillaTraderNames = new Dictionary<MongoId, string>
    {
        [Traders.PRAPOR] = "Prapor",
        [Traders.THERAPIST] = "Therapist",
        [Traders.FENCE] = "Fence",
        [Traders.SKIER] = "Skier",
        [Traders.PEACEKEEPER] = "Peacekeeper",
        [Traders.MECHANIC] = "Mechanic",
        [Traders.RAGMAN] = "Ragman",
        [Traders.JAEGER] = "Jaeger",
        [Traders.LIGHTHOUSEKEEPER] = "Lightkeeper",
        [Traders.BTR] = "BTR Driver",
        [Traders.REF] = "Ref",
        [Traders.STORYLINE] = "Storyline",
        [Traders.KERMAN] = "Kerman",
        [Traders.VOEVODA] = "Voevoda",
        [Traders.TARAN] = "Taran",
        [Traders.RADIO_STATION] = "Radio Station",
        [Traders.SCIENTIST] = "Scientist",
    };

    private static readonly MongoId[] ExchangeCurrencies = [Money.DOLLARS, Money.EUROS];

    private readonly Lock _refreshLock = new();
    private List<Trader> _buyers = [];
    private Dictionary<MongoId, MongoId> _currencyOfferOwners = [];
    private Dictionary<MongoId, double> _currencyPurchasePrices = [];

    /// <summary>Traders Ledger may pass sold items on to, as allowed by the config.</summary>
    public IReadOnlyList<Trader> Buyers => _buyers;

    /// <summary>Maps each currency offer in Ledger's stock to the trader that really sells it.</summary>
    public IReadOnlyDictionary<MongoId, MongoId> CurrencyOfferOwners => _currencyOfferOwners;

    /// <summary>Rouble price of one unit of each foreign currency when bought from a trader.</summary>
    public IReadOnlyDictionary<MongoId, double> CurrencyPurchasePrices => _currencyPurchasePrices;

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var traderBase = CreateBase();
        var trader = new Trader
        {
            Assort = CreateEmptyAssort(),
            Base = traderBase,
            QuestAssort = new Dictionary<string, Dictionary<MongoId, MongoId>>
            {
                ["Started"] = [],
                ["Success"] = [],
                ["Fail"] = [],
            },
            Dialogue = [],
        };

        if (!tradersTable.TryAdd(Id, trader))
        {
            logger.Error("[Ledger] A trader with Ledger's id already exists, the trader was not added.");
            return Task.CompletedTask;
        }

        imageRouter.AddRoute(AvatarRoute, System.IO.Path.Combine(configService.ModPath, "data", "ledger.jpg"));
        traderConfig.UpdateTime.Add(
            new UpdateTime
            {
                Name = Nickname,
                TraderId = Id,
                Seconds = new MinMax<int>(RefreshSeconds, RefreshSeconds),
            }
        );
        AddLocales();

        return Task.CompletedTask;
    }

    /// <summary>Check whether a trader is one of the game's own traders.</summary>
    public static bool IsVanilla(MongoId traderId)
    {
        return VanillaTraderNames.ContainsKey(traderId);
    }

    /// <summary>Get every trader that buys items from players, including those the config excludes.</summary>
    public List<Trader> GetAllBuyingTraders()
    {
        return
        [
            .. tradersTable
                .Where(pair => pair.Key != Id && BuysAnything(pair.Value.Base))
                .Select(pair => pair.Value)
                .OrderBy(trader => IsVanilla(trader.Base.Id) ? 0 : 1)
                .ThenBy(trader => GetDisplayName(trader.Base), StringComparer.OrdinalIgnoreCase),
        ];
    }

    public static string GetDisplayName(TraderBase traderBase)
    {
        if (VanillaTraderNames.TryGetValue(traderBase.Id, out var name))
        {
            return name;
        }

        return string.IsNullOrWhiteSpace(traderBase.Nickname) ? traderBase.Id.ToString() : traderBase.Nickname;
    }

    /// <summary>Rebuilds the buyer list, accepted items and currency stock from the current config.</summary>
    public void Refresh()
    {
        lock (_refreshLock)
        {
            if (!tradersTable.TryGetValue(Id, out var ledger))
            {
                return;
            }

            var config = configService.Config;
            var buyers = config.General.Enabled ? GetAllBuyingTraders().Where(IsAllowedBuyer).ToList() : [];

            ApplyBuyData(ledger.Base, buyers, config.General.Enabled && config.Exchange.BuyCurrency);
            ApplyCurrencyStock(ledger, config.General.Enabled && config.Exchange.SellCurrency);
            _buyers = buyers;
        }
    }

    private bool IsAllowedBuyer(Trader trader)
    {
        var config = configService.Config.Traders;
        var traderId = trader.Base.Id;
        if (traderId == Traders.FENCE)
        {
            return true;
        }

        if (!config.IncludeModded && !IsVanilla(traderId))
        {
            return false;
        }

        return !config.Excluded.Contains(traderId.ToString(), StringComparer.OrdinalIgnoreCase);
    }

    private static bool BuysAnything(TraderBase traderBase)
    {
        return traderBase.ItemsBuy is not null
            && (traderBase.ItemsBuy.Category.Count > 0 || traderBase.ItemsBuy.IdList.Count > 0);
    }

    private void ApplyBuyData(TraderBase ledgerBase, List<Trader> buyers, bool buyCurrency)
    {
        HashSet<MongoId> categories = [];
        HashSet<MongoId> ids = [];
        HashSet<MongoId> prohibitedCandidates = [];
        var bestCoefficient = 100d;

        foreach (var buyer in buyers)
        {
            categories.UnionWith(buyer.Base.ItemsBuy!.Category);
            ids.UnionWith(buyer.Base.ItemsBuy.IdList);
            prohibitedCandidates.UnionWith(buyer.Base.ItemsBuyProhibited?.IdList ?? []);

            var coefficient = buyer.Base.LoyaltyLevels?.FirstOrDefault()?.BuyPriceCoefficient ?? 100;
            bestCoefficient = Math.Min(bestCoefficient, coefficient);
        }

        HashSet<MongoId> prohibited =
        [
            .. prohibitedCandidates.Where(tpl => !buyers.Any(buyer => traderHelper.TraderBuysItem(buyer.Base, tpl))),
        ];

        if (buyCurrency)
        {
            ids.UnionWith(ExchangeCurrencies);
            prohibited.ExceptWith(ExchangeCurrencies);
        }

        ledgerBase.ItemsBuy = new ItemBuyData { Category = categories, IdList = ids };
        ledgerBase.ItemsBuyProhibited = new ItemBuyData { Category = [], IdList = prohibited };
        ledgerBase.LoyaltyLevels![0].BuyPriceCoefficient = bestCoefficient;
    }

    private void ApplyCurrencyStock(Trader ledger, bool sellCurrency)
    {
        var assort = CreateEmptyAssort();
        Dictionary<MongoId, MongoId> owners = [];
        Dictionary<MongoId, double> prices = [];

        foreach (var currencyTpl in ExchangeCurrencies)
        {
            var offer = FindCheapestCurrencyOffer(currencyTpl);
            if (offer is null)
            {
                continue;
            }

            var (owner, item, price) = offer.Value;
            prices[currencyTpl] = price;

            if (!sellCurrency)
            {
                continue;
            }

            assort.Items!.Add(cloner.Clone(item)!);
            assort.BarterScheme![item.Id] = cloner.Clone(owner.Assort.BarterScheme![item.Id])!;
            assort.LoyalLevelItems![item.Id] = 1;
            owners[item.Id] = owner.Base.Id;
        }

        ledger.Assort = assort;
        _currencyOfferOwners = owners;
        _currencyPurchasePrices = prices;
    }

    private (Trader Owner, Item Item, double Price)? FindCheapestCurrencyOffer(MongoId currencyTpl)
    {
        (Trader Owner, Item Item, double Price)? cheapest = null;

        foreach (var (traderId, trader) in tradersTable)
        {
            if (
                traderId == Id
                || !IsVanilla(traderId)
                || trader.Assort?.Items is null
                || trader.Assort.BarterScheme is null
            )
            {
                continue;
            }

            foreach (var item in trader.Assort.Items)
            {
                if (item.Template != currencyTpl || item.SlotId != "hideout")
                {
                    continue;
                }

                if (
                    !trader.Assort.BarterScheme.TryGetValue(item.Id, out var schemes)
                    || schemes.Count == 0
                    || schemes[0].Count != 1
                )
                {
                    continue;
                }

                var payment = schemes[0][0];
                if (payment.Template != Money.ROUBLES || payment.Count is null)
                {
                    continue;
                }

                if (
                    trader.Assort.LoyalLevelItems is not null
                    && trader.Assort.LoyalLevelItems.GetValueOrDefault(item.Id, 1) > 1
                )
                {
                    continue;
                }

                if (cheapest is null || payment.Count.Value < cheapest.Value.Price)
                {
                    cheapest = (trader, item, payment.Count.Value);
                }
            }
        }

        return cheapest;
    }

    private static TraderAssort CreateEmptyAssort()
    {
        return new TraderAssort
        {
            Items = [],
            BarterScheme = new Dictionary<MongoId, List<List<BarterScheme>>>(),
            LoyalLevelItems = new Dictionary<MongoId, int>(),
        };
    }

    private static TraderBase CreateBase()
    {
        return new TraderBase
        {
            Id = Id,
            Name = FullName,
            Surname = "Reznik",
            Nickname = Nickname,
            Location = Location,
            Avatar = $"{AvatarRoute}.jpg",
            AvailableInRaid = false,
            BalanceRub = 7000000,
            BalanceDollar = 0,
            BalanceEuro = 0,
            BuyerUp = true,
            Currency = CurrencyType.RUB,
            CustomizationSeller = false,
            Discount = 0,
            DiscountEnd = 0,
            GridHeight = 120,
            ProhibitedItemsSellModifier = 0,
            UnlockedByDefault = true,
            Medic = false,
            NextResupply = 0,
            IsAvailableInPVE = true,
            IsCanTransferItems = false,
            IsCanTransferItemsFromPve = false,
            SellCategory = [],
            ItemsSell = [],
            ItemsBuy = new ItemBuyData { Category = [], IdList = [] },
            ItemsBuyProhibited = new ItemBuyData { Category = [], IdList = [] },
            TransferableItems = new ItemBuyData { Category = [], IdList = [] },
            ProhibitedTransferableItems = new ItemBuyData { Category = [], IdList = [] },
            Insurance = new TraderInsurance
            {
                Availability = false,
                ExcludedCategory = [],
                MaxReturnHour = 0,
                MaxStorageTime = 0,
                MinPayment = 0,
                MinReturnHour = 0,
            },
            Repair = new TraderRepair
            {
                Availability = false,
                Currency = Money.ROUBLES,
                CurrencyCoefficient = 1,
                ExcludedCategory = [],
                ExcludedIdList = [],
                Quality = 0,
            },
            LoyaltyLevels =
            [
                new TraderLoyaltyLevel
                {
                    MinLevel = 1,
                    MinSalesSum = 0,
                    MinStanding = 0,
                    BuyPriceCoefficient = 50,
                    RepairPriceCoefficient = 0,
                    InsurancePriceCoefficient = 0,
                    ExchangePriceCoefficient = 0,
                    HealPriceCoefficient = 0,
                },
            ],
        };
    }

    private void AddLocales()
    {
        foreach (var (_, locale) in localeTable.Global)
        {
            locale.AddTransformer(data =>
            {
                if (data is null)
                {
                    return data;
                }

                data[$"{Id} FullName"] = FullName;
                data[$"{Id} FirstName"] = FirstName;
                data[$"{Id} Nickname"] = Nickname;
                data[$"{Id} Location"] = Location;
                data[$"{Id} Description"] = Description;
                return data;
            });
        }
    }
}
