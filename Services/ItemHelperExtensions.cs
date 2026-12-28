using SPTarkov.Server.Core.Helpers.Items;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;

namespace Ledger.Services;

public static class ItemHelperExtensions
{
    /// <summary>Get an item's condition as a share of full condition, between just above 0 and 1.</summary>
    public static double GetSafeQuality(this ItemHelper itemHelper, Item item)
    {
        var quality = itemHelper.GetItemQualityModifier(item);

        return double.IsFinite(quality) && quality > 0 ? Math.Min(quality, 1) : 1;
    }
}
