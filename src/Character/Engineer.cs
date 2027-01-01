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
    public override CharacterGender Gender => CharacterGender.Feminine;

    protected override CharacterModel? UnlocksAfterRunAs => null;

    public override Color NameColor => new Color("E6A8FF");

    public override Color DreadNameColor => new Color("F5B8E8C0");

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

    public override Color EnergyLabelOutlineColor => new Color("321445FF");

    public override Color DialogueColor => new Color("2A153D");

    public override VfxColor SpeechBubbleColor => VfxColor.Purple;

    public override Color MapDrawingColor => new Color("D88CFF");

    public override Color RemoteTargetingLineColor => new Color("F2A2E8");

    public override Color RemoteTargetingLineOutline => new Color("3A154A");

    public override string CharacterSelectSfx => "event:/sfx/characters/defect/defect_select";

    public override string DeathSfx => "event:/sfx/characters/defect/defect_die";

    public override string CharacterTransitionSfx => "event:/sfx/ui/wipe_ironclad";

    protected override IEnumerable<string> ExtraAssetPaths => new[]
    {
        "res://images/ui/top_panel/character_icon_engineer_outline.png",
        "res://materials/cards/frames/card_frame_engineer_mat.tres",
        "res://images/relics/yummy_cookie_engineer.png",
        "res://images/relics/yummy_cookie_engineer_outline.png",
        "res://images/vfx/engineer/engineer_holo_gear_ring.png",
        "res://images/vfx/engineer/engineer_holo_gear_small.png",
        "res://images/vfx/engineer/engineer_star_flare.png",
        "res://images/vfx/engineer/eng_vfx_zzz.png",
        "res://images/vfx/engineer/eng_vfx_cog_particle.png",
        "res://images/vfx/engineer/eng_vfx_smith_burst.png",
        "res://images/vfx/engineer/eng_vfx_slash_arc.png",
        "res://images/vfx/engineer/eng_vfx_beam_core.png",
        "res://images/vfx/engineer/eng_vfx_rivet_mega.png",
        "res://images/vfx/engineer/eng_vfx_saw_disc.png",
        "res://images/vfx/engineer/eng_vfx_shield_hex.png",
        "res://images/vfx/engineer/eng_vfx_lightning_bolt.png",
        "res://images/characters/engineer/rig/eng_expr_blink.png",
        "res://images/characters/engineer/rig/eng_expr_focus.png",
        "res://images/characters/engineer/rig/eng_expr_happy.png",
        "res://images/characters/engineer/rig/eng_expr_cozy.png",
        "res://images/characters/engineer/rig/eng_expr_wince.png",
        "res://images/characters/engineer/rig/eng_expr_sleep.png",
        "res://images/characters/engineer/rig/eng_expr_dead.png",
        "res://images/characters/engineer/engineer_select_bg_wide.png",
        "res://images/characters/engineer/rig/sel_flow_mask.png",
        "res://images/characters/engineer/rig/sel_expr_blink_clean.png"
    };

    public override List<string> GetArchitectAttackVfx() => new List<string>
    {
        "vfx/vfx_attack_blunt",
        "vfx/vfx_attack_slash",
        "vfx/vfx_heavy_blunt"
    };
}
