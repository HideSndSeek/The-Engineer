using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Potions;

// 1. Common Potion: Gain 6 Torque.
public sealed class TorqueOil : EngineerPotionModel
{
    public override PotionRarity Rarity => PotionRarity.Common;
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.AnyPlayer;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(6m)
    };

    public override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>()
    };

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        AssertValidForTargetedPotion(target);
        await EngineerHooks.GainTorque(choiceContext, target!, DynamicVars["TorquePower"].BaseValue, target, null);
    }
}

// 2. Uncommon Potion: Upgrade ALL cards in your Hand for the rest of combat.
public sealed class TinkersFlask : EngineerPotionModel
{
    public override PotionRarity Rarity => PotionRarity.Uncommon;
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.Self;

    protected override Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (Owner != null)
        {
            EngineerHooks.UpgradeAllCardsInHand(Owner);
        }
        return Task.CompletedTask;
    }
}

// 3. Rare Potion: Add 3 Upgraded Cogs into your Hand.
public sealed class LiquidBrass : EngineerPotionModel
{
    public override PotionRarity Rarity => PotionRarity.Rare;
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.Self;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(3)
    };

    public override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true);

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (Owner?.Creature.CombatState != null)
        {
            await EngineerHooks.CreateCogs(Owner, Owner.Creature.CombatState, PileType.Hand, DynamicVars.Cards.IntValue, upgraded: true);
        }
    }
}
