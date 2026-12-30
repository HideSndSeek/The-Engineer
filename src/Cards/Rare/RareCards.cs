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

// 1. Wrecking Ball (REDESIGNED): 3E Attack. Deal 24 [32] damage. Costs 1 less [E] for every 4 Torque you have.
public sealed class WreckingBall : EngineerCardModel
{
    protected override bool ShouldGlowGoldInternal => EngineerHooks.GetTorqueAmount(Owner?.Creature) >= 4;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(24m, ValueProp.Move),
        new DynamicVar("TorqueStep", 4m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public WreckingBall() : base(3, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (card != this || Owner == null)
        {
            modifiedCost = originalCost;
            return false;
        }
        int discount = EngineerHooks.GetTorqueAmount(Owner.Creature) / DynamicVars["TorqueStep"].IntValue;
        modifiedCost = Math.Max(0m, originalCost - discount);
        return true;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayHeavyCrusherImpact(new[] { cardPlay.Target }, mega: true);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(8m);
}

// 2. Hydraulic Press (REDESIGNED): 2E Attack. Deal 14 [18] damage. Gain 6 [9] Block (+2 per Torque spent) and Upgrade 1 [2] random card(s) in your Hand.
public sealed class HydraulicPress : EngineerCardModel
{
    protected override bool ShouldGlowGoldInternal => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(14m, ValueProp.Move),
        new CalculationBaseVar(6m),
        new CalculationExtraVar(2m),
        new CalculatedBlockVar(ValueProp.Unpowered).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetTorqueAmount(card.Owner?.Creature)),
        new DynamicVar("Upgrades", 1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.Static(StaticHoverTip.Block)
    };
    public HydraulicPress() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        decimal blk = DynamicVars.CalculatedBlock.Calculate(cardPlay.Target);
        EngineerCardVfx.PlayHeavyCrusherImpact(new[] { cardPlay.Target }, mega: true);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        if (blk > 0m)
        {
            await CreatureCmd.GainBlock(Owner.Creature, blk, ValueProp.Unpowered, null);
        }
        await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, Owner, DynamicVars["Upgrades"].IntValue, exclude: this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4m);
        DynamicVars.CalculationBase.UpgradeValueBy(3m);
        DynamicVars["Upgrades"].UpgradeValueBy(1m);
    }
}

// 3. Prototype Cannon (ENHANCED): 2E Attack. Infinitely-upgradable via Cogs played while in Hand; evolves title & gains Retain at +3 (Refined)!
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
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[] { HoverTipFactory.FromKeyword(CardKeyword.Retain) });
    public PrototypeCannon() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is Cog && cardPlay.Card.Owner == Owner && Pile?.Type == PileType.Hand && IsUpgradable)
        {
            await EngineerHooks.UpgradeCardAsync(choiceContext, this);
        }
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayThermalBeam(Owner.Creature, new[] { cardPlay.Target }, wide: CurrentUpgradeLevel >= 3);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3 + CurrentUpgradeLevel);
        if (CurrentUpgradeLevel >= 3)
        {
            AddKeyword(CardKeyword.Retain);
        }
    }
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
        EngineerCardVfx.PlayCrescentSlash(cardPlay.Target, surgical: true);
        await DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.ExtraDamage.UpgradeValueBy(1m);
    }
}

