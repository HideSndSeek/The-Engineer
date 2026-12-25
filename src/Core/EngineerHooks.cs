using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Powers;

namespace TheEngineer.Core;

public interface IEngineerUpgradeListener
{
    Task OnEngineerCardUpgradedInCombat(Player owner, CardModel upgradedCard);
}

public interface IEngineerTorqueSpentListener
{
    Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent);
}

public sealed class EngineerCombatTracker
{
    public int UpgradesThisCombat { get; set; }
    public int CogsPlayedThisCombat { get; set; }
    public int TorqueSpentThisTurn { get; set; }
    public bool PlayedUpgradedCardThisTurn { get; set; }
    public CardModel? LastTorqueSpentCard { get; set; }
    public int CurrentTurn { get; set; } = -1;

    public void EnsureTurn(int roundNumber)
    {
        if (CurrentTurn != roundNumber)
        {
            CurrentTurn = roundNumber;
            TorqueSpentThisTurn = 0;
            PlayedUpgradedCardThisTurn = false;
            LastTorqueSpentCard = null;
        }
    }
}

public static class EngineerHooks
{
    private static readonly ConditionalWeakTable<ICombatState, Dictionary<Player, EngineerCombatTracker>> Trackers = new();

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
        tracker.EnsureTurn(combatState.RoundNumber);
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

    public static bool HasPlayedUpgradedCardThisTurn(ICombatState? combatState, Player? player)
    {
        return GetTracker(combatState, player).PlayedUpgradedCardThisTurn;
    }

    public static bool DoesEnemyIntendAttack(Creature? target)
    {
        var intents = target?.Monster?.NextMove?.Intents;
        if (intents == null) return false;
        return intents.Any(i => i.IntentType == IntentType.Attack || i.IntentType == IntentType.DeathBlow);
    }

    public static int GetCogsInExhaustPile(Player? player)
    {
        if (player == null)
        {
            return 0;
        }
        return PileType.Exhaust.GetPile(player).Cards.Count(c => c is Cog);
    }

    public static int GetUpgradedCardsInHand(Player? player, CardModel? exclude = null)
    {
        if (player == null)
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

    public static int GetTorqueAmount(Creature? creature)
    {
        return creature?.GetPowerAmount<TorquePower>() ?? 0;
    }

    public static async Task GainTorque(PlayerChoiceContext choiceContext, Creature target, decimal amount, Creature? applier, CardModel? source)
    {
        if (amount <= 0m || target.IsDead)
        {
            return;
        }
        await PowerCmd.Apply<TorquePower>(choiceContext, target, amount, applier ?? target, source);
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
                CardCmd.Upgrade(cog);
            }
            cogs.Add(cog);
        }
        await CardPileCmd.AddGeneratedCardsToCombat(cogs, pileType, creator ?? owner);
        return cogs;
    }

    public static int UpgradeRandomCardsInHand(Player owner, int count, CardModel? exclude = null, Func<CardModel, bool>? predicate = null)
    {
        var candidates = PileType.Hand.GetPile(owner).Cards
            .Where(c => c != exclude && c.IsUpgradable && (predicate == null || predicate(c)))
            .ToList();
        int upgraded = 0;
        for (int i = 0; i < count && candidates.Count > 0; i++)
        {
            CardModel? picked = owner.RunState.Rng.CombatCardSelection.NextItem(candidates);
            if (picked == null) break;
            candidates.Remove(picked);
            CardCmd.Upgrade(picked);
            upgraded++;
        }
        return upgraded;
    }

    public static int UpgradeAllCardsInHand(Player owner, CardModel? exclude = null)
    {
        var candidates = PileType.Hand.GetPile(owner).Cards
            .Where(c => c != exclude && c.IsUpgradable)
            .ToList();
        foreach (CardModel card in candidates)
        {
            CardCmd.Upgrade(card);
        }
        return candidates.Count;
    }

    public static void OnCardUpgradedInCombatSync(CardModel card)
    {
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding)
        {
            return;
        }
        Player? owner = card.Owner;
        ICombatState? combatState = card.CombatState ?? owner?.Creature?.CombatState;
        if (owner == null || combatState == null)
        {
            return;
        }
        if (card.Pile != null && card.Pile.Type == PileType.Deck)
        {
            return;
        }

        var tracker = GetTracker(combatState, owner);
        tracker.UpgradesThisCombat++;

        _ = DispatchUpgradeListenersAsync(owner, combatState, card);
    }

    private static async Task DispatchUpgradeListenersAsync(Player owner, ICombatState combatState, CardModel card)
    {
        try
        {
            foreach (PowerModel power in owner.Creature.Powers.ToList())
            {
                if (power is IEngineerUpgradeListener listener)
                {
                    await listener.OnEngineerCardUpgradedInCombat(owner, card);
                }
            }
            foreach (RelicModel relic in owner.Relics.ToList())
            {
                if (relic is IEngineerUpgradeListener listener)
                {
                    await listener.OnEngineerCardUpgradedInCombat(owner, card);
                }
            }
            if (owner.PlayerCombatState != null)
            {
                foreach (CardModel combatCard in owner.PlayerCombatState.AllCards.ToList())
                {
                    if (combatCard is IEngineerUpgradeListener listener)
                    {
                        await listener.OnEngineerCardUpgradedInCombat(owner, card);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            MegaCrit.Sts2.Core.Logging.Log.Error($"[TheEngineer] Error in upgrade listeners: {ex}");
        }
    }

    public static async Task NotifyTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource = null)
    {
        if (amountSpent <= 0 || owner.Creature.CombatState == null)
        {
            return;
        }
        var tracker = GetTracker(owner.Creature.CombatState, owner);
        tracker.TorqueSpentThisTurn += amountSpent;
        tracker.LastTorqueSpentCard = cardSource;

        foreach (PowerModel power in owner.Creature.Powers.ToList())
        {
            if (power is IEngineerTorqueSpentListener listener)
            {
                await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent);
            }
        }
        foreach (RelicModel relic in owner.Relics.ToList())
        {
            if (relic is IEngineerTorqueSpentListener listener)
            {
                await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent);
            }
        }
        if (owner.PlayerCombatState != null)
        {
            foreach (CardModel combatCard in owner.PlayerCombatState.AllCards.ToList())
            {
                if (combatCard is IEngineerTorqueSpentListener listener)
                {
                    await listener.OnEngineerTorqueSpent(choiceContext, owner, amountSpent);
                }
            }
        }
    }
}
