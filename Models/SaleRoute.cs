using SPTarkov.Server.Core.Models.Common;

namespace Ledger.Models;

public enum SaleDestination
{
    Trader,
    Flea,
    Exchange,
    Ledger,
}

/// <summary>Where one sold item goes and what the player is paid for it.</summary>
public record SaleRoute
{
    public required MongoId ItemId { get; init; }
    public required MongoId TemplateId { get; init; }
    public required SaleDestination Destination { get; init; }
    public MongoId? TraderId { get; init; }
    public required MongoId CurrencyTpl { get; init; }
    public required double Amount { get; init; }
    public required double RoubleValue { get; init; }
    public double Preference { get; init; }
    public int LevelsToGain { get; init; }
    public double Fee { get; init; }
    public double FleaPrice { get; init; }
    public double Tax { get; init; }
}
