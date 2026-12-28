using System;
using System.Reflection;
using EFT.Trading;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Loads the server state in one request when the player opens Ledger's trade screen.</summary>
internal class DealScreenShowPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TraderDealScreen), nameof(TraderDealScreen.Show));
    }

    [PatchPrefix]
    private static void Prefix(Trader trader)
    {
        try
        {
            BuyerTooltipPatch.LedgerScreenOpen = trader != null && ClientConfig.IsLedgerTrader(trader.Id);
            if (!BuyerTooltipPatch.LedgerScreenOpen)
            {
                return;
            }

            SaleNotifier.SetBaseline(ServerState.FetchAndApply()?.LastSale);
        }
        catch (Exception ex)
        {
            Log.Error("Preparing quotes for the trade screen", ex);
        }
    }
}
