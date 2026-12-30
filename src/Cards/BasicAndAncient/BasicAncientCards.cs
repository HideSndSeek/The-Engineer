using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Cards.BasicAndAncient;

// === BASIC (4) ===

public sealed class StrikeEngineer : EngineerCardModel
{
    protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Strike };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new DamageVar(6m, ValueProp.Move) };

    public StrikeEngineer() : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt", null, "blunt_attack.mp3").Execute(choiceContext);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

public sealed class DefendEngineer : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override HashSet<CardTag> CanonicalTags => new HashSet<CardTag> { CardTag.Defend };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new BlockVar(5m, ValueProp.Move) };

    public DefendEngineer() : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(3m);
}

// Basic Attack #2 (Transcends into Titan Rivet via Archaic Tooth!)
public sealed class Rivet : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(6m, ValueProp.Move),
        new CardsVar(1)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();

    public Rivet() : base(1, CardType.Attack, CardRarity.Basic, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayTitanRivetSlam(cardPlay.Target, mega: false);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_attack_blunt", null, "blunt_attack.mp3").Execute(choiceContext);
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue);
    }

    protected override void OnUpgrade() => DynamicVars.Damage.UpgradeValueBy(3m);
}

// Basic Skill #2: Upgrade a card in your Hand. Gain 2 Torque. (Upgrades to 0 Energy!)
public sealed class Calibrate : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public Calibrate() : base(1, CardType.Skill, CardRarity.Basic, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardModel? picked = await CardSelectCmd.FromHandForUpgrade(choiceContext, Owner, this);
        if (picked != null)
        {
            await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
        }
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}

// === SIGNATURE TOKEN (1) ===

// Cog: 0E Retain, Exhaust. Gain 2 [3] Torque.
public sealed class Cog : EngineerCardModel
{
    public override string CustomPortraitPath => "res://images/packed/card_portraits/engineer/cog.png";

    public override IEnumerable<CardKeyword> CanonicalKeywords => new[]
    {
        CardKeyword.Retain,
        CardKeyword.Exhaust
    };

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public Cog() : base(0, CardType.Skill, CardRarity.Token, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["TorquePower"].UpgradeValueBy(1m);
}

// === ANCIENT CARDS (2) ===

// Ancient #1 (Archaic Tooth transcendence of Rivet): Deal 15 [20] damage. Add 2 Upgraded Cogs into your Hand.
public sealed class TitanRivet : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DamageVar(15m, ValueProp.Move),
        new CardsVar(2)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true);

    public TitanRivet() : base(1, CardType.Attack, CardRarity.Ancient, TargetType.AnyEnemy) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        EngineerCardVfx.PlayTitanRivetSlam(cardPlay.Target, mega: true);
        await DamageCmd.Attack(DynamicVars.Damage.BaseValue).FromCard(this, cardPlay)
            .Targeting(cardPlay.Target).WithHitFx("vfx/vfx_heavy_blunt", null, "heavy_attack.mp3").Execute(choiceContext);
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue, upgraded: true);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Damage.UpgradeValueBy(5m);
    }
}

// Ancient #2 (Dusty Tome): 2E Power. Torque is no longer consumed when used. At start of turn, lose 2 [1] Torque.
public sealed class PerpetualEngine : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<PerpetualEnginePower>(2m)
    };

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };

    public PerpetualEngine() : base(2, CardType.Power, CardRarity.Ancient, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        EngineerCardVfx.PlayCelestialMandala(Owner.Creature, grand: true);
        await CreatureCmd.TriggerAnim(Owner.Creature, "PowerUp", Owner.Character.PowerUpAnimDelay);
        decimal newDrain = DynamicVars["PerpetualEnginePower"].BaseValue;
        PerpetualEnginePower? existing = Owner.Creature.GetPower<PerpetualEnginePower>();
        if (existing != null)
        {
            existing.FlashExternal();
            int targetDrain = System.Math.Min(existing.Amount, (int)newDrain);
            if (targetDrain < existing.Amount)
            {
                await PowerCmd.ModifyAmount(choiceContext, existing, targetDrain - existing.Amount, Owner.Creature, this);
            }
        }
        else
        {
            await PowerCmd.Apply<PerpetualEnginePower>(choiceContext, Owner.Creature, newDrain, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars["PerpetualEnginePower"].UpgradeValueBy(-1m);
}
