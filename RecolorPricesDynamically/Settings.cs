using System;
using MCM.Abstractions.Base.Global;
using MCM.Abstractions.FluentBuilder;
using MCM.Common;
using TaleWorlds.Library;

namespace RecolorPricesDynamically
{
    public sealed class ModSettingsData
    {
        public bool UpdatesCostGold { get; set; } = true;
        public int UpdateCost { get; set; } = 500;
    }

    public static class McmManager
    {
        public const int MinUpdateCost = 300;
        public const int MaxUpdateCost = 3000;

        public static ModSettingsData Data { get; } = new ModSettingsData();
        private static FluentGlobalSettings _registeredSettings;

        public static void Register()
        {
            Unregister();

            Data.UpdateCost = MBMath.ClampInt(Data.UpdateCost, MinUpdateCost, MaxUpdateCost);

            var builder = BaseSettingsBuilder.Create("RecolorPricesDynamically_v1", "Recolor Prices Dynamically")
                .SetFormat("json2")
                .SetFolderName("RecolorPricesDynamically")
                .SetSubFolder("");

            builder.CreateGroup("1. Trade Price Updates", group => group
                .SetGroupOrder(0)
                .AddBool("UpdatesCostGold", "Trade Price Updates Cost Gold?",
                    new ProxyRef<bool>(() => Data.UpdatesCostGold, v => Data.UpdatesCostGold = v),
                    b => b.SetOrder(0).SetRequireRestart(false)
                          .SetHintText("When ON, clicking the trade price update button deducts gold from your account."))
                .AddInteger("UpdateCost", "Trade Price Update Cost", MinUpdateCost, MaxUpdateCost,
                    new ProxyRef<int>(() => Data.UpdateCost, v => Data.UpdateCost = MBMath.ClampInt(v, MinUpdateCost, MaxUpdateCost)),
                    b => b.SetOrder(1).SetRequireRestart(false)
                          .SetHintText($"Gold deducted when pressing the trade price update button ({MinUpdateCost}-{MaxUpdateCost}). Only applies when 'Trade Price Updates Cost Gold?' is ON."))
            );

            _registeredSettings = builder.BuildAsGlobal();
            _registeredSettings.Register();
        }

        public static void Unregister()
        {
            if (_registeredSettings != null)
            {
                _registeredSettings.Unregister();
                _registeredSettings = null;
            }
        }
    }
}
