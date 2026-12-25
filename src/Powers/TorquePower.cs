using System.Collections.Generic;
using System.Threading.Tasks;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.ValueProps;
using TheEngineer.Core;

namespace TheEngineer.Powers;

public interface ITorqueMultiplier
{
    int TorqueMultiplier { get; }
}

public interface ITorqueExemptCard { }

public sealed class TorquePower : EngineerPowerModel
{
    private class Data
    {
        public CardPlay? activeCardPlay;
        public int amountWhenCardStarted;
        public bool usedOnActivePlay;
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

    public override Task BeforeCardPlayed(CardPlay cardPlay)
    {
        if (cardPlay.Card.Owner.Creature != Owner || Amount <= 0)
        {
            return Task.CompletedTask;
        }
        if (!CardUsesTorque(cardPlay.Card))
        {
            return Task.CompletedTask;
        }
        Data data = GetInternalData<Data>();
        if (data.activeCardPlay == null)
        {
            data.activeCardPlay = cardPlay;
            data.amountWhenCardStarted = Amount;
            data.usedOnActivePlay = false;
        }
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
        if (dealer != Owner || !props.IsPoweredAttack() || cardSource == null || cardSource is ITorqueExemptCard)
        {
            return 0m;
        }
        Data data = GetInternalData<Data>();
        int mult = cardSource is ITorqueMultiplier m ? m.TorqueMultiplier : 1;

        if (cardPlay == null)
        {
            return Amount * mult;
        }
        if (data.activeCardPlay != null && cardPlay == data.activeCardPlay)
        {
            data.usedOnActivePlay = true;
            return data.amountWhenCardStarted * mult;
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
        if (target != Owner || !props.IsPoweredCardOrMonsterMoveBlock() || cardSource == null || cardSource is ITorqueExemptCard)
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
        if (data.activeCardPlay != null && cardPlay == data.activeCardPlay)
        {
            data.usedOnActivePlay = true;
            return data.amountWhenCardStarted;
        }
        return 0m;
    }

    public override async Task AfterCardPlayed(PlayerChoiceContext choiceContext, CardPlay cardPlay)
    {
        Data data = GetInternalData<Data>();
        if (cardPlay != data.activeCardPlay)
        {
            return;
        }
        int spent = data.usedOnActivePlay ? data.amountWhenCardStarted : 0;
        data.activeCardPlay = null;
        data.amountWhenCardStarted = 0;
        data.usedOnActivePlay = false;

        if (spent <= 0)
        {
            return;
        }

        // Perpetual Engine and Overdrive prevent Torque consumption!
        bool perpetual = Owner.HasPower<PerpetualEnginePower>();
        bool overdrive = Owner.HasPower<OverdrivePower>();
        if (!perpetual && !overdrive)
        {
            int toRemove = System.Math.Min(spent, Amount);
            if (toRemove > 0)
            {
                await PowerCmd.ModifyAmount(choiceContext, this, -toRemove, null, null);
            }
        }
        else
        {
            Owner.GetPower<PerpetualEnginePower>()?.FlashExternal();
            Owner.GetPower<OverdrivePower>()?.FlashExternal();
        }

        if (Owner.Player != null)
        {
            await EngineerHooks.NotifyTorqueSpent(choiceContext, Owner.Player, spent, cardPlay.Card);
        }
    }
}
