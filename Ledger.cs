using Ledger.Patches;
using Ledger.Services;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

namespace Ledger;

public record ModMetadata : IModMetadata, IModBlazorMetadata
{
    public string ModGuid { get; init; } = "com.refringe.ledger";
    public string Name { get; init; } = "Ledger";
    public string Author { get; init; } = "Refringe";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } = new("1.0.0");
    public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
    public bool HasPrepatcher { get; init; }

    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/refringe/spt-ledger";
    public string License { get; init; } = "MIT";

    public string? WWWRootUrl { get; init; }
    public string? HomePage { get; init; } = "/ledger";
    public string? HomePageDescription { get; init; } = "Configure where the Ledger trader sells your items.";
}

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad - 1)]
public class LedgerPlugin(
    ISptLogger<LedgerPlugin> logger,
    ConfigService configService,
    LedgerTrader ledgerTrader,
    SaleProcessor saleProcessor,
    FleaPriceBook fleaPriceBook,
    HttpServerHelper httpServerHelper
) : IOnLoad
{
    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        new ConfirmTradingPatch(configService, ledgerTrader, saleProcessor, logger).Enable();
        ApplyConfig();

        if (!configService.Config.General.Enabled)
        {
            logger.Warning("[Ledger] Mod is disabled in the configuration file.");
        }

        var backendUrl = httpServerHelper.GetBackendUrl().Replace("://0.0.0.0", "://127.0.0.1");
        logger.Info($"[Ledger] Web config: {backendUrl}/ledger");

        return Task.CompletedTask;
    }

    /// <summary>Applies the current config to the Ledger trader.</summary>
    public void ApplyConfig()
    {
        ledgerTrader.Refresh();
        fleaPriceBook.Clear();

        var buyers = string.Join(", ", ledgerTrader.Buyers.Select(buyer => LedgerTrader.GetDisplayName(buyer.Base)));
        logger.Info($"[Ledger] Passing sales on to {ledgerTrader.Buyers.Count} traders: {buyers}.");

        if (configService.Config.General.Debug)
        {
            var prices = string.Join(
                ", ",
                ledgerTrader.CurrencyPurchasePrices.Select(pair => $"{pair.Key} at {pair.Value}")
            );
            logger.Info(
                $"[Ledger] Currency offers in stock: {ledgerTrader.CurrencyOfferOwners.Count}. "
                    + $"Purchase prices: {prices}."
            );
        }
    }
}
