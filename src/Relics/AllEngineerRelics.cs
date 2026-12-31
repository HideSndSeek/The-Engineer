using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Relics;

// 1. Starter Relic: At the start of each combat, Upgrade a random card in your Hand and gain 2 Torque.
public sealed class PocketWrench : EngineerRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Starter;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || EngineerHooks.GetPlayerTurnNumber(Owner.Creature.CombatState, Owner) != 1) return;
        Flash();
        await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, Owner, 1);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, null);
    }
}

// 2. Upgraded Starter Relic (Touch of Orobas — Starter rarity matching vanilla BlackBlood/InfusedCore/RingOfTheDrake):
// At the start of each combat, Upgrade ALL cards in your Hand and gain 3 Torque. At the start of each subsequent turn, gain 2 Torque.
public sealed class MasterworkWrench : EngineerRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Starter;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(3m),
        new DynamicVar("TurnTorque", 2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task AfterPlayerTurnStart(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || Owner.Creature.CombatState == null) return;
        Flash();
        if (EngineerHooks.GetPlayerTurnNumber(Owner.Creature.CombatState, Owner) == 1)
        {
            await EngineerHooks.UpgradeAllCardsInHandAsync(choiceContext, Owner);
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, null);
        }
        else
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TurnTorque"].BaseValue, Owner.Creature, null);
        }
    }
}

// 3. Common Relic: Whenever you play a Cog, gain 2 Block.
public sealed class GreaseCan : EngineerRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Common;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(2m, ValueProp.Unpowered)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[] { HoverTipFactory.Static(StaticHoverTip.Block) });

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner != Owner || cardPlay.Card is not Cog) return;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding || Owner.Creature.IsDead) return;
        Flash();
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block.BaseValue, ValueProp.Unpowered, null);
    }
}

// 4. Uncommon Relic #1: At the start of your turn, if you have no Torque, gain 2 Torque.
public sealed class TensionSpring : EngineerRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || Owner.Creature.IsDead) return;
        if (EngineerHooks.GetTorqueAmount(Owner.Creature) == 0)
        {
            Flash();
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, null);
        }
    }
}

// 5. Uncommon Relic #2: At the start of each combat, add 2 Cogs into your Hand.
public sealed class BlueprintTube : EngineerRelicModel
{
    public override RelicRarity Rarity => RelicRarity.Uncommon;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(2)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public override async Task AfterPlayerTurnStartLate(PlayerChoiceContext choiceContext, Player player)
    {
        if (player != Owner || EngineerHooks.GetPlayerTurnNumber(Owner.Creature.CombatState, Owner) != 1) return;
        Flash();
        await EngineerHooks.CreateCogs(Owner, Owner.Creature.CombatState, PileType.Hand, DynamicVars.Cards.IntValue);
    }
}

// 6. Rare Relic #1: In combat, every 3 times you spend Torque, gain [E].
public sealed class PressureValve : EngineerRelicModel, IEngineerTorqueSpentListener
{
    private const int Threshold = 3;
    private int _counter;

    public override RelicRarity Rarity => RelicRarity.Rare;

    public override bool ShowCounter => CombatManager.Instance.IsInProgress;

    public override int DisplayAmount => _counter;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(1)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.ForEnergy(this)
    };

    public override Task BeforeCombatStart()
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public async Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner != Owner || Owner.Creature.CombatState == null) return;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding || Owner.Creature.IsDead) return;
        _counter++;
        if (_counter >= Threshold)
        {
            _counter = 0;
            Status = RelicStatus.Normal;
            Flash();
            await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
        }
        else
        {
            Status = _counter == Threshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        }
        InvokeDisplayAmountChanged();
    }
}

// 7. Rare Relic #2: Whenever you Upgrade a card during combat, deal 3 damage to ALL enemies.
public sealed class AnvilStamp : EngineerRelicModel, IEngineerUpgradeListener
{
    public override RelicRarity Rarity => RelicRarity.Rare;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(3m, ValueProp.Unpowered)
    };

    public async Task OnEngineerCardUpgradedInCombat(PlayerChoiceContext choiceContext, Player owner, CardModel upgradedCard)
    {
        if (owner != Owner || Owner.Creature.CombatState == null) return;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding || Owner.Creature.IsDead) return;
        var targets = Owner.Creature.CombatState.HittableEnemies.ToList();
        if (targets.Count == 0) return;
        Flash();
        await CreatureCmd.Damage(choiceContext, targets, DynamicVars.Damage.BaseValue, ValueProp.Unpowered, Owner.Creature);
    }
}

// 8. Rare Relic #3: In combat, every 5 cards you play, gain 2 Torque and draw 1 card.
public sealed class ClockworkEscapement : EngineerRelicModel
{
    private const int Threshold = 5;
    private int _counter;

    public override RelicRarity Rarity => RelicRarity.Rare;

    public override bool ShowCounter => CombatManager.Instance.IsInProgress;

    public override int DisplayAmount => _counter;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m),
        new CardsVar(1)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };

    public override Task BeforeCombatStart()
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner != Owner) return;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding || Owner.Creature.IsDead) return;
        _counter++;
        if (_counter >= Threshold)
        {
            _counter = 0;
            Status = RelicStatus.Normal;
            Flash();
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, null);
            await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
        }
        else
        {
            Status = _counter == Threshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        }
        InvokeDisplayAmountChanged();
    }
}

// 9. Shop Relic: In combat, every 3 cards you Exhaust, Upgrade a random card from your Discard Pile and return it to your Hand.
public sealed class SalvageMagnet : EngineerRelicModel
{
    private const int Threshold = 3;
    private int _counter;

    public override RelicRarity Rarity => RelicRarity.Shop;

    public override bool ShowCounter => CombatManager.Instance.IsInProgress;

    public override int DisplayAmount => _counter;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(1)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust)
    };

    public override Task BeforeCombatStart()
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override Task AfterCombatEnd(CombatRoom _)
    {
        _counter = 0;
        Status = RelicStatus.Normal;
        InvokeDisplayAmountChanged();
        return Task.CompletedTask;
    }

    public override async Task AfterCardExhausted(PlayerChoiceContext choiceContext, CardModel card, bool causedByEthereal)
    {
        if (card.Owner != Owner || Owner.Creature.CombatState == null) return;
        if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsEnding || Owner.Creature.IsDead) return;

        _counter++;
        if (_counter >= Threshold)
        {
            _counter = 0;
            Status = RelicStatus.Normal;
            var candidates = PileType.Discard.GetPile(Owner).Cards
                .Where(c => c.Type != CardType.Status && c.Type != CardType.Curse && c.Type != CardType.Quest)
                .ToList();
            if (candidates.Count > 0)
            {
                Flash();
                CardModel? picked = Owner.RunState.Rng.CombatCardSelection.NextItem(candidates);
                if (picked != null)
                {
                    if (picked.IsUpgradable)
                    {
                        await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
                    }
                    if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.IsEnding && !Owner.Creature.IsDead && picked.Pile?.Type == PileType.Discard)
                    {
                        await CardPileCmd.Add(picked, PileType.Hand);
                    }
                }
            }
        }
        else
        {
            Status = _counter == Threshold - 1 ? RelicStatus.Active : RelicStatus.Normal;
        }
        InvokeDisplayAmountChanged();
    }
}
