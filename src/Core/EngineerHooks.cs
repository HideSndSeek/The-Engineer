using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Powers;

namespace TheEngineer.Core;

public interface IEngineerUpgradeListener
{
    Task OnEngineerCardUpgradedInCombat(PlayerChoiceContext choiceContext, Player owner, CardModel upgradedCard);
}

public interface IEngineerTorqueSpentListener
{
    Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed);
}

public sealed class EngineerCombatTracker
{
    public int UpgradesThisCombat { get; set; }
    public int CogsPlayedThisCombat { get; set; }
    public int CardsPlayedThisTurn { get; set; }
    public int TorqueSpentThisTurn { get; set; }
    public bool PlayedCogThisTurn { get; set; }
    public bool PlayedUpgradedCardThisTurn { get; set; }
    public bool ExhaustedCardThisTurn { get; set; }
    public CardModel? LastTorqueSpentCard { get; set; }
    public int CurrentTurn { get; set; } = -1;

    public void EnsureTurn(int turnNumber)
    {
        if (CurrentTurn != turnNumber)
        {
            CurrentTurn = turnNumber;
            CardsPlayedThisTurn = 0;
            TorqueSpentThisTurn = 0;
            PlayedCogThisTurn = false;
            PlayedUpgradedCardThisTurn = false;
            ExhaustedCardThisTurn = false;
            LastTorqueSpentCard = null;
        }
    }
}

public static class EngineerHooks
{
    private sealed class SyncUpgradeQueue
    {
        public readonly Queue<(Player Owner, CardModel Card)> Pending = new();
        public bool IsDraining;
    }

    private static readonly ConditionalWeakTable<ICombatState, Dictionary<Player, EngineerCombatTracker>> Trackers = new();
    private static readonly ConditionalWeakTable<ICombatState, SyncUpgradeQueue> SyncUpgradeQueues = new();

    [ThreadStatic]
    private static int _suppressSyncUpgradeHook;

    public static int GetPlayerTurnNumber(ICombatState? combatState, Player? player)
    {
        return player?.PlayerCombatState?.TurnNumber ?? combatState?.RoundNumber ?? 0;
    }

    public static bool WillConsumeTorque(Creature? creature)
    {
        return creature != null
            && !creature.HasPower<PerpetualEnginePower>()
            && !creature.HasPower<OverdrivePower>()
            && !creature.HasPower<PressureLockPower>();
    }

    public static EngineerCombatTracker GetTracker(ICombatState? combatState, Player? player)
    {
        if (combatState == null || player == null)
        {
            return new EngineerCombatTracker();
        }
        var dict = Trackers.GetOrCreateValue(combatState);
        if (!dict.TryGetValue(player, out var tracker))
        {
            tracker = new EngineerCombatTracker();
            dict[player] = tracker;
        }
        tracker.EnsureTurn(GetPlayerTurnNumber(combatState, player));
        return tracker;
    }

