using MegaCrit.Sts2.Core.Models;

namespace TheEngineer.Potions;

public abstract class EngineerPotionModel : PotionModel
{
    public virtual string CustomImagePath =>
        $"res://images/potions/{Id.Entry.ToLowerInvariant()}.png";

    public virtual string CustomLargeImagePath =>
        $"res://images/potions/large/{Id.Entry.ToLowerInvariant()}.png";

    public virtual string CustomOutlinePath =>
        $"res://images/potions/outline/{Id.Entry.ToLowerInvariant()}.png";
}
