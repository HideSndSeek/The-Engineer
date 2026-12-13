using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Models;
using TheEngineer.Relics;

namespace TheEngineer.Character;

public sealed class EngineerRelicPool : RelicPoolModel
{
    public override string EnergyColorName => "engineer";

    public override Color LabOutlineColor => new Color("2AEBBE");

    protected override IEnumerable<RelicModel> GenerateAllRelics() => new RelicModel[]
    {
        ModelDb.Relic<PocketWrench>(),        // Starter
        ModelDb.Relic<GreaseCan>(),           // Common
        ModelDb.Relic<TensionSpring>(),       // Uncommon
        ModelDb.Relic<BlueprintTube>(),       // Uncommon
        ModelDb.Relic<PressureValve>(),       // Rare
        ModelDb.Relic<AnvilStamp>(),          // Rare
        ModelDb.Relic<ClockworkEscapement>(), // Rare
        ModelDb.Relic<SalvageMagnet>()        // Shop
    };
}
