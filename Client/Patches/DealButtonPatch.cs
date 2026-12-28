using System;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Starts watching for the sale result when the player confirms a deal with Ledger.</summary>
internal class DealButtonPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TraderDealScreen), nameof(TraderDealScreen.OnDealButtonClick));
    }

    [PatchPostfix]
    private static void Postfix(TraderDealScreen __instance)
    {
        try
        {
            var trader = __instance._trader;
            if (trader != null && ClientConfig.IsLedger(trader.Id) && __instance.TradeMode == ETradeMode.Sale)
            {
                Log.Debug("Deal confirmed with Ledger, waiting for the sale result.");
                SaleNotifier.Arm();
            }
        }
        catch (Exception ex)
        {
            Log.Error("Watching for the sale result", ex);
        }
    }
}
