# The Engineer / 工程师

> **Slay the Spire 2** Original Playable Character Mod · 《杀戮尖塔2》原创角色 Mod

Take the initials of all 6 vanilla playable characters — **F**ool, **R**egent, **I**ronclad, **N**ecrobinder, **D**efect, **S**ilent — add **E**, and you spell **FRIENDS**. Meet **The Engineer（工程师）**, a banished Spirewright returning to dismantle the Spire she helped forge.

> **Credit / 说明**：本 Mod 的所有开发工作（机制设计、代码实现、美术资源、动画制作与中英双语本地化等）均由 **Gemini Neon** 独立完成。

---

## Features / 核心内容

- **91 Original Class Cards** (4 Basic, 20 Common, 38 Uncommon, 27 Rare, 2 Ancient, including 5 Multiplayer co-op cards, plus the signature **Cog** token)
- **9 Custom Relics** (including Touch of Orobas upgrade **Masterwork Wrench**, custom **Yummy Cookie** visuals, and **Sea Glass** support)
- **3 Original Potions** (*Torque Oil*, *Tinker's Flask*, *Liquid Brass*)
- **28 Custom Powers** with dedicated icons, custom starlight energy orb, bespoke combat VFX, and multi-pose character animations
- **Full English & Simplified Chinese Localization** + custom dialogue for all 9 Ancients
- **Native Multiplayer Support** and zero external mod dependencies

## Core Mechanics / 三大核心机制

1. **Torque & Pressure Lock（扭矩与锁压）**: Accumulate **Torque** to boost your next Attack's damage and/or your next Block card's Block; combine with **Pressure Lock**, **Overdrive**, and **Perpetual Engine** to preserve Torque across consecutive plays.
2. **In-Combat Upgrades & Prototypes（战中改造与原型机）**: Continuously upgrade cards mid-fight — **Prototype Cannon** upgrades every time you play a Cog while in Hand with no upgrade cap (evolving into *Refined Cannon* and *Masterwork Cannon*), alongside **Siege Engine**, **Celestial Craft Form**, and **Master Reality**.
3. **Cogs & Scrap Loops（齿轮与废料循环）**: 0-cost Retain/Exhaust **Cogs** fuel both Torque and Exhaust/Discard synergies (**Chain Saw**, **Teardown**, **Salvage**, **Scrapyard**, **Rebound Wrench**).

---

## Install / 安装方式

- **Steam Workshop**: Subscribe to [`The Engineer / 工程师`](https://steamcommunity.com/sharedfiles/filedetails/?id=3863835476) (AppID `2868840`) and enable it in-game.

## Build from Source / 从源码构建

Requires **.NET 9 SDK**, **Python 3** (with `Pillow`), and a local installation of *Slay the Spire 2*.

```bash
# 1. Compile TheEngineer.dll
dotnet build -c Release

# 2. Pack TheEngineer.pck (Godot 4.5.1 PCK v3)
python3 scripts/build_pck.py

# 3. Run automated localization / asset / scene audit
python3 scripts/audit_mod.py
```

Copy `bin/Release/net9.0/TheEngineer.dll`, `build/TheEngineer.pck`, and `TheEngineer.json` into your Slay the Spire 2 `mods/TheEngineer/` folder.

## Automated Trailer Choreographer / 自动化片场录屏工具

The opt-in in-game trailer choreographer (`EngineerShowcaseDirector.cs`) used to record our 1080p60 showcase trailer is open-sourced under [`tools/showcase/`](tools/showcase/README.md). It is excluded from default builds (`-p:IncludeShowcaseDirector=true` opt-in only) so it never ships in the production mod DLL.

## License

[MIT](LICENSE)