    public static int GetUpgradesThisCombat(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).UpgradesThisCombat;
    }

    public static int GetCogsPlayedThisCombat(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).CogsPlayedThisCombat;
    }

    public static bool HasPlayedCogThisTurn(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).PlayedCogThisTurn;
    }

    public static int GetCardsPlayedThisTurn(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).CardsPlayedThisTurn;
    }

    public static bool HasPlayedUpgradedCardThisTurn(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).PlayedUpgradedCardThisTurn;
    }

    public static bool HasExhaustedCardThisTurn(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).ExhaustedCardThisTurn;
    }

    public static bool DoesEnemyIntendAttack(Creature? target)
    {
        var intents = target?.Monster?.NextMove?.Intents;
        if (intents == null) return false;
        return intents.Any(i => i.IntentType == IntentType.Attack || i.IntentType == IntentType.DeathBlow);
    }

    public static int GetCogsInExhaustPile(Player? player)
    {
        if (player?.PlayerCombatState == null)
        {
            return 0;
        }
        return PileType.Exhaust.GetPile(player).Cards.Count(c => c is Cog);
    }

    public static int GetUpgradedCardsInHand(Player? player, CardModel? exclude = null)
    {
        if (player?.PlayerCombatState == null)
        {
            return 0;
        }
        return PileType.Hand.GetPile(player).Cards.Count(c => c != exclude && c.IsUpgraded);
    }

    public static int GetUpgradedCardsInCombat(Player? player)
    {
        if (player?.PlayerCombatState == null)
        {
            return 0;
        }
        return player.PlayerCombatState.AllCards.Count(c => c.IsUpgraded);
    }

    public static Player? GetSafeOwner(CardModel? card)
    {
        return (card == null || card.IsCanonical) ? null : card.Owner;
    }

    public static int GetTorqueAmount(Creature? creature)
    {
        return creature?.GetPowerAmount<TorquePower>() ?? 0;
    }

    public static int GetUsedTorqueForPlay(Creature? creature, CardPlay? cardPlay)
    {
        return creature?.GetPower<TorquePower>()?.GetUsedTorqueForPlay(cardPlay) ?? 0;
    }

    public static async Task GainTorque(PlayerChoiceContext choiceContext, Creature target, decimal amount, Creature? applier, CardModel? source)
    {
        if (amount <= 0m || target.IsDead)
        {
            return;
        }
        await PowerCmd.Apply<TorquePower>(choiceContext, target, amount, applier ?? target, source);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static Task AddGeneratedCardsDirect(List<CardModel> cogs, PileType pileType, Player creator) =>
        CardPileCmd.AddGeneratedCardsToCombat(cogs, pileType, creator);

    private static async Task AddGeneratedCardsFallback(List<CardModel> cogs, PileType pileType, Player creator)
    {
        MethodInfo? batchMethod = typeof(CardPileCmd)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .FirstOrDefault(m =>
            {
                if (m.Name != "AddGeneratedCardsToCombat") return false;
                var ps = m.GetParameters();
                return ps.Length >= 3
                    && typeof(IEnumerable<CardModel>).IsAssignableFrom(ps[0].ParameterType)
                    && ps[1].ParameterType == typeof(PileType)
                    && ps[2].ParameterType == typeof(Player)
                    && ps.Skip(3).All(p => p.HasDefaultValue);
            });

        if (batchMethod != null)
        {
            var ps = batchMethod.GetParameters();
            object?[] args = new object?[ps.Length];
            args[0] = cogs;
            args[1] = pileType;
            args[2] = creator;
            for (int i = 3; i < ps.Length; i++) args[i] = ps[i].DefaultValue;
            if (batchMethod.Invoke(null, args) is Task task)
            {
                await task;
                return;
            }
        }

        await CardPileCmd.Add(cogs, pileType);
    }

    public static async Task<IReadOnlyList<CardModel>> CreateCogs(
        Player owner,
        ICombatState? combatState,
        PileType pileType,
        int count,
        bool upgraded = false,
        Player? creator = null)
    {
        if (combatState == null || count <= 0 || CombatManager.Instance.IsOverOrEnding)
        {
            return Array.Empty<CardModel>();
        }
        var cogs = new List<CardModel>(count);
        for (int i = 0; i < count; i++)
        {
            CardModel cog = combatState.CreateCard<Cog>(owner);
            if (upgraded && cog.IsUpgradable)
            {
                // Pre-upgraded generated cards are not yet in a combat pile (Pile == null) and must not trigger in-combat Upgrade hooks.
                CardCmd.Upgrade(cog);
            }
            cogs.Add(cog);
        }
        Player effectiveCreator = creator ?? owner;
        try
        {
            await AddGeneratedCardsDirect(cogs, pileType, effectiveCreator);
        }
        catch (MissingMethodException mmex)
        {
            Log.Warn($"[TheEngineer] CreateCogs direct overload mismatch ({mmex.Message}); using reflection fallback.");
            try
            {
                await AddGeneratedCardsFallback(cogs, pileType, effectiveCreator);
            }
            catch (Exception fallbackEx)
            {
                Log.Error($"[TheEngineer] CreateCogs fallback failed: {fallbackEx}");
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[TheEngineer] CreateCogs error (prevented card softlock): {ex}");
        }
        return cogs;
    }

    /// <summary>
    /// Upgrades a card in combat and sequentially awaits all Engineer upgrade listeners using the active PlayerChoiceContext,
    /// avoiding fire-and-forget races with multi-upgrade cards and selection prompts.
    /// </summary>
    public static async Task<bool> UpgradeCardAsync(PlayerChoiceContext choiceContext, CardModel card)
    {
        if (card == null || !card.IsUpgradable)
        {
            return false;
        }
        bool shouldDispatch = CombatManager.Instance.IsInProgress
            && !CombatManager.Instance.IsEnding
            && card.Pile != null
            && card.Pile.Type.IsCombatPile();

        _suppressSyncUpgradeHook++;
        try
        {
            CardCmd.Upgrade(card);
        }
        finally
        {
            _suppressSyncUpgradeHook--;
        }

        if (shouldDispatch)
        {
            Player? owner = card.Owner;
            ICombatState? combatState = card.CombatState ?? owner?.Creature?.CombatState;
            if (owner != null && combatState != null)
            {
                GetTracker(combatState, owner).UpgradesThisCombat++;
                await DispatchUpgradeListenersAsync(choiceContext, owner, combatState, card);
            }
        }
        return true;
    }

    public static async Task<int> UpgradeRandomCardsInHandAsync(
        PlayerChoiceContext choiceContext,
        Player owner,
        int count,
        CardModel? exclude = null,
        Func<CardModel, bool>? predicate = null)
    {
        if (owner?.PlayerCombatState == null || owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return 0;
        }
        var candidates = PileType.Hand.GetPile(owner).Cards
            .Where(c => c != exclude && c.IsUpgradable && (predicate == null || predicate(c)))
            .ToList();
        var pickedList = new List<CardModel>(Math.Min(count, candidates.Count));
        for (int i = 0; i < count && candidates.Count > 0; i++)
        {
            CardModel? picked = owner.RunState.Rng.CombatCardSelection.NextItem(candidates);
            if (picked == null) break;
            candidates.Remove(picked);
            pickedList.Add(picked);
        }
        int upgraded = 0;
        foreach (CardModel card in pickedList)
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) break;
            if (await UpgradeCardAsync(choiceContext, card))
            {
                upgraded++;
            }
        }
        return upgraded;
    }

    public static async Task<int> UpgradeAllCardsInHandAsync(PlayerChoiceContext choiceContext, Player owner, CardModel? exclude = null)
    {
        if (owner?.PlayerCombatState == null || owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return 0;
        }
        var candidates = PileType.Hand.GetPile(owner).Cards
            .Where(c => c != exclude && c.IsUpgradable)
            .ToList();
        int upgraded = 0;
        foreach (CardModel card in candidates)
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) break;
            if (await UpgradeCardAsync(choiceContext, card))
            {
                upgraded++;
            }
        }
        return upgraded;
    }

    public static void OnCardUpgradedInCombatSync(CardModel card)
    {
        if (_suppressSyncUpgradeHook > 0)
        {
            return;
        }
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding)
        {
            return;
        }
        Player? owner = card.Owner;
        ICombatState? combatState = card.CombatState ?? owner?.Creature?.CombatState;
        if (owner == null || combatState == null || owner.Creature.IsDead)
        {
            return;
        }
        // Only cards actually inside a combat pile (Hand/Draw/Discard/Exhaust/Play) count as in-combat upgrades.
        // Excludes Deck upgrades and pre-upgraded generated/unchosen cards (Pile == null).
        if (card.Pile == null || !card.Pile.Type.IsCombatPile())
        {
            return;
        }

        var tracker = GetTracker(combatState, owner);
        tracker.UpgradesThisCombat++;

        // Serialize external synchronous CardCmd.Upgrade notifications through a per-combat FIFO queue.
        SyncUpgradeQueue queue = SyncUpgradeQueues.GetOrCreateValue(combatState);
        queue.Pending.Enqueue((owner, card));
        if (!queue.IsDraining)
        {
            queue.IsDraining = true;
            TaskHelper.RunSafely(DrainSyncUpgradeQueueAsync(combatState, queue));
        }
    }

    private static async Task DrainSyncUpgradeQueueAsync(ICombatState combatState, SyncUpgradeQueue queue)
    {
        try
        {
            var fallbackCtx = new BlockingPlayerChoiceContext();
            while (queue.Pending.Count > 0)
            {
                var (owner, card) = queue.Pending.Dequeue();
                if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding)
                {
                    queue.Pending.Clear();
                    break;
                }
                if (owner.Creature.IsDead)
                {
                    continue;
                }
                await DispatchUpgradeListenersAsync(fallbackCtx, owner, combatState, card);
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[TheEngineer] Error draining sync upgrade queue: {ex}");
        }
        finally
        {
            queue.IsDraining = false;
        }
    }

    private static async Task DispatchUpgradeListenersAsync(PlayerChoiceContext choiceContext, Player owner, ICombatState combatState, CardModel card)
    {
        if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }
        foreach (PowerModel power in owner.Creature.Powers.ToList())
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
            if (power is IEngineerUpgradeListener listener)
            {
                try { await listener.OnEngineerCardUpgradedInCombat(choiceContext, owner, card); }
                catch (Exception ex) { Log.Error($"[TheEngineer] Error in power upgrade listener {power.GetType().Name}: {ex}"); }
            }
        }
        foreach (RelicModel relic in owner.Relics.ToList())
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
            if (relic is IEngineerUpgradeListener listener)
            {
                try { await listener.OnEngineerCardUpgradedInCombat(choiceContext, owner, card); }
                catch (Exception ex) { Log.Error($"[TheEngineer] Error in relic upgrade listener {relic.GetType().Name}: {ex}"); }
            }
        }
        if (owner.PlayerCombatState != null)
        {
            foreach (CardModel combatCard in owner.PlayerCombatState.AllCards.ToList())
            {
                if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
                if (combatCard is IEngineerUpgradeListener listener)
                {
                    try { await listener.OnEngineerCardUpgradedInCombat(choiceContext, owner, card); }
                    catch (Exception ex) { Log.Error($"[TheEngineer] Error in card upgrade listener {combatCard.GetType().Name}: {ex}"); }
                }
            }
        }
    }

    public static async Task NotifyTorqueSpent(
        PlayerChoiceContext choiceContext,
        Player owner,
        int amountSpent,
        CardModel? cardSource = null,
        bool actuallyConsumed = true)
    {
        if (amountSpent <= 0 || owner.Creature.CombatState == null || owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding)
        {
            return;
        }
        var tracker = GetTracker(owner.Creature.CombatState, owner);
        tracker.TorqueSpentThisTurn += amountSpent;
        tracker.LastTorqueSpentCard = cardSource;

        foreach (PowerModel power in owner.Creature.Powers.ToList())
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
            if (power is IEngineerTorqueSpentListener listener)
            {
                try { await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent, cardSource, actuallyConsumed); }
                catch (Exception ex) { Log.Error($"[TheEngineer] Error in power TorqueSpent listener {power.GetType().Name}: {ex}"); }
            }
        }
        foreach (RelicModel relic in owner.Relics.ToList())
        {
            if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
            if (relic is IEngineerTorqueSpentListener listener)
            {
                try { await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent, cardSource, actuallyConsumed); }
                catch (Exception ex) { Log.Error($"[TheEngineer] Error in relic TorqueSpent listener {relic.GetType().Name}: {ex}"); }
            }
        }
        if (owner.PlayerCombatState != null)
        {
            foreach (CardModel combatCard in owner.PlayerCombatState.AllCards.ToList())
            {
                if (owner.Creature.IsDead || CombatManager.Instance.IsOverOrEnding) return;
                if (combatCard is IEngineerTorqueSpentListener listener)
                {
                    try { await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent, cardSource, actuallyConsumed); }
                    catch (Exception ex) { Log.Error($"[TheEngineer] Error in card TorqueSpent listener {combatCard.GetType().Name}: {ex}"); }
                }
            }
        }
    }
}
