using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.Extensions;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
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

                var tooltipPostfix = new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.AddLiveMarketTooltip));
                MethodInfo merchTooltip = AccessTools.Method(typeof(ItemMenuVM), "SetMerchandiseComponentTooltip");
                MethodInfo horseTooltip = AccessTools.Method(typeof(ItemMenuVM), "SetHorseComponentTooltip");
                MethodInfo tradeRumorsGetter = AccessTools.PropertyGetter(typeof(TradeRumorsCampaignBehavior), "TradeRumors");

                if (horseTooltip != null)
                    harmony.Patch(horseTooltip, postfix: tooltipPostfix);

                if (merchTooltip != null)
                {
                    harmony.Patch(
                        merchTooltip,
                        prefix: new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.BeginSuppressVanillaRumors)),
                        postfix: tooltipPostfix,
                        finalizer: new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.EndSuppressVanillaRumors)));
                }

                if (tradeRumorsGetter != null)
                {
                    harmony.Patch(
                        tradeRumorsGetter,
                        prefix: new HarmonyMethod(typeof(InventoryScreenColorPatch), nameof(InventoryScreenColorPatch.SuppressTradeRumorsPrefix)));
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
        private const string SellHeaderLabel = "Best Sell Prices";
        private const string BuyHeaderLabel = "Best Buy Prices";
        private const string CheaperLabel = "Cheaper in ";
        private const string CheapestHereLabel = "Lowest price here";
        private const string RowMarkerTag = "\u200B";
        private const int MaxTooltipTowns = 5;

        private static readonly Color HeaderColor = new Color(0.95f, 0.85f, 0.55f, 1f);
        private static readonly Color BestColor = new Color(0.22f, 1.0f, 0.22f, 1f);
        private static readonly Color AltBestColor = new Color(0.64f, 0.83f, 0.42f, 1f);
        private static readonly Color BuyColor = new Color(0.96f, 0.88f, 0.77f, 1f);
        private static readonly Color RedColor = new Color(1.0f, 0.30f, 0.30f, 1f);

        private static readonly FieldInfo TargetItemField = AccessTools.Field(typeof(ItemMenuVM), "_targetItem");
        private static readonly MethodInfo CreateColoredPropertyMethod = AccessTools.Method(typeof(ItemMenuVM), "CreateColoredProperty");
        private static readonly IEnumerable<TradeRumor> EmptyRumors = new List<TradeRumor>(0);

        private static bool _suppressVanillaRumors;
        private static bool _reportedTooltipError;
        private static string _lastLoggedItem;
        private static WeakReference<SPInventoryVM> _activeInventory;

        private static readonly string DebugLogPath = System.IO.Path.Combine(
            System.IO.Path.GetDirectoryName(typeof(InventoryScreenColorPatch).Assembly.Location) ?? ".",
            "tooltip_debug.log");

        internal static void LogDebug(string msg)
        {
            try
            {
                File.AppendAllText(DebugLogPath, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}{Environment.NewLine}");
            }
            catch
            {
            }
        }

        public static bool HasActiveInventory =>
            _activeInventory != null && _activeInventory.TryGetTarget(out _);

        internal static void BeginSuppressVanillaRumors(ref bool __state)
        {
            __state = _suppressVanillaRumors;
            _suppressVanillaRumors = __state || GlobalPriceCache.HasCache;
        }

        internal static Exception EndSuppressVanillaRumors(Exception __exception, bool __state)
        {
            _suppressVanillaRumors = __state;
            return __exception;
        }

        internal static bool SuppressTradeRumorsPrefix(ref IEnumerable<TradeRumor> __result)
        {
            if (!_suppressVanillaRumors)
                return true;

            __result = EmptyRumors;
            return false;
        }

        internal static void AddLiveMarketTooltip(ItemMenuVM __instance)
        {
            try
            {
                if (__instance == null)
                {
                    LogDebug("EARLY: __instance is null");
                    return;
                }
                if (Campaign.Current == null)
                {
                    LogDebug("EARLY: Campaign.Current is null");
                    return;
                }

                var properties = __instance.TargetItemProperties;
                if (properties == null)
                {
                    LogDebug("EARLY: TargetItemProperties is null");
                    return;
                }

                // Remove any previously injected market lines to prevent duplicates.
                for (int i = properties.Count - 1; i >= 0; i--)
                {
                    string label = properties[i]?.DefinitionLabel;
                    if (label != null &&
                        (label.Contains(RowMarkerTag) ||
                         label == SellHeaderLabel ||
                         label == BuyHeaderLabel ||
                         label.StartsWith(CheaperLabel, StringComparison.Ordinal) ||
                         label == CheapestHereLabel))
                    {
                        properties.RemoveAt(i);
                    }
                }

                if (!GlobalPriceCache.HasCache)
                    return;

                object rawTarget = TargetItemField?.GetValue(__instance);
                var itemVM = rawTarget as ItemVM;
                var spItemVM = rawTarget as SPItemVM;
                ItemObject item = itemVM?.ItemRosterElement.EquipmentElement.Item;
                if (item == null)
                {
                    LogDebug($"EARLY: item is null (rawTarget={rawTarget?.GetType().FullName ?? "null"}, TargetItemField={TargetItemField != null})");
                    return;
                }

                var towns = Town.AllTowns;
                if (towns == null || towns.Count == 0)
                {
                    LogDebug("EARLY: Town.AllTowns is empty");
                    return;
                }

                MobileParty mainParty = MobileParty.MainParty;
                Vec2 playerPos = mainParty != null ? mainParty.GetPosition2D : Vec2.Zero;
                int currentCost = spItemVM != null ? spItemVM.ItemCost : 0;

                var bestBuys = new List<(string TownName, int Price, int DistKm, string Dir, int Stock)>(MaxTooltipTowns + 1);
                var bestSells = new List<(string TownName, int Price, int DistKm, string Dir, int Stock)>(MaxTooltipTowns + 1);

                for (int i = 0; i < towns.Count; i++)
                {
                    Town town = towns[i];
                    if (town?.Settlement == null || town.MarketData == null)
                        continue;

                    string townName = town.Name != null ? town.Name.ToString() : town.Settlement.Name?.ToString();
                    if (string.IsNullOrEmpty(townName))
                        continue;

                    Vec2 townPos = town.Settlement.GetPosition2D;
                    int distKm = mainParty != null ? (int)Math.Round(playerPos.Distance(townPos)) : 0;
                    string dir = mainParty != null ? GetCompassDirection(playerPos, townPos) : string.Empty;
                    int stock = town.Settlement.ItemRoster != null ? town.Settlement.ItemRoster.GetItemNumber(item) : 0;

                    int buyPrice = town.MarketData.GetPrice(item, mainParty, isSelling: false, null);
                    if (buyPrice > 0)
                        InsertLowest(bestBuys, townName, buyPrice, distKm, dir, stock);

                    int sellPrice = town.MarketData.GetPrice(item, mainParty, isSelling: true, null);
                    if (sellPrice > 0)
                        InsertHighest(bestSells, townName, sellPrice, distKm, dir, stock);
                }

                if (bestBuys.Count == 0 && bestSells.Count == 0)
                {
                    LogDebug($"EARLY: 0 prices for {item.StringId} across {towns.Count} towns");
                    return;
                }

                int beforeCount = properties.Count;

                if (currentCost > 0 && bestBuys.Count > 0)
                {
                    if (bestBuys[0].Price < currentCost)
                    {
                        AddTooltipRow(__instance, properties,
                            $"{RowMarkerTag}{CheaperLabel}{bestBuys[0].TownName}: {bestBuys[0].Price}g",
                            string.Empty, RedColor);
                    }
                    else
                    {
                        AddTooltipRow(__instance, properties,
                            $"{RowMarkerTag}{CheapestHereLabel}",
                            string.Empty, BestColor);
                    }
                }

                if (bestSells.Count > 0)
                {
                    AddTooltipRow(__instance, properties, $"{RowMarkerTag}{SellHeaderLabel}", string.Empty, HeaderColor);
                    for (int i = 0; i < bestSells.Count; i++)
                    {
                        var entry = bestSells[i];
                        string profitText = string.Empty;
                        if (currentCost > 0)
                        {
                            int pct = (int)Math.Round(((entry.Price - currentCost) / (float)currentCost) * 100f);
                            profitText = pct >= 0 ? $"  +{pct}%" : $"  {pct}%";
                        }

                        string value = $"{entry.DistKm} km {entry.Dir}  {entry.Price}g{profitText}";
                        Color color = i == 0 ? BestColor : AltBestColor;
                        AddTooltipRow(__instance, properties, $"{RowMarkerTag}{entry.TownName}", value, color);
                    }
                }

                if (bestBuys.Count > 0)
                {
                    AddTooltipRow(__instance, properties, $"{RowMarkerTag}{BuyHeaderLabel}", string.Empty, HeaderColor);
                    for (int i = 0; i < bestBuys.Count; i++)
                    {
                        var entry = bestBuys[i];
                        string value = $"{entry.DistKm} km {entry.Dir}  {entry.Price}g  Stock: {entry.Stock}";
                        AddTooltipRow(__instance, properties, $"{RowMarkerTag}{entry.TownName}", value, BuyColor);
                    }
                }

                if (_lastLoggedItem != item.StringId)
                {
                    _lastLoggedItem = item.StringId;
                    string bestBuy = bestBuys.Count > 0 ? $"{bestBuys[0].TownName}:{bestBuys[0].Price}" : "none";
                    string bestSell = bestSells.Count > 0 ? $"{bestSells[0].TownName}:{bestSells[0].Price}" : "none";
                    LogDebug($"OK: {item.StringId} cost={currentCost} towns={towns.Count} props={beforeCount}->{properties.Count} " +
                             $"bestBuy={bestBuy} bestSell={bestSell}");
                }
            }
            catch (Exception ex)
            {
                LogDebug($"EXCEPTION: {ex}");
                if (!_reportedTooltipError)
                {
                    _reportedTooltipError = true;
                    InformationManager.DisplayMessage(new InformationMessage(
                        $"[RecolorPricesDynamically] Tooltip error: {ex.Message}", Colors.Red));
                }
            }
        }

        private static void AddTooltipRow(
            ItemMenuVM instance,
            MBBindingList<ItemMenuTooltipPropertyVM> properties,
            string definition,
            string value,
            Color color)
        {
            if (CreateColoredPropertyMethod != null)
            {
                CreateColoredPropertyMethod.Invoke(instance, new object[]
                {
                    properties,
                    definition,
                    value,
                    color,
                    0,
                    null,
                    TaleWorlds.Core.ViewModelCollection.Information.TooltipProperty.TooltipPropertyFlags.None
                });
            }
            else
            {
                properties.Add(new ItemMenuTooltipPropertyVM(definition, value, 0, color));
            }
        }

        private static string GetCompassDirection(Vec2 from, Vec2 to)
        {
            float dx = to.X - from.X;
            float dy = to.Y - from.Y;
            double angle = Math.Atan2(dy, dx) * (180.0 / Math.PI);
            if (angle < 0)
                angle += 360.0;

            if (angle >= 337.5 || angle < 22.5) return "E";
            if (angle < 67.5) return "NE";
            if (angle < 112.5) return "N";
            if (angle < 157.5) return "NW";
            if (angle < 202.5) return "W";
            if (angle < 247.5) return "SW";
            if (angle < 292.5) return "S";
            return "SE";
        }

        private static void InsertLowest(
            List<(string TownName, int Price, int DistKm, string Dir, int Stock)> list,
            string townName, int price, int distKm, string dir, int stock)
        {
            if (list.Count == MaxTooltipTowns && price >= list[list.Count - 1].Price)
                return;

            int insertAt = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                if (price < list[i].Price)
                {
                    insertAt = i;
                    break;
                }
            }

            list.Insert(insertAt, (townName, price, distKm, dir, stock));
            if (list.Count > MaxTooltipTowns)
                list.RemoveAt(MaxTooltipTowns);
        }

        private static void InsertHighest(
            List<(string TownName, int Price, int DistKm, string Dir, int Stock)> list,
            string townName, int price, int distKm, string dir, int stock)
        {
            if (list.Count == MaxTooltipTowns && price <= list[list.Count - 1].Price)
                return;

            int insertAt = list.Count;
            for (int i = 0; i < list.Count; i++)
            {
                if (price > list[i].Price)
                {
                    insertAt = i;
                    break;
                }
            }

            list.Insert(insertAt, (townName, price, distKm, dir, stock));
            if (list.Count > MaxTooltipTowns)
                list.RemoveAt(MaxTooltipTowns);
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