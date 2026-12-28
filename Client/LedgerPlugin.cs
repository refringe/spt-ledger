using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Ledger.Client.Patches;
using SPTushonka.Reflection.Patching;

namespace Ledger.Client;

[BepInPlugin("com.refringe.ledger", "Ledger", "1.0.0")]
[BepInDependency("com.sptushonka.core")]
public class LedgerPlugin : BasePlugin
{
    public static ManualLogSource LogSource;

    public override void Load()
    {
        LogSource = Log;

        new UserItemPricePatch().Enable();
        new PriceModifierPatch().Enable();
        new DealScreenShowPatch().Enable();
        new DealButtonPatch().Enable();
        new DealScreenUpdatePatch().Enable();
        new BuyerTooltipPatch().Enable();

        ModulePatch.Summarise("Ledger");
        LogSource.LogInfo("Ledger loaded!");
    }
}
