using HarmonyLib;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace RecolorPricesDynamically
{
    public class SubModule : MBSubModuleBase
    {
        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            var harmony = new Harmony("com.mythal.recolorpricesdynamically");
            harmony.PatchAll();
        }
    }

    [HarmonyPatch(typeof(SPItemVM), "RefreshValues")]
    public static class SPItemVMRefreshValuesPatch
    {
        [HarmonyPostfix]
        public static void Postfix(SPItemVM __instance)
        {
            ApplyVanilla5TierGradient(__instance);
        }

        internal static void ApplyVanilla5TierGradient(SPItemVM vm)
        {
            if (vm == null || vm.ItemCost <= 0)
                return;

            ItemObject item = vm.ItemRosterElement.EquipmentElement.Item;
            if (item == null || item.Value <= 0)
                return;

            float ratio = vm.ItemCost / (float)item.Value;

            // Vanilla SPItemVM.ProfitType 5-tier color states:
            // 4 = Vivid Bright Green  (<= 0.65x base price: -35% or cheaper)
            // 3 = Soft Green          (<= 0.85x base price: -15% to -35%)
            // 2 = Neutral Off-White   (0.85x to 1.15x: within ±15%)
            // 1 = Warm Amber/Orange   (1.15x to 1.35x: +15% to +35%)
            // 0 = Vivid Red           (>= 1.35x base price: +35% or more)
            if (ratio <= 0.65f)
                vm.ProfitType = 4;
            else if (ratio <= 0.85f)
                vm.ProfitType = 3;
            else if (ratio < 1.15f)
                vm.ProfitType = 2;
            else if (ratio < 1.35f)
                vm.ProfitType = 1;
            else
                vm.ProfitType = 0;
        }
    }

    // Re-apply after UpdateTotalCost (which internally calls vanilla's UpdateProfitType)
    [HarmonyPatch(typeof(SPItemVM), "UpdateTotalCost")]
    public static class SPItemVMUpdateTotalCostPatch
    {
        [HarmonyPostfix]
        public static void Postfix(SPItemVM __instance)
        {
            SPItemVMRefreshValuesPatch.ApplyVanilla5TierGradient(__instance);
        }
    }
}
