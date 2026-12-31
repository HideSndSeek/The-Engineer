using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Potions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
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
        EngineerCardVfx.PlayOverclockSurge(target);
        await EngineerHooks.GainTorque(choiceContext, target!, DynamicVars["TorquePower"].BaseValue, Owner.Creature, null);
    }
}

// 2. Uncommon Potion (REDESIGNED — 100% unique vs Blessing of the Forge!):
// Choose 1 card in your Hand. Upgrade it and add a copy of it into your Hand.
public sealed class TinkersFlask : EngineerPotionModel
{
    public override PotionRarity Rarity => PotionRarity.Uncommon;
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.Self;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(1)
    };

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (Owner?.PlayerCombatState == null) return;
        var prompt = new LocString("potions", "TINKERS_FLASK.selectionPrompt");
        var prefs = new CardSelectorPrefs(prompt, 1) { Cancelable = false };
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            EngineerCardVfx.PlayOverclockSurge(Owner.Creature);
            if (picked.IsUpgradable)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
            }
            if (CombatManager.Instance.IsOverOrEnding || Owner.Creature.IsDead || picked.Pile == null || !picked.Pile.Type.IsCombatPile())
            {
                return;
            }
            int copies = DynamicVars.Cards.IntValue;
            for (int i = 0; i < copies; i++)
            {
                CardModel copy = picked.CreateClone();
                await CardPileCmd.AddGeneratedCardToCombat(copy, PileType.Hand, Owner);
            }
        }
    }
}

// 3. Rare Potion (REDESIGNED — 100% unique vs Cunning Potion!):
// Add 2 Upgraded Cogs into your Hand. Whenever you play a Cog this combat, Upgrade a random card in your Hand.
public sealed class LiquidBrass : EngineerPotionModel
{
    public override PotionRarity Rarity => PotionRarity.Rare;
    public override PotionUsage Usage => PotionUsage.CombatOnly;
    public override TargetType TargetType => TargetType.Self;

    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(2),
        new PowerVar<LiquidBrassPower>(1m)
    };

    public override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true)
            .Concat(new[] { HoverTipFactory.FromPower<LiquidBrassPower>() });

    protected override async Task OnUse(PlayerChoiceContext choiceContext, Creature? target)
    {
        if (Owner?.Creature.CombatState != null)
        {
            EngineerCardVfx.PlayCelestialMandala(Owner.Creature, grand: false);
            await EngineerHooks.CreateCogs(Owner, Owner.Creature.CombatState, PileType.Hand, DynamicVars.Cards.IntValue, upgraded: true);
            await PowerCmd.Apply<LiquidBrassPower>(choiceContext, Owner.Creature, DynamicVars["LiquidBrassPower"].BaseValue, Owner.Creature, null);
        }
    }
}
