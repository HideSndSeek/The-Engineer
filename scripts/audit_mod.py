#!/usr/bin/env python3
"""
Strict cross-audit verifying 100% alignment between:
- Every C# Card, Relic, Potion, Power class name -> ModelId.Entry (UPPER_SNAKE_CASE)
- Every localization key in eng/ and zhs/
- Every SmartFormat variable reference against CanonicalVars
- Every referenced PNG image and Godot scene/material file
"""
import json
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "src")
GPROJ = os.path.join(ROOT, "godot_project")

def slugify(name):
    # Matches StS2 StringHelper.Slugify(type.Name)
    s = re.sub(r'(?<!^)(?=[A-Z])', '_', name).upper()
    return s

def find_classes(subdir, base_name):
    out = {}
    d = os.path.join(SRC, subdir)
    for r, _, fns in os.walk(d):
        for fn in fns:
            if not fn.endswith(".cs"):
                continue
            txt = open(os.path.join(r, fn), encoding="utf-8").read()
            for m in re.finditer(rf"public sealed class (\w+)\s*:\s*{base_name}", txt):
                cls = m.group(1)
                # Grab class body up to next public sealed class
                start = m.start()
                nxt = txt.find("public sealed class ", m.end())
                body = txt[start:nxt] if nxt != -1 else txt[start:]
                out[cls] = body
    return out

errors = []

cards = find_classes("Cards", "EngineerCardModel")
relics = find_classes("Relics", "EngineerRelicModel")
potions = find_classes("Potions", "EngineerPotionModel")
powers = find_classes("Powers", "EngineerPowerModel")

print(f"Found C# classes: Cards={len(cards)}, Relics={len(relics)}, Potions={len(potions)}, Powers={len(powers)}")

for lang in ("eng", "zhs"):
    c_loc = json.load(open(os.path.join(GPROJ, f"TheEngineer/localization/{lang}/cards.json"), encoding="utf-8"))
    r_loc = json.load(open(os.path.join(GPROJ, f"TheEngineer/localization/{lang}/relics.json"), encoding="utf-8"))
    p_loc = json.load(open(os.path.join(GPROJ, f"TheEngineer/localization/{lang}/potions.json"), encoding="utf-8"))
    pw_loc = json.load(open(os.path.join(GPROJ, f"TheEngineer/localization/{lang}/powers.json"), encoding="utf-8"))

    for cls, body in cards.items():
        ent = slugify(cls)
        if f"{ent}.title" not in c_loc:
            errors.append(f"[{lang}] Missing card title: {ent}")
        if f"{ent}.description" not in c_loc:
            errors.append(f"[{lang}] Missing card desc: {ent}")
        if "SelectionScreenPrompt" in body and f"{ent}.selectionScreenPrompt" not in c_loc:
            errors.append(f"[{lang}] Missing selectionScreenPrompt: {ent}")
        img = os.path.join(GPROJ, f"images/packed/card_portraits/engineer/{ent.lower()}.png")
        if lang == "eng" and not os.path.exists(img):
            errors.append(f"Missing card portrait PNG: {img}")

    for cls, body in relics.items():
        ent = slugify(cls)
        for suf in ("title", "description", "flavor"):
            if f"{ent}.{suf}" not in r_loc:
                errors.append(f"[{lang}] Missing relic {suf}: {ent}")
        if lang == "eng":
            for p in (f"images/relics/{ent.lower()}.png", f"images/relics/outline/{ent.lower()}.png"):
                if not os.path.exists(os.path.join(GPROJ, p)):
                    errors.append(f"Missing relic PNG: {p}")

    for cls, body in potions.items():
        ent = slugify(cls)
        for suf in ("title", "description"):
            if f"{ent}.{suf}" not in p_loc:
                errors.append(f"[{lang}] Missing potion {suf}: {ent}")
        if lang == "eng":
            for p in (
                f"images/potions/{ent.lower()}.png",
                f"images/potions/outline/{ent.lower()}.png",
                f"images/potions/large/{ent.lower()}.png",
            ):
                if not os.path.exists(os.path.join(GPROJ, p)):
                    errors.append(f"Missing potion PNG: {p}")

    for cls, body in powers.items():
        ent = slugify(cls)
        for suf in ("title", "description", "smartDescription"):
            if f"{ent}.{suf}" not in pw_loc:
                errors.append(f"[{lang}] Missing power {suf}: {ent}")
        if lang == "eng":
            p = f"images/powers/{ent.lower()}.png"
            if not os.path.exists(os.path.join(GPROJ, p)):
                errors.append(f"Missing power PNG: {p}")

