using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Factories;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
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

// 13. Prototype Shield: 1E Skill, Retain. Gain 6 [8] Block. When Retained, increase Block by 2 [3] this combat.
public sealed class PrototypeShield : EngineerCardModel
{
    private decimal _extraBlockFromRetain;
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new DynamicVar("Increase", 2m)
    };
    public PrototypeShield() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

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
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["Increase"].UpgradeValueBy(1m);
    }
}

// 14. Overhaul: 1E Skill, Exhaust. Upgrade ALL cards in your Hand. Gain 2 [3] Torque.
public sealed class Overhaul : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<TorquePower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Overhaul() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        EngineerHooks.UpgradeAllCardsInHand(Owner, exclude: this);
        await EngineerHooks.GainTorque(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["TorquePower"].UpgradeValueBy(1m);
}

// 15. Gearbox: 1E Skill, Exhaust (loses Exhaust on Upgrade). Double your Torque.
public sealed class Gearbox : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public Gearbox() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int cur = EngineerHooks.GetTorqueAmount(Owner.Creature);
        if (cur > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, cur, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => RemoveKeyword(CardKeyword.Exhaust);
}

// 16. Blueprint: 1E Skill. Draw 2 [3] cards. Put 1 card from your Hand on top of your Draw Pile and Upgrade it.
public sealed class Blueprint : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new CardsVar(2) };
    public Blueprint() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner);
        }
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            if (picked.IsUpgradable) CardCmd.Upgrade(picked);
            await CardPileCmd.Add(picked, PileType.Draw, CardPilePosition.Top);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Cards.UpgradeValueBy(1m);
}

// 17. Smelt: 1E Skill. Exhaust any number of cards in your Hand. Gain 2 [3] Torque for each card Exhausted.
public sealed class Smelt : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<TorquePower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.FromPower<TorquePower>()
    };
    public Smelt() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        int maxCards = PileType.Hand.GetPile(Owner).Cards.Count;
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 0, maxCards);
        var picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).ToList();
        foreach (CardModel card in picked)
        {
            await CardCmd.Exhaust(choiceContext, card);
        }
        if (picked.Count > 0)
        {
            await EngineerHooks.GainTorque(choiceContext, Owner.Creature, picked.Count * DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
        }
    }

    protected override void OnUpgrade() => DynamicVars["TorquePower"].UpgradeValueBy(1m);
}

// 18. Bulkhead: 2E Skill. Gain 11 [15] Block. Block is not removed at the start of your next turn.
public sealed class Bulkhead : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(11m, ValueProp.Move),
        new PowerVar<BlurPower>(1m)
    };
    public Bulkhead() : base(2, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PowerCmd.Apply<BlurPower>(choiceContext, Owner.Creature, 1m, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(4m);
}

// 19. Jury-Rig: 0E Skill, Exhaust. Add a random [Choose 1 of 3] Upgraded Engineer card into your Hand. Costs 0 [E] this turn.
public sealed class JuryRig : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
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
            chosen.SetToFreeThisTurn();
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
        for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner);
        }
        await EngineerHooks.CreateCogs(Owner, CombatState, PileType.Hand, DynamicVars["Cogs"].IntValue);
    }

    protected override void OnUpgrade()
    {
        DynamicVars["Cogs"].UpgradeValueBy(1m);
    }
}

// 21. Torque Converter: 1E Skill. Gain 4 [5] Block twice. (Double-dips Torque!)
public sealed class TorqueConverter : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(4m, ValueProp.Move),
        new RepeatVar(2)
    };
    public TorqueConverter() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        for (int i = 0; i < DynamicVars.Repeat.IntValue; i++)
        {
            await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        }
    }

    protected override void OnUpgrade() => DynamicVars.Block.UpgradeValueBy(1m);
}

// 22. Teardown: 1E Skill. Exhaust a card in your Hand. Gain [E][E] [and draw 1 card].
public sealed class Teardown : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new EnergyVar(2),
        new CardsVar(1)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.FromKeyword(CardKeyword.Exhaust),
        HoverTipFactory.ForEnergy(this)
    };
    public Teardown() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        var prefs = new CardSelectorPrefs(SelectionScreenPrompt, 1);
        CardModel? picked = (await CardSelectCmd.FromHand(choiceContext, Owner, prefs, null, this)).FirstOrDefault();
        if (picked != null)
        {
            await CardCmd.Exhaust(choiceContext, picked);
            await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
            if (IsUpgraded)
            {
                await CardPileCmd.Draw(choiceContext, Owner);
            }
        }
    }
}

