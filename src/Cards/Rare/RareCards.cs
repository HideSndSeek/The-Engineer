using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Cards;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Cards.Rare;

// === RARE ATTACKS (9) ===

// 1. Wrecking Ball: 3E Attack. Deal 22 [28] damage. Torque affects this card 3 times.
public sealed class WreckingBall : EngineerCardModel, ITorqueMultiplier
{
    public int TorqueMultiplier => DynamicVars["Multiplier"].IntValue;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(22m, ValueProp.Move),
        new DynamicVar("Multiplier", 3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public WreckingBall() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(6m);
}

// 2. Hydraulic Press: 2E Attack. Deal 11 [15] damage. Gain Block equal to unblocked damage dealt.
public sealed class HydraulicPress : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(11m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };
    public HydraulicPress() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        AttackCommand cmd = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        decimal unblocked = cmd.Results.SelectMany(r => r).Sum(r => r.UnblockedDamage);
        if (unblocked > 0m)
        {
            await CreatureCmd.GainBlock(Owner.Creature, unblocked, ValueProp.Unpowered, null);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);
}

// 3. Prototype Cannon: 2E Attack. THE Engineer's sole infinitely-upgradable card (modeled on DingyDagger & Searing Blow).
// Quadratic scaling (3 + CurrentUpgradeLevel per Upgrade), evolves title at +3 (Refined) and +6 (Masterwork).
// Whenever you play a Cog while this is in your Hand, Upgrade this card.
public sealed class PrototypeCannon : EngineerCardModel
{
    public override int MaxUpgradeLevel => 999999999;

    public override string Title
    {
        get
        {
            int lvl = CurrentUpgradeLevel;
            string key = lvl < 3 ? "PROTOTYPE_CANNON.title" : (lvl < 6 ? "PROTOTYPE_CANNON.title.refined" : "PROTOTYPE_CANNON.title.masterwork");
            string baseTitle = new LocString("cards", key).GetFormattedText();
            return lvl > 0 ? $"{baseTitle}+{lvl}" : baseTitle;
        }
    }

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(12m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public PrototypeCannon() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is Cog && cardPlay.Card.Owner == Owner && Pile?.Type == PileType.Hand && IsUpgradable)
        {
            CardCmd.Upgrade(this);
        }
        return Task.CompletedTask;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3 + CurrentUpgradeLevel);
}

// 4. Masterwork Strike: 1E Attack. Deal 6 [8] damage + 2 [3] for each Upgraded card in combat.
public sealed class MasterworkStrike : EngineerCardModel
{
    protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Strike };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(6m),
        new ExtraDamageVar(2m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetUpgradedCardsInCombat(card.Owner))
    };
    public MasterworkStrike() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.ExtraDamage.UpgradeValueBy(1m);
    }
}

// 5. Demolish: 1E Attack, Exhaust. Deal 12 [16] damage. If Fatal, permanently Upgrade a random card in your Deck.
public sealed class Demolish : EngineerCardModel
{
    public override bool CanBeGeneratedInCombat => false;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(12m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Fatal) };
    public Demolish() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        bool canTriggerFatal = cardPlay.Target.Powers.All(p => p.ShouldOwnerDeathTriggerFatal());
        AttackCommand cmd = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        if (canTriggerFatal && cmd.Results.SelectMany(r => r).Any(r => r.WasTargetKilled))
        {
            var upgradable = Owner.Deck.Cards.Where(c => c.IsUpgradable).ToList();
            if (upgradable.Count > 0)
            {
                CardModel pick = Owner.RunState.Rng.Niche.NextItem(upgradable);
                CardCmd.Upgrade(pick);
                CardCmd.Preview(pick, 1.8f);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);
}

