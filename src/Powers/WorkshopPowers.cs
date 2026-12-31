using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Core;

namespace TheEngineer.Powers;

// Ancient Power: Torque is no longer consumed when used. At start of turn, lose X Torque.
public sealed class PerpetualEnginePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return;
        TorquePower? torque = Owner.GetPower<TorquePower>();
        if (torque != null && torque.Amount > 0)
        {
            Flash();
            int drop = Math.Min(Amount, torque.Amount);
            await PowerCmd.ModifyAmount(choiceContext, torque, -drop, Owner, null);
        }
    }
}

// Next Turn Torque (from Pressure Lock & Torque Converter)
public sealed class NextTurnTorquePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
        await PowerCmd.Remove(this);
    }
}

// Overdrive: For the rest of this turn, Torque is not consumed when used.
public sealed class OverdrivePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            await PowerCmd.Remove(this);
        }
    }
}

// Pressure Lock: The next X time(s) you trigger Torque this turn, Torque is not consumed.
public sealed class PressureLockPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            await PowerCmd.Remove(this);
        }
    }
}

// Bulkhead: At the start of your next turn, gain Torque equal to half of your remaining Block (rounded up, up to X).
public sealed class BulkheadPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.Static(StaticHoverTip.Block),
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task BeforeSideTurnStart(PlayerChoiceContext choiceContext, CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (!participants.Contains(Owner)) return;
        int leftover = Owner.Block;
        int gain = Math.Min(Amount, (leftover + 1) / 2);
        if (gain > 0)
        {
            Flash();
            await EngineerHooks.GainTorque(choiceContext, Owner, gain, Owner, null);
        }
        await PowerCmd.Remove(this);
    }
}

// Counterweight (REDESIGNED): Your next X card(s) played this turn cost 0 (modeled on vanilla FreeAttackPower / Swivel).
public sealed class CounterweightPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.ForEnergy(this) };

    public override bool TryModifyEnergyCostInCombatLate(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        modifiedCost = originalCost;
        if (card.Owner.Creature != Owner || card.EnergyCost.CostsX)
        {
            return false;
        }
        if (card.Pile?.Type is not (PileType.Hand or PileType.Play))
        {
            return false;
        }
        modifiedCost = 0m;
        return true;
    }

    public override async Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card?.Owner?.Creature == Owner
            && cardPlay.PlayIndex == 0
            && !cardPlay.IsAutoPlay
            && !cardPlay.Card.EnergyCost.CostsX)
        {
            Flash();
            await PowerCmd.Decrement(this);
        }
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            await PowerCmd.Remove(this);
        }
    }
}

// Auto-Turret: Whenever you spend Torque, deal X damage to a random enemy.
public sealed class AutoTurretPower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner != Owner.Player || CombatState == null) return;
        Creature? target = owner.RunState.Rng.CombatTargets.NextItem(CombatState.HittableEnemies);
        if (target == null) return;
        Flash();
        await CreatureCmd.Damage(choiceContext, target, Amount, ValueProp.Unpowered, Owner);
    }
}

// Flywheel: At start of turn, gain X Torque.
public sealed class FlywheelPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }
}

// Assembly Line: At start of turn, add X Cogs into your Hand (or Upgraded Cogs when stack has upgraded flag).
public sealed class AssemblyLinePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DynamicVar("UpgradedCount", 0m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public int UpgradedCopies
    {
        get => DynamicVars["UpgradedCount"].IntValue;
        set => DynamicVars["UpgradedCount"].BaseValue = value;
    }

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player || CombatState == null) return;
        Flash();
        int upg = Math.Min(UpgradedCopies, Amount);
        int norm = Amount - upg;
        if (norm > 0) await EngineerHooks.CreateCogs(player, CombatState, PileType.Hand, norm, upgraded: false);
        if (upg > 0) await EngineerHooks.CreateCogs(player, CombatState, PileType.Hand, upg, upgraded: true);
    }
}

// Precision Lathe: At start of turn (after draw), Upgrade X random cards in your Hand.
public sealed class PrecisionLathePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return;
        int upgraded = await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, player, Amount);
        if (upgraded > 0)
        {
            Flash();
        }
    }
}

// Quality Control: Whenever you play an Upgraded card, gain X Block.
public sealed class QualityControlPower : EngineerPowerModel
{
    private sealed class Data
    {
        public readonly HashSet<CardPlay> SeenPlays = new(ReferenceEqualityComparer.Instance);
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };
    protected override object InitInternalData() => new Data();

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card?.Owner?.Creature == Owner && cardPlay.Card.IsUpgraded)
        {
            GetInternalData<Data>().SeenPlays.Add(cardPlay);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null || !GetInternalData<Data>().SeenPlays.Remove(cardPlay)) return;
        Flash();
        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            GetInternalData<Data>().SeenPlays.Clear();
        }
        return Task.CompletedTask;
    }
}

// Scrap Compactor: Whenever a card is Exhausted, gain X Torque.
public sealed class ScrapCompactorPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner.Creature != Owner) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }
}

