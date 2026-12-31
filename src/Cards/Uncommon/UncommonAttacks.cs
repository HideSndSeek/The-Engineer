using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Commands.Builders;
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

namespace TheEngineer.Cards.Uncommon;

// 1. Prototype Drill (REDESIGNED): 1E Attack. Deal 3 [4] damage 3 times. Gain 1 Torque for each hit that deals unblocked damage.
public sealed class PrototypeDrill : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(3m, ValueProp.Move),
        new HitCountVar(3),
        new PowerVar<TorquePower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public PrototypeDrill() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        AttackCommand cmd = await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(DynamicVars.HitCount.IntValue)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        int unblockedHits = cmd.Results.SelectMany(r => r).Count(r => r.UnblockedDamage > 0m);
        if (unblockedHits > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, unblockedHits * DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(1m);
}

// 2. Steam Vent: 1E Attack. Deal 7 [10] damage to ALL enemies. If this consumed Torque, apply 1 [2] Weak to ALL enemies.
public sealed class SteamVent : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(7m, ValueProp.Move),
        new PowerVar<WeakPower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromPower<WeakPower>()
    };
    public SteamVent() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (CombatState != null)
        {
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
                .TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
            if (EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay) > 0)
            {
                await PowerCmd.Apply<WeakPower>(choiceContext, CombatState.HittableEnemies.ToList(), DynamicVars.Weak.BaseValue, Owner.Creature, this);
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars.Weak.UpgradeValueBy(1m);
    }
}

// 3. Jackhammer (REDESIGNED): 2E Attack. Deal 5 [7] damage 3 times. Add 1 Cog into your Hand, plus 1 more for every 3 Torque spent on this attack.
public sealed class Jackhammer : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) >= 3;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(5m, ValueProp.Move),
        new HitCountVar(3),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[] { HoverTipFactory.FromPower<TorquePower>() });
    public Jackhammer() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayHeavyCrusherImpact(new[] { cardPlay.Target }, mega: false);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(DynamicVars.HitCount.IntValue)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
        int usedTorque = EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay);
        int cogs = DynamicVars.Cards.IntValue + (usedTorque / 3);
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, cogs);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 4. Precision Cut (ENHANCED): 1E Attack. Deal 7 [10] damage. If you played an Upgraded card this turn, gain [E] and add 1 Upgraded Cog into your Hand.
public sealed class PrecisionCut : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.HasPlayedUpgradedCardThisTurn(CombatState, Owner);
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(7m, ValueProp.Move),
        new EnergyVar(1),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.ForEnergy(this) });
    public PrecisionCut() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        bool bonus = EngineerHooks.HasPlayedUpgradedCardThisTurn(CombatState, Owner);
        EngineerCardVfx.PlayCrescentSlash(cardPlay.Target, surgical: true);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        if (bonus)
        {
            await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
            await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue, upgraded: true);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

// 5. Counterweight (REDESIGNED): 2E Attack. Gain 7 [10] Block. Deal 7 [10] damage. If this consumed Torque, the next card you play this turn costs 0.
public sealed class Counterweight : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(7m, ValueProp.Move),
        new DamageVar(7m, ValueProp.Move)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };
    public Counterweight() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        if (EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay) > 0)
        {
            await PowerCmd.Apply<CounterweightPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3m);
        DynamicVars.Damage.UpgradeValueBy(3m);
    }
}

// 6. Scrap Cannon (REDESIGNED): 1E Attack. Deal 6 [8] damage + 3 [4] for each Cog played this combat.
public sealed class ScrapCannon : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CalculationBaseVar(6m),
        new ExtraDamageVar(3m),
        new CalculatedDamageVar(ValueProp.Move).WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetCogsPlayedThisCombat(card.CombatState, EngineerHooks.GetSafeOwner(card)))
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public ScrapCannon() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayShrapnelBarrage(Owner.Creature, new[] { cardPlay.Target });
        await DamageCmd.Attack(DynamicVars.CalculatedDamage).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.CalculationBase.UpgradeValueBy(2m);
        DynamicVars.ExtraDamage.UpgradeValueBy(1m);
    }
}

