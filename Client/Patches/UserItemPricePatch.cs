using System;
using System.Reflection;
using EFT.InventoryLogic;
using EFT.Trading;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Notes which item the game is pricing while it works out what Ledger pays for it.</summary>
internal class UserItemPricePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Trader), nameof(Trader.GetUserItemPrice));
    }

    [PatchPrefix]
    private static void Prefix(Trader __instance, Item item)
    {
        try
        {
            Quotes.PricingItemId = item != null && ClientConfig.IsLedger(__instance.Id) ? item.Id : null;
            if (Quotes.PricingItemId != null)
            {
                Quotes.LastPricedItemId = Quotes.PricingItemId;
            }
        }
        catch (Exception ex)
        {
            Quotes.PricingItemId = null;
            Log.Error("Noting the item being priced", ex);
        }
    }

    [PatchPostfix]
    private static void Postfix()
    {
        Quotes.PricingItemId = null;
    }
}
