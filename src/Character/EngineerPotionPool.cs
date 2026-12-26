using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Models;
using TheEngineer.Potions;

namespace TheEngineer.Character;

public sealed class EngineerPotionPool : PotionPoolModel
{
    public override string EnergyColorName => "engineer";

    public override Color LabOutlineColor => new Color("E492F5");

    protected override IEnumerable<PotionModel> GenerateAllPotions() => new PotionModel[]
    {
        ModelDb.Potion<TorqueOil>(),     // Common
        ModelDb.Potion<TinkersFlask>(),  // Uncommon
        ModelDb.Potion<LiquidBrass>()    // Rare
    };
}
