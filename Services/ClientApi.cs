using System.Text.Json;
using Ledger.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Ledger.Services;

/// <summary>Builds the JSON the client plugin reads: its settings, price quotes and the last sale.</summary>
[Injectable(InjectionType.Singleton)]
public class ClientApi(
    ConfigService configService,
    SaleQuoter saleQuoter,
    SaleProcessor saleProcessor,
    ProfileHelper profileHelper,
    TradersTable tradersTable
)
{
    private const string FleaBuyer = "Flea Market";
    private const string LedgerBuyer = "Ledger";
    private const string MainGridSlot = "main";

    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public string SettingsJson()
    {
        return JsonSerializer.Serialize(GetSettings(), Options);
    }

    /// <summary>Get the settings, every stash quote and the player's last sale in one response.</summary>
    public string StateJson(MongoId sessionId)
    {
        var state = new ClientState
        {
            Settings = GetSettings(),
            Quotes = GetQuotes(sessionId),
            LastSale = GetLastSale(sessionId),
        };

        return JsonSerializer.Serialize(state, Options);
    }

    private ClientSettings GetSettings()
    {
        var general = configService.Config.General;

        return new ClientSettings
        {
            Enabled = general.Enabled,
            Debug = general.Debug,
            TraderId = LedgerTrader.Id.ToString(),
        };
    }

    /// <summary>Get quotes for every item in the player's stash that can be sold on its own.</summary>
    private List<ClientRoute> GetQuotes(MongoId sessionId)
    {
        List<ClientRoute> routes = [];
        var pmcData = configService.Config.General.Enabled ? profileHelper.GetPmcProfile(sessionId) : null;
        var stashId = pmcData?.Inventory?.Stash?.ToString();
        foreach (var item in pmcData?.Inventory?.Items ?? [])
        {
            if (item.ParentId != stashId && !IsContainerSlot(item.SlotId))
            {
                continue;
            }

            var route = saleQuoter.Quote(pmcData!, item.Id);
            if (route is not null)
            {
                routes.Add(ToClientRoute(route));
            }
        }

        return routes;
    }

    private ClientSale GetLastSale(MongoId sessionId)
    {
        var (saleId, routes) = saleProcessor.GetLastSale(sessionId);

        return new ClientSale { SaleId = saleId, Routes = [.. routes.Select(ToClientRoute)] };
    }

    private static bool IsContainerSlot(string? slotId)
    {
        return slotId == MainGridSlot || int.TryParse(slotId, out _);
    }

    private ClientRoute ToClientRoute(SaleRoute route)
    {
        return new ClientRoute
        {
            ItemId = route.ItemId.ToString(),
            Destination = route.Destination.ToString(),
            TraderId = route.TraderId?.ToString(),
            Buyer = GetBuyerName(route),
            CurrencyTpl = route.CurrencyTpl.ToString(),
            Amount = route.Amount,
            RoubleValue = route.RoubleValue,
            Fee = route.Fee,
            FleaPrice = route.FleaPrice,
            Tax = route.Tax,
        };
    }

    private string GetBuyerName(SaleRoute route)
    {
        if (route.Destination == SaleDestination.Flea)
        {
            return FleaBuyer;
        }

        if (route.TraderId is not null && tradersTable.TryGetValue(route.TraderId.Value, out var trader))
        {
            return LedgerTrader.GetDisplayName(trader.Base);
        }

        return LedgerBuyer;
    }
}