// 7. Discharge (ENHANCED): 1E Attack. Deal 6 [8] damage. Torque affects this card 2 [3] times, and arcs half the Torque bonus damage to ALL other enemies.
public sealed class Discharge : EngineerCardModel, ITorqueMultiplier
{
    public int TorqueMultiplier => DynamicVars["Multiplier"].IntValue;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(6m, ValueProp.Move),
        new DynamicVar("Multiplier", 2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Discharge() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        int previewTorque = EngineerHooks.GetTorqueAmount(Owner.Creature);
        var othersForVfx = CombatState != null ? CombatState.HittableEnemies.Where(e => e != cardPlay.Target) : Enumerable.Empty<Creature>();
        EngineerCardVfx.PlayTeslaDischarge(Owner.Creature, cardPlay.Target, previewTorque > 0 ? othersForVfx : Enumerable.Empty<Creature>());
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
        int usedTorque = EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay);
        if (usedTorque > 0 && CombatState != null)
        {
            int splash = (usedTorque * TorqueMultiplier) / 2;
            var others = CombatState.HittableEnemies.Where(e => e != cardPlay.Target).ToList();
            if (others.Count > 0 && splash > 0)
            {
                await CreatureCmd.Damage(choiceContext, others, splash, ValueProp.Unpowered, Owner.Creature);
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(2m);
        DynamicVars["Multiplier"].UpgradeValueBy(1m);
    }
}

// 8. Overpressure: 2E Attack. Deal 10 [14] damage to ALL enemies. Costs 1 less [E] for each Upgraded card in your Hand.
public sealed class Overpressure : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(10m, ValueProp.Move) };
    public Overpressure() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    public override bool TryModifyEnergyCostInCombat(CardModel card, decimal originalCost, out decimal modifiedCost)
    {
        if (card != this || IsCanonical || Owner == null)
        {
            modifiedCost = originalCost;
            return false;
        }
        int upgCount = EngineerHooks.GetUpgradedCardsInHand(Owner, exclude: this);
        modifiedCost = Math.Max(0m, originalCost - upgCount);
        return true;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (CombatState != null)
        {
            EngineerCardVfx.PlayHeavyCrusherImpact(CombatState.HittableEnemies, mega: true);
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(4m);
}

// 9. Prototype Mortar (REDESIGNED): 2E Attack, Retain. Deal 9 [12] damage to ALL enemies. Whenever you spend Torque while this is in your Hand, increase its damage by 3 [4] this combat.
public sealed class PrototypeMortar : EngineerCardModel, IEngineerTorqueSpentListener
{
    private decimal _extraDamageFromTorque;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(9m, ValueProp.Move),
        new DynamicVar("Increase", 3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public PrototypeMortar() : base(2, CardType.Attack, CardRarity.Uncommon, TargetType.AllEnemies) { }

    public Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner == Owner && Pile?.Type == PileType.Hand)
        {
            decimal inc = DynamicVars["Increase"].BaseValue;
            DynamicVars.Damage.BaseValue += inc;
            _extraDamageFromTorque += inc;
        }
        return Task.CompletedTask;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars.Damage.BaseValue += _extraDamageFromTorque;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (CombatState != null)
        {
            EngineerCardVfx.PlayShrapnelBarrage(Owner.Creature, CombatState.HittableEnemies);
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).TargetingAllOpponents(CombatState).WithHitFx("vfx/vfx_heavy_blunt").Execute(choiceContext);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars["Increase"].UpgradeValueBy(1m);
    }
}

// 10. Rivet Gun: X-cost Attack. Deal 5 [7] damage X times. Add X Cogs into your Hand.
public sealed class RivetGun : EngineerCardModel
{
    protected override bool HasEnergyCostX => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(5m, ValueProp.Move) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public RivetGun() : base(0, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        int x = ResolveEnergyXValue();
        if (x > 0)
        {
            EngineerCardVfx.PlayShrapnelBarrage(Owner.Creature, new[] { cardPlay.Target });
            await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(x)
                .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
            await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, x);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(2m);
}

// 11. Rebound Wrench (REDESIGNED): 1E Attack. Deal 8 [11] damage. Return up to 1 [2] Cog(s) from your Exhaust Pile into your Hand Upgraded.
public sealed class ReboundWrench : EngineerCardModel
{
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetCogsInExhaustPile(Owner) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(8m, ValueProp.Move),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.FromKeyword(CardKeyword.Exhaust) });
    public ReboundWrench() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt").Execute(choiceContext);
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

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(3m);
        DynamicVars.Cards.UpgradeValueBy(1m);
    }
}

// 12. Chain Saw: 1E Attack. Deal 3 [4] damage. Hits an additional time for each Cog in your Exhaust Pile.
public sealed class ChainSaw : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(3m, ValueProp.Move),
        new CalculationBaseVar(1m),
        new CalculationExtraVar(1m),
        new CalculatedHitCountVar("CalculatedHits").WithMultiplier((CardModel card, Creature? _) => EngineerHooks.GetCogsInExhaustPile(EngineerHooks.GetSafeOwner(card)))
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public ChainSaw() : base(1, CardType.Attack, CardRarity.Uncommon, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        int hits = Math.Max(1, (int)((CalculatedVar)DynamicVars["CalculatedHits"]).Calculate(cardPlay.Target));
        EngineerCardVfx.PlayGyroSawSweep(Owner.Creature, new[] { cardPlay.Target });
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).WithHitCount(hits)
            .FromCard(this, cardPlay).Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_slash").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(1m);
}
