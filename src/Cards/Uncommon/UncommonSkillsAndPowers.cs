using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Localization.DynamicVars;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Character;
using TheEngineer.Core;
using TheEngineer.Powers;

namespace TheEngineer.Cards.Uncommon;

// === UNCOMMON SKILLS (16) ===

// 13. Prototype Shield (REDESIGNED): 1E Skill, Retain. Gain 6 [8] Block. Whenever you play a Cog while this is in your Hand, increase its Block by 2 [3] this combat.
public sealed class PrototypeShield : EngineerCardModel
{
    private decimal _extraBlockFromCogs;
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new DynamicVar("Increase", 2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public PrototypeShield() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay.Card is Cog && cardPlay.Card.Owner == Owner && Pile?.Type == PileType.Hand)
        {
            decimal inc = DynamicVars["Increase"].BaseValue;
            DynamicVars.Block.BaseValue += inc;
            _extraBlockFromCogs += inc;
        }
        return Task.CompletedTask;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars.Block.BaseValue += _extraBlockFromCogs;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["Increase"].UpgradeValueBy(1m);
    }
}

// 14. Overhaul (REDESIGNED): 1E Skill, Exhaust. Upgrade ALL Cogs in combat. Choose 1 [2] card(s) in your Hand: Upgrade them and reduce their cost by 1 [E] this turn.
public sealed class Overhaul : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(1) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[] { HoverTipFactory.ForEnergy(this) });
    public Overhaul() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (Owner.PlayerCombatState != null)
        {
            foreach (CardModel cog in Owner.PlayerCombatState.AllCards.Where(c => c is Cog && c.IsUpgradable).ToList())
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, cog);
            }
        }
        int count = DynamicVars.Cards.IntValue;
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 0, count);
        var picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).ToList();
        foreach (CardModel card in picked)
        {
            if (card.IsUpgradable)
            {
                await EngineerHooks.UpgradeCardAsync(choiceContext, card);
            }
            if (!card.EnergyCost.CostsX)
            {
                card.EnergyCost.AddThisTurnOrUntilPlayed(-1);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// 15. Gearbox (REDESIGNED): 1E Skill. Gain 3 [5] Torque. Whenever you spend Torque while this is in your Hand, increase this card's Torque gain by 1 [2] this combat.
public sealed class Gearbox : EngineerCardModel, IEngineerTorqueSpentListener
{
    private decimal _extraTorque;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new PowerVar<TorquePower>(3m),
        new DynamicVar("Increase", 1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Gearbox() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public Task OnEngineerTorqueSpent(PlayerChoiceContext choiceContext, Player owner, int amountSpent, CardModel? cardSource, bool actuallyConsumed)
    {
        if (owner == Owner && Pile?.Type == PileType.Hand)
        {
            decimal inc = DynamicVars["Increase"].BaseValue;
            DynamicVars["TorquePower"].BaseValue += inc;
            _extraTorque += inc;
        }
        return Task.CompletedTask;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars["TorquePower"].BaseValue += _extraTorque;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["TorquePower"].UpgradeValueBy(2m);
        DynamicVars["Increase"].UpgradeValueBy(1m);
    }
}

// 16. Blueprint (REDESIGNED): 1E Skill. Look at the top 3 [4] cards of your Draw Pile. Choose 1 [2] to Upgrade, then add 1 of them into your Hand.
public sealed class Blueprint : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(3),
        new DynamicVar("Upgrades", 1m)
    };
    public Blueprint() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        CardPile drawPile = PileType.Draw.GetPile(Owner);
        if (drawPile.IsEmpty)
        {
            await CardPileCmd.ShuffleIfNecessary(choiceContext, Owner);
        }
        var topCards = drawPile.Cards.Take(DynamicVars.Cards.IntValue).ToList();
        if (topCards.Count == 0) return;

        var upgCandidates = topCards.Where(c => c.IsUpgradable).ToList();
        if (upgCandidates.Count > 0)
        {
            int maxUpg = Math.Min(DynamicVars["Upgrades"].IntValue, upgCandidates.Count);
            var upgPrefs = new CardSelectorPrefs(SelectionScreenPrompt, maxUpg) { Cancelable = false };
            var toUpgrade = (await CardSelectCmd.FromSimpleGrid(choiceContext, upgCandidates, Owner, upgPrefs)).ToList();
            foreach (CardModel c in toUpgrade)
            {
                if (c.IsUpgradable)
                {
                    await EngineerHooks.UpgradeCardAsync(choiceContext, c);
                }
            }
        }

        // Filter out any top cards already drawn into Hand (e.g. by Overclock Engine triggering on the upgrade above)
        var remainingInDraw = topCards.Where(c => c.Pile?.Type == PileType.Draw).ToList();
        if (remainingInDraw.Count == 0) return;

        // Use FromSimpleGrid (supports 1..N cards cleanly without FromChooseACardScreen's <3 cards ArgumentException!)
        var handPrompt = new LocString("cards", "BLUEPRINT.handSelectionPrompt");
        var handPrefs = new CardSelectorPrefs(handPrompt, 1) { Cancelable = false };
        CardModel? pickedToHand = (await CardSelectCmd.FromSimpleGrid(choiceContext, remainingInDraw, Owner, handPrefs)).FirstOrDefault();
        if (pickedToHand != null && pickedToHand.Pile?.Type == PileType.Draw)
        {
            await CardPileCmd.Add(pickedToHand, PileType.Hand);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars["Upgrades"].UpgradeValueBy(1m);
    }
}

// 17. Smelt (STREAMLINED): 1E Skill. Exhaust up to 2 [3] cards in your Hand. For each card Exhausted, gain 3 [4] Torque.
public sealed class Smelt : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(2),
        new PowerVar<TorquePower>(3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public Smelt() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int maxCards = Math.Min(DynamicVars.Cards.IntValue, PileType.Hand.GetPile(Owner).Cards.Count);
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 0, maxCards);
        var picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).ToList();
        int exhausted = 0;
        foreach (CardModel card in picked)
        {
            if (card.Pile?.Type != PileType.Hand) continue;
            if (await CardCmd.Exhaust(choiceContext, card) != null)
            {
                exhausted++;
            }
        }
        if (exhausted > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, exhausted * DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 18. Bulkhead (REDESIGNED): 2E Skill. Gain 11 [15] Block. At the start of your next turn, gain Torque equal to half of your remaining Block (up to 6 [9]).
public sealed class Bulkhead : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(11m, ValueProp.Move),
        new PowerVar<BulkheadPower>(6m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Bulkhead() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PowerCmd.Apply<BulkheadPower>(choiceContext, Owner.Creature, DynamicVars["BulkheadPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(4m);
        DynamicVars["BulkheadPower"].UpgradeValueBy(3m);
    }
}

// 19. Jury-Rig (REDESIGNED): 0E Skill, Exhaust. Add a random [Choose 1 of 3] Upgraded Engineer card into your Hand. It costs 1 less [E] this turn for each Cog played this combat.
public sealed class JuryRig : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>().Concat(new[] { HoverTipFactory.ForEnergy(this) });
    public JuryRig() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var pool = ModelDb.CardPool<EngineerCardPool>()
            .GetUnlockedCards(Owner.UnlockState, Owner.RunState.CardMultiplayerConstraint)
            .Where(c => c.Rarity != CardRarity.Basic && c.Rarity != CardRarity.Ancient && c.CanBeGeneratedInCombat && c.Id != Id);

        CardModel? chosen;
        if (IsUpgraded)
        {
            var options = CardFactory.GetDistinctForCombat(Owner, pool, 3, Owner.RunState.Rng.CombatCardGeneration).ToList();
            foreach (var opt in options)
            {
                if (opt.IsUpgradable) CardCmd.Upgrade(opt);
            }
            chosen = options.Count > 0 ? await CardSelectCmd.FromChooseACardScreen(choiceContext, options, Owner, canSkip: false) : null;
        }
        else
        {
            chosen = CardFactory.GetDistinctForCombat(Owner, pool, 1, Owner.RunState.Rng.CombatCardGeneration).FirstOrDefault();
            if (chosen != null && chosen.IsUpgradable) CardCmd.Upgrade(chosen);
        }

        if (chosen != null)
        {
            int discount = EngineerHooks.GetCogsPlayedThisCombat(CombatState, Owner);
            if (!chosen.EnergyCost.CostsX && discount > 0)
            {
                int cur = chosen.EnergyCost.GetWithModifiers(CostModifiers.Local);
                chosen.EnergyCost.SetThisTurnOrUntilPlayed(Math.Max(0, cur - discount));
            }
            await CardPileCmd.AddGeneratedCardToCombat(chosen, PileType.Hand, Owner);
        }
    }
}

