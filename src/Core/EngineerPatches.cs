using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Ancients;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.RestSite;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Potions;
using MegaCrit.Sts2.Core.Nodes.Relics;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Blitz;
using MegaCrit.Sts2.Core.Nodes.Screens.CardLibrary;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.CustomRun;
using MegaCrit.Sts2.Core.Nodes.Screens.Dread;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Screens.StatsScreen;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Managers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Cards.Rare;
using TheEngineer.Character;
using TheEngineer.Potions;
using TheEngineer.Powers;
using TheEngineer.Relics;

namespace TheEngineer.Core;

internal static class EngineerTextureCache
{
    private static readonly object SyncLock = new();
    private static readonly Dictionary<string, Texture2D> Cache = new();
    private static readonly Dictionary<string, Texture2D> MippedCardCache = new();

    public static Texture2D? Load(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }
        lock (SyncLock)
        {
            if (Cache.TryGetValue(path, out var existing))
            {
                if (GodotObject.IsInstanceValid(existing))
                {
                    return existing;
                }
                Cache.Remove(path);
            }
        }
        Texture2D? tex = null;
        try
        {
            if (ResourceLoader.Exists(path))
            {
                tex = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to load texture {path}: {ex.Message}");
        }
        if (tex != null && GodotObject.IsInstanceValid(tex))
        {
            lock (SyncLock)
            {
                Cache[path] = tex;
            }
        }
        return tex;
    }

    /// <summary>
    /// Returns a GPU-mipmapped copy of a high-res texture (card portraits 1000x760/606x852,
    /// HD potions 160x160, 256x256 icons, and articulated character rig parts) so Godot's downscaled
    /// UI slots render with razor-sharp trilinear+anisotropic filtering instead of bilinear aliasing!
    /// </summary>
    public static Texture2D? LoadMipmapped(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }
        lock (SyncLock)
        {
            if (MippedCardCache.TryGetValue(path, out var existing))
            {
                if (GodotObject.IsInstanceValid(existing))
                {
                    return existing;
                }
                MippedCardCache.Remove(path);
            }
        }
        Texture2D? raw = Load(path);
        if (raw == null)
        {
            return null;
        }
        Texture2D result = raw;
        try
        {
            using Image? img = raw.GetImage();
            if (img != null)
            {
                if (img.IsCompressed())
                {
                    img.Decompress();
                }
                if (img.GenerateMipmaps() == Error.Ok)
                {
                    ImageTexture mipped = ImageTexture.CreateFromImage(img);
                    if (GodotObject.IsInstanceValid(mipped))
                    {
                        result = mipped;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Mipmap generation skipped for {path}: {ex.Message}");
            result = raw;
        }
        if (GodotObject.IsInstanceValid(result))
        {
            lock (SyncLock)
            {
                MippedCardCache[path] = result;
            }
        }
        return result;
    }

    public static Texture2D? LoadCardPortraitMipmapped(string path) => LoadMipmapped(path);
}

// 1. Inject all Engineer models into ModelDb on startup
[HarmonyPatch(typeof(ModelDb), "Init")]
internal static class EngineerModelDbInitPatch
{
    private static void Postfix()
    {
        int injected = 0;
        foreach (Type type in Assembly.GetExecutingAssembly().GetTypes())
        {
            if (!type.IsAbstract && !type.IsInterface && typeof(AbstractModel).IsAssignableFrom(type) && !ModelDb.Contains(type))
            {
                try
                {
                    ModelDb.Inject(type);
                    injected++;
                }
                catch (Exception ex)
                {
                    Log.Error($"[TheEngineer] Failed to inject {type.FullName}: {ex.Message}");
                }
            }
        }
        Log.Info($"[TheEngineer] Injected {injected} models into ModelDb.");
    }
}

// 2. Guard ProgressSaveManager.UpdateEpochsPostRun from iterating custom characters
[HarmonyPatch(typeof(ProgressSaveManager), "UpdateEpochsPostRun")]
internal static class EngineerEpochGuardPatch
{
    [ThreadStatic]
    internal static int Depth;

    private static void Prefix() => Depth++;

    private static Exception? Finalizer(Exception? __exception)
    {
        if (Depth > 0) Depth--;
        return __exception;
    }
}

// 3. Append Engineer to ModelDb.AllCharacters
[HarmonyPatch(typeof(ModelDb), "get_AllCharacters")]
internal static class EngineerAllCharactersPatch
{
    private static void Postfix(ref IEnumerable<CharacterModel> __result)
    {
        if (EngineerEpochGuardPatch.Depth > 0)
        {
            return;
        }
        CharacterModel? eng = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(typeof(Engineer)));
        if (eng != null)
        {
            __result = __result.Concat(new[] { eng }).Distinct().ToArray();
        }
    }
}

// 4. Register all custom ModelIds into ModelIdSerializationCache for save/net compatibility
[HarmonyPatch(typeof(ModelIdSerializationCache), "Init")]
internal static class EngineerSerializationCachePatch
{
    private static void Postfix()
    {
        var entryToId = typeof(ModelIdSerializationCache).GetField("_entryNameToNetIdMap", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as Dictionary<string, int>;
        var idToEntry = typeof(ModelIdSerializationCache).GetField("_netIdToEntryNameMap", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as List<string>;
        var catToId = typeof(ModelIdSerializationCache).GetField("_categoryNameToNetIdMap", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as Dictionary<string, int>;
        var idToCat = typeof(ModelIdSerializationCache).GetField("_netIdToCategoryNameMap", BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null) as List<string>;
        if (entryToId == null || idToEntry == null || catToId == null || idToCat == null)
        {
            return;
        }

        bool changed = false;
        foreach (Type t in Assembly.GetExecutingAssembly().GetTypes().OrderBy(x => x.FullName, StringComparer.Ordinal))
        {
            if (t.IsAbstract || t.IsInterface || !typeof(AbstractModel).IsAssignableFrom(t))
            {
                continue;
            }
            ModelId id = ModelDb.GetId(t);
            if (!catToId.ContainsKey(id.Category))
            {
                catToId[id.Category] = idToCat.Count;
                idToCat.Add(id.Category);
                changed = true;
            }
            if (!entryToId.ContainsKey(id.Entry))
            {
                entryToId[id.Entry] = idToEntry.Count;
                idToEntry.Add(id.Entry);
                changed = true;
            }
        }
        if (changed)
        {
            typeof(ModelIdSerializationCache).GetProperty("EntryIdBitSize", BindingFlags.Static | BindingFlags.Public)
                ?.SetValue(null, Mathf.CeilToInt(Math.Log2(idToEntry.Count)));
            typeof(ModelIdSerializationCache).GetProperty("CategoryIdBitSize", BindingFlags.Static | BindingFlags.Public)
                ?.SetValue(null, Mathf.CeilToInt(Math.Log2(idToCat.Count)));
        }
    }
}

// 5. Hook CardCmd.Upgrade to notify Engineer's in-combat upgrade synergies
[HarmonyPatch(typeof(CardCmd), "Upgrade", new[] { typeof(IEnumerable<CardModel>), typeof(CardPreviewStyle) })]
internal static class EngineerCardUpgradeHookPatch
{
    private static void Prefix(ref IEnumerable<CardModel> cards, out List<CardModel> __state)
    {
        if (cards == null)
        {
            __state = new List<CardModel>();
            return;
        }
        var materialized = cards as IList<CardModel> ?? cards.ToList();
        cards = materialized;
        __state = materialized.Where(c => c != null && c.IsUpgradable).ToList();
    }

    private static void Postfix(List<CardModel> __state)
    {
        if (__state == null || __state.Count == 0)
        {
            return;
        }
        foreach (CardModel card in __state)
        {
            EngineerHooks.OnCardUpgradedInCombatSync(card);
        }
    }
}

// 6. Track Cog plays and Upgraded card plays per turn (snapshot IsUpgraded BEFORE OnPlay to match QualityControl/PatentPending!)
internal static class EngineerCardPlaySnapshot
{
    private sealed class Flag { public bool WasUpgraded; }
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CardPlay, Flag> Snapshots = new();

    internal static void Record(CardPlay cardPlay, bool isUpgraded)
    {
        Snapshots.GetOrCreateValue(cardPlay).WasUpgraded = isUpgraded;
    }

    internal static bool ConsumeWasUpgraded(CardPlay cardPlay, bool fallback)
    {
        if (Snapshots.TryGetValue(cardPlay, out Flag? f))
        {
            Snapshots.Remove(cardPlay);
            return f.WasUpgraded;
        }
        return fallback;
    }
}

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Hooks.Hook), "BeforeCardPlayed")]
internal static class EngineerGlobalBeforeCardPlayedPatch
{
    private static ulong _lastCastSfxMsec;

