using MegaCrit.Sts2.Core.Models;

namespace TheEngineer.Powers;

public abstract class EngineerPowerModel : PowerModel
{
    public virtual string CustomIconPath =>
        $"res://images/powers/{Id.Entry.ToLowerInvariant()}.png";

    public void FlashExternal() => Flash();
}