// 23. Pressure Lock: 1E Skill. Gain 6 [8] Block. Next turn, gain 3 [4] Torque.
public sealed class PressureLock : EngineerCardModel
{
    public override bool GainsBlock => true;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new PowerVar<TorquePower>(3m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public PressureLock() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PowerCmd.Apply<NextTurnTorquePower>(choiceContext, Owner.Creature, DynamicVars["TorquePower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["TorquePower"].UpgradeValueBy(1m);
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
        for (int i = 0; i < count; i++)
        {
            CardModel? picked = await CardSelectCmd.FromHandForUpgrade(choiceContext, Owner, this);
            if (picked == null) break;
            CardCmd.Upgrade(picked);
        }
        for (int i = 0; i < DynamicVars.Cards.IntValue; i++)
        {
            await CardPileCmd.Draw(choiceContext, Owner);
        }
    }

    protected override void OnUpgrade() => DynamicVars["Upgrades"].UpgradeValueBy(1m);
}

// 25. Shock Absorber: 1E Skill, Exhaust. Gain 6 [8] Block. Gain 2 [3] Plating.
public sealed class ShockAbsorber : EngineerCardModel
{
    public override bool GainsBlock => true;
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[]
    {
        new BlockVar(6m, ValueProp.Move),
        new PowerVar<PlatingPower>(2m)
    };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<PlatingPower>() };
    public ShockAbsorber() : base(1, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await CreatureCmd.GainBlock(Owner.Creature, DynamicVars.Block, cardPlay);
        await PowerCmd.Apply<PlatingPower>(choiceContext, Owner.Creature, DynamicVars["PlatingPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade()
    {
        DynamicVars.Block.UpgradeValueBy(2m);
        DynamicVars["PlatingPower"].UpgradeValueBy(1m);
    }
}

// 26. Backup Generator: 0E Skill, Retain, Exhaust. Gain [E] [[E][E]].
public sealed class BackupGenerator : EngineerCardModel
{
    public override IEnumerable<CardKeyword> CanonicalKeywords => new[] { CardKeyword.Retain, CardKeyword.Exhaust };
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new EnergyVar(1) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.ForEnergy(this) };
    public BackupGenerator() : base(0, CardType.Skill, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PlayerCmd.GainEnergy(DynamicVars.Energy.IntValue, Owner);
    }

    protected override void OnUpgrade() => DynamicVars.Energy.UpgradeValueBy(1m);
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
        if (cardPlay.Target.Player != null)
        {
            if (IsUpgraded) EngineerHooks.UpgradeAllCardsInHand(cardPlay.Target.Player);
            else EngineerHooks.UpgradeRandomCardsInHand(cardPlay.Target.Player, 2);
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

// 33. Quality Control: 1E Power. Whenever you play an Upgraded card, gain 1 [2] Block.
public sealed class QualityControl : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<QualityControlPower>(1m) };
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

// 36. Piston Shield: 1E Power. Whenever you gain Block from a card, deal 2 [4] damage to a random enemy.
public sealed class PistonShield : EngineerCardModel
{
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<PistonShieldPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.Static(StaticHoverTip.Block) };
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

// 38. Synchronized Gears (MultiplayerOnly): 1E Power. Whenever you gain Torque, all allies gain 2 [3] Torque.
public sealed class SynchronizedGears : EngineerCardModel
{
    public override CardMultiplayerConstraint MultiplayerConstraint => CardMultiplayerConstraint.MultiplayerOnly;
    protected override IEnumerable<DynamicVar> CanonicalVars => new DynamicVar[] { new PowerVar<SynchronizedGearsPower>(2m) };
    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[] { HoverTipFactory.FromPower<TorquePower>() };
    public SynchronizedGears() : base(1, CardType.Power, CardRarity.Uncommon, TargetType.Self) { }

    protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        await PowerCmd.Apply<SynchronizedGearsPower>(choiceContext, Owner.Creature, DynamicVars["SynchronizedGearsPower"].BaseValue, Owner.Creature, this);
    }

    protected override void OnUpgrade() => DynamicVars["SynchronizedGearsPower"].UpgradeValueBy(1m);
}
