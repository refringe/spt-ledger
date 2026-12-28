using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Replaces the price Ledger shows for an item with the payout the server quotes for it.</summary>
internal class PriceModifierPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Profile.TraderInfo), nameof(Profile.TraderInfo.ApplyPriceModifier));
    }

    [PatchPostfix]
    private static void Postfix(Profile.TraderInfo __instance, ref double __result)
    {
        try
        {
            var itemId = Quotes.PricingItemId;
            if (itemId == null || !ClientConfig.IsLedger(__instance.Id))
            {
                return;
            }

            if (Quotes.TryGet(itemId, out var quote))
            {
                Log.DebugOnce(
                    $"quote:{itemId}:{quote.RoubleValue}",
                    $"Item {itemId}: game price {__result:F0}, quote {quote.RoubleValue:F0} via {quote.Buyer} "
                        + $"({quote.Amount:F0} of {quote.CurrencyTpl}, fee {quote.Fee:F0}, flea tax {quote.Tax:F0})"
                );
                __result = quote.RoubleValue;
            }
            else
            {
                Log.DebugOnce(
                    $"noquote:{itemId}",
                    $"Item {itemId}: no quote from the server, game price {__result:F0} kept"
                );
            }
        }
        catch (Exception ex)
        {
            Log.Error("Applying the server quote to the shown price", ex);
        }
    }
}
