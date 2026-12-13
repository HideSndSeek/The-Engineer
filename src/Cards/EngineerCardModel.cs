using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Models;

namespace TheEngineer.Cards;

public abstract class EngineerCardModel : CardModel
{
    protected EngineerCardModel(int canonicalEnergyCost, CardType type, CardRarity rarity, TargetType targetType, bool shouldShowInCardLibrary = true)
        : base(canonicalEnergyCost, type, rarity, targetType, shouldShowInCardLibrary)
    {
    }

    public virtual string CustomPortraitPath =>
        $"res://images/packed/card_portraits/engineer/{Id.Entry.ToLowerInvariant()}.png";

    public override string PortraitPath => CustomPortraitPath;
    protected override string PortraitPngPath => CustomPortraitPath;
}