// 20. Toolbelt: 1E Skill. Draw 2 cards. Add 1 [2] Cogs into your Hand.
public sealed class Toolbelt : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new CardsVar(2),
        new DynamicVar("Cogs", 1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public Toolbelt() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars["Cogs"].IntValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["Cogs"].UpgradeValueBy(1m);
    }
}

// 21. Torque Converter (ENHANCED): 1E Skill. Gain 4 [5] Block twice. If this consumed Torque, next turn gain 2 [3] Torque.
public sealed class TorqueConverter : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(4m, ValueProp.Move),
        new RepeatVar(2),
        new PowerVar<TorquePower>(2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public TorqueConverter() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        for (int i = 0; i < DynamicVars.Repeat.IntValue; i++)
        {
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        }
        if (EngineerHooks.GetUsedTorqueForPlay(Owner.Creature, cardPlay) > 0)
        {
            await PowerCmd.Apply<NextTurnTorquePower>(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(1m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
    }
}

// 22. Teardown (REDESIGNED): 1E Skill. Exhaust a card in your Hand. Gain [E] and add 1 [2] Cog(s) into your Hand (if it was Upgraded, gain [E][E] and add 2 [3] Upgraded Cogs instead).
public sealed class Teardown : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(1),
        new CardsVar(1),
        new DynamicVar("UpgradedCogs", 2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips =>
        HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: true).Concat(new[]
        {
            HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
            HoverTipFactory.ForEnergy(this)
        });
    public Teardown() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            bool wasUpgraded = picked.IsUpgraded;
            await CardCmd.Exhaust(choiceContext, picked);
            if (wasUpgraded)
            {
                await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue + 1, Owner);
                await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars["UpgradedCogs"].IntValue, upgraded: true);
            }
            else
            {
                await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
                await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars.Cards.IntValue, upgraded: false);
            }
        }
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Cards.UpgradeValueBy(1m);
        DynamicVars["UpgradedCogs"].UpgradeValueBy(1m);
    }
}

