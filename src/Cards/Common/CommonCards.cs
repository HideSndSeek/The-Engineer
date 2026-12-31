using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Cards.Common;

// 1. Wrench Toss: 1E Attack. Deal 7 [9] damage. Gain 2 [3] Torque.
public sealed class WrenchToss : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(7m, ValueProp.Move),
        new PowerVar<TorquePower>(2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public WrenchToss() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 2. Twin Piston (REDESIGNED): 1E Attack. Deal 5 [7] damage. If you have Torque, hit twice!
public sealed class TwinPiston : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public TwinPiston() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        int hits = EngineerHooks.GetTorqueAmount(Owner.Creature) > 0 ? 2 : 1;
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(hits)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 3. Prototype Bolt (REDESIGNED): 1E Attack. Deal 6 [8] damage. Whenever you Upgrade a card in combat, increase this card's damage by 2 [3] this combat.
public sealed class PrototypeBolt : EngineerCardModel, IEngineerUpgradeListener
{
    private decimal _extraDamageFromUpgrades;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(6m, ValueProp.Move),
        new DynamicVar("Increase", 2m)
    };
    public PrototypeBolt() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    public Task OnEngineerCardUpgradedInCombat(PlayerChoiceContext choiceContext, Player owner, CardModel upgradedCard)
    {
        if (owner == Owner)
        {
            decimal inc = DynamicVars["Increase"].BaseValue;
            DynamicVars.Damage.BaseValue += inc;
            _extraDamageFromUpgrades += inc;
        }
        return Task.CompletedTask;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars.Damage.BaseValue += _extraDamageFromUpgrades;
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["Increase"].UpgradeValueBy(1m);
    }
}

// 4. Shrapnel Blast (REDESIGNED): 1E Attack. Deal 6 [8] damage to ALL enemies. Add 1 Cog into your Discard Pile for each enemy hit.
public sealed class ShrapnelBlast : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(6m, ValueProp.Move),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public ShrapnelBlast() : base(1, CardType.Attack, CardRarity.Common, TargetType.AllEnemies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int hitCount = 0;
        if (CombatState != null)
        {
            var cmd = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
            hitCount = cmd.Results.SelectMany(r => r).Select(r => r.Receiver).Where(r => r != null).Distinct().Count();
        }
        if (hitCount > 0)
        {
            await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Discard, hitCount * DynamicVars.Cards.IntValue);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 5. Fine Tune (STREAMLINED): 1E Attack. Deal 7 [10] damage. Upgrade a card in your Hand.
public sealed class FineTune : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(7m, ValueProp.Move)
    };
    public FineTune() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
        if (PileType.Hand.GetPile(Owner).Cards.Any(c => c != this && c.IsUpgradable))
        {
            CardModel? picked = await CardSelectCmd.FromHandForUpgrade(choiceContext, Owner, this);
            if (picked != null)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

// 6. Hammer Down (REDESIGNED): 2E Attack. Deal 11 [14] damage. If this consumed Torque, apply 2 [3] Vulnerable and regain 2 [3] Torque.
public sealed class HammerDown : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(11m, ValueProp.Move),
        new PowerVar<VulnerablePower>(2m),
        new PowerVar<TorquePower>(2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromPower<VulnerablePower>()
    };
    public HammerDown() : base(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        bool willConsume = EngineerHooks.WillConsumeTorque(Owner.Creature);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        int usedTorque = EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay);
        if (usedTorque > 0)
        {
            if (cardPlay.Target.IsAlive)
            {
                await PowerCmd.Apply<VulnerablePower>(choiceContext, cardPlay.Target, DynamicVars.Vulnerable.BaseValue, Owner.Creature, this);
            }
            if (willConsume)
            {
                await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars.Vulnerable.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 7. Scrap Shot (ORIGINAL): 0E Attack. Deal 5 [7] damage. If you have Exhausted a card this turn, gain 2 [3] Torque.
public sealed class ScrapShot : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.HasExhaustedCardThisTurn(CombatState, Owner);
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move),
        new PowerVar<TorquePower>(2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public ScrapShot() : base(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        bool exhaustedThisTurn = EngineerHooks.HasExhaustedCardThisTurn(CombatState, Owner);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
        if (exhaustedThisTurn)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 8. Gear Grind: 1E Attack. Deal 5 [7] damage + 2 [3] per Upgraded card in your Hand.
public sealed class GearGrind : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(5m),
        new ExtraDamageVar(2m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetUpgradedCardsInHand(EngineerHooks.GetSafeOwner(card), exclude: card))
    };
    public GearGrind() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.ExtraDamage.UpgradeValueBy(1m);
    }
}

// 9. Spark Plug: 0E Attack. Deal 3 [5] damage. If this consumed Torque, draw 1 card.
public sealed class SparkPlug : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(3m, ValueProp.Move),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public SparkPlug() : base(0, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        if (EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay) > 0)
        {
            await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 10. Heavy Wrench (REDESIGNED): 2E Attack. Deal 14 [18] damage. If this consumes Torque, also gain Block equal to the Torque spent.
public sealed class HeavyWrench : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(14m, ValueProp.Move)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.Static(StaticHoverTip.Block)
    };
    public HeavyWrench() : base(2, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        int usedTorque = EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay);
        if (usedTorque > 0)
        {
            await CreatureCmd.GainBlock(Owner.Creature, usedTorque, ValueProp.Unpowered, null);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);
}