// Ratchet: Whenever you spend Torque, regain X Torque (only when Torque was actually consumed).
public sealed class RatchetPower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner != Owner.Player || !actuallyConsumed) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }
}

// Piston Shield (REDESIGNED): Whenever you spend Torque on a Skill, deal X damage to ALL enemies.
public sealed class PistonShieldPower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner != Owner.Player || CombatState == null) return;
        if (cardSource == null || cardSource.Type != CardType.Skill) return;
        if (!CombatState.HittableEnemies.Any()) return;
        Flash();
        await CreatureCmd.Damage(choiceContext, CombatState.HittableEnemies.ToList(), Amount, ValueProp.Unpowered, Owner);
    }
}

// Lubrication: The first time you play a Cog each turn, draw X cards.
public sealed class LubricationPower : EngineerPowerModel
{
    private class Data { public int lastTurnTriggered = -1; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    protected override object InitInternalData() => new Data();

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || cardPlay.Card is not Cog || CombatState == null || Owner.Player == null) return;
        Data data = GetInternalData<Data>();
        int turn = EngineerHooks.GetPlayerTurnNumber(CombatState, Owner.Player);
        if (data.lastTurnTriggered == turn) return;
        data.lastTurnTriggered = turn;
        Flash();
        await CardPileCmd.Draw(choiceContext, Amount, Owner.Player);
    }
}

// Synchronized Gears (Multiplayer): Whenever you gain Torque, all allies gain an equal amount of Torque (per stack).
public sealed class SynchronizedGearsPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    // Per-async-flow re-entrancy guard prevents infinite feedback loops when 2+ Engineers hold Synchronized Gears without blocking concurrent co-op turns!
    private static readonly AsyncLocal<int> PropagationDepth = new();

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power, decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (PropagationDepth.Value > 0 || power is not TorquePower || power.Owner != Owner || amount <= 0m || CombatState == null) return;
        PropagationDepth.Value++;
        try
        {
            var allies = CombatState.PlayerCreatures.Where(c => c != Owner && c.IsAlive).ToList();
            if (allies.Count > 0)
            {
                Flash();
                decimal shared = amount * Amount;
                foreach (Creature ally in allies)
                {
                    await EngineerHooks.GainTorque(choiceContext, ally, shared, Owner, null);
                }
            }
        }
        finally
        {
            PropagationDepth.Value--;
        }
    }
}

// Clockwork Form (3-cost Rare Form): Whenever you play a card, Upgrade a random card in your Hand and gain X Torque.
public sealed class ClockworkFormPower : EngineerPowerModel
{
    private sealed class Data
    {
        public readonly HashSet<CardPlay> SeenPlays = new(ReferenceEqualityComparer.Instance);
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    protected override object InitInternalData() => new Data();

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card?.Owner?.Creature == Owner)
        {
            GetInternalData<Data>().SeenPlays.Add(cardPlay);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null || Owner.Player == null || !GetInternalData<Data>().SeenPlays.Remove(cardPlay)) return;
        Flash();
        await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, Owner.Player, 1, exclude: cardPlay.Card);
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            GetInternalData<Data>().SeenPlays.Clear();
        }
        return Task.CompletedTask;
    }
}

// Overclock Engine: Whenever you Upgrade a card during combat, draw X card(s).
public sealed class OverclockEnginePower : EngineerPowerModel, IEngineerUpgradeListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public async Task OnEngineerCardUpgradedInCombat(PlayerChoiceContext choiceContext, Player owner, CardModel upgradedCard)
    {
        if (owner != Owner.Player) return;
        Flash();
        await CardPileCmd.Draw(choiceContext, Amount, owner);
    }
}

// Mainspring: At the end of your turn, gain X Torque for each card Retained in your Hand.
public sealed class MainspringPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>(), HoverTipFactory.FromKeyword(CardKeyword.Retain) };

    public override async Task AfterFlush(PlayerChoiceContext choiceContext, Player player, IReadOnlyCollection<CardModel> flushedCards, IReadOnlyCollection<CardModel> retainedCards)
    {
        if (player != Owner.Player || retainedCards.Count == 0) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, retainedCards.Count * Amount, Owner, null);
    }
}

// Iron Fortress: Whenever you Upgrade a card during combat, gain X Plating.
public sealed class IronFortressPower : EngineerPowerModel, IEngineerUpgradeListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<PlatingPower>() };

    public async Task OnEngineerCardUpgradedInCombat(PlayerChoiceContext choiceContext, Player owner, CardModel upgradedCard)
    {
        if (owner != Owner.Player) return;
        Flash();
        await PowerCmd.Apply<PlatingPower>(choiceContext, Owner, Amount, Owner, null);
    }
}

// Master Reality (internal ID ProductionSurgePower): Whenever a card is created during combat, Upgrade it.
public sealed class ProductionSurgePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Single;

    public override async Task AfterCardGeneratedForCombat(CardModel card, Player? creator)
    {
        if (card?.Owner?.Creature != Owner || Owner.IsDead || CombatManager.Instance.IsOverOrEnding) return;
        if (!card.IsUpgraded && card.IsUpgradable)
        {
            Flash();
            await EngineerHooks.UpgradeCardAsync(new BlockingPlayerChoiceContext(), card);
        }
    }
}