// 23. Pressure Lock (REDESIGNED): 1E Skill. Gain 7 [10] Block without consuming Torque. The next 1 [2] time(s) you trigger Torque this turn, it is not consumed.
public sealed class PressureLock : EngineerCardModel, ITorqueExemptCard
{
    public override bool GainsBlock => true;
    protected override bool ShouldGlowGoldInCombat => EngineerHooks.GetTorqueAmount(Owner?.Creature) > 0;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(7m, ValueProp.Move),
        new PowerVar<PressureLockPower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromPower<TorquePower>(),
        HoverTipFactory.FromPower<PressureLockPower>()
    };
    public PressureLock() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PowerCmd.Apply<PressureLockPower>(choiceContext, Owner.Creature, DynamicVars["PressureLockPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(3m);
        DynamicVars["PressureLockPower"].UpgradeValueBy(1m);
    }
}

// 24. Polish: 0E Skill. Upgrade 1 [2] card(s) in your Hand. Draw 1 card.
public sealed class Polish : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new DynamicVar("Upgrades", 1m),
        new CardsVar(1)
    };
    public Polish() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int count = DynamicVars["Upgrades"].IntValue;
        int upgradableInHand = PileType.Hand.GetPile(Owner).Cards.Count(c => c != this && c.IsUpgradable);
        if (upgradableInHand > 0)
        {
            if (count <= 1 || upgradableInHand == 1)
            {
                CardModel? picked = await CardSelectCmd.FromHandForUpgrade(choiceContext, Owner, this);
                if (picked != null)
                {
                    await EngineerHooks.UpgradeCardAsync(choiceContext, picked);
                }
            }
            else
            {
                // Multi-select avoids overwriting NPlayerHand's single-slot _upgradePreview on a 2nd FromHandForUpgrade call!
                int selectCount = Math.Min(count, upgradableInHand);
                var prefs = new CardSelectorPrefs(CardSelectorPrefs.UpgradeSelectionPrompt, selectCount);
                var picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, c => c.IsUpgradable, this)).ToList();
                foreach (CardModel card in picked)
                {
                    await EngineerHooks.UpgradeCardAsync(choiceContext, card);
                }
            }
        }
        await CardPileCmd.Draw(choiceContext, DynamicVars.Cards.IntValue, Owner);
    }

    protected override void OnUpgrade() => DynamicVars["Upgrades"].UpgradeValueBy(1m);
}