    private static void Prefix(CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        if (card == null)
        {
            return;
        }
        EngineerCardPlaySnapshot.Record(cardPlay!, card.IsUpgraded);

        // Automatically trigger Engineer's Cast / PowerUp animations & SFX on all non-Block Skills & Powers
        // (matching vanilla StS2 cards that call CreatureCmd.TriggerAnim; Attacks & Block skills already animate via Attack/GainBlock).
        Player? owner = card.Owner;
        if (owner?.Character is not Engineer || owner.Creature.IsDead || !CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding)
        {
            return;
        }
        if (card is PerpetualEngine or ClockworkForm)
        {
            return; // Already explicitly await CreatureCmd.TriggerAnim(..., "PowerUp", ...)
        }
        NCreatureVisuals? visuals = EngineerVisualsAnimator.GetCombatVisuals(owner.Creature);
        if (visuals == null)
        {
            return;
        }
        if (card.Type == CardType.Power)
        {
            EngineerVisualsAnimator.PlayTrigger(visuals, "PowerUp");
            TryPlayCastSfxThrottled(owner.Character.PowerUpSfx);
        }
        else if (card.Type == CardType.Skill && !card.GainsBlock)
        {
            EngineerVisualsAnimator.PlayTrigger(visuals, "Cast");
            TryPlayCastSfxThrottled(owner.Character.CastSfx);
        }
    }

    private static void TryPlayCastSfxThrottled(string sfxPath)
    {
        ulong now = Time.GetTicksMsec();
        if (now - _lastCastSfxMsec < 140)
        {
            return;
        }
        _lastCastSfxMsec = now;
        try { SfxCmd.Play(sfxPath); } catch { }
    }
}

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Hooks.Hook), "AfterCardPlayed")]
internal static class EngineerGlobalAfterCardPlayedPatch
{
    private static void Prefix(MegaCrit.Sts2.Core.Combat.ICombatState combatState, CardPlay cardPlay)
    {
        CardModel? card = cardPlay?.Card;
        Player? owner = card?.Owner;
        if (card == null || owner == null || combatState == null)
        {
            return;
        }
        var tracker = EngineerHooks.GetTracker(combatState, owner);
        tracker.CardsPlayedThisTurn++;
        if (card is Cog)
        {
            tracker.CogsPlayedThisCombat++;
            tracker.PlayedCogThisTurn = true;
        }
        if (EngineerCardPlaySnapshot.ConsumeWasUpgraded(cardPlay!, card.IsUpgraded))
        {
            tracker.PlayedUpgradedCardThisTurn = true;
        }
    }
}

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Hooks.Hook), "AfterCardExhausted")]
internal static class EngineerGlobalAfterCardExhaustedPatch
{
    private static void Prefix(MegaCrit.Sts2.Core.Combat.ICombatState combatState, CardModel card)
    {
        Player? owner = card?.Owner;
        if (owner == null || combatState == null)
        {
            return;
        }
        EngineerHooks.GetTracker(combatState, owner).ExhaustedCardThisTurn = true;
    }
}

// 7. Energy Icon Path for "engineer"
[HarmonyPatch(typeof(EnergyIconHelper), "GetPath", new[] { typeof(string) })]
internal static class EngineerEnergyIconPathPatch
{
    private static bool Prefix(string prefix, ref string __result)
    {
        if (prefix == "engineer")
        {
            __result = "res://images/packed/common_ui/card/energy_engineer.png";
            return false;
        }
        return true;
    }
}

// 8. Card Portrait patches for Engineer cards & Cog (mipmapped Portrait + full HD BigPortrait!)
[HarmonyPatch(typeof(CardModel), "get_Portrait")]
internal static class EngineerCardPortraitPatch
{
    private static bool Prefix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerCardModel engCard)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.LoadCardPortraitMipmapped(engCard.CustomPortraitPath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(NCard), "UpdatePortrait")]
internal static class EngineerCardPortraitFilterPatch
{
    private static readonly AccessTools.FieldRef<NCard, TextureRect?> PortraitRef =
        AccessTools.FieldRefAccess<NCard, TextureRect?>("_portrait");
    private static readonly AccessTools.FieldRef<NCard, TextureRect?> AncientPortraitRef =
        AccessTools.FieldRefAccess<NCard, TextureRect?>("_ancientPortrait");

    private static void Postfix(NCard __instance)
    {
        try
        {
            if (__instance == null)
            {
                return;
            }
            // Always reset TextureFilter on pooled/recycled NCard instances so vanilla atlas portraits never bleed!
            var filter = __instance.Model is EngineerCardModel
                ? CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic
                : CanvasItem.TextureFilterEnum.ParentNode;
            TextureRect? p = PortraitRef(__instance);
            if (p != null && GodotObject.IsInstanceValid(p))
            {
                p.TextureFilter = filter;
            }
            TextureRect? ap = AncientPortraitRef(__instance);
            if (ap != null && GodotObject.IsInstanceValid(ap))
            {
                ap.TextureFilter = filter;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to apply mipmap filter on NCard portrait: {ex.Message}");
        }
    }
}

[HarmonyPatch(typeof(CardModel), "get_BigPortrait")]
internal static class EngineerCardBigPortraitPatch
{
    private static bool Prefix(CardModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerCardModel engCard)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.Load(engCard.CustomPortraitPath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CardModel), "get_HasPortrait")]
internal static class EngineerCardHasPortraitPatch
{
    private static bool Prefix(CardModel __instance, ref bool __result)
    {
        if (__instance is not EngineerCardModel engCard)
        {
            return true;
        }
        __result = ResourceLoader.Exists(engCard.CustomPortraitPath);
        return false;
    }
}

// 9. Relic Icon & Outline patches for Engineer relics + Yummy Cookie character symmetry!
internal static class EngineerYummyCookieHelper
{
    internal const string CookieBaseName = "yummy_cookie_engineer";
    internal const string CookieIconPath = "res://images/relics/yummy_cookie_engineer.png";
    internal const string CookieOutlinePath = "res://images/relics/yummy_cookie_engineer_outline.png";

