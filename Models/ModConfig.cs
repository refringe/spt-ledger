using System.Text.Json;
using System.Text.Json.Serialization;

namespace Ledger.Models;

public class ModConfig
{
    public GeneralSettings General { get; set; } = new();
    public TraderSettings Traders { get; set; } = new();
    public CurrencySettings Currency { get; set; } = new();
    public FleaSettings Flea { get; set; } = new();
    public ExchangeSettings Exchange { get; set; } = new();
    public FeeSettings Fee { get; set; } = new();

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static ModConfig FromJson(string json)
    {
        var config = JsonSerializer.Deserialize<ModConfig>(json, Options) ?? new ModConfig();
        config.Normalize();
        return config;
    }

    public string ToJson()
    {
        return JsonSerializer.Serialize(this, Options);
    }

    /// <summary>Replaces missing sections with defaults and clamps numeric settings to their allowed ranges.</summary>
    public void Normalize()
    {
        General ??= new GeneralSettings();
        Traders ??= new TraderSettings();
        Currency ??= new CurrencySettings();
        Flea ??= new FleaSettings();
        Exchange ??= new ExchangeSettings();
        Fee ??= new FeeSettings();

        Traders.Excluded ??= [];
        Flea.PricePercent = Math.Clamp(Flea.PricePercent, 1, 200);
        Flea.PercentileLow = Math.Clamp(Flea.PercentileLow, 0, 100);
        Flea.PercentileHigh = Math.Clamp(Flea.PercentileHigh, Flea.PercentileLow, 100);
        Fee.Percent = Math.Clamp(Fee.Percent, 0, 50);
        Fee.FleaSurchargePercent = Math.Clamp(Fee.FleaSurchargePercent, 0, 100);
        Fee.FleaSurchargePercentPerLevel = Math.Clamp(Fee.FleaSurchargePercentPerLevel, 0, 100);
        Flea.RequiredMarginPercent = Math.Clamp(Flea.RequiredMarginPercent, 0, 1000);
        Traders.LoyaltyBonusPercentPerLevel = Math.Clamp(Traders.LoyaltyBonusPercentPerLevel, 0, 1000);
        Traders.ReservedPercentPerLevel = Math.Clamp(Traders.ReservedPercentPerLevel, 0, 100);
        Exchange.BuyRatePercent = Math.Clamp(Exchange.BuyRatePercent, 1, 100);
    }
}

public class GeneralSettings
{
    public bool Enabled { get; set; } = true;
    public bool Debug { get; set; }
}

public class TraderSettings
{
    public bool IncludeModded { get; set; } = true;
    public bool IgnoreLocked { get; set; }
    public double LoyaltyBonusPercentPerLevel { get; set; } = 15;
    public double ReservedPercentPerLevel { get; set; } = 30;
    public List<string> Excluded { get; set; } = [];
}

public enum CurrencyValuation
{
    GameRate,
    PurchasePrice,
}

public class CurrencySettings
{
    public CurrencyValuation Valuation { get; set; } = CurrencyValuation.GameRate;
}

public class FleaSettings
{
    public bool Enabled { get; set; } = true;
    public bool IgnoreLevelRequirement { get; set; }
    public bool ApplyTax { get; set; } = true;
    public bool AddReputation { get; set; } = true;
    public int PercentileLow { get; set; } = 40;
    public int PercentileHigh { get; set; } = 60;
    public int PricePercent { get; set; } = 100;
    public double RequiredMarginPercent { get; set; } = 25;
}

public class FeeSettings
{
    public double Percent { get; set; } = 2.5;
    public double FleaSurchargePercent { get; set; } = 30;
    public double FleaSurchargePercentPerLevel { get; set; } = 5;
}

public class ExchangeSettings
{
    public bool SellCurrency { get; set; } = true;
    public bool BuyCurrency { get; set; } = true;
    public int BuyRatePercent { get; set; } = 100;
}
