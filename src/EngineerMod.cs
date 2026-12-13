using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MegaCrit.Sts2.Core.Models.CardPools;
using MegaCrit.Sts2.Core.Models.RelicPools;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Relics;

namespace TheEngineer;

[ModInitializer("Init")]
public static class EngineerMod
{
    public const string ModId = "TheEngineer";
    private static bool _initialized;

    public static void Init()
    {
        if (_initialized)
        {
            return;
        }
        _initialized = true;

        var harmony = new Harmony("antigravity.theengineer");
        int ok = 0;
        int fail = 0;
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
        {
            if (type.GetCustomAttributes(typeof(HarmonyPatch), inherit: true).Length == 0)
            {
                continue;
            }
            try
            {
                new PatchClassProcessor(harmony, type).Patch();
                ok++;
            }
            catch (Exception ex)
            {
                fail++;
                Log.Error($"[TheEngineer] Failed to apply Harmony patch {type.Name}: {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        // Register Engineer token card & Ancient upgraded starter relic into shared pools
        ModHelper.AddModelToPool<TokenCardPool, Cog>();
        ModHelper.AddModelToPool<EventRelicPool, MasterworkWrench>();

        Log.Info($"[TheEngineer] Initialized The Engineer mod ({ok} patches applied, {fail} failed).");
    }
}