    private static readonly FieldInfo? CachedRandomCharField = AccessTools.Field(typeof(YummyCookie), "_cachedRandomCharacter");
    private static readonly PropertyInfo? IconBaseNameProp = AccessTools.Property(typeof(RelicModel), "IconBaseName");

    [ThreadStatic]
    private static bool _evaluatingBaseName;

    internal static bool IsEngineerCookie(RelicModel relic)
    {
        if (relic is not YummyCookie cookie) return false;
        if (!cookie.IsCanonical && cookie.Owner != null)
        {
            return cookie.Owner.Character is Engineer;
        }
        object? cached = CachedRandomCharField?.GetValue(null);
        if (cached == null && !_evaluatingBaseName && IconBaseNameProp != null)
        {
            // Force lazy initialization of YummyCookie._cachedRandomCharacter BEFORE deciding whether to intercept get_Icon/get_PackedIconPath!
            _evaluatingBaseName = true;
            try { _ = IconBaseNameProp.GetValue(cookie); }
            finally { _evaluatingBaseName = false; }
            cached = CachedRandomCharField?.GetValue(null);
        }
        return cached is Engineer;
    }
}

[HarmonyPatch(typeof(YummyCookie), "get_IconBaseName")]
internal static class EngineerYummyCookieIconBaseNamePatch
{
    private static void Postfix(YummyCookie __instance, ref string __result)
    {
        if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            __result = EngineerYummyCookieHelper.CookieBaseName;
        }
    }
}