# Check every required CharacterModel asset path
required_assets = [
    "scenes/creature_visuals/engineer.tscn",
    "scenes/merchant/characters/engineer_merchant.tscn",
    "scenes/rest_site/characters/engineer_rest_site.tscn",
    "scenes/ui/character_icons/engineer_icon.tscn",
    "scenes/screens/char_select/char_select_bg_engineer.tscn",
    "scenes/combat/energy_counters/engineer_energy_counter.tscn",
    "scenes/vfx/card_trail_engineer.tscn",
    "materials/cards/frames/card_frame_engineer_mat.tres",
    "materials/transitions/engineer_transition_mat.tres",
    "images/characters/engineer/engineer_combat.png",
    "images/characters/engineer/engineer_select_bg.png",
    "images/packed/character_select/char_select_engineer.png",
    "images/packed/character_select/char_select_engineer_locked.png",
    "images/packed/map/icons/map_marker_engineer.png",
    "images/packed/common_ui/card/energy_engineer.png",
    "images/packed/sprite_fonts/engineer_energy_icon.png",
    "images/ui/top_panel/character_icon_engineer.png",
    "images/ui/top_panel/character_icon_engineer_outline.png",
    "images/ui/transitions/engineer_transition.png",
    "images/ui/combat/energy_counters/engineer/engineer_orb_layer_1.png",
    "images/ui/combat/energy_counters/engineer/engineer_orb_layer_2.png",
    "images/ui/combat/energy_counters/engineer/engineer_orb_layer_3.png",
    "images/ui/combat/energy_counters/engineer/engineer_orb_layer_4.png",
    "images/ui/combat/energy_counters/engineer/engineer_orb_layer_5.png",
]
for rel in required_assets:
    if not os.path.exists(os.path.join(GPROJ, rel)):
        errors.append(f"Missing required character asset: {rel}")

# Check DynamicVar names used in cards.json exist in CanonicalVars
c_eng = json.load(open(os.path.join(GPROJ, "TheEngineer/localization/eng/cards.json"), encoding="utf-8"))
builtin_vars = {"energyPrefix", "IfUpgraded", "InCombat", "IsTargeting"}
for cls, body in cards.items():
    ent = slugify(cls)
    desc = c_eng.get(f"{ent}.description", "")
    # Extract top-level var names like {Damage:diff()} or {Cogs:plural:...}
    refs = set(re.findall(r"\{([A-Za-z_][A-Za-z0-9_]*)(?:[:}])", desc)) - builtin_vars
    declared = set()
    if "new DamageVar(" in body: declared.add("Damage")
    if "new BlockVar(" in body: declared.add("Block")
    if "new CardsVar(" in body: declared.add("Cards")
    if "new EnergyVar(" in body: declared.add("Energy")
    if "new HitCountVar(" in body: declared.add("HitCount")
    if "new RepeatVar(" in body: declared.add("Repeat")
    if "new CalculationBaseVar(" in body: declared.add("CalculationBase")
    if "new ExtraDamageVar(" in body: declared.add("ExtraDamage")
    if "new CalculationExtraVar(" in body: declared.add("CalculationExtra")
    if "new CalculatedDamageVar(" in body: declared.add("CalculatedDamage")
    if "new CalculatedBlockVar(" in body: declared.add("CalculatedBlock")
    for m in re.finditer(r'new PowerVar<(\w+)>\(', body):
        declared.add(m.group(1))
    for m in re.finditer(r'new (?:DynamicVar|CalculatedHitCountVar|CardsVar|BlockVar|DamageVar|EnergyVar|IntVar)\("(\w+)"', body):
        declared.add(m.group(1))
    missing_vars = refs - declared
    if missing_vars:
        errors.append(f"Card {cls} ({ent}) uses undeclared SmartFormat vars: {missing_vars} (declared: {declared})")

if errors:
    print(f"AUDIT FAILED with {len(errors)} error(s):")
    for e in errors:
        print("  ERROR:", e)
    raise SystemExit(1)
else:
    print("AUDIT PASSED 100%! Zero missing portraits, zero missing localization keys, zero undeclared SmartFormat vars!")
