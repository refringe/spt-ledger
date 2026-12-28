namespace Ledger.Models;

public record ClientSettings
{
    public bool Enabled { get; init; }
    public bool Debug { get; init; }
    public string TraderId { get; init; } = string.Empty;
}

public record ClientState
{
    public ClientSettings Settings { get; init; } = new();
    public List<ClientRoute> Quotes { get; init; } = [];
    public ClientSale LastSale { get; init; } = new();
}

public record ClientSale
{
    public long SaleId { get; init; }
    public List<ClientRoute> Routes { get; init; } = [];
}

public record ClientRoute
{
    public string ItemId { get; init; } = string.Empty;
    public string Destination { get; init; } = string.Empty;
    public string? TraderId { get; init; }
    public string Buyer { get; init; } = string.Empty;
    public string CurrencyTpl { get; init; } = string.Empty;
    public double Amount { get; init; }
    public double RoubleValue { get; init; }
    public double Fee { get; init; }
    public double FleaPrice { get; init; }
    public double Tax { get; init; }
}