[HarmonyPatch(typeof(RelicModel), "get_PackedIconPath")]
internal static class EngineerYummyCookiePackedIconPathPatch
{
    private static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            __result = EngineerYummyCookieHelper.CookieIconPath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_PackedIconOutlinePath")]
internal static class EngineerYummyCookiePackedOutlinePathPatch
{
    private static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            __result = EngineerYummyCookieHelper.CookieOutlinePath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_BigIconPath")]
internal static class EngineerYummyCookieBigIconPathPatch
{
    private static bool Prefix(RelicModel __instance, ref string __result)
    {
        if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            __result = EngineerYummyCookieHelper.CookieIconPath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_Icon")]
internal static class EngineerRelicIconPatch
{
    private static bool Prefix(RelicModel __instance, ref Texture2D __result)
    {
        if (__instance is EngineerRelicModel engRelic)
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(engRelic.CustomIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        else if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(EngineerYummyCookieHelper.CookieIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        return true;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_BigIcon")]
internal static class EngineerRelicBigIconPatch
{
    private static bool Prefix(RelicModel __instance, ref Texture2D __result)
    {
        if (__instance is EngineerRelicModel engRelic)
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(engRelic.CustomIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        else if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(EngineerYummyCookieHelper.CookieIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        return true;
    }
}

[HarmonyPatch(typeof(RelicModel), "get_IconOutline")]
internal static class EngineerRelicOutlinePatch
{
    private static bool Prefix(RelicModel __instance, ref Texture2D __result)
    {
        if (__instance is EngineerRelicModel engRelic)
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(engRelic.CustomOutlinePath)
                          ?? EngineerTextureCache.LoadMipmapped(engRelic.CustomIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        else if (EngineerYummyCookieHelper.IsEngineerCookie(__instance))
        {
            Texture2D? tex = EngineerTextureCache.LoadMipmapped(EngineerYummyCookieHelper.CookieOutlinePath)
                          ?? EngineerTextureCache.LoadMipmapped(EngineerYummyCookieHelper.CookieIconPath);
            if (tex != null) { __result = tex; return false; }
        }
        return true;
    }
}

[HarmonyPatch(typeof(NRelic), "Reload")]
internal static class EngineerRelicFilterPatch
{
    private static readonly AccessTools.FieldRef<NRelic, RelicModel?> ModelRef =
        AccessTools.FieldRefAccess<NRelic, RelicModel?>("_model");

    private static void Postfix(NRelic __instance)
    {
        try
        {
            if (__instance == null || !__instance.IsNodeReady())
            {
                return;
            }
            RelicModel? model = ModelRef(__instance);
            bool isEng = model is EngineerRelicModel || (model != null && EngineerYummyCookieHelper.IsEngineerCookie(model));
            var filter = isEng
                ? CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic
                : CanvasItem.TextureFilterEnum.ParentNode;
            if (__instance.Icon != null && GodotObject.IsInstanceValid(__instance.Icon))
            {
                __instance.Icon.TextureFilter = filter;
            }
            if (__instance.Outline != null && GodotObject.IsInstanceValid(__instance.Outline))
            {
                __instance.Outline.TextureFilter = filter;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to apply mipmap filter on NRelic: {ex.Message}");
        }
    }
}

// 10. Potion Image, Path, Outline & Mipmap Filter patches (covers Belt, Shop, Reward, Potion Lab, Run History, Throw VFX, and LargeImage!)
[HarmonyPatch(typeof(PotionModel), "get_PackedImagePath")]
internal static class EngineerPotionPackedImagePathPatch
{
    private static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is EngineerPotionModel engPot && ResourceLoader.Exists(engPot.CustomImagePath))
        {
            __result = engPot.CustomImagePath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_PackedOutlinePath")]
internal static class EngineerPotionPackedOutlinePathPatch
{
    private static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is EngineerPotionModel engPot && ResourceLoader.Exists(engPot.CustomOutlinePath))
        {
            __result = engPot.CustomOutlinePath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_ImagePath")]
internal static class EngineerPotionImagePathPatch
{
    private static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is EngineerPotionModel engPot && ResourceLoader.Exists(engPot.CustomImagePath))
        {
            __result = engPot.CustomImagePath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_LargeImagePath")]
internal static class EngineerPotionLargeImagePathPatch
{
    private static bool Prefix(PotionModel __instance, ref string __result)
    {
        if (__instance is EngineerPotionModel engPot)
        {
            if (ResourceLoader.Exists(engPot.CustomLargeImagePath))
            {
                __result = engPot.CustomLargeImagePath;
                return false;
            }
            if (ResourceLoader.Exists(engPot.CustomImagePath))
            {
                __result = engPot.CustomImagePath;
                return false;
            }
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_OutlinePath")]
internal static class EngineerPotionOutlinePathPatch
{
    private static bool Prefix(PotionModel __instance, ref string? __result)
    {
        if (__instance is EngineerPotionModel engPot)
        {
            __result = ResourceLoader.Exists(engPot.CustomOutlinePath) ? engPot.CustomOutlinePath : null;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_Image")]
internal static class EngineerPotionImagePatch
{
    private static bool Prefix(PotionModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerPotionModel engPot)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.LoadMipmapped(engPot.CustomImagePath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_LargeImage")]
internal static class EngineerPotionLargeImagePatch
{
    private static bool Prefix(PotionModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerPotionModel engPot)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.Load(engPot.CustomLargeImagePath)
                      ?? EngineerTextureCache.Load(engPot.CustomImagePath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PotionModel), "get_Outline")]
internal static class EngineerPotionOutlinePatch
{
    private static bool Prefix(PotionModel __instance, ref Texture2D? __result)
    {
        if (__instance is not EngineerPotionModel engPot)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.LoadMipmapped(engPot.CustomOutlinePath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(NPotion), "Reload")]
internal static class EngineerPotionFilterPatch
{
    private static readonly AccessTools.FieldRef<NPotion, PotionModel?> ModelRef =
        AccessTools.FieldRefAccess<NPotion, PotionModel?>("_model");

    private static void Postfix(NPotion __instance)
    {
        try
        {
            if (__instance == null || !__instance.IsNodeReady())
            {
                return;
            }
            var filter = ModelRef(__instance) is EngineerPotionModel
                ? CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic
                : CanvasItem.TextureFilterEnum.ParentNode;
            if (__instance.Image != null && GodotObject.IsInstanceValid(__instance.Image))
            {
                __instance.Image.TextureFilter = filter;
            }
            if (__instance.Outline != null && GodotObject.IsInstanceValid(__instance.Outline))
            {
                __instance.Outline.TextureFilter = filter;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to apply mipmap filter on NPotion: {ex.Message}");
        }
    }
}

// 11. Power Icon & Path patches (covers combat buff bar, hovertips, and card tooltips!)
[HarmonyPatch(typeof(PowerModel), "get_PackedIconPath")]
internal static class EngineerPowerPackedIconPathPatch
{
    private static bool Prefix(PowerModel __instance, ref string __result)
    {
        if (__instance is EngineerPowerModel engPow && ResourceLoader.Exists(engPow.CustomIconPath))
        {
            __result = engPow.CustomIconPath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PowerModel), "get_IconPath")]
internal static class EngineerPowerIconPathPatch
{
    private static bool Prefix(PowerModel __instance, ref string __result)
    {
        if (__instance is EngineerPowerModel engPow && ResourceLoader.Exists(engPow.CustomIconPath))
        {
            __result = engPow.CustomIconPath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PowerModel), "get_ResolvedBigIconPath")]
internal static class EngineerPowerResolvedBigIconPathPatch
{
    private static bool Prefix(PowerModel __instance, ref string __result)
    {
        if (__instance is EngineerPowerModel engPow && ResourceLoader.Exists(engPow.CustomIconPath))
        {
            __result = engPow.CustomIconPath;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PowerModel), "get_Icon")]
internal static class EngineerPowerIconPatch
{
    private static bool Prefix(PowerModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerPowerModel engPow)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.LoadMipmapped(engPow.CustomIconPath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(PowerModel), "get_BigIcon")]
internal static class EngineerPowerBigIconPatch
{
    private static bool Prefix(PowerModel __instance, ref Texture2D __result)
    {
        if (__instance is not EngineerPowerModel engPow)
        {
            return true;
        }
        Texture2D? tex = EngineerTextureCache.LoadMipmapped(engPow.CustomIconPath);
        if (tex != null)
        {
            __result = tex;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(NPower), "Reload")]
internal static class EngineerPowerFilterPatch
{
    private static readonly AccessTools.FieldRef<NPower, PowerModel?> ModelRef =
        AccessTools.FieldRefAccess<NPower, PowerModel?>("_model");
    private static readonly AccessTools.FieldRef<NPower, TextureRect?> IconRef =
        AccessTools.FieldRefAccess<NPower, TextureRect?>("_icon");

    private static void Postfix(NPower __instance)
    {
        try
        {
            if (__instance == null || !__instance.IsNodeReady())
            {
                return;
            }
            var filter = ModelRef(__instance) is EngineerPowerModel
                ? CanvasItem.TextureFilterEnum.LinearWithMipmapsAnisotropic
                : CanvasItem.TextureFilterEnum.ParentNode;
            TextureRect? icon = IconRef(__instance);
            if (icon != null && GodotObject.IsInstanceValid(icon))
            {
                icon.TextureFilter = filter;
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to apply mipmap filter on NPower: {ex.Message}");
        }
    }
}

// 12. Character SFX & Multiplayer Hand Fallbacks (mechanical Defect SFX/hands)
[HarmonyPatch(typeof(CharacterModel), "get_AttackSfx")]
internal static class EngineerAttackSfxPatch
{
    private static bool Prefix(CharacterModel __instance, ref string __result)
    {
        if (__instance is Engineer)
        {
            __result = "event:/sfx/characters/defect/defect_attack";
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CharacterModel), "get_CastSfx")]
internal static class EngineerCastSfxPatch
{
    private static bool Prefix(CharacterModel __instance, ref string __result)
    {
        if (__instance is Engineer)
        {
            __result = "event:/sfx/characters/defect/defect_cast";
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CharacterModel), "get_ArmPointingTexture")]
internal static class EngineerArmPointPatch
{
    private static bool Prefix(CharacterModel __instance, ref Texture2D __result)
    {
        if (__instance is Engineer)
        {
            __result = ModelDb.Character<Defect>().ArmPointingTexture;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CharacterModel), "get_ArmRockTexture")]
internal static class EngineerArmRockPatch
{
    private static bool Prefix(CharacterModel __instance, ref Texture2D __result)
    {
        if (__instance is Engineer)
        {
            __result = ModelDb.Character<Defect>().ArmRockTexture;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CharacterModel), "get_ArmPaperTexture")]
internal static class EngineerArmPaperPatch
{
    private static bool Prefix(CharacterModel __instance, ref Texture2D __result)
    {
        if (__instance is Engineer)
        {
            __result = ModelDb.Character<Defect>().ArmPaperTexture;
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(CharacterModel), "get_ArmScissorsTexture")]
internal static class EngineerArmScissorsPatch
{
    private static bool Prefix(CharacterModel __instance, ref Texture2D __result)
    {
        if (__instance is Engineer)
        {
            __result = ModelDb.Character<Defect>().ArmScissorsTexture;
            return false;
        }
        return true;
    }
}

// 13. Articulated Live2D Visuals, Character Select, Combat, Death/GameOver, Rest Site & Merchant Animation Hooks
[HarmonyPatch(typeof(NCreatureVisuals), "_Ready")]
internal static class EngineerCreatureVisualsReadyPatch
{
    private static void Postfix(NCreatureVisuals __instance)
    {
        if (__instance.Name == (StringName)"Engineer"
            && __instance.GetNodeOrNull<Node2D>("%Visuals") is Node2D rig
            && rig.GetClass() != "SpineSprite")
        {
            EngineerVisualsAnimator.AttachLiveRig(rig, isCombat: true, isRestSite: false);
        }
    }
}

[HarmonyPatch(typeof(NCreature), "_Ready")]
internal static class EngineerCreatureReadyPatch
{
    private static void Postfix(NCreature __instance)
    {
        if (__instance.Visuals != null && __instance.Visuals.Name == (StringName)"Engineer" && __instance.Entity != null)
        {
            EngineerVisualsAnimator.RegisterCombatCreature(__instance.Entity, __instance.Visuals);
            int torque = __instance.Entity.GetPowerAmount<TorquePower>();
            EngineerVisualsAnimator.SetTorqueVisual(__instance.Visuals, torque);
            bool hasForm = __instance.Entity.GetPowerAmount<ClockworkFormPower>() > 0;
            EngineerVisualsAnimator.SetFormVisual(__instance.Visuals, hasForm);
        }
    }
}

[HarmonyPatch(typeof(NCreature), "SetAnimationTrigger")]
internal static class EngineerCreatureAnimTriggerPatch
{
    private static void Postfix(NCreature __instance, string trigger)
    {
        if (__instance.Visuals != null && __instance.Visuals.Name == (StringName)"Engineer")
        {
            EngineerVisualsAnimator.PlayTrigger(__instance.Visuals, trigger);
        }
    }
}

[HarmonyPatch(typeof(NCreature), "StartDeathAnim")]
internal static class EngineerCreatureStartDeathAnimPatch
{
    private static void Prefix(NCreature __instance, out bool __state)
    {
        __state = __instance.Visuals != null
            && __instance.Visuals.Name == (StringName)"Engineer"
            && (__instance.DeathAnimationTask == null || __instance.DeathAnimationTask.IsCompleted);
    }

    private static void Postfix(NCreature __instance, bool __state, ref float __result)
    {
        if (!__state || __instance.Visuals == null || __instance.Visuals.Name != (StringName)"Engineer")
        {
            return;
        }
        // Vanilla StartDeathAnim only runs PlayDeath & RemoveFormVfx inside `if (_spineAnimator != null)`.
        if (__instance.Entity?.Player != null)
        {
            try { SfxCmd.PlayDeath(__instance.Entity.Player); } catch { }
            try { __instance.Visuals.RemoveFormVfx(); } catch { }
        }
        EngineerVisualsAnimator.PlayTrigger(__instance.Visuals, "Dead");
        // Ensure combat awaits our full 1.05s multi-beat death collapse before opening Game Over!
        if (__result < 1.05f)
        {
            __result = 1.05f;
        }
    }
}

[HarmonyPatch(typeof(NGameOverScreen), "MoveCreaturesToDifferentLayerAndDisableUi")]
internal static class EngineerGameOverScreenDeathPatch
{
    private static readonly AccessTools.FieldRef<NGameOverScreen, Control> CreatureContainerRef =
        AccessTools.FieldRefAccess<NGameOverScreen, Control>("_creatureContainer");

    private static void Postfix(NGameOverScreen __instance)
    {
        try
        {
            Control? container = CreatureContainerRef(__instance);
            if (container == null || !GodotObject.IsInstanceValid(container))
            {
                return;
            }
            TriggerDeathInSubtree(container);
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] GameOver death animation hook error: {ex.Message}");
        }
    }

    private static void TriggerDeathInSubtree(Node node)
    {
        if (node is NCreatureVisuals visuals && visuals.Name == (StringName)"Engineer")
        {
            EngineerVisualsAnimator.PlayTrigger(visuals, "DeadImmediate");
            return;
        }
        if (node is NMerchantCharacter merch && merch.Name == (StringName)"EngineerMerchant")
        {
            if (merch.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
            {
                EngineerVisualsAnimator.PlayTriggerOnRig(rig, "DeadImmediate", isCombat: false);
            }
            return;
        }
        foreach (Node child in node.GetChildren())
        {
            TriggerDeathInSubtree(child);
        }
    }
}

[HarmonyPatch(typeof(NCreature), "StartReviveAnim")]
internal static class EngineerCreatureStartReviveAnimPatch
{
    private static void Postfix(NCreature __instance)
    {
        if (__instance.Visuals != null && __instance.Visuals.Name == (StringName)"Engineer")
        {
            EngineerVisualsAnimator.PlayTrigger(__instance.Visuals, "Revive");
        }
    }
}

[HarmonyPatch(typeof(NCreature), "ImmediatelySetIdle")]
internal static class EngineerCreatureImmediatelySetIdlePatch
{
    private static void Postfix(NCreature __instance)
    {
        if (__instance.Visuals != null && __instance.Visuals.Name == (StringName)"Engineer")
        {
            EngineerVisualsAnimator.PlayTrigger(__instance.Visuals, "ForceIdle");
        }
    }
}

[HarmonyPatch(typeof(NCreature), "OnCombatEnded")]
internal static class EngineerCreatureVictoryPatch
{
    private static void Postfix(NCreature __instance)
    {
        if (__instance.Visuals != null && __instance.Visuals.Name == (StringName)"Engineer"
            && __instance.Entity != null && __instance.Entity.IsAlive)
        {
            EngineerVisualsAnimator.PlayTrigger(__instance.Visuals, "Victory");
        }
    }
}

internal static class EngineerTorqueAuraSync
{
    internal static void Sync(NCreature creatureNode)
    {
        if (creatureNode.Visuals != null && creatureNode.Visuals.Name == (StringName)"Engineer" && creatureNode.Entity != null)
        {
            EngineerVisualsAnimator.SetTorqueVisual(creatureNode.Visuals, creatureNode.Entity.GetPowerAmount<TorquePower>());
            EngineerVisualsAnimator.SetFormVisual(creatureNode.Visuals, creatureNode.Entity.GetPowerAmount<ClockworkFormPower>() > 0);
        }
    }
}

[HarmonyPatch(typeof(NCreature), "OnPowerApplied")]
internal static class EngineerPowerAppliedVisualPatch
{
    private static void Postfix(NCreature __instance) => EngineerTorqueAuraSync.Sync(__instance);
}

[HarmonyPatch(typeof(NCreature), "OnPowerIncreased")]
internal static class EngineerPowerIncreasedVisualPatch
{
    private static void Postfix(NCreature __instance) => EngineerTorqueAuraSync.Sync(__instance);
}

[HarmonyPatch(typeof(NCreature), "OnPowerRemoved")]
internal static class EngineerPowerRemovedVisualPatch
{
    private static void Postfix(NCreature __instance) => EngineerTorqueAuraSync.Sync(__instance);
}

[HarmonyPatch(typeof(Creature), "GainBlockInternal")]
internal static class EngineerGainBlockVisualPatch
{
    private static void Postfix(Creature __instance, decimal amount)
    {
        if (amount > 0m
            && __instance.Player?.Character is Engineer
            && CombatManager.Instance.IsInProgress
            && !CombatManager.Instance.IsEnding
            && !__instance.IsDead)
        {
            NCreatureVisuals? visuals = EngineerVisualsAnimator.GetCombatVisuals(__instance);
            if (visuals != null)
            {
                EngineerVisualsAnimator.PlayTrigger(visuals, "Block");
            }
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "_Ready")]
internal static class EngineerRestSiteReadyPatch
{
    private static void Postfix(NRestSiteCharacter __instance)
    {
        if (__instance.Name == (StringName)"EngineerRestSite"
            && __instance.GetNodeOrNull<Node2D>("Visuals") is Node2D rig
            && rig.GetClass() != "SpineSprite")
        {
            EngineerVisualsAnimator.AttachLiveRig(rig, isCombat: false, isRestSite: true);
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "FlipX")]
internal static class EngineerRestSiteFlipXPatch
{
    private static void Postfix(NRestSiteCharacter __instance)
    {
        if (__instance.Name == (StringName)"EngineerRestSite"
            && __instance.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
        {
            EngineerVisualsAnimator.ToggleFacingFlipped(rig);
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "HideFlameGlow")]
internal static class EngineerRestSiteHideFlamePatch
{
    private static void Postfix(NRestSiteCharacter __instance)
    {
        if (__instance.Name == (StringName)"EngineerRestSite"
            && __instance.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
        {
            EngineerVisualsAnimator.SetCampfireFlame(rig, false);
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "ShowHoveredRestSiteOption")]
internal static class EngineerRestSiteHoverPatch
{
    private static void Postfix(NRestSiteCharacter __instance, RestSiteOption? option)
    {
        if (__instance.Name == (StringName)"EngineerRestSite"
            && __instance.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
        {
            EngineerVisualsAnimator.SetRestSiteHover(rig, option?.OptionId);
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "ShowSelectedRestSiteOption")]
internal static class EngineerRestSiteOptionReactionPatch
{
    private static void Postfix(NRestSiteCharacter __instance, RestSiteOption? option)
    {
        if (__instance.Name == (StringName)"EngineerRestSite"
            && __instance.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
        {
            EngineerVisualsAnimator.PlayRestSiteOption(rig, option?.OptionId);
        }
    }
}

[HarmonyPatch(typeof(NRestSiteCharacter), "Shake")]
internal static class EngineerRestSiteShakePatch
{
    private static bool Prefix(NRestSiteCharacter __instance)
    {
        // Sleep-only campfire pose: ignore clicks on Engineer at the campfire (no shake or poke feedback).
        return __instance.Name != (StringName)"EngineerRestSite";
    }
}

[HarmonyPatch(typeof(HealRestSiteOption), "ExecuteRestSiteHeal")]
internal static class EngineerRestSiteHealDirectPatch
{
    private static void Prefix(Player player)
    {
        if (player?.Character is not Engineer) return;
        NRestSiteCharacter? ch = NRestSiteRoom.Instance?.GetCharacterForPlayer(player);
        if (ch != null && ch.GetNodeOrNull<Node2D>("Visuals") is Node2D rig)
        {
            EngineerVisualsAnimator.PlayRestSiteOption(rig, "HEAL");
        }
    }
}

[HarmonyPatch(typeof(NMerchantCharacter), "_Ready")]
internal static class EngineerMerchantReadyPatch
{
    private static bool Prefix(NMerchantCharacter __instance)
    {
        if (__instance.Name != (StringName)"EngineerMerchant")
        {
            return true;
        }
        // IMPORTANT: child 0 is GroundShadow, child 1 is Visuals! Resolve "Visuals" explicitly!
        Node2D? rig = __instance.GetNodeOrNull<Node2D>("Visuals")
            ?? (__instance.GetChildCount() > 0 ? __instance.GetChild(0) as Node2D : null);
        if (rig == null)
        {
            return false;
        }
        if (rig.GetClass() != "SpineSprite")
        {
            EngineerVisualsAnimator.AttachLiveRig(rig, isCombat: false, isRestSite: false);
            return false;
        }
        return true;
    }
}

[HarmonyPatch(typeof(NMerchantCharacter), "PlayAnimation")]
internal static class EngineerMerchantPlayAnimPatch
{
    private static bool Prefix(NMerchantCharacter __instance, string anim)
    {
        if (__instance.Name != (StringName)"EngineerMerchant")
        {
            return true;
        }
        Node2D? rig = __instance.GetNodeOrNull<Node2D>("Visuals")
            ?? (__instance.GetChildCount() > 0 ? __instance.GetChild(0) as Node2D : null);
        if (rig == null)
        {
            return false;
        }
        if (rig.GetClass() != "SpineSprite")
        {
            if (string.Equals(anim, "die", StringComparison.OrdinalIgnoreCase))
            {
                EngineerVisualsAnimator.PlayTriggerOnRig(rig, "DeadImmediate", isCombat: false);
            }
            else if (string.Equals(anim, "relaxed_loop", StringComparison.OrdinalIgnoreCase))
            {
                EngineerVisualsAnimator.PlayTriggerOnRig(rig, "Relaxed", isCombat: false);
            }
            return false;
        }
        return true;
    }
}

internal static class EngineerCharSelectBgAttachHelper
{
    private static readonly AccessTools.FieldRef<NCharacterSelectScreen, Control> BgContainerRef =
        AccessTools.FieldRefAccess<NCharacterSelectScreen, Control>("_bgContainer");
    private static readonly AccessTools.FieldRef<NDreadScreen, Control> DreadBgRef =
        AccessTools.FieldRefAccess<NDreadScreen, Control>("_bgContainer");
    private static readonly AccessTools.FieldRef<NBlitzScreen, Control> BlitzBgRef =
        AccessTools.FieldRefAccess<NBlitzScreen, Control>("_bgContainer");
    private static readonly AccessTools.FieldRef<NMultiplayerLoadGameScreen, Control> MpLoadBgRef =
        AccessTools.FieldRefAccess<NMultiplayerLoadGameScreen, Control>("_bgContainer");

    private static bool IsEngineerSelectBg(Node? node, out Control? ctrl)
    {
        ctrl = node as Control;
        if (ctrl == null || !GodotObject.IsInstanceValid(ctrl))
        {
            return false;
        }
        // NOTE: NCharacterSelectScreen.SelectCharacter renames the bg node to "<Id.Entry>_bg"
        // (e.g. "THEENGINEER_ENGINEER_bg"), so never rely solely on the original scene root name!
        if (ctrl.Name == (StringName)"EngineerCharacterSelectBg")
        {
            return true;
        }
        return ctrl.GetNodeOrNull<TextureRect>("LiveStage/Backdrop") != null;
    }

    internal static void HookBgContainer(Control? bgContainer)
    {
        try
        {
            if (bgContainer == null || !GodotObject.IsInstanceValid(bgContainer))
            {
                return;
            }
            if (!bgContainer.HasMeta("eng_bg_watcher"))
            {
                bgContainer.SetMeta("eng_bg_watcher", true);
                bgContainer.Connect(Node.SignalName.ChildEnteredTree, Callable.From((Node child) =>
                {
                    if (IsEngineerSelectBg(child, out Control? ctrl) && ctrl != null)
                    {
                        EngineerSelectBgAnimator.Attach(ctrl);
                    }
                }));
            }
            TryAttachInContainer(bgContainer);
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to hook char select bg container: {ex.Message}");
        }
    }

    internal static void TryAttachInContainer(Control? bgContainer)
    {
        try
        {
            if (bgContainer == null || !GodotObject.IsInstanceValid(bgContainer))
            {
                return;
            }
            foreach (Node child in bgContainer.GetChildren())
            {
                if (IsEngineerSelectBg(child, out Control? ctrl) && ctrl != null)
                {
                    EngineerSelectBgAnimator.Attach(ctrl);
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to attach Live2D char select bg animator: {ex.Message}");
        }
    }

    internal static void HookContainer(NCharacterSelectScreen screen) => HookBgContainer(BgContainerRef(screen));
    internal static void TryAttach(NCharacterSelectScreen screen) => TryAttachInContainer(BgContainerRef(screen));
    internal static void HookDread(NDreadScreen screen) => HookBgContainer(DreadBgRef(screen));
    internal static void HookBlitz(NBlitzScreen screen) => HookBgContainer(BlitzBgRef(screen));
    internal static void HookMpLoad(NMultiplayerLoadGameScreen screen) => HookBgContainer(MpLoadBgRef(screen));

    internal static void ScaleButtonContainerIfCrowded(Control? container)
    {
        if (container == null || !GodotObject.IsInstanceValid(container))
        {
            return;
        }
        int count = container.GetChildCount();
        if (count > 7)
        {
            float scale = Math.Clamp(7.2f / count, 0.72f, 1.0f);
            container.Scale = new Vector2(scale, scale);
        }
    }
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "_Ready")]
internal static class EngineerCharSelectBgReadyPatch
{
    private static void Postfix(NCharacterSelectScreen __instance) => EngineerCharSelectBgAttachHelper.HookContainer(__instance);
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "SelectCharacter")]
internal static class EngineerCharSelectBgLivePatch
{
    private static void Postfix(NCharacterSelectScreen __instance) => EngineerCharSelectBgAttachHelper.TryAttach(__instance);
}

[HarmonyPatch(typeof(NCharacterSelectScreen), "OnSubmenuOpened")]
internal static class EngineerCharSelectBgOpenPatch
{
    private static void Postfix(NCharacterSelectScreen __instance) => EngineerCharSelectBgAttachHelper.TryAttach(__instance);
}

[HarmonyPatch(typeof(NDreadScreen), "_Ready")]
internal static class EngineerDreadBgReadyPatch
{
    private static void Postfix(NDreadScreen __instance) => EngineerCharSelectBgAttachHelper.HookDread(__instance);
}

[HarmonyPatch(typeof(NBlitzScreen), "_Ready")]
internal static class EngineerBlitzBgReadyPatch
{
    private static void Postfix(NBlitzScreen __instance) => EngineerCharSelectBgAttachHelper.HookBlitz(__instance);
}

[HarmonyPatch(typeof(NMultiplayerLoadGameScreen), "_Ready")]
internal static class EngineerMpLoadBgReadyPatch
{
    private static void Postfix(NMultiplayerLoadGameScreen __instance) => EngineerCharSelectBgAttachHelper.HookMpLoad(__instance);
}

// 14. Character Select Button Scaling when 7+ characters exist (Standard, Dread, Blitz, Custom Run)
[HarmonyPatch(typeof(NCharacterSelectScreen), "InitCharacterButtons")]
internal static class EngineerCharSelectFitPatch
{
    private static readonly AccessTools.FieldRef<NCharacterSelectScreen, Control> ContainerRef =
        AccessTools.FieldRefAccess<NCharacterSelectScreen, Control>("_charButtonContainer");

    private static void Postfix(NCharacterSelectScreen __instance) =>
        EngineerCharSelectBgAttachHelper.ScaleButtonContainerIfCrowded(ContainerRef(__instance));
}

[HarmonyPatch(typeof(NDreadScreen), "InitCharacterButtons")]
internal static class EngineerDreadFitPatch
{
    private static readonly AccessTools.FieldRef<NDreadScreen, Control> ContainerRef =
        AccessTools.FieldRefAccess<NDreadScreen, Control>("_charButtonContainer");

    private static void Postfix(NDreadScreen __instance) =>
        EngineerCharSelectBgAttachHelper.ScaleButtonContainerIfCrowded(ContainerRef(__instance));
}

[HarmonyPatch(typeof(NBlitzScreen), "InitCharacterButtons")]
internal static class EngineerBlitzFitPatch
{
    private static readonly AccessTools.FieldRef<NBlitzScreen, Control> ContainerRef =
        AccessTools.FieldRefAccess<NBlitzScreen, Control>("_charButtonContainer");

    private static void Postfix(NBlitzScreen __instance) =>
        EngineerCharSelectBgAttachHelper.ScaleButtonContainerIfCrowded(ContainerRef(__instance));
}

[HarmonyPatch(typeof(NCustomRunScreen), "InitCharacterButtons")]
internal static class EngineerCustomRunFitPatch
{
    private static readonly AccessTools.FieldRef<NCustomRunScreen, Control> ContainerRef =
        AccessTools.FieldRefAccess<NCustomRunScreen, Control>("_charButtonContainer");

    private static void Postfix(NCustomRunScreen __instance) =>
        EngineerCharSelectBgAttachHelper.ScaleButtonContainerIfCrowded(ContainerRef(__instance));
}

// 15. Card Library Pool Filter Button
[HarmonyPatch(typeof(NCardLibrary), "_Ready")]
internal static class EngineerCardLibraryPatch
{
    private static void Postfix(NCardLibrary __instance)
    {
        try
        {
            if (__instance.FindChild("EngineerPool", recursive: true, owned: false) != null)
            {
                return;
            }
            CharacterModel? eng = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(typeof(Engineer)));
            if (eng == null)
            {
                return;
            }
            NCardPoolFilter? template = AccessTools.Field(typeof(NCardLibrary), "_foolFilter")?.GetValue(__instance) as NCardPoolFilter
                ?? AccessTools.Field(typeof(NCardLibrary), "_necrobinderFilter")?.GetValue(__instance) as NCardPoolFilter;
            if (template == null)
            {
                return;
            }
            var poolFilters = AccessTools.Field(typeof(NCardLibrary), "_poolFilters")?.GetValue(__instance) as Dictionary<NCardPoolFilter, Func<CardModel, bool>>;
            var charPoolFilters = AccessTools.Field(typeof(NCardLibrary), "_cardPoolFilters")?.GetValue(__instance) as Dictionary<CharacterModel, NCardPoolFilter>;
            if (poolFilters == null || charPoolFilters == null)
            {
                return;
            }

            MethodInfo? updateMethod = AccessTools.Method(typeof(NCardLibrary), "UpdateCardPoolFilter");
            FieldInfo? lastHoveredField = AccessTools.Field(typeof(NCardLibrary), "_lastHoveredControl");

            NCardPoolFilter filter = (NCardPoolFilter)template.Duplicate(6);
            filter.Name = "EngineerPool";
            FixOwnerRecursive(filter, filter);
            Control? imgCtrl = filter.GetNodeOrNull<Control>("Image");
            if (imgCtrl?.GetMaterial() is ShaderMaterial mat)
            {
                imgCtrl.Material = (ShaderMaterial)mat.Duplicate();
            }
            Node parent = template.GetParent();
            parent.AddChild(filter, forceReadableName: false, Node.InternalMode.Disabled);
            parent.MoveChild(filter, template.GetIndex() + 1);

            Texture2D? icon = EngineerTextureCache.Load("res://images/ui/top_panel/character_icon_engineer.png");
            if (imgCtrl is TextureRect rect && icon != null)
            {
                rect.Texture = icon;
            }
            filter.Loc = new LocString("characters", "ENGINEER.title");
            filter.Visible = true;

            HashSet<ModelId> engCardIds = ModelDb.CardPool<EngineerCardPool>().AllCardIds.ToHashSet();
            poolFilters[filter] = c => engCardIds.Contains(c.Id);
            charPoolFilters[eng] = filter;

            if (updateMethod != null)
            {
                filter.Connect("Toggled", Callable.From((NCardPoolFilter f) => { updateMethod.Invoke(__instance, new object[] { f }); }));
            }
            if (lastHoveredField != null)
            {
                filter.Connect(Control.SignalName.FocusEntered, Callable.From(() => lastHoveredField.SetValue(__instance, filter)));
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Failed to inject CardLibrary filter: {ex.Message}");
        }
    }

    private static void FixOwnerRecursive(Node node, Node owner)
    {
        foreach (Node child in node.GetChildren())
        {
            child.Owner = owner;
            FixOwnerRecursive(child, owner);
        }
    }
}

// 16. Stats Screen Character Section
[HarmonyPatch(typeof(NGeneralStatsGrid), "LoadStats")]
internal static class EngineerStatsGridPatch
{
    private static readonly MethodInfo? CreateCharSection = AccessTools.Method(typeof(NGeneralStatsGrid), "CreateCharacterSection");
    private static readonly AccessTools.FieldRef<NGeneralStatsGrid, Control> StatContainerRef =
        AccessTools.FieldRefAccess<NGeneralStatsGrid, Control>("_characterStatContainer");
    private static readonly AccessTools.FieldRef<NCharacterStats, CharacterStats> CharStatsRef =
        AccessTools.FieldRefAccess<NCharacterStats, CharacterStats>("_characterStats");

    private static void Postfix(NGeneralStatsGrid __instance)
    {
        if (CreateCharSection == null) return;
        CharacterModel? eng = ModelDb.GetByIdOrNull<CharacterModel>(ModelDb.GetId(typeof(Engineer)));
        if (eng == null) return;
        Control? container = StatContainerRef(__instance);
        if (container != null && container.GetChildren().OfType<NCharacterStats>().Any(s => CharStatsRef(s)?.Id == eng.Id))
        {
            return;
        }
        CreateCharSection.Invoke(__instance, new object[] { SaveManager.Instance.Progress, eng.Id });
    }
}

// 17. Archaic Tooth Transcendence: Rivet -> Titan Rivet
[HarmonyPatch(typeof(ArchaicTooth), "TranscendenceUpgrades", MethodType.Getter)]
internal static class EngineerArchaicToothPatch
{
    private static void Postfix(ref Dictionary<ModelId, CardModel> __result)
    {
        if (__result != null)
        {
            __result[ModelDb.Card<Rivet>().Id] = ModelDb.Card<TitanRivet>();
        }
    }
}

// 18. Touch of Orobas Refinement: Pocket Wrench -> Masterwork Wrench
[HarmonyPatch(typeof(TouchOfOrobas), "RefinementUpgrades", MethodType.Getter)]
internal static class EngineerTouchOfOrobasPatch
{
    private static void Postfix(ref Dictionary<ModelId, RelicModel> __result)
    {
        if (__result != null)
        {
            __result[ModelDb.Relic<PocketWrench>().Id] = ModelDb.Relic<MasterworkWrench>();
        }
    }
}

// 19. Ancient Dialogues for all 9 Ancients
[HarmonyPatch(typeof(AncientDialogueSet), "PopulateLocKeys")]
internal static class EngineerAncientDialoguePatch
{
    private static void Postfix(AncientDialogueSet __instance, string ancientEntry)
    {
        string engEntry = ModelDb.GetId(typeof(Engineer)).Entry;
        if (__instance.CharacterDialogues.ContainsKey(engEntry))
        {
            return;
        }
        IReadOnlyList<AncientDialogue>? list = ancientEntry switch
        {
            "NEOW" or "NONUPEIPE" or "DARV" or "VAKUU" or "PAEL" or "OROBAS" or "TANX" or "TEZCATARA" => new[]
            {
                MakeDialogue(1, 0),
                MakeDialogue(1, 1),
                MakeDialogue(1, 4)
            },
            "THE_ARCHITECT" => new[]
            {
                MakeArchitectDialogue(1, 0),
                MakeArchitectDialogue(1, 1),
                MakeArchitectDialogue(1, 2)
            },
            _ => null
        };
        if (list == null) return;

        try
        {
            __instance.CharacterDialogues[engEntry] = list;
            for (int i = 0; i < list.Count; i++)
            {
                list[i].PopulateLines(ancientEntry, engEntry, i);
                var lines = list[i].Lines;
                for (int j = 0; j < lines.Count - 1; j++)
                {
                    LocString? lineText = lines[j].LineText;
                    if (lineText != null)
                    {
                        string key = lineText.LocEntryKey;
                        string prefix = key.Substring(0, key.LastIndexOf('.'));
                        lines[j].NextButtonText = new LocString("ancients", prefix + ".next");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"[TheEngineer] Ancient dialogue injection failed for {ancientEntry}: {ex.Message}");
        }
    }

    private static AncientDialogue MakeDialogue(int lineCount, int visitIndex)
    {
        var sfx = new string[lineCount];
        Array.Fill(sfx, "");
        return new AncientDialogue(sfx) { VisitIndex = visitIndex };
    }

    private static AncientDialogue MakeArchitectDialogue(int lineCount, int visitIndex)
    {
        var sfx = new string[lineCount];
        Array.Fill(sfx, "");
        return new AncientDialogue(sfx)
        {
            VisitIndex = visitIndex,
            StartAttackers = ArchitectAttackers.None,
            EndAttackers = ArchitectAttackers.Both
        };
    }
}

// 20. Safe Combat Victory & Architect Run Victory for Custom Character
[HarmonyPatch(typeof(SaveManager), "UpdateProgressAfterCombatWon")]
internal static class EngineerCombatWonEpochPatch
{
    private static bool Prefix(Player localPlayer, CombatRoom combatRoom)
    {
        if (localPlayer?.Character is not Engineer)
        {
            return true;
        }
        var progress = SaveManager.Instance.Progress;
        ModelId charId = localPlayer.Character.Id;
        ModelId? encId = combatRoom.CombatState?.Encounter?.Id;
        if (encId != null)
        {
            var encStats = progress.GetOrCreateEncounterStats(encId);
            if (encStats.FightStats.All(f => f.Character != charId))
            {
                encStats.FightStats.Add(new MegaCrit.Sts2.Core.Saves.FightStats { Character = charId, Wins = 1, Losses = 0 });
            }
            else
            {
                encStats.IncrementWin(charId);
            }
        }
        var spawned = combatRoom.Encounter?.SpawnedEnemies;
        if (spawned != null)
        {
            foreach (var enemy in spawned)
            {
                var enemyStats = progress.GetOrCreateEnemyStats(enemy.Id);
                bool firstEver = enemyStats.FightStats.Count == 0;
                if (enemyStats.FightStats.All(f => f.Character != charId))
                {
                    enemyStats.FightStats.Add(new MegaCrit.Sts2.Core.Saves.FightStats { Character = charId, Wins = 1, Losses = 0 });
                    if (firstEver)
                    {
                        localPlayer.DiscoveredEnemies.Add(enemy.Id);
                    }
                }
                else
                {
                    enemyStats.IncrementWin(charId);
                }
            }
        }
        return false;
    }
}

[HarmonyPatch(typeof(TheArchitect), "WinRun")]
internal static class EngineerArchitectWinRunPatch
{
    private static readonly MethodInfo? PublicWinRun = typeof(RunManager).GetMethod("WinRun", BindingFlags.Instance | BindingFlags.Public, Type.EmptyTypes);
    private static readonly MethodInfo? SetEventState = AccessTools.Method(typeof(EventModel), "SetEventState", new[] { typeof(LocString), typeof(IEnumerable<EventOption>) });

    private static bool Prefix(TheArchitect __instance, ref Task __result)
    {
        if (AccessTools.Field(typeof(TheArchitect), "_dialogue")?.GetValue(__instance) != null)
        {
            return true;
        }
        __result = WinRunFallback(__instance);
        return false;
    }

    private static async Task WinRunFallback(TheArchitect architect)
    {
        if (PublicWinRun != null)
        {
            if (LocalContext.IsMe(architect.Owner))
            {
                await (Task)PublicWinRun.Invoke(RunManager.Instance, null)!;
            }
            try
            {
                SetEventState?.Invoke(architect, new object[] { new LocString("ancients", "PROCEED.description"), Array.Empty<EventOption>() });
                return;
            }
            catch (Exception ex)
            {
                Log.Warn($"[TheEngineer] Architect SetEventState fallback error: {ex.Message}");
                return;
            }
        }
        if (LocalContext.IsMe(architect.Owner))
        {
            RunManager.Instance.ActChangeSynchronizer.SetLocalPlayerReady();
        }
    }
}
