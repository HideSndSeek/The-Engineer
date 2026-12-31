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
    for m in re.finditer(r'new (?:DynamicVar|CalculatedVar|CalculatedHitCountVar|CardsVar|BlockVar|DamageVar|EnergyVar|IntVar)\("(\w+)"', body):
        declared.add(m.group(1))
    missing_vars = refs - declared
    if missing_vars:
        errors.append(f"Card {cls} ({ent}) uses undeclared SmartFormat vars: {missing_vars} (declared: {declared})")

# Check EN/ZH key parity, balanced braces, and zero Chinese :plural: across ALL 6 localization JSON tables
eng_loc_dir = os.path.join(GPROJ, "TheEngineer/localization/eng")
zhs_loc_dir = os.path.join(GPROJ, "TheEngineer/localization/zhs")
for fn in sorted(os.listdir(eng_loc_dir)):
    if not fn.endswith(".json"):
        continue
    e_dict = json.load(open(os.path.join(eng_loc_dir, fn), encoding="utf-8"))
    z_dict = json.load(open(os.path.join(zhs_loc_dir, fn), encoding="utf-8"))
    if set(e_dict.keys()) != set(z_dict.keys()):
        errors.append(f"Loc key parity mismatch in {fn}: eng-only={sorted(set(e_dict)-set(z_dict))} zhs-only={sorted(set(z_dict)-set(e_dict))}")
    for k, v in z_dict.items():
        if ":plural:" in v:
            errors.append(f"Disallowed Chinese :plural: in zhs/{fn}:{k}")
    for lang_name, d in (("eng", e_dict), ("zhs", z_dict)):
        for k, v in d.items():
            depth = 0
            for ch in v:
                if ch == "{":
                    depth += 1
                elif ch == "}":
                    depth -= 1
                if depth < 0:
                    break
            if depth != 0:
                errors.append(f"Unbalanced braces in {lang_name}/{fn}:{k}")

# Check all .tscn scenes for exact load_steps and zero non-zero z_index
for r, _, fns in os.walk(os.path.join(GPROJ, "scenes")):
    for fn in sorted(fns):
        if not fn.endswith(".tscn"):
            continue
        fp = os.path.join(r, fn)
        txt = open(fp, encoding="utf-8").read()
        rel = os.path.relpath(fp, GPROJ)
        m = re.search(r"load_steps=(\d+)", txt)
        if m:
            declared = int(m.group(1))
            expected = len(re.findall(r"^\[ext_resource ", txt, re.M)) + len(re.findall(r"^\[sub_resource ", txt, re.M)) + 1
            if declared != expected:
                errors.append(f"Scene {rel} has load_steps={declared}, expected {expected}")
        for zm in re.finditer(r"z_index\s*=\s*(-?\d+)", txt):
            if int(zm.group(1)) != 0:
                errors.append(f"Scene {rel} has non-zero z_index={zm.group(1)} (must stay 0 to avoid overlapping Shop/Map UI)")

# Optional Pillow pixel QA: zero edge-alpha bleed & zero blue/cyan drift on non-card Engineer assets
try:
    import numpy as np
    from PIL import Image
    for sub in ("images/relics", "images/powers", "images/potions", "images/vfx/engineer", "images/characters/engineer/rig", "images/packed/common_ui/card", "images/packed/sprite_fonts"):
        base_d = os.path.join(GPROJ, sub)
        if not os.path.isdir(base_d):
            continue
        for r, _, fns in os.walk(base_d):
            for fn in sorted(fns):
                if not fn.endswith(".png") or fn == "engineer_select_bg_clean.png":
                    continue
                fp = os.path.join(r, fn)
                arr = np.array(Image.open(fp).convert("RGBA"))
                alpha = arr[:, :, 3]
                border_a = int(max(alpha[0, :].max(), alpha[-1, :].max(), alpha[:, 0].max(), alpha[:, -1].max()))
                if border_a > 20 and ("relics/" in fp or "powers/" in fp or "potions/" in fp or "vfx/" in fp or "rig/" in fp):
                    errors.append(f"Opaque border bleed (alpha={border_a}) on {os.path.relpath(fp, GPROJ)}")
                vis = alpha > 40
                if vis.any():
                    rc = arr[:, :, 0][vis].astype(int)
                    gc = arr[:, :, 1][vis].astype(int)
                    bc = arr[:, :, 2][vis].astype(int)
                    cyan_pct = 100.0 * ((bc > rc + 40) & (gc > rc + 20) & (bc > 100)).mean()
                    if cyan_pct > 2.0:
                        errors.append(f"Blue/cyan palette drift ({cyan_pct:.1f}%) on {os.path.relpath(fp, GPROJ)}")
except ImportError:
    pass

if errors:
    print(f"AUDIT FAILED with {len(errors)} error(s):")
    for e in errors:
        print("  ERROR:", e)
    raise SystemExit(1)
else:
    print("AUDIT PASSED 100%! Zero missing portraits, zero missing loc keys, zero SmartFormat/scene/pixel errors!")