// Turbine (REDESIGNED): Whenever you spend Threshold (6 / 4+) or more Torque on a single card, gain Amount [E] and draw Amount card(s).
public sealed class TurbinePower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DynamicVar("Threshold", 6m)
    };
    public int Threshold => DynamicVars["Threshold"].IntValue;
    public override int DisplayAmount => Threshold;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.ForEnergy(this)
    };

    public void SetThreshold(int val)
    {
        DynamicVars["Threshold"].BaseValue = val;
        InvokeDisplayAmountChanged();
    }

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner != Owner.Player || amountSpent < Threshold) return;
        Flash();
        await PlayerCmd.GainEnergy(Amount, owner);
        await CardPileCmd.Draw(choiceContext, Amount, owner);
    }
}

// Scrapyard (REDESIGNED): Non-Cog Exhaust -> add CogCount Upgraded Cogs to Hand; Cog Exhaust -> deal Amount damage to ALL enemies.
public sealed class ScrapyardPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DynamicVar("CogCount", 1m)
    };
    public int CogCount
    {
        get => DynamicVars["CogCount"].IntValue;
        set => DynamicVars["CogCount"].BaseValue = value;
    }
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true);

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner.Creature != Owner || CombatState == null || Owner.Player == null) return;
        if (card is Cog)
        {
            var targets = CombatState.HittableEnemies.ToList();
            if (targets.Count > 0)
            {
                Flash();
                await CreatureCmd.Damage(choiceContext, targets, Amount, ValueProp.Unpowered, Owner);
            }
        }
        else
        {
            Flash();
            await EngineerHooks.CreateCogs(Owner.Player, CombatState, PileType.Hand, CogCount, upgraded: true);
        }
    }
}

// Patent Pending (REDESIGNED): The first time you play an Upgraded card each turn, gain [E] and add an Upgraded Cog into your Hand.
public sealed class PatentPendingPower : EngineerPowerModel
{
    private sealed class Data
    {
        public int lastTurnTriggered = -1;
        public readonly HashSet<CardPlay> SeenPlays = new(ReferenceEqualityComparer.Instance);
    }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.ForEnergy(this) });
    protected override object InitInternalData() => new Data();

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card?.Owner?.Creature == Owner && cardPlay.Card.IsUpgraded)
        {
            GetInternalData<Data>().SeenPlays.Add(cardPlay);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null || CombatState == null || Owner.Player == null) return;
        Data data = GetInternalData<Data>();
        if (!data.SeenPlays.Remove(cardPlay)) return;
        int turn = EngineerHooks.GetPlayerTurnNumber(CombatState, Owner.Player);
        if (data.lastTurnTriggered == turn) return;
        data.lastTurnTriggered = turn;
        Flash();
        await PlayerCmd.GainEnergy(Amount, Owner.Player);
        await EngineerHooks.CreateCogs(Owner.Player, CombatState, PileType.Hand, Amount, upgraded: true);
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            GetInternalData<Data>().SeenPlays.Clear();
        }
        return Task.CompletedTask;
    }
}

// Governor (REDESIGNED): At the end of your turn, for each unspent [E], gain X Torque.
public sealed class GovernorPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.ForEnergy(this),
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (!participants.Contains(Owner) || Owner.Player?.PlayerCombatState == null) return;
        int unspent = Owner.Player.PlayerCombatState.Energy;
        if (unspent > 0)
        {
            Flash();
            await EngineerHooks.GainTorque(choiceContext, Owner, unspent * Amount, Owner, null);
        }
    }
}

// Master Assembly (Multiplayer): Whenever ANY player plays an Upgraded card, ALL players gain X Torque.
public sealed class MasterAssemblyPower : EngineerPowerModel
{
    private sealed class Data
    {
        public readonly HashSet<CardPlay> SeenPlays = new(ReferenceEqualityComparer.Instance);
    }

    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    protected override object InitInternalData() => new Data();

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card != null && cardPlay.Card.IsUpgraded)
        {
            GetInternalData<Data>().SeenPlays.Add(cardPlay);
        }
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null || CombatState == null || !GetInternalData<Data>().SeenPlays.Remove(cardPlay)) return;
        Flash();
        foreach (Creature ally in CombatState.PlayerCreatures.Where(c => c.IsAlive).ToList())
        {
            await EngineerHooks.GainTorque(choiceContext, ally, Amount, Owner, null);
        }
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            GetInternalData<Data>().SeenPlays.Clear();
        }
        return Task.CompletedTask;
    }
}

// Liquid Brass (Potion Buff): Whenever you play a Cog this combat, Upgrade X random cards in your Hand.
public sealed class LiquidBrassPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is not Cog || cardPlay.Card.Owner.Creature != Owner || Owner.Player == null)
        {
            return;
        }
        int upgraded = await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, Owner.Player, Amount);
        if (upgraded > 0)
        {
            Flash();
        }
    }
}
