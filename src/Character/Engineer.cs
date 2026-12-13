using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Characters;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Relics;

namespace TheEngineer.Character;

public sealed class Engineer : CharacterModel
{
    public override CharacterGender Gender => CharacterGender.Masculine;

    protected override CharacterModel? UnlocksAfterRunAs => null;

    public override Color NameColor => new Color("2AEBBE");

    public override Color DreadNameColor => new Color("55F5CE C0".Replace(" ", ""));

    public override int StartingHp => 75;

    public override int StartingGold => 99;

    public override int MaxEnergy => 3;

    public override float AttackAnimDelay => 0.15f;

    public override float CastAnimDelay => 0.25f;

    public override CardPoolModel CardPool => ModelDb.CardPool<EngineerCardPool>();

    public override RelicPoolModel RelicPool => ModelDb.RelicPool<EngineerRelicPool>();

    public override PotionPoolModel PotionPool => ModelDb.PotionPool<EngineerPotionPool>();

    public override IEnumerable<CardModel> StartingDeck => new CardModel[]
    {
        ModelDb.Card<StrikeEngineer>(),
        ModelDb.Card<StrikeEngineer>(),
        ModelDb.Card<StrikeEngineer>(),
        ModelDb.Card<StrikeEngineer>(),
        ModelDb.Card<DefendEngineer>(),
        ModelDb.Card<DefendEngineer>(),
        ModelDb.Card<DefendEngineer>(),
        ModelDb.Card<DefendEngineer>(),
        ModelDb.Card<Rivet>(),
        ModelDb.Card<Calibrate>()
    };

    public override IReadOnlyList<RelicModel> StartingRelics => new RelicModel[]
    {
        ModelDb.Relic<PocketWrench>()
    };

    public override Color EnergyLabelOutlineColor => new Color("153B38FF");

    public override Color DialogueColor => new Color("183D3B");

    public override VfxColor SpeechBubbleColor => VfxColor.Cyan;

    public override Color MapDrawingColor => new Color("26A69A");

    public override Color RemoteTargetingLineColor => new Color("4CE0C6");

    public override Color RemoteTargetingLineOutline => new Color("133836");

    public override string CharacterSelectSfx => "event:/sfx/characters/defect/defect_select";

    public override string DeathSfx => "event:/sfx/characters/defect/defect_die";

    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_defect";

    protected override IEnumerable<string> ExtraAssetPaths => new[]
    {
        "res://images/ui/top_panel/character_icon_engineer_outline.png",
        "res://materials/cards/frames/card_frame_engineer_mat.tres"
    };

    public override List<string> GetArchitectAttackVfx() => new List<string>
    {
        "vfx/vfx_attack_blunt",
        "vfx/vfx_attack_slash",
        "vfx/vfx_heavy_blunt"
    };
}
