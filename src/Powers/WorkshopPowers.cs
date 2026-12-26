using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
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
        if (side == CombatSide.Player)
        {
            await PowerCmd.Remove(this);
        }
    }
}

// Bulkhead: At the start of your next turn, gain Torque equal to half of your remaining Block (up to X).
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
        if (side != CombatSide.Player) return;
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

// Counterweight: Your next card played this turn costs X less Energy.
public sealed class CounterweightPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.ForEnergy(this) };

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (card.Owner.Creature == Owner && !card.EnergyCost.CostsX && originalCost > 0m)
        {
            modifiedCost = Math.Max(0m, originalCost - Amount);
            return true;
        }
        modifiedCost = originalCost;
        return false;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner) return;
        Flash();
        await PowerCmd.Remove(this);
    }

    public override async Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player)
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

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent)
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
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public int UpgradedCopies { get; set; }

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

    public override Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return Task.CompletedTask;
        Flash();
        EngineerHooks.UpgradeRandomCardsInHand(player, Amount);
        return Task.CompletedTask;
    }
}

// Quality Control: Whenever you play an Upgraded card, gain X Block.
public sealed class QualityControlPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || !cardPlay.Card.IsUpgraded) return;
        Flash();
        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null);
    }
}

// Scrap Compactor: Whenever a card is Exhausted, gain X Torque.
public sealed class ScrapCompactorPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner.Creature != Owner) return;
        Flash();
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }
}

// Ratchet: Whenever you spend Torque, regain X Torque.
public sealed class RatchetPower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent)
    {
        if (owner != Owner.Player) return;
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

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent)
    {
        if (owner != Owner.Player || CombatState == null) return;
        CardModel? src = EngineerHooks.GetTracker(CombatState, owner).LastTorqueSpentCard;
        if (src == null || src.Type != CardType.Skill) return;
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
        if (data.lastTurnTriggered == CombatState.RoundNumber) return;
        data.lastTurnTriggered = CombatState.RoundNumber;
        Flash();
        for (int i = 0; i < Amount; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner.Player);
        }
    }
}

// Synchronized Gears (Multiplayer): Whenever you gain Torque, all allies gain X Torque.
public sealed class SynchronizedGearsPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    private bool _propagating;

    public override async Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power, decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (_propagating || power is not TorquePower || power.Owner != Owner || amount <= 0m || CombatState == null) return;
        _propagating = true;
        try
        {
            var allies = CombatState.PlayerCreatures.Where(c => c != Owner && c.IsAlive).ToList();
            if (allies.Count > 0)
            {
                Flash();
                foreach (Creature ally in allies)
                {
                    await EngineerHooks.GainTorque(choiceContext, ally, Amount, Owner, null);
                }
            }
        }
        finally
        {
            _propagating = false;
        }
    }
}

// Clockwork Form (3-cost Rare Form): Whenever you play a card, Upgrade a random card in your Hand and gain X Torque.
public sealed class ClockworkFormPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || Owner.Player == null) return;
        Flash();
        EngineerHooks.UpgradeRandomCardsInHand(Owner.Player, 1, exclude: cardPlay.Card);
        await EngineerHooks.GainTorque(choiceContext, Owner, Amount, Owner, null);
    }
}

// Overclock Engine: Whenever you Upgrade a card during combat, draw X card(s).
public sealed class OverclockEnginePower : EngineerPowerModel, IEngineerUpgradeListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public async Task OnEngineerCardUpgradedInCombat(Player owner, CardModel upgradedCard)
    {
        if (owner != Owner.Player) return;
        Flash();
        var ctx = new ThrowingPlayerChoiceContext();
        for (int i = 0; i < Amount; i++)
        {
            await CardPileCmd.Draw(ctx, owner);
        }
    }
}

// Mainspring: At the end of your turn, gain X Torque for each card Retained in your Hand.
public sealed class MainspringPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>(), HoverTipFactory.FromKeyword(CardKeyword.Retain) };

    public override async Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side != CombatSide.Player || Owner.Player == null) return;
        int retained = PileType.Hand.GetPile(Owner.Player).Cards.Count(c => c.ShouldRetainThisTurn);
        if (retained > 0)
        {
            Flash();
            await EngineerHooks.GainTorque(choiceContext, Owner, retained * Amount, Owner, null);
        }
    }
}