// 5. Demolish (REDESIGNED): 2E Attack, Exhaust. Remove ALL enemies' Block and deal 14 [18] damage to ALL enemies.
// For each enemy whose Block was broken or who is killed, gain 4 [6] Torque and add 1 Cog into your Hand.
public sealed class Demolish : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(14m, ValueProp.Move),
        new PowerVar<TorquePower>(4m),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[]
        {
            HoverTipFactory.FromPower<TorquePower>(),
            HoverTipFactory.Static(StaticHoverTip.Block)
        });
    public Demolish() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (CombatState == null) return;
        var enemies = CombatState.HittableEnemies.ToList();
        var brokenSet = new HashSet<Creature>();
        foreach (Creature enemy in enemies)
        {
            if (enemy.Block > 0)
            {
                brokenSet.Add(enemy);
                await CreatureCmd.LoseBlock(choiceContext, enemy, enemy.Block, Owner.Creature);
            }
        }
        EngineerCardVfx.PlayHeavyCrusherImpact(enemies, mega: true);
        AttackCommand cmd = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        foreach (var r in cmd.Results.SelectMany(x => x))
        {
            if (r.WasTargetKilled && r.Receiver != null)
            {
                brokenSet.Add(r.Receiver);
            }
        }
        int triggers = brokenSet.Count;
        if (triggers > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, triggers * DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
            await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, triggers * DynamicVars.Cards.IntValue);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4m);
        DynamicVars["TorquePower"].UpgradeValueBy(2m);
    }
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
        EngineerCardVfx.PlayShrapnelBarrage(Owner.Creature, new[] { cardPlay.Target });
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(hits)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 7. Gyro Slash (REDESIGNED): 1E Attack. Deal 6 [9] damage to ALL enemies. When this consumes Torque, regain half of the Torque spent (rounded up).
public sealed class GyroSlash : EngineerCardModel
{
    protected override bool ShouldGlowGoldInternal => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(6m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public GyroSlash() : base(1, CardType.Attack, CardRarity.Rare, TargetType.AllEnemies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int torque = EngineerHooks.GetTorqueAmount(Owner.Creature);
        bool willConsume = EngineerHooks.WillConsumeTorque(Owner.Creature);
        if (CombatState != null)
        {
            EngineerCardVfx.PlayGyroSawSweep(Owner.Creature, CombatState.HittableEnemies);
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
                .TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        }
        if (torque > 0 && willConsume)
        {
            int refund = (torque + 1) / 2;
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, refund, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

// 8. Siege Engine (ENHANCED): 5E Attack. Deal 26 [34] damage. Costs 1 less [E] for each card Upgraded this combat. If played at 0 [E], hits ALL enemies!
public sealed class SiegeEngine : EngineerCardModel
{
    private bool IsFreeNow => Owner != null && CombatState != null &&
        EnergyCost.GetWithModifiers(CostModifiers.All) == 0;

    protected override bool ShouldGlowGoldInternal => IsFreeNow;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(26m, ValueProp.Move) };
    public SiegeEngine() : base(5, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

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
        bool playedAtZero = cardPlay.Resources.EnergyValue == 0;
        if (playedAtZero && CombatState != null)
        {
            EngineerCardVfx.PlayThermalBeam(Owner.Creature, CombatState.HittableEnemies, wide: true);
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        }
        else
        {
            EngineerCardVfx.PlayThermalBeam(Owner.Creature, new[] { cardPlay.Target }, wide: true);
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(8m);
}

// 9. Thermal Lance (REDESIGNED): 2E Attack. Deal 12 [16] damage. If this consumed Torque, apply 1 [2] Vulnerable and deal damage equal to the Torque spent to ALL enemies.
public sealed class ThermalLance : EngineerCardModel
{
    protected override bool ShouldGlowGoldInternal => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(12m, ValueProp.Move),
        new PowerVar<VulnerablePower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromPower<VulnerablePower>()
    };
    public ThermalLance() : base(2, CardType.Attack, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        int torque = EngineerHooks.GetTorqueAmount(Owner.Creature);
        var beamTargets = (torque > 0 && CombatState != null) ? CombatState.HittableEnemies : (IEnumerable<Creature>)new[] { cardPlay.Target };
        EngineerCardVfx.PlayThermalBeam(Owner.Creature, beamTargets, wide: torque > 0);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        if (torque > 0)
        {
            await PowerCmd.Apply<VulnerablePower>(choiceContext, cardPlay.Target, DynamicVars.Vulnerable.BaseValue, Owner.Creature, this);
            if (CombatState != null && CombatState.HittableEnemies.Any())
            {
                await CreatureCmd.Damage(choiceContext, CombatState.HittableEnemies.ToList(), torque, ValueProp.Unpowered, Owner.Creature);
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(4m);
        DynamicVars.Vulnerable.UpgradeValueBy(1m);
    }
}

// === RARE SKILLS (8) ===

// 10. Prototype Vault (REDESIGNED): 2E Skill, Retain, Exhaust. Gain 12 [16] Block + 4 [6] for each card Upgraded this combat.
public sealed class PrototypeVault : EngineerCardModel
{
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain, CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(12m),
        new CalculationExtraVar(4m),
        new CalculatedBlockVar(ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetUpgradesThisCombat(card.CombatState, card.Owner))
    };
    public PrototypeVault() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        decimal blk = DynamicVars.CalculatedBlock.Calculate(cardPlay.Target);
        EngineerCardVfx.PlayHexAegisShield(Owner.Creature, mega: true);
        await CreatureCmd.GainBlock(Owner.Creature, blk, ValueProp.Move, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(4m);
        DynamicVars.CalculationExtra.UpgradeValueBy(2m);
    }
}

// 11. Master Blueprint (REDESIGNED): 2E [1E+] Skill, Exhaust. Upgrade ALL cards in your Hand. Gain 2 [3] Torque for each Upgraded card in your Hand and draw 1 card.
public sealed class MasterBlueprint : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public MasterBlueprint() : base(2, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        EngineerCardVfx.PlayOverclockSurge(Owner.Creature);
        // Snapshot the cards currently in Hand before any Overclock Engine draws triggered by upgrading!
        var initialHand = PileType.Hand.GetPile(Owner).Cards.Where(c => c != this).ToList();
        await EngineerHooks.UpgradeAllCardsInHandAsync(choiceContext, Owner, exclude: this);
        int upgInHand = initialHand.Count(c => c.IsUpgraded && c.Pile?.Type == PileType.Hand);
        if (upgInHand > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, upgInHand * DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 12. Reverse Engineer (REDESIGNED): 1E Skill, Exhaust, AnyEnemy. If the enemy intends to Attack, apply 2 [3] Weak and gain 6 [9] Torque; otherwise, apply 2 [3] Vulnerable and Upgrade ALL cards in your Hand.
public sealed class ReverseEngineer : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<WeakPower>(2m),
        new PowerVar<VulnerablePower>(2m),
        new PowerVar<TorquePower>(6m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<WeakPower>(),
        HoverTipFactory.FromPower<VulnerablePower>(),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public ReverseEngineer() : base(1, CardType.Skill, CardRarity.Rare, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        if (EngineerHooks.DoesEnemyIntendAttack(cardPlay.Target))
        {
            await PowerCmd.Apply<WeakPower>(choiceContext, cardPlay.Target, DynamicVars.Weak.BaseValue, Owner.Creature, this);
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
        else
        {
            await PowerCmd.Apply<VulnerablePower>(choiceContext, cardPlay.Target, DynamicVars.Vulnerable.BaseValue, Owner.Creature, this);
            await EngineerHooks.UpgradeAllCardsInHandAsync(choiceContext, Owner, exclude: this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Weak.UpgradeValueBy(1m);
        DynamicVars.Vulnerable.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(3m);
    }
}

// 13. Overdrive (REDESIGNED): 1E [0E+] Skill, Exhaust. Gain 3 [4] Torque. For the rest of this turn, Torque is not consumed when used. Add a Burn into your Discard Pile.
public sealed class Overdrive : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromCard<Burn>()
    };
    public Overdrive() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        EngineerCardVfx.PlayOverclockSurge(Owner.Creature);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        await PowerCmd.Apply<OverdrivePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
        if (CombatState != null)
        {
            CardModel burn = CombatState.CreateCard<Burn>(Owner);
            await CardPileCmd.AddGeneratedCardToCombat(burn, PileType.Discard, Owner);
        }
    }

    protected override void OnUpgrade()
    {
        EnergyCost.UpgradeBy(-1);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 14. Clockwork Reset (REDESIGNED): 1E Skill, Exhaust. Return up to 4 [6] Cogs from your Exhaust Pile into your Hand Upgraded.
public sealed class ClockworkReset : EngineerCardModel
{
    protected override bool ShouldGlowGoldInternal => EngineerHooks.GetCogsInExhaustPile(Owner) > 0;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(4)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.FromKeyword(CardKeyword.Exhaust) });
    public ClockworkReset() : base(1, CardType.Skill, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var exhaustedCogs = PileType.Exhaust.GetPile(Owner).Cards.Where(c => c is Cog).Take(DynamicVars.Cards.IntValue).ToList();
        foreach (CardModel cog in exhaustedCogs)
        {
            await CardPileCmd.Add(cog, PileType.Hand);
            if (cog.IsUpgradable)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, cog);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(2m);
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
            EngineerCardVfx.PlayHexAegisShield(Owner.Creature, mega: amt >= 16m);
            await CreatureCmd.GainBlock(Owner.Creature, amt, ValueProp.Unpowered, cardPlay);
        }
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// 16. Retrofit (ENHANCED): 1E [0E+] Skill, Exhaust. Choose a card in your Hand. Upgrade it and grant it Replay 1 this combat.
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
            if (picked.IsUpgradable)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
            }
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
        if (CombatState == null) return;
        foreach (Creature ally in CombatState.PlayerCreatures.Where(c => c.IsAlive).ToList())
        {
            if (ally.Player == null) continue;
            await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, ally.Player);
            await EngineerHooks.UpgradeAllCardsInHandAsync(choiceContext, ally.Player, exclude: this);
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
        EngineerCardVfx.PlayCelestialMandala(Owner.Creature, grand: true);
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
        EngineerCardVfx.PlayOverclockSurge(Owner.Creature);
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
        EngineerCardVfx.PlayHexAegisShield(Owner.Creature, mega: true);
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

// 23. Turbine (REDESIGNED): 2E Power. Whenever you spend 6 [4] or more Torque on a single card, gain [E] and draw 1 card.
public sealed class Turbine : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DynamicVar("Threshold", 6m),
        new EnergyVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.ForEnergy(this)
    };
    public Turbine() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        TurbinePower? p = await PowerCmd.Apply<TurbinePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
        if (p != null)
        {
            p.SetThreshold(Math.Min(p.Threshold, DynamicVars["Threshold"].IntValue));
        }
    }

    protected override void OnUpgrade() => DynamicVars["Threshold"].UpgradeValueBy(-2m);
}

// 24. Scrapyard (REDESIGNED): 2E Power. Whenever a non-Cog card is Exhausted, add 1 [2] Upgraded Cog(s) into your Hand. Whenever a Cog is Exhausted, deal 4 [6] damage to ALL enemies.
public sealed class Scrapyard : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(1),
        new DamageVar(4m, ValueProp.Unpowered)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.FromKeyword(CardKeyword.Exhaust) });
    public Scrapyard() : base(2, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        bool hadPower = Owner.Creature.HasPower<ScrapyardPower>();
        ScrapyardPower? p = await PowerCmd.Apply<ScrapyardPower>(choiceContext, Owner.Creature, DynamicVars.Damage.BaseValue, Owner.Creature, this);
        if (p != null)
        {
            p.CogCount = hadPower ? p.CogCount + DynamicVars.Cards.IntValue : DynamicVars.Cards.IntValue;
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars.Damage.UpgradeValueBy(2m);
    }
}

// 25. Patent Pending (REDESIGNED): 1E Power (Innate on Upgrade). The first time you play an Upgraded card each turn, gain [E] and add 1 Upgraded Cog into your Hand.
public sealed class PatentPending : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(1),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.ForEnergy(this) });
    public PatentPending() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<PatentPendingPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
    }

    protected override void OnUpgrade() => AddKeyword(CardKeyword.Innate);
}

// 26. Governor (REDESIGNED): 1E Power. At the end of your turn, convert each unspent [E] into 3 [5] Torque.
public sealed class Governor : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<GovernorPower>(3m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.ForEnergy(this),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public Governor() : base(1, CardType.Power, CardRarity.Rare, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<GovernorPower>(choiceContext, Owner.Creature, DynamicVars["GovernorPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["GovernorPower"].UpgradeValueBy(2m);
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