// 6. Chain Reaction: 1E Attack. Deal 6 [8] damage. Exhaust all Cogs in your Hand; repeat this attack once for each Cog Exhausted.
public sealed class ChainReaction : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(6m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[] { HoverTipFactory.FromKeyword(CardKeyword.Exhaust) });
    public ChainReaction() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        var cogs = PileType.Hand.GetPile(Owner).Cards.Where(c => c is Cog).ToList();
        foreach (CardModel cog in cogs)
        {
            await CardCmd.Exhaust(choiceContext, cog);
        }
        int hits = 1 + cogs.Count;
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(hits)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 7. Gyro Slash: 0E Attack. Deal 4 [6] damage to ALL enemies. Whenever you Upgrade a card during combat, return this from Discard to Hand.
public sealed class GyroSlash : EngineerCardModel, IEngineerUpgradeListener
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(4m, ValueProp.Move) };
    public GyroSlash() : base(0, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    public async Task OnEngineerCardUpgradedInCombat(Player owner, CardModel upgradedCard)
    {
        if (owner == Owner && Pile?.Type == PileType.Discard)
        {
            await CardPileCmd.Add(this, PileType.Hand);
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 8. Siege Engine: 6E Attack. Deal 28 [36] damage. Costs 1 less [E] for each card Upgraded this combat.
public sealed class SiegeEngine : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(28m, ValueProp.Move) };
    public SiegeEngine() : base(6, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (card != this || Owner == null || CombatState == null)
        {
            modifiedCost = originalCost;
            return false;
        }
        int upgrades = EngineerHooks.GetUpgradesThisCombat(CombatState, Owner);
        modifiedCost = Math.Max(0m, originalCost - upgrades);
        return true;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(8m);
}

// 9. Thermal Lance: 2E Attack. Deal 12 [16] damage. Next turn, your first Attack is played an additional time.
public sealed class ThermalLance : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(12m, ValueProp.Move) };
    public ThermalLance() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        await PowerCmd.Apply<ThermalLancePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);
}

// === RARE SKILLS (8) ===

// 10. Prototype Vault: 2E Skill, Retain, Exhaust. Gain 16 [22] Block. When Retained, increase Block by 5 [7] this combat.
public sealed class PrototypeVault : EngineerCardModel
{
    private decimal _extraBlockFromRetain;
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain, CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(16m, ValueProp.Move),
        new DynamicVar("Increase", 5m)
    };
    public PrototypeVault() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    public override Task BeforeSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (side == CombatSide.Player && Pile?.Type == PileType.Hand && ShouldRetainThisTurn)
        {
            decimal inc = DynamicVars["Increase"].BaseValue;
            DynamicVars.Block.BaseValue += inc;
            _extraBlockFromRetain += inc;
        }
        return Task.CompletedTask;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars.Block.BaseValue += _extraBlockFromRetain;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(6m);
        DynamicVars["Increase"].UpgradeValueBy(2m);
    }
}

// 11. Master Blueprint: 2E [1E+] Skill, Exhaust. Upgrade ALL cards in your Draw Pile, Hand, and Discard Pile for the rest of combat.
public sealed class MasterBlueprint : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    public MasterBlueprint() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var all = PileType.Draw.GetPile(Owner).Cards
            .Concat(PileType.Hand.GetPile(Owner).Cards)
            .Concat(PileType.Discard.GetPile(Owner).Cards)
            .Where(c => c != this && c.IsUpgradable)
            .ToList();
        foreach (CardModel card in all)
        {
            CardCmd.Upgrade(card);
        }
        return Task.CompletedTask;
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// 12. Reverse Engineer: 1E Skill, Exhaust. Choose a card in your Hand. Add 1 [2] Upgraded copy of it into your Hand.
public sealed class ReverseEngineer : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(1) };
    public ReverseEngineer() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
            {
                CardModel clone = picked.CreateClone();
                if (clone.IsUpgradable) CardCmd.Upgrade(clone);
                await CardPileCmd.AddGeneratedCardToCombat(clone, PileType.Hand, Owner);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// 13. Overdrive: 0E Skill, Exhaust. Gain [E][E], 3 [5] Torque, and draw 1 card. Add a Burn into your Discard Pile.
public sealed class Overdrive : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(2),
        new PowerVar<TorquePower>(3m),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.ForEnergy(this),
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromCard<Burn>()
    };
    public Overdrive() : base(0, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner);
        }
        CardModel burn = CombatState.CreateCard<Burn>(Owner);
        await CardPileCmd.AddGeneratedCardToCombat(burn, PileType.Discard, Owner);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["TorquePower"].UpgradeValueBy(2m);
    }
}