// Iron Fortress: Whenever you Upgrade a card during combat, gain X Plating.
public sealed class IronFortressPower : EngineerPowerModel, IEngineerUpgradeListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<PlatingPower>() };

    public async Task OnEngineerCardUpgradedInCombat(Player owner, CardModel upgradedCard)
    {
        if (owner != Owner.Player) return;
        Flash();
        await PowerCmd.Apply<PlatingPower>(new ThrowingPlayerChoiceContext(), Owner, Amount, Owner, null);
    }
}

// Production Surge: Whenever you create a card in combat, Upgrade it and gain X Block.
public sealed class ProductionSurgePower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };

    public override async Task AfterCardGeneratedForCombat(CardModel card, Player? creator)
    {
        if (card.Owner.Creature != Owner) return;
        Flash();
        if (card.IsUpgradable)
        {
            CardCmd.Upgrade(card);
        }
        await CreatureCmd.GainBlock(Owner, Amount, ValueProp.Unpowered, null);
    }
}

// Turbine (REDESIGNED): Whenever you spend Threshold (6 / 4+) or more Torque on a single card, gain [E] and draw 1 card.
public sealed class TurbinePower : EngineerPowerModel, IEngineerTorqueSpentListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public int Threshold { get; set; } = 6;
    public override int DisplayAmount => Threshold;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.ForEnergy(this)
    };

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent)
    {
        if (owner != Owner.Player || amountSpent < Threshold) return;
        Flash();
        await PlayerCmd.GainEnergy(Amount, owner);
        for (int i = 0; i < Amount; i++)
        {
            await CardPileCmd.Draw(choiceContext, owner);
        }
    }
}

// Scrapyard (REDESIGNED): Non-Cog Exhaust -> add CogCount Upgraded Cogs to Hand; Cog Exhaust -> deal Amount damage to ALL enemies.
public sealed class ScrapyardPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public int CogCount { get; set; } = 1;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true);

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner.Creature != Owner || CombatState == null || Owner.Player == null) return;
        Flash();
        if (card is Cog)
        {
            if (CombatState.HittableEnemies.Any())
            {
                await CreatureCmd.Damage(choiceContext, CombatState.HittableEnemies.ToList(), Amount, ValueProp.Unpowered, Owner);
            }
        }
        else
        {
            await EngineerHooks.CreateCogs(Owner.Player, CombatState, PileType.Hand, CogCount, upgraded: true);
        }
    }
}

// Patent Pending (REDESIGNED): The first time you play an Upgraded card each turn, gain [E] and add an Upgraded Cog into your Hand.
public sealed class PatentPendingPower : EngineerPowerModel
{
    private class Data { public int lastTurnTriggered = -1; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.ForEnergy(this) });
    protected override object InitInternalData() => new Data();

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || !cardPlay.Card.IsUpgraded || CombatState == null || Owner.Player == null) return;
        Data data = GetInternalData<Data>();
        if (data.lastTurnTriggered == CombatState.RoundNumber) return;
        data.lastTurnTriggered = CombatState.RoundNumber;
        Flash();
        await PlayerCmd.GainEnergy(Amount, Owner.Player);
        await EngineerHooks.CreateCogs(Owner.Player, CombatState, PileType.Hand, Amount, upgraded: true);
    }
}

// Governor (REDESIGNED): At the end of your turn, convert each unspent [E] into X Torque.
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
        if (side != CombatSide.Player || Owner.Player?.PlayerCombatState == null) return;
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
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (!cardPlay.Card.IsUpgraded || CombatState == null) return;
        Flash();
        foreach (Creature ally in CombatState.PlayerCreatures.Where(c => c.IsAlive).ToList())
        {
            await EngineerHooks.GainTorque(choiceContext, ally, Amount, Owner, null);
        }
    }
}

// Liquid Brass (Potion Buff): Whenever you play a Cog this combat, Upgrade X random cards in your Hand.
public sealed class LiquidBrassPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is not Cog || cardPlay.Card.Owner.Creature != Owner || Owner.Player == null)
        {
            return Task.CompletedTask;
        }
        Flash();
        EngineerHooks.UpgradeRandomCardsInHand(Owner.Player, Amount);
        return Task.CompletedTask;
    }
}
