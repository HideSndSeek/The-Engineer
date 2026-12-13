using MegaCrit.Sts2.Core.Models;

namespace TheEngineer.Relics;

public abstract class EngineerRelicModel : RelicModel
{
    public virtual string CustomIconPath =>
        $"res://images/relics/{Id.Entry.ToLowerInvariant()}.png";

    public virtual string CustomOutlinePath =>
        $"res://images/relics/outline/{Id.Entry.ToLowerInvariant()}.png";

    public override string PackedIconPath => CustomIconPath;
    protected override string PackedIconOutlinePath => CustomOutlinePath;
    protected override string BigIconPath => CustomIconPath;
}
