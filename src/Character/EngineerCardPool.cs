using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Models;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Cards.Common;
using TheEngineer.Cards.Uncommon;
using TheEngineer.Cards.Rare;

namespace TheEngineer.Character;

public sealed class EngineerCardPool : CardPoolModel
{
    public override string Title => "engineer";

    public override string EnergyColorName => "engineer";

    public override string CardFrameMaterialPath => "card_frame_engineer";

    public override Color DeckEntryCardColor => new Color("26A69A");

    public override Color EnergyOutlineColor => new Color("143A37");

    public override bool IsColorless => false;

    protected override CardModel[] GenerateAllCards() => new CardModel[]
    {
        // Basic (4)
        ModelDb.Card<StrikeEngineer>(),
        ModelDb.Card<DefendEngineer>(),
        ModelDb.Card<Rivet>(),
        ModelDb.Card<Calibrate>(),

        // Ancient (2)
        ModelDb.Card<TitanRivet>(),
        ModelDb.Card<PerpetualEngine>(),

        // Common (20)
        ModelDb.Card<WrenchToss>(),
        ModelDb.Card<TwinPiston>(),
        ModelDb.Card<PrototypeBolt>(),
        ModelDb.Card<ShrapnelBlast>(),
        ModelDb.Card<FineTune>(),
        ModelDb.Card<HammerDown>(),
        ModelDb.Card<ScrapShot>(),
        ModelDb.Card<GearGrind>(),
        ModelDb.Card<SparkPlug>(),
        ModelDb.Card<HeavyWrench>(),
        ModelDb.Card<QuickPatch>(),
        ModelDb.Card<IronPlating>(),
        ModelDb.Card<WindUp>(),
        ModelDb.Card<SpareParts>(),
        ModelDb.Card<Drafting>(),
        ModelDb.Card<SafetyValve>(),
        ModelDb.Card<Clamp>(),
        ModelDb.Card<OilSlick>(),
        ModelDb.Card<Salvage>(),
        ModelDb.Card<SpringLoad>(),

        // Uncommon (38)
        ModelDb.Card<PrototypeDrill>(),
        ModelDb.Card<SteamVent>(),
        ModelDb.Card<Jackhammer>(),
        ModelDb.Card<PrecisionCut>(),
        ModelDb.Card<Counterweight>(),
        ModelDb.Card<ScrapCannon>(),
        ModelDb.Card<Discharge>(),
        ModelDb.Card<Overpressure>(),
        ModelDb.Card<PrototypeMortar>(),
        ModelDb.Card<RivetGun>(),
        ModelDb.Card<ReboundWrench>(),
        ModelDb.Card<ChainSaw>(),
        ModelDb.Card<PrototypeShield>(),
        ModelDb.Card<Overhaul>(),
        ModelDb.Card<Gearbox>(),
        ModelDb.Card<Blueprint>(),
        ModelDb.Card<Smelt>(),
        ModelDb.Card<Bulkhead>(),
        ModelDb.Card<JuryRig>(),
        ModelDb.Card<Toolbelt>(),
        ModelDb.Card<TorqueConverter>(),
        ModelDb.Card<Teardown>(),
        ModelDb.Card<PressureLock>(),
        ModelDb.Card<Polish>(),
        ModelDb.Card<ShockAbsorber>(),
        ModelDb.Card<BackupGenerator>(),
        ModelDb.Card<FieldRepair>(),
        ModelDb.Card<ShareSchematics>(),
        ModelDb.Card<AutoTurret>(),
        ModelDb.Card<Flywheel>(),
        ModelDb.Card<AssemblyLine>(),
        ModelDb.Card<PrecisionLathe>(),
        ModelDb.Card<QualityControl>(),
        ModelDb.Card<ScrapCompactor>(),
        ModelDb.Card<Ratchet>(),
        ModelDb.Card<PistonShield>(),
        ModelDb.Card<Lubrication>(),
        ModelDb.Card<SynchronizedGears>(),

        // Rare (27)
        ModelDb.Card<WreckingBall>(),
        ModelDb.Card<HydraulicPress>(),
        ModelDb.Card<PrototypeCannon>(),
        ModelDb.Card<MasterworkStrike>(),
        ModelDb.Card<Demolish>(),
        ModelDb.Card<ChainReaction>(),
        ModelDb.Card<GyroSlash>(),
        ModelDb.Card<SiegeEngine>(),
        ModelDb.Card<ThermalLance>(),
        ModelDb.Card<PrototypeVault>(),
        ModelDb.Card<MasterBlueprint>(),
        ModelDb.Card<ReverseEngineer>(),
        ModelDb.Card<Overdrive>(),
        ModelDb.Card<ClockworkReset>(),
        ModelDb.Card<EmergencyBulkhead>(),
        ModelDb.Card<Retrofit>(),
        ModelDb.Card<SupplyDrop>(),
        ModelDb.Card<ClockworkForm>(),
        ModelDb.Card<OverclockEngine>(),
        ModelDb.Card<Mainspring>(),
        ModelDb.Card<IronFortress>(),
        ModelDb.Card<ProductionSurge>(),
        ModelDb.Card<Turbine>(),
        ModelDb.Card<Scrapyard>(),
        ModelDb.Card<PatentPending>(),
        ModelDb.Card<Governor>(),
        ModelDb.Card<MasterAssembly>()
    };
}
