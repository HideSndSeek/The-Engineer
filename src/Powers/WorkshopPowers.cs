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
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Character;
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

// Next Turn Torque (from Pressure Lock)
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

// Piston Shield: Whenever you gain Block from a card, deal X damage to a random enemy.
public sealed class PistonShieldPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };

    public override async Task AfterBlockGained(Creature creature, decimal amount, ValueProp props, CardModel? cardSource)
    {
        if (creature != Owner || amount <= 0m || cardSource == null || CombatState == null || Owner.Player == null) return;
        Creature? target = Owner.Player.RunState.Rng.CombatTargets.NextItem(CombatState.HittableEnemies);
        if (target == null) return;
        Flash();
        await CreatureCmd.Damage(new ThrowingPlayerChoiceContext(), target, Amount, ValueProp.Unpowered, Owner);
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

// Overclock Engine: Whenever you Upgrade a card during combat, draw 1 card and gain X Torque.
public sealed class OverclockEnginePower : EngineerPowerModel, IEngineerUpgradeListener
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public async Task OnEngineerCardUpgradedInCombat(Player owner, CardModel upgradedCard)
    {
        if (owner != Owner.Player) return;
        Flash();
        var ctx = new ThrowingPlayerChoiceContext();
        await CardPileCmd.Draw(ctx, owner);
        await EngineerHooks.GainTorque(ctx, Owner, Amount, Owner, null);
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

// Turbine: Every X (5 base / 4 upgraded, tracked via threshold) cards you play, gain [E] and draw 1 card.
public sealed class TurbinePower : EngineerPowerModel
{
    private class Data { public int counter; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public int Threshold { get; set; } = 5;
    public override int DisplayAmount => Math.Max(1, Threshold - GetInternalData<Data>().counter % Threshold);
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.ForEnergy(this) };
    protected override object InitInternalData() => new Data();

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || Owner.Player == null) return;
        Data data = GetInternalData<Data>();
        data.counter++;
        if (data.counter >= Threshold)
        {
            data.counter = 0;
            Flash();
            await PlayerCmd.GainEnergy(Amount, Owner.Player);
            for (int i = 0; i < Amount; i++)
            {
                await CardPileCmd.Draw(choiceContext, Owner.Player);
            }
        }
        InvokeDisplayAmountChanged();
    }
}

// Scrapyard: Whenever a card is Exhausted, deal X damage to a random enemy and gain Y Block.
public sealed class ScrapyardPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    public int BlockAmount { get; set; } = 3;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner.Creature != Owner || CombatState == null || Owner.Player == null) return;
        Flash();
        Creature? target = Owner.Player.RunState.Rng.CombatTargets.NextItem(CombatState.HittableEnemies);
        if (target != null)
        {
            await CreatureCmd.Damage(choiceContext, target, Amount, ValueProp.Unpowered, Owner);
        }
        await CreatureCmd.GainBlock(Owner, BlockAmount, ValueProp.Unpowered, null);
    }
}

// Patent Pending: At the start of your turn, add X random Upgraded Engineer cards into your Hand. They cost 1 less [E] this turn.
public sealed class PatentPendingPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override async Task BeforeHandDraw(Player player, PlayerChoiceContext choiceContext, ICombatState combatState)
    {
        if (player != Owner.Player) return;
        Flash();
        var pool = ModelDb.CardPool<EngineerCardPool>().GetUnlockedCards(player.UnlockState, player.RunState.CardMultiplayerConstraint)
            .Where(c => c.Rarity != CardRarity.Basic && c.Rarity != CardRarity.Ancient && c.CanBeGeneratedInCombat);
        for (int i = 0; i < Amount; i++)
        {
            CardModel? card = CardFactory.GetDistinctForCombat(player, pool, 1, player.RunState.Rng.CombatCardGeneration).FirstOrDefault();
            if (card != null)
            {
                if (card.IsUpgradable) CardCmd.Upgrade(card);
                if (!card.EnergyCost.CostsX)
                {
                    int cur = card.EnergyCost.GetWithModifiers(CostModifiers.Local);
                    card.EnergyCost.SetThisTurnOrUntilPlayed(Math.Max(0, cur - 1));
                }
                await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, player);
            }
        }
    }
}

// Governor: At the start of your turn, reduce the cost of the highest-cost card in your Hand by X this turn.
public sealed class GovernorPower : EngineerPowerModel
{
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;

    public override Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner.Player) return Task.CompletedTask;
        CardModel? highest = PileType.Hand.GetPile(player).Cards
            .Where(c => !c.EnergyCost.CostsX && c.EnergyCost.GetWithModifiers(CostModifiers.Local) > 0)
            .OrderByDescending(c => c.EnergyCost.GetWithModifiers(CostModifiers.Local))
            .FirstOrDefault();
        if (highest != null)
        {
            Flash();
            int cur = highest.EnergyCost.GetWithModifiers(CostModifiers.Local);
            highest.EnergyCost.SetThisTurnOrUntilPlayed(Math.Max(0, cur - Amount));
        }
        return Task.CompletedTask;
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

// Thermal Lance: Your first Attack next turn is played an additional time.
public sealed class ThermalLancePower : EngineerPowerModel
{
    private class Data { public bool activeThisTurn; }
    public override PowerType Type => PowerType.Buff;
    public override PowerStackType StackType => PowerStackType.Counter;
    protected override object InitInternalData() => new Data();

    public override Task AfterSideTurnStart(CombatSide side, IReadOnlyList<Creature> participants, ICombatState combatState)
    {
        if (side == CombatSide.Player)
        {
            GetInternalData<Data>().activeThisTurn = true;
        }
        return Task.CompletedTask;
    }

    public override int ModifyCardPlayCount(CardModel card, Creature? target, int playCount)
    {
        Data data = GetInternalData<Data>();
        if (data.activeThisTurn && card.Owner.Creature == Owner && card.Type == CardType.Attack)
        {
            return playCount + Amount;
        }
        return playCount;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Data data = GetInternalData<Data>();
        if (data.activeThisTurn && cardPlay.Card.Owner.Creature == Owner && cardPlay.Card.Type == CardType.Attack)
        {
            Flash();
            await PowerCmd.Remove(this);
        }
    }
}
