using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Character;
using TheEngineer.Core;

namespace TheEngineer.Powers;

public interface ITorqueMultiplier
{
    int TorqueMultiplier { get; }
}

public interface ITorqueExemptCard { }

public sealed class TorquePower : EngineerPowerModel
{
    private sealed class PlayTorqueState
    {
        public int AmountWhenCardStarted;
        public bool UsedOnActivePlay;
    }

    private sealed class Data
    {
        // Keyed per CardPlay by object reference so nested plays, Echo Form, or any interrupted/faulted card
        // can NEVER wedge TorquePower into an unconsumable state for the rest of combat!
        public readonly Dictionary<CardPlay, PlayTorqueState> ActivePlays = new(ReferenceEqualityComparer.Instance);
    }

    public override PowerType Type => PowerType.Buff;

    public override PowerStackType StackType => PowerStackType.Counter;

    protected override IEnumerable<IHoverTip> ExtraHoverTips => new[]
    {
        HoverTipFactory.Static(StaticHoverTip.Block)
    };

    protected override object InitInternalData() => new Data();

    private static bool CardUsesTorque(CardModel? card)
    {
        if (card == null || card is ITorqueExemptCard)
        {
            return false;
        }
        return card.Type == CardType.Attack || card.GainsBlock || (card.Enchantment?.GainsBlock ?? false);
    }

    private PlayTorqueState? GetOrCreateActivePlayState(Data data, CardPlay cardPlay, CardModel cardSource)
    {
        if (data.ActivePlays.TryGetValue(cardPlay, out PlayTorqueState? state))
        {
            return state;
        }
        // Lazy-snapshot for mid-play Torque gained BEFORE the card's attack/block (e.g. Chain Reaction + Scrap Compactor)
        if (Amount <= 0 || cardSource.Owner?.Creature != Owner || !CardUsesTorque(cardSource))
        {
            return null;
        }
        state = new PlayTorqueState
        {
            AmountWhenCardStarted = Amount,
            UsedOnActivePlay = false
        };
        data.ActivePlays[cardPlay] = state;
        return state;
    }

    internal int GetUsedTorqueForPlay(CardPlay? cardPlay)
    {
        if (cardPlay == null) return 0;
        Data data = GetInternalData<Data>();
        return data.ActivePlays.TryGetValue(cardPlay, out PlayTorqueState? state) && state.UsedOnActivePlay
            ? state.AmountWhenCardStarted
            : 0;
    }

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay?.Card?.Owner?.Creature != Owner || Amount <= 0)
        {
            return Task.CompletedTask;
        }
        if (!CardUsesTorque(cardPlay.Card))
        {
            return Task.CompletedTask;
        }
        Data data = GetInternalData<Data>();
        data.ActivePlays[cardPlay] = new PlayTorqueState
        {
            AmountWhenCardStarted = Amount,
            UsedOnActivePlay = false
        };
        return Task.CompletedTask;
    }

    public override decimal ModifyDamageAdditive(
        Creature? target,
        decimal amount,
        ValueProp props,
        Creature? dealer,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (dealer != Owner || !props.IsPoweredAttack() || cardSource == null || !CardUsesTorque(cardSource))
        {
            return 0m;
        }
        Data data = GetInternalData<Data>();
        int mult = cardSource is ITorqueMultiplier m ? m.TorqueMultiplier : 1;

        if (cardPlay == null)
        {
            return Amount * mult;
        }
        PlayTorqueState? state = GetOrCreateActivePlayState(data, cardPlay, cardSource);
        if (state != null)
        {
            state.UsedOnActivePlay = true;
            return state.AmountWhenCardStarted * mult;
        }
        return 0m;
    }

    public override decimal ModifyBlockAdditive(
        Creature target,
        decimal block,
        ValueProp props,
        CardModel? cardSource,
        CardPlay? cardPlay)
    {
        if (target != Owner || !props.IsPoweredCardOrMonsterMoveBlock() || cardSource == null || cardSource is ITorqueExemptCard || cardSource.Owner?.Creature != Owner)
        {
            return 0m;
        }
        if (!cardSource.GainsBlock && !(cardSource.Enchantment?.GainsBlock ?? false))
        {
            return 0m;
        }
        Data data = GetInternalData<Data>();
        if (cardPlay == null)
        {
            return Amount;
        }
        PlayTorqueState? state = GetOrCreateActivePlayState(data, cardPlay, cardSource);
        if (state != null)
        {
            state.UsedOnActivePlay = true;
            return state.AmountWhenCardStarted;
        }
        return 0m;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        if (cardPlay == null)
        {
            return;
        }
        Data data = GetInternalData<Data>();
        if (!data.ActivePlays.TryGetValue(cardPlay, out PlayTorqueState? state))
        {
            return;
        }
        data.ActivePlays.Remove(cardPlay);

        int spent = state.UsedOnActivePlay ? state.AmountWhenCardStarted : 0;
        if (spent <= 0)
        {
            return;
        }

        // Perpetual Engine, Overdrive, and Pressure Lock prevent Torque consumption!
        bool perpetual = Owner.HasPower<PerpetualEnginePower>();
        bool overdrive = Owner.HasPower<OverdrivePower>();
        PressureLockPower? pressureLock = Owner.GetPower<PressureLockPower>();
        bool actuallyConsumed = false;
        if (perpetual || overdrive)
        {
            Owner.GetPower<PerpetualEnginePower>()?.FlashExternal();
            Owner.GetPower<OverdrivePower>()?.FlashExternal();
        }
        else if (pressureLock != null && pressureLock.Amount > 0)
        {
            pressureLock.FlashExternal();
            await PowerCmd.Decrement(pressureLock);
        }
        else
        {
            int toRemove = System.Math.Min(spent, Amount);
            if (toRemove <= 0)
            {
                // Already consumed by a nested card play; do not double-fire NotifyTorqueSpent!
                return;
            }
            actuallyConsumed = true;
            spent = toRemove;
            await PowerCmd.ModifyAmount(choiceContext, this, -toRemove, null, null);
        }

        if (Owner.Player != null)
        {
            await EngineerHooks.NotifyTorqueSpent(choiceContext, Owner.Player, spent, cardPlay.Card, actuallyConsumed);
        }
    }

    public override Task AfterPowerAmountChanged(PlayerChoiceContext choiceContext, PowerModel power, decimal amount, Creature? applier, CardModel? cardSource)
    {
        if (power == this && Owner?.Player?.Character is Engineer)
        {
            NCreatureVisuals? visuals = EngineerVisualsAnimator.GetCombatVisuals(Owner);
            if (visuals != null)
            {
                EngineerVisualsAnimator.SetTorqueVisual(visuals, Amount);
            }
        }
        return Task.CompletedTask;
    }

    public override Task AfterSideTurnEnd(PlayerChoiceContext choiceContext, CombatSide side, IEnumerable<Creature> participants)
    {
        if (participants.Contains(Owner))
        {
            // Defensive cleanup of any stale entries from interrupted card plays
            GetInternalData<Data>().ActivePlays.Clear();
        }
        return Task.CompletedTask;
    }
}
