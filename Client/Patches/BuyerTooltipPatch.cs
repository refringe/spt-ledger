using System;
using System.Linq;
using System.Reflection;
using EFT.UI;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client.Patches;

/// <summary>Adds the name of the buyer to the price tooltip of an item the player can sell to Ledger.</summary>
internal class BuyerTooltipPatch : ModulePatch
{
    private const int ShowParameterCount = 4;

    public static bool LedgerScreenOpen { get; set; }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools
            .GetDeclaredMethods(typeof(PriceTooltip))
            .Single(method => method.Name == "Show" && method.GetParameters().Length == ShowParameterCount);
    }

    [PatchPostfix]
    private static void Postfix(PriceTooltip __instance, string text, int price)
    {
        try
        {
            if (!LedgerScreenOpen || !Quotes.TryFindBuyer(price, out var buyer))
            {
                return;
            }

            __instance.SetText($"{text}\nBuyer: {buyer}");
            Log.DebugOnce($"tooltip:{text}:{price}:{buyer}", $"Tooltip for \"{text}\" at {price}: buyer {buyer}");
        }
        catch (Exception ex)
        {
            Log.Error("Adding the buyer to the price tooltip", ex);
        }
    }
}