// 11. Quick Patch (REDESIGNED): 1E Attack. Deal 5 [7] damage. Gain 3 [4] Block + 2 [3] per other Upgraded card in your Hand.
public sealed class QuickPatch : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move),
        new CalculationBaseVar(3m),
        new CalculationExtraVar(2m),
        new CalculatedBlockVar(ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetUpgradedCardsInHand(EngineerHooks.GetSafeOwner(card), exclude: card))
    };
    public QuickPatch() : base(1, CardType.Attack, CardRarity.Common, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        decimal blk = DynamicVars.CalculatedBlock.Calculate(cardPlay.Target);
        await CreatureCmd.GainBlock(Owner.Creature, blk, ValueProp.Move, cardPlay);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars.CalculationBase.UpgradeValueBy(1m);
        DynamicVars.CalculationExtra.UpgradeValueBy(1m);
    }
}

// 12. Iron Plating (REDESIGNED): 1E Skill. Gain 7 [9] Block. If you played a Cog this turn, gain 4 [6] additional Block.
public sealed class IronPlating : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.HasPlayedCogThisTurn(CombatState, Owner);
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(7m, ValueProp.Move),
        new DynamicVar("BonusBlock", 4m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public IronPlating() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool playedCog = EngineerHooks.HasPlayedCogThisTurn(CombatState, Owner);
        decimal baseBlock = DynamicVars.Block.BaseValue + (playedCog ? DynamicVars["BonusBlock"].BaseValue : 0m);
        await CreatureCmd.GainBlock(Owner.Creature, baseBlock, ValueProp.Move, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["BonusBlock"].UpgradeValueBy(2m);
    }
}

// 13. Wind Up (REDESIGNED): 1E Skill. Gain 2 [3] Torque, plus 1 [2] additional Torque for each card played this turn.
public sealed class WindUp : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetCardsPlayedThisTurn(CombatState, Owner) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(2m),
        new CalculationExtraVar(1m),
        new CalculatedVar("CalculatedTorque").WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetCardsPlayedThisTurn(card.CombatState, EngineerHooks.GetSafeOwner(card)))
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public WindUp() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        decimal torque = ((CalculatedVar)DynamicVars["CalculatedTorque"]).Calculate(cardPlay.Target);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, torque, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(1m);
        DynamicVars.CalculationExtra.UpgradeValueBy(1m);
    }
}

// 14. Spare Parts: 1E Skill. Add 2 [3] Cogs into your Hand.
public sealed class SpareParts : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(2) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public SpareParts() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue);
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// 15. Drafting: 1E Skill. Draw 2 cards. Upgrade 1 [2] random card(s) in your Hand.
public sealed class Drafting : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(2),
        new DynamicVar("Upgrades", 1m)
    };
    public Drafting() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
        await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, Owner, DynamicVars["Upgrades"].IntValue, exclude: this);
    }

    protected override void OnUpgrade() => DynamicVars["Upgrades"].UpgradeValueBy(1m);
}

// 16. Safety Valve (REDESIGNED): 1E Skill. Gain 6 [9] Block. If this consumed Torque, apply 1 [2] Weak to ALL enemies and add 1 Cog into your Hand.
public sealed class SafetyValve : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new PowerVar<WeakPower>(1m),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[]
        {
            HoverTipFactory.FromPower<TorquePower>(),
            HoverTipFactory.FromPower<WeakPower>()
        });
    public SafetyValve() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        if (EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay) > 0 && CombatState != null)
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, CombatState.HittableEnemies.ToList(), DynamicVars.Weak.BaseValue, Owner.Creature, this);
            await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3m);
        DynamicVars.Weak.UpgradeValueBy(1m);
    }
}

// 17. Clamp (REDESIGNED): 1E Skill. Gain 6 [8] Block. Choose a card in your Hand: Retain it this turn and Upgrade it.
public sealed class Clamp : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new BlockVar(6m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromKeyword(CardKeyword.Retain) };
    public Clamp() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            CardCmd.ApplySingleTurnRetain(picked);
            if (picked.IsUpgradable)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(2m);
}

// 18. Oil Slick: 0E Skill. Gain 3 [4] Block. Gain 1 [2] Torque.
public sealed class OilSlick : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(3m, ValueProp.Move),
        new PowerVar<TorquePower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public OilSlick() : base(0, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 19. Salvage (REDESIGNED): 1E Skill. Draw 1 card. Exhaust up to 1 [2] card(s) from your Discard Pile. Gain 5 Block for each card Exhausted.
public sealed class Salvage : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(1),
        new DynamicVar("ExhaustCount", 1m),
        new BlockVar(5m, ValueProp.Move)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust)
    };
    public Salvage() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
        var discardCards = PileType.Discard.GetPile(Owner).Cards.ToList();
        if (discardCards.Count == 0)
        {
            return;
        }
        int maxSelect = Math.Min(DynamicVars["ExhaustCount"].IntValue, discardCards.Count);
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 0, maxSelect);
        var picked = (await CardSelectCmd.FromSimpleGrid(choiceContext, discardCards, Owner, prefs)).ToList();
        int exhausted = 0;
        foreach (CardModel card in picked)
        {
            if (card.Pile?.Type != PileType.Discard) continue;
            if (await CardCmd.Exhaust(choiceContext, card) != null)
            {
                exhausted++;
            }
        }
        for (int i = 0; i < exhausted; i++)
        {
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars["ExhaustCount"].UpgradeValueBy(1m);
    }
}

// 20. Spring-Load: 1E Skill. Gain 3 [5] Torque. Next turn, gain [E].
public sealed class SpringLoad : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(3m),
        new EnergyVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.ForEnergy(this)
    };
    public SpringLoad() : base(1, CardType.Skill, CardRarity.Common, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        await PowerCmd.Apply<EnergyNextTurnPower>(choiceContext, Owner.Creature, DynamicVars.Energy.BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["TorquePower"].UpgradeValueBy(2m);
}