// 25. Shock Absorber (ENHANCED): 1E Skill, Exhaust. Gain 6 [8] Block and 1 [2] Plating, plus 1 Plating for every 2 Upgraded cards in your Hand.
public sealed class ShockAbsorber : EngineerCardModel
{
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new PowerVar<PlatingPower>(1m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<PlatingPower>() };
    public ShockAbsorber() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        int bonus = EngineerHooks.GetUpgradedCardsInHand(Owner, exclude: this) / 2;
        decimal plating = DynamicVars["PlatingPower"].BaseValue + bonus;
        await PowerCmd.Apply<PlatingPower>(choiceContext, Owner.Creature, plating, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["PlatingPower"].UpgradeValueBy(1m);
    }
}

// 26. Backup Generator (REDESIGNED): 0E Skill, Retain, Exhaust. Gain [E]. Gains +2 [+3] Torque for each turn this card was Retained in your Hand.
public sealed class BackupGenerator : EngineerCardModel
{
    private decimal _chargedTorque;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain, CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(1),
        new PowerVar<TorquePower>(0m),
        new DynamicVar("Charge", 2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.ForEnergy(this),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public BackupGenerator() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    public override Task AfterFlush(PlayerChoiceContext choiceContext, Player player, IReadOnlyCollection<CardModel> flushedCards, IReadOnlyCollection<CardModel> retainedCards)
    {
        if (player == Owner && retainedCards.Contains(this))
        {
            decimal inc = DynamicVars["Charge"].BaseValue;
            DynamicVars["TorquePower"].BaseValue += inc;
            _chargedTorque += inc;
        }
        return Task.CompletedTask;
    }

    protected override void AfterDowngraded()
    {
        base.AfterDowngraded();
        DynamicVars["TorquePower"].BaseValue += _chargedTorque;
    }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
        decimal t = DynamicVars["TorquePower"].BaseValue;
        if (t > 0m)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, t, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars["Charge"].UpgradeValueBy(1m);
}

// 27. Field Repair (MultiplayerOnly): 1E Skill. Choose another player. Upgrade 2 [ALL] cards in their Hand and give them 4 [6] Torque.
public sealed class FieldRepair : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<TorquePower>(4m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public FieldRepair() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AnyAlly) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        ArgumentNullException.ThrowIfNull(cardPlay.Target);
        if (cardPlay.Target.IsAlive && cardPlay.Target.Player != null)
        {
            if (IsUpgraded) await EngineerHooks.UpgradeAllCardsInHandAsync(choiceContext, cardPlay.Target.Player);
            else await EngineerHooks.UpgradeRandomCardsInHandAsync(choiceContext, cardPlay.Target.Player, 2);
        }
        await EngineerHooks.GainTorque(choiceContext, cardPlay.Target, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["TorquePower"].UpgradeValueBy(2m);
}

// 28. Share Schematics (MultiplayerOnly): 1E Skill. ALL players add 2 [3] Cogs into their Hand.
public sealed class ShareSchematics : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(2) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public ShareSchematics() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.AllAllies) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (CombatState == null) return;
        foreach (Creature ally in CombatState.PlayerCreatures.Where(c => c.IsAlive).ToList())
        {
            if (ally.Player != null)
            {
                await EngineerHooks.CreateCogs(ally.Player, CombatState, PileType.Hand, DynamicVars.Cards.IntValue, creator: Owner);
            }
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// === UNCOMMON POWERS (10) ===

// 29. Auto-Turret: 1E Power. Whenever you spend Torque, deal 3 [5] damage to a random enemy.
public sealed class AutoTurret : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<AutoTurretPower>(3m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public AutoTurret() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<AutoTurretPower>(choiceContext, Owner.Creature, DynamicVars["AutoTurretPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["AutoTurretPower"].UpgradeValueBy(2m);
}

// 30. Flywheel: 1E Power. At the start of your turn, gain 2 [3] Torque.
public sealed class Flywheel : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<FlywheelPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Flywheel() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<FlywheelPower>(choiceContext, Owner.Creature, DynamicVars["FlywheelPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["FlywheelPower"].UpgradeValueBy(1m);
}

// 31. Assembly Line: 1E Power. At the start of your turn, add a Cog [Cog+] into your Hand.
public sealed class AssemblyLine : EngineerCardModel
{
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>(upgrade: IsUpgraded);
    public AssemblyLine() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        AssemblyLinePower? p = await PowerCmd.Apply<AssemblyLinePower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
        if (p != null && IsUpgraded)
        {
            p.UpgradedCopies++;
        }
    }
}

// 32. Precision Lathe: 1E Power. At the start of your turn, Upgrade 1 [2] random card(s) in your Hand.
public sealed class PrecisionLathe : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<PrecisionLathePower>(1m) };
    public PrecisionLathe() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<PrecisionLathePower>(choiceContext, Owner.Creature, DynamicVars["PrecisionLathePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["PrecisionLathePower"].UpgradeValueBy(1m);
}

// 33. Quality Control: 1E Power. Whenever you play an Upgraded card, gain 2 [3] Block.
public sealed class QualityControl : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<QualityControlPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };
    public QualityControl() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<QualityControlPower>(choiceContext, Owner.Creature, DynamicVars["QualityControlPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["QualityControlPower"].UpgradeValueBy(1m);
}

// 34. Scrap Compactor: 1E Power. Whenever a card is Exhausted, gain 1 [2] Torque.
public sealed class ScrapCompactor : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<ScrapCompactorPower>(1m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public ScrapCompactor() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<ScrapCompactorPower>(choiceContext, Owner.Creature, DynamicVars["ScrapCompactorPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["ScrapCompactorPower"].UpgradeValueBy(1m);
}

// 35. Ratchet: 1E Power. Whenever you spend Torque, regain 1 [2] Torque.
public sealed class Ratchet : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<RatchetPower>(1m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Ratchet() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<RatchetPower>(choiceContext, Owner.Creature, DynamicVars["RatchetPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["RatchetPower"].UpgradeValueBy(1m);
}

// 36. Piston Shield (REDESIGNED): 1E Power. Whenever you spend Torque on a Skill, deal 4 [6] damage to ALL enemies.
public sealed class PistonShield : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<PistonShieldPower>(4m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public PistonShield() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<PistonShieldPower>(choiceContext, Owner.Creature, DynamicVars["PistonShieldPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["PistonShieldPower"].UpgradeValueBy(2m);
}

// 37. Lubrication: 1E Power. The first time you play a Cog each turn, draw 1 [2] card(s).
public sealed class Lubrication : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<LubricationPower>(1m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => HoverTipFactory.FromCardWithCardHoverTips<Cog>();
    public Lubrication() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<LubricationPower>(choiceContext, Owner.Creature, DynamicVars["LubricationPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["LubricationPower"].UpgradeValueBy(1m);
}

// 38. Synchronized Gears (MultiplayerOnly): 1E [0E+] Power. Whenever you gain Torque, all allies gain an equal amount of Torque.
public sealed class SynchronizedGears : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public SynchronizedGears() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<SynchronizedGearsPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
    }

    protected override void OnUpgrade() => EnergyCost.UpgradeBy(-1);
}
