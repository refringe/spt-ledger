using System;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Checks for an awaited sale result while the trade screen is open.</summary>
internal class DealScreenUpdatePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(TraderDealScreen), nameof(TraderDealScreen.Update));
    }

    [PatchPostfix]
    private static void Postfix()
    {
        try
        {
            SaleNotifier.Tick();
        }
        catch (Exception ex)
        {
            Log.Error("Checking for the sale result", ex);
        }
    }
}