// 14. Clockwork Reset: 1E Skill, Exhaust. Shuffle your Discard Pile into your Draw Pile. Draw 3 [4] cards. Gain 3 [4] Torque.
public sealed class ClockworkReset : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(3),
        new PowerVar<TorquePower>(3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public ClockworkReset() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var discardCards = PileType.Discard.GetPile(Owner).Cards.ToList();
        if (discardCards.Count > 0)
        {
            await CardPileCmd.Add(discardCards, PileType.Draw);
            await CardPileCmd.Shuffle(choiceContext, Owner);
        }
        for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner);
        }
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 15. Emergency Bulkhead: 1E [0E+] Skill, Retain, Exhaust. Gain Block equal to 2 times your Torque (does not consume Torque).
public sealed class EmergencyBulkhead : EngineerCardModel, ITorqueExemptCard
{
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain, CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(0m),
        new CalculationExtraVar(2m),
        new CalculatedBlockVar(ValueProp.Unpowered).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetTorqueAmount(card.Owner?.Creature))
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public EmergencyBulkhead() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        decimal amt = DynamicVars.CalculatedBlock.Calculate(cardPlay.Target);
        if (amt > 0m)
        {
            await CreatureCmd.GainBlock(Owner.Creature, amt, ValueProp.Unpowered, cardPlay);
        }
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// 16. Retrofit: 1E [0E+] Skill, Exhaust. Choose a card in your Hand. It gains Replay 1 this combat.
public sealed class Retrofit : EngineerCardModel
{
    public override bool CanBeGeneratedInCombat => false;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.ReplayStatic) };
    public Retrofit() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            picked.BaseReplayCount++;
        }
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// 17. Supply Drop (MultiplayerOnly): 2E Skill, Exhaust. ALL players draw 2 [3] cards and Upgrade ALL cards in their Hand.
public sealed class SupplyDrop : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(2) };
    public SupplyDrop() : base(2, CardType.Skill, CardRarity.Rare, TargetType.AllAllies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        foreach (Creature ally in CombatState.PlayerCreatures.Where(c => c.IsAlive).ToList())
        {
            if (ally.Player == null) continue;
            for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
            {
                await CardPileCmd.Draw(choiceContext, ally.Player);
            }
            EngineerHooks.UpgradeAllCardsInHand(ally.Player, exclude: this);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// === RARE POWERS (10) ===

// 18. Clockwork Form: 3E Power, Ethereal (loses Ethereal on Upgrade). Whenever you play a card, Upgrade a random card in your Hand and gain 1 Torque.
public sealed class ClockworkForm : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Ethereal };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<ClockworkFormPower>(1m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public ClockworkForm() : base(3, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.TriggerAnim(Owner.Creature, "PowerUp", Owner.Character.PowerUpAnimDelay);
        await PowerCmd.Apply<ClockworkFormPower>(choiceContext, Owner.Creature, DynamicVars["ClockworkFormPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Ethereal);
}

// 19. Overclock Engine: 2E [1E+] Power. Whenever you Upgrade a card during combat, draw 1 card.
public sealed class OverclockEngine : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<OverclockEnginePower>(1m) };
    public OverclockEngine() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<OverclockEnginePower>(choiceContext, Owner.Creature, DynamicVars["OverclockEnginePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// 20. Mainspring: 2E Power. At the end of your turn, gain 2 [3] Torque for each card Retained in your Hand.
public sealed class Mainspring : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<MainspringPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromKeyword(CardKeyword.Retain)
    };
    public Mainspring() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<MainspringPower>(choiceContext, Owner.Creature, DynamicVars["MainspringPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["MainspringPower"].UpgradeValueBy(1m);
}

// 21. Iron Fortress: 2E Power. Gain 3 [5] Plating. Whenever you Upgrade a card during combat, gain 1 Plating.
public sealed class IronFortress : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<PlatingPower>(3m),
        new PowerVar<IronFortressPower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<PlatingPower>() };
    public IronFortress() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<PlatingPower>(choiceContext, Owner.Creature, DynamicVars["PlatingPower"].BaseValue, Owner.Creature, this);
        await PowerCmd.Apply<IronFortressPower>(choiceContext, Owner.Creature, DynamicVars["IronFortressPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["PlatingPower"].UpgradeValueBy(2m);
}

// 22. Production Surge: 2E Power. Whenever you create a card in combat, Upgrade it and gain 2 [3] Block.
public sealed class ProductionSurge : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<ProductionSurgePower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };
    public ProductionSurge() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<ProductionSurgePower>(choiceContext, Owner.Creature, DynamicVars["ProductionSurgePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["ProductionSurgePower"].UpgradeValueBy(1m);
}

// 23. Turbine: 2E Power. Every 6 [5] cards you play, gain [E] and draw 1 card.
public sealed class Turbine : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(6),
        new EnergyVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.ForEnergy(this) };
    public Turbine() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        TurbinePower? p = await PowerCmd.Apply<TurbinePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
        if (p != null)
        {
            p.Threshold = Math.Min(p.Threshold, DynamicVars.Cards.IntValue);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(-1m);
}

// 24. Scrapyard: 2E Power. Whenever a card is Exhausted, deal 4 [6] damage to a random enemy and gain 2 [3] Block.
public sealed class Scrapyard : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(4m, ValueProp.Unpowered),
        new BlockVar(2m, ValueProp.Unpowered)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.Static(StaticHoverTip.Block)
    };
    public Scrapyard() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool hadPower = Owner.Creature.HasPower<ScrapyardPower>();
        ScrapyardPower? p = await PowerCmd.Apply<ScrapyardPower>(choiceContext, Owner.Creature, DynamicVars.Damage.BaseValue, Owner.Creature, this);
        if (p != null)
        {
            p.BlockAmount = hadPower ? p.BlockAmount + DynamicVars.Block.IntValue : DynamicVars.Block.IntValue;
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars.Block.UpgradeValueBy(1m);
    }
}

// 25. Patent Pending: 1E Power (Innate on Upgrade). At the start of your turn, add a random Upgraded Engineer card into your Hand. It costs 1 less [E] this turn.
public sealed class PatentPending : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<PatentPendingPower>(1m) };
    public PatentPending() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<PatentPendingPower>(choiceContext, Owner.Creature, DynamicVars["PatentPendingPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Innate);
}

// 26. Governor: 1E Power. At the start of your turn, reduce the cost of the highest-cost card in your Hand by 1 [2] this turn.
public sealed class Governor : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<GovernorPower>(1m) };
    public Governor() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<GovernorPower>(choiceContext, Owner.Creature, DynamicVars["GovernorPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["GovernorPower"].UpgradeValueBy(1m);
}

// 27. Master Assembly (MultiplayerOnly): 2E Power. Whenever ANY player plays an Upgraded card, ALL players gain 2 [3] Torque.
public sealed class MasterAssembly : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<MasterAssemblyPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public MasterAssembly() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<MasterAssemblyPower>(choiceContext, Owner.Creature, DynamicVars["MasterAssemblyPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["MasterAssemblyPower"].UpgradeValueBy(1m);
}
