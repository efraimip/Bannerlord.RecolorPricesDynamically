using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.ViewModelCollection.Inventory;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection;
using TaleWorlds.Engine;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ScreenSystem;

namespace RecolorPricesDynamically
{
    public class SubModule : MBSubModuleBase
    {
        private float _tickTimer;
        private GauntletLayer _buttonLayer;
        private GauntletMovieIdentifier _buttonMovie;
        private RecolorButtonVM _buttonVM;
        private ScreenBase _attachedScreen;
        private bool _mcmRegisteredOnMenu;

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            if (!_mcmRegisteredOnMenu)
            {
                _mcmRegisteredOnMenu = true;
                TryRegisterMcm();
            }
        }

        public override void OnGameInitializationFinished(Game game)
        {
            base.OnGameInitializationFinished(game);
            if (game.GameType is Campaign)
            {
                TryRegisterMcm();
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void TryRegisterMcm()
        {
            try
            {
                McmManager.Register();
            }
            catch
            {
                // MCM is optional; mod still works with default settings if not loaded.
            }
        }

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            TryRegisterMcm();

            try
            {
                var harmony = new Harmony("com.mythal.recolorpricesdynamically");
                var invPostfix = new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.OnInventoryUpdated));

                foreach (ConstructorInfo ctor in AccessTools.GetDeclaredConstructors(typeof(SPInventoryVM)))
                {
                    harmony.Patch(ctor, postfix: invPostfix);
                }

                string[] invMethods =
                {
                    "RefreshValues",
                    "ExecuteFilterNone",
                    "ExecuteFilterWeapons",
                    "ExecuteFilterArmors",
                    "ExecuteFilterMounts",
                    "ExecuteFilterShieldRanged",
                    "ExecuteFilterMisc",
                    "ExecuteSortByName",
                    "ExecuteSortByType",
                    "ExecuteSortByQuantity",
                    "ExecuteSortByCost",
                    "UpdateRightCharacter",
                    "UpdateLeftCharacter",
                    "ExecuteCompleteTranasfer",
                    "ExecuteResetTranasfer",
                    "ExecuteBuyAllItems",
                    "ExecuteSellAllItems"
                };

                foreach (string methodName in invMethods)
                {
                    MethodInfo target = AccessTools.Method(typeof(SPInventoryVM), methodName);
                    if (target != null)
                        harmony.Patch(target, postfix: invPostfix);
                }

                var itemPostfix = new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.OnItemUpdated));
                string[] itemMethods = { "RefreshValues", "UpdateProfitType", "UpdateTotalCost", "set_ItemCost", "set_TransactionCount" };
                foreach (string methodName in itemMethods)
                {
                    MethodInfo target = AccessTools.Method(typeof(SPItemVM), methodName);
                    if (target != null)
                        harmony.Patch(target, postfix: itemPostfix);
                }

                MethodInfo tradeRumorTooltip = AccessTools.Method(typeof(ItemMenuVM), "SetMerchandiseComponentTooltip");
                if (tradeRumorTooltip != null)
                {
                    harmony.Patch(
                        tradeRumorTooltip,
                        prefix: new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.AddCurrentTownTradeRumors)),
                        finalizer: new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.RemoveCurrentTownTradeRumors)));
                }
            }
            catch (Exception ex)
            {
                InformationManager.DisplayMessage(new InformationMessage(
                    $"[RecolorPricesDynamically] Patch error: {ex.Message}", Colors.Red));
            }
        }

        protected override void OnApplicationTick(float dt)
        {
            base.OnApplicationTick(dt);

            ScreenBase topScreen = ScreenManager.TopScreen;
            bool isInventoryScreen = topScreen != null &&
                topScreen.GetType().Name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) >= 0;

            UpdateHeaderButton(topScreen, isInventoryScreen);

            if (!isInventoryScreen || !InventoryScreenColorPatch.HasActiveInventory)
                return;

            _tickTimer += dt;
            if (_tickTimer >= 0.2f)
            {
                _tickTimer = 0f;
                _buttonVM?.RefreshAgeText();
                InventoryScreenColorPatch.RecolorActiveInventory();
            }
        }

        private void UpdateHeaderButton(ScreenBase topScreen, bool isInventoryScreen)
        {
            if (isInventoryScreen && topScreen != null && _attachedScreen != topScreen)
            {
                RemoveHeaderButton();
                try
                {
                    _attachedScreen = topScreen;
                    _buttonVM = new RecolorButtonVM();
                    _buttonLayer = new GauntletLayer("RecolorPriceButtonLayer", 200, false);
                    _buttonMovie = _buttonLayer.LoadMovie("RecolorPriceButton", _buttonVM);
                    _buttonLayer.InputRestrictions.SetInputRestrictions(true, InputUsageMask.Mouse);
                    topScreen.AddLayer(_buttonLayer);
                }
                catch
                {
                    RemoveHeaderButton();
                }
            }
            else if (!isInventoryScreen && _attachedScreen != null)
            {
                RemoveHeaderButton();
            }
        }

        private void RemoveHeaderButton()
        {
            if (_attachedScreen != null && _buttonLayer != null)
            {
                if (_buttonMovie != null)
                    _buttonLayer.ReleaseMovie(_buttonMovie);
                _attachedScreen.RemoveLayer(_buttonLayer);
            }
            _buttonMovie = null;
            _buttonLayer = null;
            _buttonVM = null;
            _attachedScreen = null;
        }
    }

    public class RecolorButtonVM : ViewModel
    {
        private string _ageText;
        private string _ageTextColor;

        [DataSourceProperty]
        public string AgeText
        {
            get => _ageText;
            set
            {
                if (_ageText != value)
                {
                    _ageText = value;
                    OnPropertyChangedWithValue(value, nameof(AgeText));
                }
            }
        }

        [DataSourceProperty]
        public string AgeTextColor
        {
            get => _ageTextColor;
            set
            {
                if (_ageTextColor != value)
                {
                    _ageTextColor = value;
                    OnPropertyChangedWithValue(value, nameof(AgeTextColor));
                }
            }
        }

        public RecolorButtonVM()
        {
            RefreshAgeText();
        }

        public void RefreshAgeText()
        {
            if (!GlobalPriceCache.HasCache)
            {
                AgeText = "????";
                AgeTextColor = "#FFD987FF";
                return;
            }

            int days = GlobalPriceCache.DaysSinceLastUpdate;
            if (days <= 0)
            {
                AgeText = "CURRENT";
                AgeTextColor = "#00FF00FF";
            }
            else if (days == 1)
            {
                AgeText = "1D OLD";
                AgeTextColor = "#A2D46CFF";
            }
            else if (days == 2)
            {
                AgeText = "2D OLD";
                AgeTextColor = "#FFD987FF";
            }
            else if (days == 3)
            {
                AgeText = "3D OLD";
                AgeTextColor = "#D87F49FF";
            }
            else
            {
                AgeText = $"{days}D OLD";
                AgeTextColor = "#FF0000FF";
            }
        }

        public void ExecuteRecolor()
        {
            TaleWorlds.Engine.SoundEvent.PlaySound2D("event:/ui/notification/coins_positive");

            int paidCost = 0;

            if (McmManager.Data.UpdatesCostGold && Hero.MainHero != null)
            {
                int cost = MBMath.ClampInt(McmManager.Data.UpdateCost, McmManager.MinUpdateCost, McmManager.MaxUpdateCost);
                if (Hero.MainHero.Gold < cost)
                {
                    InformationManager.DisplayMessage(new InformationMessage(
                        $"Not enough gold! Need {cost} gold to update trade prices.", Colors.Red));
                    return;
                }

                Hero.MainHero.ChangeHeroGold(-cost);
                paidCost = cost;
            }

            InventoryScreenColorPatch.RecolorActiveInventory(rebuildCache: true);
            RefreshAgeText();

            string msg = paidCost > 0
                ? $"Trade prices updated! (-{paidCost} denars)"
                : "Trade prices updated!";
            InformationManager.DisplayMessage(new InformationMessage(msg, Colors.Green));
        }
    }

    public static class GlobalPriceCache
    {
        private static Dictionary<ItemObject, float> _averagePrices;
        private static Campaign _cachedCampaign;
        private static double _lastBuildDay = -1.0;

        public static bool HasCache =>
            _averagePrices != null && _cachedCampaign == Campaign.Current && _lastBuildDay >= 0.0;

        public static int DaysSinceLastUpdate
        {
            get
            {
                if (!HasCache || Campaign.Current == null)
                    return -1;

                double elapsed = CampaignTime.Now.ToDays - _lastBuildDay;
                return elapsed > 0.0 ? (int)Math.Floor(elapsed) : 0;
            }
        }

        public static void Clear()
        {
            _averagePrices = null;
            _cachedCampaign = null;
            _lastBuildDay = -1.0;
        }

        public static void RebuildCache()
        {
            if (Campaign.Current == null)
                return;

            BuildCache();
        }

        public static float GetGlobalAveragePrice(ItemObject item)
        {
            if (item == null)
                return 0f;

            if (Campaign.Current == null)
                return 0f;

            // --- DISABLED: Automatic price cache build on first trade screen open ---
            // Uncomment the block below to revert to automatically building the global
            // price cache the first time you open the trade/inventory screen:
            //
            // if (_averagePrices == null || _cachedCampaign != Campaign.Current)
            //     BuildCache();
            // --- END DISABLED AUTO-BUILD BLOCK ---

            if (!HasCache)
                return 0f;

            if (_averagePrices != null && _averagePrices.TryGetValue(item, out float avg) && avg > 0f)
                return avg;

            return item.Value;
        }

        private static void BuildCache()
        {
            _cachedCampaign = Campaign.Current;
            _averagePrices = new Dictionary<ItemObject, float>();
            _lastBuildDay = CampaignTime.Now.ToDays;

            var towns = Town.AllTowns;
            if (towns == null || towns.Count == 0)
                return;

            foreach (ItemObject item in Items.All)
            {
                if (item == null || item.Value <= 0)
                    continue;

                long total = 0;
                int count = 0;

                for (int i = 0; i < towns.Count; i++)
                {
                    Town town = towns[i];
                    if (town?.MarketData == null)
                        continue;

                    int price = town.MarketData.GetPrice(item);
                    if (price > 0)
                    {
                        total += price;
                        count++;
                    }
                }

                _averagePrices[item] = count > 0 ? (float)total / count : item.Value;
            }
        }
    }

    public static class InventoryScreenColorPatch
    {
        internal sealed class TradeRumorScope
        {
            public List<TradeRumor> ActiveRumors;
            public List<TradeRumor> TemporaryRumors;
        }

        private static readonly FieldInfo TargetItemField = AccessTools.Field(typeof(ItemMenuVM), "_targetItem");
        private static readonly FieldInfo TradeRumorsField = AccessTools.Field(typeof(TradeRumorsCampaignBehavior), "_tradeRumors");
        private static WeakReference<SPInventoryVM> _activeInventory;

        public static bool HasActiveInventory =>
            _activeInventory != null && _activeInventory.TryGetTarget(out _);

        internal static void AddCurrentTownTradeRumors(ItemMenuVM __instance, ref TradeRumorScope __state)
        {
            if (!GlobalPriceCache.HasCache || Campaign.Current == null)
                return;

            var itemVM = TargetItemField?.GetValue(__instance) as ItemVM;
            ItemObject item = itemVM?.ItemRosterElement.EquipmentElement.Item;
            if (item == null)
                return;

            var behavior = Campaign.Current.GetCampaignBehavior<TradeRumorsCampaignBehavior>();
            if (behavior == null)
                return;

            var activeRumors = TradeRumorsField?.GetValue(behavior) as List<TradeRumor>;
            var towns = Town.AllTowns;
            if (activeRumors == null || towns == null)
                return;

            __state = new TradeRumorScope
            {
                ActiveRumors = activeRumors,
                TemporaryRumors = new List<TradeRumor>()
            };

            for (int i = 0; i < towns.Count; i++)
            {
                Town town = towns[i];
                if (town?.Settlement == null || town.MarketData == null)
                    continue;

                int price = town.MarketData.GetPrice(item);
                if (price <= 0)
                    continue;

                var rumor = new TradeRumor(town.Settlement, item, price, price, 5);
                activeRumors.Add(rumor);
                __state.TemporaryRumors.Add(rumor);
            }
        }

        internal static Exception RemoveCurrentTownTradeRumors(ItemMenuVM __instance, TradeRumorScope __state, Exception __exception)
        {
            if (__state != null)
            {
                for (int i = 0; i < __state.TemporaryRumors.Count; i++)
                    __state.ActiveRumors.Remove(__state.TemporaryRumors[i]);
            }

            return __exception;
        }

        public static void OnInventoryUpdated(SPInventoryVM __instance)
        {
            if (__instance == null)
                return;

            _activeInventory = new WeakReference<SPInventoryVM>(__instance);
            RecolorAllLists(__instance);
        }

        public static void RecolorActiveInventory(bool rebuildCache = false)
        {
            if (_activeInventory == null)
                return;

            if (!_activeInventory.TryGetTarget(out SPInventoryVM vm) || vm == null)
            {
                _activeInventory = null;
                return;
            }

            if (rebuildCache)
            {
                GlobalPriceCache.Clear();
                GlobalPriceCache.RebuildCache();
            }

            RecolorAllLists(vm);
        }

        public static void RecolorAllLists(SPInventoryVM vm)
        {
            if (vm == null)
                return;

            if (!GlobalPriceCache.HasCache)
            {
                if (vm.LeftItemListVM != null)
                {
                    for (int i = 0; i < vm.LeftItemListVM.Count; i++)
                        ClearProfitColor(vm.LeftItemListVM[i]);
                }

                if (vm.RightItemListVM != null)
                {
                    for (int i = 0; i < vm.RightItemListVM.Count; i++)
                        ClearProfitColor(vm.RightItemListVM[i]);
                }

                return;
            }

            if (vm.LeftItemListVM != null)
            {
                for (int i = 0; i < vm.LeftItemListVM.Count; i++)
                    ApplyProfitColor(vm.LeftItemListVM[i], isPlayerSide: false);
            }

            if (vm.RightItemListVM != null)
            {
                for (int i = 0; i < vm.RightItemListVM.Count; i++)
                    ApplyProfitColor(vm.RightItemListVM[i], isPlayerSide: true);
            }
        }

        public static void OnItemUpdated(SPItemVM __instance)
        {
            if (__instance == null)
                return;

            bool isPlayerSide = __instance.InventorySide == InventoryLogic.InventorySide.PlayerInventory;
            ApplyProfitColor(__instance, isPlayerSide);
        }

        private static void ClearProfitColor(SPItemVM vm)
        {
            if (vm == null)
                return;

            if (vm.ProfitType != 0)
            {
                vm.ProfitType = 0;
                vm.OnPropertyChangedWithValue(0, nameof(SPItemVM.ProfitType));
            }
        }

        private static void ApplyProfitColor(SPItemVM vm, bool isPlayerSide)
        {
            if (!GlobalPriceCache.HasCache)
            {
                ClearProfitColor(vm);
                return;
            }

            if (vm == null || vm.ItemCost <= 0)
            {
                ClearProfitColor(vm);
                return;
            }

            if (isPlayerSide && vm.IsLocked)
                return;

            ItemObject item = vm.ItemRosterElement.EquipmentElement.Item;
            if (item == null)
                return;

            float globalAvg = GlobalPriceCache.GetGlobalAveragePrice(item);
            if (globalAvg <= 0f)
                return;

            float ratio = vm.ItemCost / globalAvg;
            int profitType = 0;

            if (!isPlayerSide)
            {
                if (ratio <= 0.70f)
                    profitType = 2;
                else if (ratio <= 0.85f)
                    profitType = 1;
                else if (ratio >= 1.30f)
                    profitType = -2;
                else if (ratio >= 1.15f)
                    profitType = -1;
            }
            else
            {
                if (ratio >= 1.30f)
                    profitType = 2;
                else if (ratio >= 1.15f)
                    profitType = 1;
                else if (ratio <= 0.70f)
                    profitType = -2;
                else if (ratio <= 0.85f)
                    profitType = -1;
            }

            if (vm.ProfitType != profitType)
            {
                vm.ProfitType = profitType;
                vm.OnPropertyChangedWithValue(profitType, nameof(SPItemVM.ProfitType));
            }
        }
    }
}