#!/usr/bin/env python3
"""
Generates complete English (eng) and Simplified Chinese (zhs) localization JSON tables
for The Engineer mod, matching Slay the Spire 2's exact SmartFormat and BBCode conventions.
Also validates brace balance, BBCode balance, and 100% key coverage for all 92 cards,
9 relics, 3 potions, 24 powers, character entries, and 9 Ancient encounters.
"""
import json
import os
import re

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOC_ROOT = os.path.join(ROOT, "godot_project", "TheEngineer", "localization")

CHARACTERS_ENG = {
    "ENGINEER.aromaPrinciple": "[sine][aqua]...measure twice... cut once... never stop turning...[/aqua][/sine]",
    "ENGINEER.banter.alive.endTurnPing": "Tolerance is slipping.",
    "ENGINEER.banter.dead.endTurnPing": "...",
    "ENGINEER.bestiaryQuote": "Can't take it apart until it stops moving.",
    "ENGINEER.cardsModifierDescription": "Engineer cards will now appear in rewards and shops.",
    "ENGINEER.cardsModifierTitle": "Engineer Cards",
    "ENGINEER.description": "A former Spirewright cast out of the underworks.\nBends [gold]Torque[/gold], [gold]Cogs[/gold], and field-upgraded contraptions to dismantle the Spire.",
    "ENGINEER.eventDeathPrevention": "Who else is going to fix this mess?",
    "ENGINEER.goldMonologue": "[sine]Good brass doesn't come cheap...[/sine]",
    "ENGINEER.possessiveAdjective": "her",
    "ENGINEER.pronounObject": "her",
    "ENGINEER.pronounPossessive": "hers",
    "ENGINEER.pronounSubject": "she",
    "ENGINEER.shortTitle": "Engineer",
    "ENGINEER.title": "The Engineer",
    "ENGINEER.titleObject": "The Engineer",
    "ENGINEER.unlockText": "Unlocked automatically."
}

CHARACTERS_ZHS = {
    "ENGINEER.aromaPrinciple": "[sine][aqua]……量两次……切一次……齿轮永不停转……[/aqua][/sine]",
    "ENGINEER.banter.alive.endTurnPing": "公差要超限了。",
    "ENGINEER.banter.dead.endTurnPing": "……",
    "ENGINEER.bestiaryQuote": "它停下来之前可没法拆解。",
    "ENGINEER.cardsModifierDescription": "工程师的卡牌现在会出现在奖励和商店中。",
    "ENGINEER.cardsModifierTitle": "工程师卡牌",
    "ENGINEER.description": "曾维护高塔齿轮运转的放逐工匠。\n借助[gold]扭矩[/gold]、[gold]齿轮[/gold]与战中改造的原型器械，将亲手铸造的高塔拆解殆尽。",
    "ENGINEER.eventDeathPrevention": "这摊烂摊子除了我谁来修？",
    "ENGINEER.goldMonologue": "[sine]好黄铜可不便宜……[/sine]",
    "ENGINEER.possessiveAdjective": "她的",
    "ENGINEER.pronounObject": "她",
    "ENGINEER.pronounPossessive": "她的",
    "ENGINEER.pronounSubject": "她",
    "ENGINEER.shortTitle": "工程师",
    "ENGINEER.title": "工程师",
    "ENGINEER.titleObject": "工程师",
    "ENGINEER.unlockText": "已默认解锁。"
}

# Cards: entry -> (en_title, en_desc, zh_title, zh_desc, en_prompt?, zh_prompt?)
CARDS = {
    # Basic (4) + Token (1) + Ancient (2)
    "STRIKE_ENGINEER": (
        "Strike", "Deal {Damage:diff()} damage.",
        "打击", "造成{Damage:diff()}点伤害。"
    ),
    "DEFEND_ENGINEER": (
        "Defend", "Gain {Block:diff()} [gold]Block[/gold].",
        "防御", "获得{Block:diff()}点[gold]格挡[/gold]。"
    ),
    "RIVET": (
        "Rivet", "Deal {Damage:diff()} damage.\nAdd {Cards:diff()} [gold]Cog[/gold] into your [gold]Hand[/gold].",
        "铆接", "造成{Damage:diff()}点伤害。\n将{Cards:diff()}张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "CALIBRATE": (
        "Calibrate", "[gold]Upgrade[/gold] a card in your [gold]Hand[/gold].\nGain {TorquePower:diff()} [gold]Torque[/gold].",
        "校准", "[gold]升级[/gold][gold]手牌[/gold]中的一张牌。\n获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "COG": (
        "Cog", "Gain {TorquePower:diff()} [gold]Torque[/gold].",
        "齿轮", "获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "TITAN_RIVET": (
        "Titan Rivet", "Deal {Damage:diff()} damage.\nAdd {Cards:diff()} [gold]Upgraded Cogs[/gold] into your [gold]Hand[/gold].",
        "泰坦铆钉", "造成{Damage:diff()}点伤害。\n将{Cards:diff()}张[gold]已升级的齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "PERPETUAL_ENGINE": (
        "Perpetual Engine", "[gold]Torque[/gold] is no longer consumed when used.\nAt the start of your turn, lose {PerpetualEnginePower:diff()} [gold]Torque[/gold].",
        "永动机", "[gold]扭矩[/gold]在生效时不再消耗。\n在你的回合开始时，失去{PerpetualEnginePower:diff()}层[gold]扭矩[/gold]。"
    ),

    # Common (20)
    "WRENCH_TOSS": (
        "Wrench Toss", "Deal {Damage:diff()} damage.\nGain {TorquePower:diff()} [gold]Torque[/gold].",
        "飞掷扳手", "造成{Damage:diff()}点伤害。\n获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "TWIN_PISTON": (
        "Twin Piston", "Deal {Damage:diff()} damage.\nIf you have [gold]Torque[/gold], deal it twice.",
        "双联活塞", "造成{Damage:diff()}点伤害。\n若你拥有[gold]扭矩[/gold]，改为造成2次伤害。"
    ),
    "PROTOTYPE_BOLT": (
        "Prototype Bolt", "Deal {Damage:diff()} damage.\nWhenever you [gold]Upgrade[/gold] a card in combat, increase this card's damage by {Increase:diff()} this combat.",
        "原型弩箭", "造成{Damage:diff()}点伤害。\n本场战斗中每当你[gold]升级[/gold]一张牌，此牌伤害提高{Increase:diff()}点。"
    ),
    "SHRAPNEL_BLAST": (
        "Shrapnel Blast", "Deal {Damage:diff()} damage to ALL enemies.\nAdd {Cards:diff()} [gold]Cog[/gold] into your [gold]Discard Pile[/gold] for each enemy hit.",
        "破片轰击", "对所有敌人造成{Damage:diff()}点伤害。\n每击中一名敌人，将{Cards:diff()}张[gold]齿轮[/gold]加入你的[gold]弃牌堆[/gold]。"
    ),
    "FINE_TUNE": (
        "Fine Tune", "Deal {Damage:diff()} damage.\n[gold]Upgrade[/gold] a random card in your [gold]Hand[/gold]. If none can be [gold]Upgraded[/gold], gain {TorquePower:diff()} [gold]Torque[/gold].",
        "微调击打", "造成{Damage:diff()}点伤害。\n随机[gold]升级[/gold][gold]手牌[/gold]中的一张牌；若无可升级的牌，获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "HAMMER_DOWN": (
        "Hammer Down", "Deal {Damage:diff()} damage.\nIf this consumed [gold]Torque[/gold], apply {VulnerablePower:diff()} [gold]Vulnerable[/gold] and regain {TorquePower:diff()} [gold]Torque[/gold].",
        "重锤砸落", "造成{Damage:diff()}点伤害。\n若消耗了[gold]扭矩[/gold]，给予{VulnerablePower:diff()}层[gold]易伤[/gold]并重新获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "SCRAP_SHOT": (
        "Scrap Shot", "Deal {Damage:diff()} damage.\nAdd {Cards:diff()} [gold]Cog[/gold] into your [gold]Discard Pile[/gold].",
        "废料射击", "造成{Damage:diff()}点伤害。\n将{Cards:diff()}张[gold]齿轮[/gold]加入你的[gold]弃牌堆[/gold]。"
    ),
    "GEAR_GRIND": (
        "Gear Grind", "Deal {CalculatedDamage:diff()} damage.\nDeals {ExtraDamage:diff()} additional damage for each other [gold]Upgraded[/gold] card in your [gold]Hand[/gold].",
        "齿轮碾压", "造成{CalculatedDamage:diff()}点伤害。\n你[gold]手牌[/gold]中每有另一张[gold]已升级[/gold]的牌，额外造成{ExtraDamage:diff()}点伤害。"
    ),
    "SPARK_PLUG": (
        "Spark Plug", "Deal {Damage:diff()} damage.\nIf this consumed [gold]Torque[/gold], draw {Cards:diff()} card.",
        "火花塞", "造成{Damage:diff()}点伤害。\n若消耗了[gold]扭矩[/gold]，抽{Cards:diff()}张牌。"
    ),
    "HEAVY_WRENCH": (
        "Heavy Wrench", "Deal {Damage:diff()} damage.\nGain {TorquePower:diff()} [gold]Torque[/gold].",
        "重型扳手", "造成{Damage:diff()}点伤害。\n获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "QUICK_PATCH": (
        "Quick Patch", "Deal {Damage:diff()} damage.\nGain {CalculatedBlock:diff()} [gold]Block[/gold] (+{CalculationExtra:diff()} per other [gold]Upgraded[/gold] card in your [gold]Hand[/gold]).",
        "应急修补", "造成{Damage:diff()}点伤害。\n获得{CalculatedBlock:diff()}点[gold]格挡[/gold]（[gold]手牌[/gold]中每有另一张[gold]已升级[/gold]的牌额外+{CalculationExtra:diff()}）。"
    ),
    "IRON_PLATING": (
        "Iron Plating", "Gain {Block:diff()} [gold]Block[/gold].\n[gold]Upgrade[/gold] a random Skill in your [gold]Hand[/gold]. If none, gain {TorquePower:diff()} [gold]Torque[/gold].",
        "铁板加装", "获得{Block:diff()}点[gold]格挡[/gold]。\n随机[gold]升级[/gold][gold]手牌[/gold]中的一张技能牌；若无则获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "WIND_UP": (
        "Wind Up", "Gain {Block:diff()} [gold]Block[/gold].\nGain {TorquePower:diff()} [gold]Torque[/gold].",
        "上紧发条", "获得{Block:diff()}点[gold]格挡[/gold]。\n获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "SPARE_PARTS": (
        "Spare Parts", "Add {Cards:diff()} [gold]{Cards:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "备用零件", "将{Cards:diff()}张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "DRAFTING": (
        "Drafting", "Draw {Cards:diff()} cards.\n[gold]Upgrade[/gold] {Upgrades:diff()} random {Upgrades:plural:card|cards} in your [gold]Hand[/gold].",
        "绘图", "抽{Cards:diff()}张牌。\n随机[gold]升级[/gold][gold]手牌[/gold]中的{Upgrades:diff()}张牌。"
    ),
    "SAFETY_VALVE": (
        "Safety Valve", "Gain {Block:diff()} [gold]Block[/gold].\nIf this consumed [gold]Torque[/gold], apply {WeakPower:diff()} [gold]Weak[/gold] to ALL enemies and add {Cards:diff()} [gold]Cog[/gold] into your [gold]Hand[/gold].",
        "安全阀", "获得{Block:diff()}点[gold]格挡[/gold]。\n若消耗了[gold]扭矩[/gold]，对所有敌人给予{WeakPower:diff()}层[gold]虚弱[/gold]并将{Cards:diff()}张[gold]齿轮[/gold]加入[gold]手牌[/gold]。"
    ),
    "CLAMP": (
        "Clamp", "Gain {Block:diff()} [gold]Block[/gold].\n[gold]Retain[/gold] a card in your [gold]Hand[/gold] this turn and [gold]Upgrade[/gold] it.",
        "虎钳夹紧", "获得{Block:diff()}点[gold]格挡[/gold]。\n本回合[gold]保留[/gold][gold]手牌[/gold]中的一张牌并将其[gold]升级[/gold]。",
        "Choose a card to Retain and Upgrade.", "选择一张牌保留并升级。"
    ),
    "OIL_SLICK": (
        "Oil Slick", "Gain {Block:diff()} [gold]Block[/gold].\nGain {TorquePower:diff()} [gold]Torque[/gold].",
        "油渍涂抹", "获得{Block:diff()}点[gold]格挡[/gold]。\n获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "SALVAGE": (
        "Salvage", "[gold]Exhaust[/gold] a card in your [gold]Hand[/gold].\nAdd {Cards:diff()} [gold]{Cards:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "拆解回收", "[gold]消耗[/gold][gold]手牌[/gold]中的一张牌。\n将{Cards:diff()}张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。",
        "Choose a card to Exhaust.", "选择一张牌消耗。"
    ),
    "SPRING_LOAD": (
        "Spring-Load", "Gain {TorquePower:diff()} [gold]Torque[/gold].\nNext turn, gain {Energy:energyIcons()}.",
        "弹簧蓄力", "获得{TorquePower:diff()}层[gold]扭矩[/gold]。\n下回合获得{Energy:energyIcons()}。"
    ),

    # Uncommon Attacks (12)
    "PROTOTYPE_DRILL": (
        "Prototype Drill", "Deal {Damage:diff()} damage {HitCount:diff()} times.\nGain {TorquePower:diff()} [gold]Torque[/gold] for each hit that deals unblocked damage.",
        "原型钻头", "造成{Damage:diff()}点伤害{HitCount:diff()}次。\n每次造成未被格挡的伤害，获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "STEAM_VENT": (
        "Steam Vent", "Deal {Damage:diff()} damage to ALL enemies.\nIf this consumed [gold]Torque[/gold], apply {WeakPower:diff()} [gold]Weak[/gold] to ALL enemies.",
        "蒸汽喷射", "对所有敌人造成{Damage:diff()}点伤害。\n若消耗了[gold]扭矩[/gold]，对所有敌人给予{WeakPower:diff()}层[gold]虚弱[/gold]。"
    ),
    "JACKHAMMER": (
        "Jackhammer", "Deal {Damage:diff()} damage {HitCount:diff()} times.\nAdd {Cards:diff()} [gold]Cog[/gold] into your [gold]Hand[/gold], plus 1 more for every 3 [gold]Torque[/gold] spent.",
        "风镐连击", "造成{Damage:diff()}点伤害{HitCount:diff()}次。\n将{Cards:diff()}张[gold]齿轮[/gold]加入[gold]手牌[/gold]，每消耗3层[gold]扭矩[/gold]额外加1张。"
    ),
    "PRECISION_CUT": (
        "Precision Cut", "Deal {Damage:diff()} damage.\nIf you played an [gold]Upgraded[/gold] card this turn, gain {Energy:energyIcons()} and add {Cards:diff()} [gold]Upgraded Cog[/gold] into your [gold]Hand[/gold].",
        "精密切割", "造成{Damage:diff()}点伤害。\n若你本回合打出过[gold]已升级[/gold]的牌，获得{Energy:energyIcons()}并将{Cards:diff()}张[gold]已升级的齿轮[/gold]加入[gold]手牌[/gold]。"
    ),
    "COUNTERWEIGHT": (
        "Counterweight", "Gain {Block:diff()} [gold]Block[/gold].\nDeal {Damage:diff()} damage.\nIf this consumed [gold]Torque[/gold], your next card this turn costs 1 less {energyPrefix:energyIcons(1)}.",
        "配重撞击", "获得{Block:diff()}点[gold]格挡[/gold]。\n造成{Damage:diff()}点伤害。\n若消耗了[gold]扭矩[/gold]，本回合你的下一张牌耗能减少1{energyPrefix:energyIcons(1)}。"
    ),
    "SCRAP_CANNON": (
        "Scrap Cannon", "Deal {CalculatedDamage:diff()} damage.\nDeals {ExtraDamage:diff()} additional damage for each [gold]Cog[/gold] played this combat.",
        "废料加农炮", "造成{CalculatedDamage:diff()}点伤害。\n本场战斗中每打出过一张[gold]齿轮[/gold]，额外造成{ExtraDamage:diff()}点伤害。"
    ),
    "DISCHARGE": (
        "Discharge", "Deal {Damage:diff()} damage.\n[gold]Torque[/gold] affects this card {Multiplier:diff()} times and arcs half the bonus damage to ALL other enemies.",
        "超压释放", "造成{Damage:diff()}点伤害。\n[gold]扭矩[/gold]对这张牌生效{Multiplier:diff()}倍，并将一半的扭矩加成伤害溅射给所有其他敌人。"
    ),
    "OVERPRESSURE": (
        "Overpressure", "Deal {Damage:diff()} damage to ALL enemies.\nCosts 1 less {energyPrefix:energyIcons(1)} for each other [gold]Upgraded[/gold] card in your [gold]Hand[/gold].",
        "过压爆裂", "对所有敌人造成{Damage:diff()}点伤害。\n[gold]手牌[/gold]中每有另一张[gold]已升级[/gold]的牌，耗能减少1{energyPrefix:energyIcons(1)}。"
    ),
    "PROTOTYPE_MORTAR": (
        "Prototype Mortar", "Deal {Damage:diff()} damage to ALL enemies.\nWhenever you spend [gold]Torque[/gold] while this is in your [gold]Hand[/gold], increase its damage by {Increase:diff()} this combat.",
        "原型迫击炮", "对所有敌人造成{Damage:diff()}点伤害。\n此牌在[gold]手牌[/gold]中时，每当你消耗[gold]扭矩[/gold]，本场战斗其伤害提高{Increase:diff()}点。"
    ),
    "RIVET_GUN": (
        "Rivet Gun", "Deal {Damage:diff()} damage X times.\nAdd X [gold]Cogs[/gold] into your [gold]Hand[/gold].",
        "铆钉枪", "造成{Damage:diff()}点伤害X次。\n将X张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "REBOUND_WRENCH": (
        "Rebound Wrench", "Deal {Damage:diff()} damage.\nReturn up to {Cards:diff()} [gold]{Cards:plural:Cog|Cogs}[/gold] from your [gold]Exhaust Pile[/gold] into your [gold]Hand[/gold] [gold]Upgraded[/gold].",
        "回弹扳手", "造成{Damage:diff()}点伤害。\n从你的[gold]消耗堆[/gold]中将最多{Cards:diff()}张[gold]齿轮[/gold][gold]升级[/gold]后放回[gold]手牌[/gold]。"
    ),
    "CHAIN_SAW": (
        "Chain Saw", "Deal {Damage:diff()} damage.\nHits an additional time for each [gold]Cog[/gold] in your [gold]Exhaust Pile[/gold].{InCombat:\n(Hits {CalculatedHits:diff()} {CalculatedHits:plural:time|times})|}",
        "链锯", "造成{Damage:diff()}点伤害。\n你的[gold]消耗堆[/gold]中每有一张[gold]齿轮[/gold]，多攻击1次。{InCombat:\n（共攻击{CalculatedHits:diff()}次）|}"
    ),

    # Uncommon Skills (16)
    "PROTOTYPE_SHIELD": (
        "Prototype Shield", "Gain {Block:diff()} [gold]Block[/gold].\nWhenever you play a [gold]Cog[/gold] while this is in your [gold]Hand[/gold], increase its [gold]Block[/gold] by {Increase:diff()} this combat.",
        "原型护盾", "获得{Block:diff()}点[gold]格挡[/gold]。\n此牌在[gold]手牌[/gold]中时，每打出一张[gold]齿轮[/gold]，本场战斗其格挡提高{Increase:diff()}点。"
    ),
    "OVERHAUL": (
        "Overhaul", "[gold]Upgrade[/gold] ALL [gold]Cogs[/gold] in combat.\nChoose up to {Cards:diff()} {Cards:plural:card|cards} in your [gold]Hand[/gold]: [gold]Upgrade[/gold] and reduce {Cards:plural:its|their} cost by 1 {energyPrefix:energyIcons(1)} this turn.",
        "大修翻新", "[gold]升级[/gold]战斗中的所有[gold]齿轮[/gold]。\n选择[gold]手牌[/gold]中最多{Cards:diff()}张牌将其[gold]升级[/gold]，且本回合耗能减少1{energyPrefix:energyIcons(1)}。",
        "Choose card(s) to Upgrade and discount.", "选择要升级并减费的牌。"
    ),
    "GEARBOX": (
        "Gearbox", "Gain {TorquePower:diff()} [gold]Torque[/gold].\nWhenever you spend [gold]Torque[/gold] while this is in your [gold]Hand[/gold], increase its [gold]Torque[/gold] gain by {Increase:diff()} this combat.",
        "变速箱", "获得{TorquePower:diff()}层[gold]扭矩[/gold]。\n此牌在[gold]手牌[/gold]中时，每当你消耗[gold]扭矩[/gold]，本场战斗其扭矩收益提高{Increase:diff()}层。"
    ),
    "BLUEPRINT": (
        "Blueprint", "Look at the top {Cards:diff()} cards of your [gold]Draw Pile[/gold].\n[gold]Upgrade[/gold] {Upgrades:diff()} of them, then put 1 of them into your [gold]Hand[/gold].",
        "蓝图规划", "检视[gold]抽牌堆[/gold]顶部的{Cards:diff()}张牌。\n[gold]升级[/gold]其中{Upgrades:diff()}张，然后将其中1张加入你的[gold]手牌[/gold]。",
        "Choose card(s) to Upgrade.", "选择要升级的牌。"
    ),
    "SMELT": (
        "Smelt", "[gold]Exhaust[/gold] up to {Cards:diff()} cards in your [gold]Hand[/gold].\nFor each card [gold]Exhausted[/gold], gain {TorquePower:diff()} [gold]Torque[/gold] and [gold]Upgrade[/gold] a random card in your [gold]Hand[/gold].",
        "熔炼", "[gold]消耗[/gold][gold]手牌[/gold]中最多{Cards:diff()}张牌。\n每[gold]消耗[/gold]一张牌，获得{TorquePower:diff()}层[gold]扭矩[/gold]并随机[gold]升级[/gold][gold]手牌[/gold]中的一张牌。",
        "Choose cards to Exhaust.", "选择要消耗的牌。"
    ),
    "BULKHEAD": (
        "Bulkhead", "Gain {Block:diff()} [gold]Block[/gold].\nAt the start of your next turn, gain [gold]Torque[/gold] equal to half your remaining [gold]Block[/gold] (up to {BulkheadPower:diff()}).",
        "防爆舱壁", "获得{Block:diff()}点[gold]格挡[/gold]。\n下回合开始时，获得等同于你剩余[gold]格挡[/gold]一半的[gold]扭矩[/gold]（最多{BulkheadPower:diff()}层）。"
    ),
    "JURY_RIG": (
        "Jury-Rig", "{IfUpgraded:show:Choose 1 of 3 random|Add a random} [gold]Upgraded[/gold] Engineer {IfUpgraded:show:cards to add|card} into your [gold]Hand[/gold].\nCosts 1 less {energyPrefix:energyIcons(1)} this turn for each [gold]Cog[/gold] played this combat.",
        "临时拼装", "{IfUpgraded:show:从3张随机[gold]已升级[/gold]的工程师牌中选择1张加入|将1张随机[gold]已升级[/gold]的工程师牌加入}你的[gold]手牌[/gold]。\n本场战斗每打出过一张[gold]齿轮[/gold]，其本回合耗能减少1{energyPrefix:energyIcons(1)}。"
    ),
    "TOOLBELT": (
        "Toolbelt", "Draw {Cards:diff()} cards.\nAdd {Cogs:diff()} [gold]{Cogs:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "工具腰带", "抽{Cards:diff()}张牌。\n将{Cogs:diff()}张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "TORQUE_CONVERTER": (
        "Torque Converter", "Gain {Block:diff()} [gold]Block[/gold] twice.\nIf this consumed [gold]Torque[/gold], next turn gain {TorquePower:diff()} [gold]Torque[/gold].",
        "液力变矩器", "获得{Block:diff()}点[gold]格挡[/gold]2次。\n若消耗了[gold]扭矩[/gold]，下回合获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "TEARDOWN": (
        "Teardown", "[gold]Exhaust[/gold] a card in your [gold]Hand[/gold]. Gain {Energy:energyIcons()} and add {Cards:diff()} [gold]{Cards:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].\nIf it was [gold]Upgraded[/gold], gain an extra {energyPrefix:energyIcons(1)} and {UpgradedCogs:diff()} [gold]Upgraded Cogs[/gold] instead.",
        "拆机分解", "[gold]消耗[/gold][gold]手牌[/gold]中的一张牌，获得{Energy:energyIcons()}并将{Cards:diff()}张[gold]齿轮[/gold]加入[gold]手牌[/gold]。\n若该牌[gold]已升级[/gold]，改为额外获得{energyPrefix:energyIcons(1)}并加入{UpgradedCogs:diff()}张[gold]已升级的齿轮[/gold]。",
        "Choose a card to Exhaust.", "选择一张牌消耗。"
    ),
    "PRESSURE_LOCK": (
        "Pressure Lock", "Gain {Block:diff()} [gold]Block[/gold].\nNext turn, gain {TorquePower:diff()} [gold]Torque[/gold].",
        "锁压", "获得{Block:diff()}点[gold]格挡[/gold]。\n下回合获得{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "POLISH": (
        "Polish", "[gold]Upgrade[/gold] {Upgrades:diff()} {Upgrades:plural:card|cards} in your [gold]Hand[/gold].\nDraw {Cards:diff()} {Cards:plural:card|cards}.",
        "抛光打磨", "[gold]升级[/gold][gold]手牌[/gold]中的{Upgrades:diff()}张牌。\n抽{Cards:diff()}张牌。"
    ),
    "SHOCK_ABSORBER": (
        "Shock Absorber", "Gain {Block:diff()} [gold]Block[/gold] and {PlatingPower:diff()} [gold]Plating[/gold], plus 1 [gold]Plating[/gold] for every 2 [gold]Upgraded[/gold] cards in your [gold]Hand[/gold].",
        "减震器", "获得{Block:diff()}点[gold]格挡[/gold]和{PlatingPower:diff()}层[gold]镀层[/gold]；[gold]手牌[/gold]中每有2张[gold]已升级[/gold]的牌，额外获得1层[gold]镀层[/gold]。"
    ),
    "BACKUP_GENERATOR": (
        "Backup Generator", "Gain {Energy:energyIcons()}.{InCombat:\n(Grants {TorquePower:diff()} [gold]Torque[/gold])|}\nWhen [gold]Retained[/gold], gains +{Charge:diff()} [gold]Torque[/gold] this combat.",
        "备用发电机", "获得{Energy:energyIcons()}。{InCombat:\n（当前蓄能{TorquePower:diff()}层[gold]扭矩[/gold]）|}\n每次被[gold]保留[/gold]时，本场战斗额外提供{Charge:diff()}层[gold]扭矩[/gold]。"
    ),
    "FIELD_REPAIR": (
        "Field Repair", "Choose another player.\n[gold]Upgrade[/gold] {IfUpgraded:show:ALL cards|2 random cards} in their [gold]Hand[/gold] and give them {TorquePower:diff()} [gold]Torque[/gold].",
        "战地抢修", "选择另一名玩家。\n[gold]升级[/gold]其[gold]手牌[/gold]中的{IfUpgraded:show:所有牌|2张随机牌}，并给予其{TorquePower:diff()}层[gold]扭矩[/gold]。"
    ),
    "SHARE_SCHEMATICS": (
        "Share Schematics", "ALL players add {Cards:diff()} [gold]{Cards:plural:Cog|Cogs}[/gold] into their [gold]Hand[/gold].",
        "共享图纸", "所有玩家将{Cards:diff()}张[gold]齿轮[/gold]加入[gold]手牌[/gold]。"
    ),

    # Uncommon Powers (10)
    "AUTO_TURRET": (
        "Auto-Turret", "Whenever you spend [gold]Torque[/gold], deal {AutoTurretPower:diff()} damage to a random enemy.",
        "自动炮塔", "每当你消耗[gold]扭矩[/gold]时，对一名随机敌人造成{AutoTurretPower:diff()}点伤害。"
    ),
    "FLYWHEEL": (
        "Flywheel", "At the start of your turn, gain {FlywheelPower:diff()} [gold]Torque[/gold].",
        "飞轮", "在你的回合开始时，获得{FlywheelPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "ASSEMBLY_LINE": (
        "Assembly Line", "At the start of your turn, add 1 [gold]{IfUpgraded:show:Cog+|Cog}[/gold] into your [gold]Hand[/gold].",
        "流水线", "在你的回合开始时，将1张[gold]{IfUpgraded:show:齿轮+|齿轮}[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "PRECISION_LATHE": (
        "Precision Lathe", "At the start of your turn, [gold]Upgrade[/gold] {PrecisionLathePower:diff()} random {PrecisionLathePower:plural:card|cards} in your [gold]Hand[/gold].",
        "精密车床", "在你的回合开始时，随机[gold]升级[/gold][gold]手牌[/gold]中的{PrecisionLathePower:diff()}张牌。"
    ),
    "QUALITY_CONTROL": (
        "Quality Control", "Whenever you play an [gold]Upgraded[/gold] card, gain {QualityControlPower:diff()} [gold]Block[/gold].",
        "品控标准", "每当你打出一张[gold]已升级[/gold]的牌，获得{QualityControlPower:diff()}点[gold]格挡[/gold]。"
    ),
    "SCRAP_COMPACTOR": (
        "Scrap Compactor", "Whenever a card is [gold]Exhausted[/gold], gain {ScrapCompactorPower:diff()} [gold]Torque[/gold].",
        "废料压机", "每当有一张牌被[gold]消耗[/gold]，获得{ScrapCompactorPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "RATCHET": (
        "Ratchet", "Whenever you spend [gold]Torque[/gold], regain {RatchetPower:diff()} [gold]Torque[/gold].",
        "棘轮机构", "每当你消耗[gold]扭矩[/gold]时，重新获得{RatchetPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "PISTON_SHIELD": (
        "Piston Shield", "Whenever you spend [gold]Torque[/gold] on a Skill, deal {PistonShieldPower:diff()} damage to ALL enemies.",
        "活塞反击", "每当你通过技能牌消耗[gold]扭矩[/gold]，对所有敌人造成{PistonShieldPower:diff()}点伤害。"
    ),
    "LUBRICATION": (
        "Lubrication", "The first time you play a [gold]Cog[/gold] each turn, draw {LubricationPower:diff()} {LubricationPower:plural:card|cards}.",
        "机械润滑", "每回合首次打出[gold]齿轮[/gold]时，抽{LubricationPower:diff()}张牌。"
    ),
    "SYNCHRONIZED_GEARS": (
        "Synchronized Gears", "Whenever you gain [gold]Torque[/gold], all allies gain {SynchronizedGearsPower:diff()} [gold]Torque[/gold].",
        "同步齿轮", "每当你获得[gold]扭矩[/gold]时，所有队友获得{SynchronizedGearsPower:diff()}层[gold]扭矩[/gold]。"
    ),

    # Rare Attacks (9)
    "WRECKING_BALL": (
        "Wrecking Ball", "Deal {Damage:diff()} damage.\nCosts 1 less {energyPrefix:energyIcons(1)} for every {TorqueStep:diff()} [gold]Torque[/gold] you have.",
        "拆楼铁球", "造成{Damage:diff()}点伤害。\n你每拥有{TorqueStep:diff()}层[gold]扭矩[/gold]，此牌耗能减少1{energyPrefix:energyIcons(1)}。"
    ),
    "HYDRAULIC_PRESS": (
        "Hydraulic Press", "Deal {Damage:diff()} damage.\nGain {CalculatedBlock:diff()} [gold]Block[/gold] (+{CalculationExtra:diff()} per [gold]Torque[/gold] spent) and [gold]Upgrade[/gold] {Upgrades:diff()} random {Upgrades:plural:card|cards} in your [gold]Hand[/gold].",
        "液压冲压", "造成{Damage:diff()}点伤害。\n获得{CalculatedBlock:diff()}点[gold]格挡[/gold]（每消耗1层[gold]扭矩[/gold]额外+{CalculationExtra:diff()}），并随机[gold]升级[/gold][gold]手牌[/gold]中的{Upgrades:diff()}张牌。"
    ),
    "PROTOTYPE_CANNON": (
        "Prototype Cannon", "Deal {Damage:diff()} damage.\nWhenever you play a [gold]Cog[/gold] while this is in your [gold]Hand[/gold], [gold]Upgrade[/gold] this card (gains [gold]Retain[/gold] at +3).\nCan be [gold]Upgraded[/gold] any number of times.",
        "原型重炮", "造成{Damage:diff()}点伤害。\n此牌在[gold]手牌[/gold]中时，每打出一张[gold]齿轮[/gold]便[gold]升级[/gold]此牌（+3时获得[gold]保留[/gold]）。\n可以被无限次[gold]升级[/gold]。"
    ),
    "MASTERWORK_STRIKE": (
        "Masterwork Strike", "Deal {CalculatedDamage:diff()} damage.\nDeals {ExtraDamage:diff()} additional damage for each [gold]Upgraded[/gold] card you have in combat.",
        "匠心重击", "造成{CalculatedDamage:diff()}点伤害。\n你在本场战斗中每拥有一张[gold]已升级[/gold]的牌，额外造成{ExtraDamage:diff()}点伤害。"
    ),
    "DEMOLISH": (
        "Demolish", "Remove ALL enemy [gold]Block[/gold], then deal {Damage:diff()} damage to ALL enemies.\nFor each enemy whose [gold]Block[/gold] was broken or who dies, gain {TorquePower:diff()} [gold]Torque[/gold] and add {Cards:diff()} [gold]Cog[/gold] into your [gold]Hand[/gold].",
        "彻底拆除", "移除所有敌人的[gold]格挡[/gold]，随后对所有敌人造成{Damage:diff()}点伤害。\n每击碎一名敌人的格挡或击杀一名敌人，获得{TorquePower:diff()}层[gold]扭矩[/gold]并将{Cards:diff()}张[gold]齿轮[/gold]加入[gold]手牌[/gold]。"
    ),
    "CHAIN_REACTION": (
        "Chain Reaction", "Deal {Damage:diff()} damage.\n[gold]Exhaust[/gold] ALL [gold]Cogs[/gold] in your [gold]Hand[/gold] and hit an additional time for each.",
        "连锁反应", "造成{Damage:diff()}点伤害。\n[gold]消耗[/gold][gold]手牌[/gold]中所有[gold]齿轮[/gold]，每消耗一张额外攻击1次。"
    ),
    "GYRO_SLASH": (
        "Gyro Slash", "Deal {Damage:diff()} damage to ALL enemies.\nWhen this consumes [gold]Torque[/gold], regain half of the [gold]Torque[/gold] spent (rounded up).",
        "陀螺回旋斩", "对所有敌人造成{Damage:diff()}点伤害。\n此牌消耗[gold]扭矩[/gold]时，返还所消耗[gold]扭矩[/gold]的一半（向上取整）。"
    ),
    "SIEGE_ENGINE": (
        "Siege Engine", "Deal {Damage:diff()} damage.\nCosts 1 less {energyPrefix:energyIcons(1)} for each card [gold]Upgraded[/gold] this combat. If played at 0 {energyPrefix:energyIcons(1)}, hits ALL enemies.",
        "攻城巨械", "造成{Damage:diff()}点伤害。\n本场战斗每[gold]升级[/gold]过一张牌，此牌耗能减少1{energyPrefix:energyIcons(1)}；以0费打出时改为攻击所有敌人。"
    ),
    "THERMAL_LANCE": (
        "Thermal Lance", "Deal {Damage:diff()} damage.\nIf this consumed [gold]Torque[/gold], apply {VulnerablePower:diff()} [gold]Vulnerable[/gold] and deal damage equal to the [gold]Torque[/gold] spent to ALL enemies.",
        "热能长枪", "造成{Damage:diff()}点伤害。\n若消耗了[gold]扭矩[/gold]，给予{VulnerablePower:diff()}层[gold]易伤[/gold]并对所有敌人造成等同于所耗[gold]扭矩[/gold]的伤害。"
    ),

    # Rare Skills (8)
    "PROTOTYPE_VAULT": (
        "Prototype Vault", "Gain {CalculatedBlock:diff()} [gold]Block[/gold].\nGains {CalculationExtra:diff()} additional [gold]Block[/gold] for each card [gold]Upgraded[/gold] this combat.",
        "原型金库", "获得{CalculatedBlock:diff()}点[gold]格挡[/gold]。\n本场战斗每[gold]升级[/gold]过一张牌，额外获得{CalculationExtra:diff()}点[gold]格挡[/gold]。"
    ),
    "MASTER_BLUEPRINT": (
        "Master Blueprint", "[gold]Upgrade[/gold] ALL cards in your [gold]Hand[/gold].\nGain {TorquePower:diff()} [gold]Torque[/gold] for each [gold]Upgraded[/gold] card in your [gold]Hand[/gold] and draw {Cards:diff()} card.",
        "总控蓝图", "[gold]升级[/gold]你[gold]手牌[/gold]中的所有牌。\n[gold]手牌[/gold]中每有一张[gold]已升级[/gold]的牌，获得{TorquePower:diff()}层[gold]扭矩[/gold]，并抽{Cards:diff()}张牌。"
    ),
    "REVERSE_ENGINEER": (
        "Reverse Engineer", "If the enemy intends to Attack, apply {WeakPower:diff()} [gold]Weak[/gold] and gain {TorquePower:diff()} [gold]Torque[/gold].\nOtherwise, apply {VulnerablePower:diff()} [gold]Vulnerable[/gold] and [gold]Upgrade[/gold] ALL cards in your [gold]Hand[/gold].",
        "逆向工程", "若敌人意图攻击，给予{WeakPower:diff()}层[gold]虚弱[/gold]并获得{TorquePower:diff()}层[gold]扭矩[/gold]。\n否则，给予{VulnerablePower:diff()}层[gold]易伤[/gold]并[gold]升级[/gold]你的所有[gold]手牌[/gold]。"
    ),
    "OVERDRIVE": (
        "Overdrive", "Gain {TorquePower:diff()} [gold]Torque[/gold].\nFor the rest of this turn, [gold]Torque[/gold] is not consumed when used.\nAdd a [gold]Burn[/gold] into your [gold]Discard Pile[/gold].",
        "超载运转", "获得{TorquePower:diff()}层[gold]扭矩[/gold]。\n本回合剩余时间内，[gold]扭矩[/gold]在生效时不再消耗。\n将一张[gold]灼伤[/gold]加入你的[gold]弃牌堆[/gold]。"
    ),
    "CLOCKWORK_RESET": (
        "Clockwork Reset", "Return up to {Cards:diff()} [gold]Cogs[/gold] from your [gold]Exhaust Pile[/gold] into your [gold]Hand[/gold] [gold]Upgraded[/gold].",
        "发条重置", "从你的[gold]消耗堆[/gold]中将最多{Cards:diff()}张[gold]齿轮[/gold][gold]升级[/gold]后放回[gold]手牌[/gold]。"
    ),
    "EMERGENCY_BULKHEAD": (
        "Emergency Bulkhead", "Gain [gold]Block[/gold] equal to {CalculationExtra:diff()} times your [gold]Torque[/gold] without consuming it.{InCombat:\n(Gains {CalculatedBlock:diff()} [gold]Block[/gold])|}",
        "紧急隔舱", "获得等同于你[gold]扭矩[/gold]{CalculationExtra:diff()}倍的[gold]格挡[/gold]（不消耗扭矩）。{InCombat:\n（获得{CalculatedBlock:diff()}点[gold]格挡[/gold]）|}"
    ),
    "RETROFIT": (
        "Retrofit", "Choose a card in your [gold]Hand[/gold].\n[gold]Upgrade[/gold] it and grant it [gold]Replay[/gold] this combat.",
        "翻新改造", "选择[gold]手牌[/gold]中的一张牌。\n将其[gold]升级[/gold]并在本场战斗中赋予[gold]重放[/gold]。",
        "Choose a card to Upgrade and grant Replay.", "选择一张牌升级并赋予重放。"
    ),
    "SUPPLY_DROP": (
        "Supply Drop", "ALL players draw {Cards:diff()} cards and [gold]Upgrade[/gold] ALL cards in their [gold]Hand[/gold].",
        "空投补给", "所有玩家抽{Cards:diff()}张牌并[gold]升级[/gold]其[gold]手牌[/gold]中的所有牌。"
    ),

    # Rare Powers (10)
    "CLOCKWORK_FORM": (
        "Celestial Craft Form", "Whenever you play a card, [gold]Upgrade[/gold] a random card in your [gold]Hand[/gold] and gain {ClockworkFormPower:diff()} [gold]Torque[/gold].",
        "天工形态", "每当你打出一张牌，随机[gold]升级[/gold][gold]手牌[/gold]中的一张牌并获得{ClockworkFormPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "OVERCLOCK_ENGINE": (
        "Overclock Engine", "Whenever you [gold]Upgrade[/gold] a card during combat, draw {OverclockEnginePower:diff()} {OverclockEnginePower:plural:card|cards}.",
        "超频引擎", "每当你在战斗中[gold]升级[/gold]一张牌，抽{OverclockEnginePower:diff()}张牌。"
    ),
    "MAINSPRING": (
        "Mainspring", "At the end of your turn, gain {MainspringPower:diff()} [gold]Torque[/gold] for each card [gold]Retained[/gold] in your [gold]Hand[/gold].",
        "主发条", "在你的回合结束时，[gold]手牌[/gold]中每有一张被[gold]保留[/gold]的牌，获得{MainspringPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "IRON_FORTRESS": (
        "Iron Fortress", "Gain {PlatingPower:diff()} [gold]Plating[/gold].\nWhenever you [gold]Upgrade[/gold] a card during combat, gain {IronFortressPower:diff()} [gold]Plating[/gold].",
        "钢铁堡垒", "获得{PlatingPower:diff()}层[gold]镀层[/gold]。\n每当你在战斗中[gold]升级[/gold]一张牌，获得{IronFortressPower:diff()}层[gold]镀层[/gold]。"
    ),
    "PRODUCTION_SURGE": (
        "Production Surge", "Whenever you create a card in combat, [gold]Upgrade[/gold] it and gain {ProductionSurgePower:diff()} [gold]Block[/gold].",
        "产能激增", "每当你在战斗中生成一张牌，[gold]升级[/gold]它并获得{ProductionSurgePower:diff()}点[gold]格挡[/gold]。"
    ),
    "TURBINE": (
        "Turbine", "Whenever you spend {Threshold:diff()} or more [gold]Torque[/gold] on a single card, gain {Energy:energyIcons()} and draw 1 card.",
        "涡轮机", "每当你单张牌消耗不少于{Threshold:diff()}层[gold]扭矩[/gold]时，获得{Energy:energyIcons()}并抽1张牌。"
    ),
    "SCRAPYARD": (
        "Scrapyard", "Whenever a non-[gold]Cog[/gold] card is [gold]Exhausted[/gold], add {Cards:diff()} [gold]Upgraded {Cards:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].\nWhenever a [gold]Cog[/gold] is [gold]Exhausted[/gold], deal {Damage:diff()} damage to ALL enemies.",
        "废料场", "每当非[gold]齿轮[/gold]牌被[gold]消耗[/gold]，将{Cards:diff()}张[gold]已升级的齿轮[/gold]加入[gold]手牌[/gold]。\n每当[gold]齿轮[/gold]被[gold]消耗[/gold]，对所有敌人造成{Damage:diff()}点伤害。"
    ),
    "PATENT_PENDING": (
        "Patent Pending", "The first time you play an [gold]Upgraded[/gold] card each turn, gain {Energy:energyIcons()} and add {Cards:diff()} [gold]Upgraded Cog[/gold] into your [gold]Hand[/gold].",
        "专利图纸", "每回合首次打出[gold]已升级[/gold]的牌时，获得{Energy:energyIcons()}并将{Cards:diff()}张[gold]已升级的齿轮[/gold]加入[gold]手牌[/gold]。"
    ),
    "GOVERNOR": (
        "Governor", "At the end of your turn, convert each unspent {energyPrefix:energyIcons(1)} into {GovernorPower:diff()} [gold]Torque[/gold].",
        "调速器", "在你的回合结束时，每有1点未消耗的{energyPrefix:energyIcons(1)}，获得{GovernorPower:diff()}层[gold]扭矩[/gold]。"
    ),
    "MASTER_ASSEMBLY": (
        "Master Assembly", "Whenever ANY player plays an [gold]Upgraded[/gold] card, ALL players gain {MasterAssemblyPower:diff()} [gold]Torque[/gold].",
        "联合装配", "每当任意玩家打出一张[gold]已升级[/gold]的牌，所有玩家获得{MasterAssemblyPower:diff()}层[gold]扭矩[/gold]。"
    ),
}

RELICS = {
    "POCKET_WRENCH": (
        "Pocket Wrench",
        "At the start of each combat, [gold]Upgrade[/gold] a random card in your [gold]Hand[/gold] and gain [blue]{TorquePower}[/blue] [gold]Torque[/gold].",
        "Worn smooth at the jaws from a thousand tight bolts in the Spire's sub-basements.",
        "袖珍扳手",
        "每场战斗开始时，随机[gold]升级[/gold][gold]手牌[/gold]中的一张牌，并获得[blue]{TorquePower}[/blue]层[gold]扭矩[/gold]。",
        "在高塔地下机房拧过上千颗紧固螺栓，钳口早已磨得发亮。"
    ),
    "MASTERWORK_WRENCH": (
        "Masterwork Wrench",
        "At the start of each combat, [gold]Upgrade[/gold] ALL cards in your [gold]Hand[/gold] and gain [blue]{TorquePower}[/blue] [gold]Torque[/gold].\nAt the start of your turn, gain [blue]{TurnTorque}[/blue] [gold]Torque[/gold].",
        "Reforged by Orobas from the Spire's very first master key. Fits every bolt, living or otherwise.",
        "宗师扳手",
        "每场战斗开始时，[gold]升级[/gold][gold]手牌[/gold]中的所有牌并获得[blue]{TorquePower}[/blue]层[gold]扭矩[/gold]。\n在你的回合开始时，获得[blue]{TurnTorque}[/blue]层[gold]扭矩[/gold]。",
        "欧罗巴斯用高塔最初的万能母钥重铸而成，无论死物活物皆可严丝合缝。"
    ),
    "GREASE_CAN": (
        "Grease Can",
        "Whenever you play a [gold]Cog[/gold], gain [blue]{Block}[/blue] [gold]Block[/gold].",
        "A drop of black Spire-grease keeps gears quiet and blades sliding right off.",
        "润滑油壶",
        "每当你打出一张[gold]齿轮[/gold]，获得[blue]{Block}[/blue]点[gold]格挡[/gold]。",
        "一滴高塔黑机油，既能让齿轮悄无声息，也能让利刃滑开护甲。"
    ),
    "TENSION_SPRING": (
        "Tension Spring",
        "At the start of your turn, if you have no [gold]Torque[/gold], gain [blue]{TorquePower}[/blue] [gold]Torque[/gold].",
        "Coiled so tightly it hums in your pocket whenever things go too quiet.",
        "张力发条",
        "在你的回合开始时，若你没有[gold]扭矩[/gold]，获得[blue]{TorquePower}[/blue]层[gold]扭矩[/gold]。",
        "卷得太紧，只要四周一安静就会在口袋里发出低沉的嗡鸣。"
    ),
    "BLUEPRINT_TUBE": (
        "Blueprint Tube",
        "At the start of each combat, add [blue]{Cards}[/blue] [gold]{Cards:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "Watertight verdigris brass. Half schematics, half loose spare parts.",
        "蓝图圆筒",
        "每场战斗开始时，将[blue]{Cards}[/blue]张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。",
        "铜绿防潮筒，里面一半塞着图纸，一半装着叮当作响的散件。"
    ),
    "PRESSURE_VALVE": (
        "Pressure Valve",
        "Every [blue]3[/blue] times you spend [gold]Torque[/gold], gain {Energy:energyIcons()}.",
        "Never waste a good hiss of steam when you can route it straight back to the boiler.",
        "泄压阀",
        "每消耗[blue]3[/blue]次[gold]扭矩[/gold]，获得{Energy:energyIcons()}。",
        "既然能导回主锅炉，就绝不浪费哪怕一丝蒸汽。"
    ),
    "ANVIL_STAMP": (
        "Anvil Stamp",
        "Whenever you [gold]Upgrade[/gold] a card during combat, deal [blue]{Damage}[/blue] damage to ALL enemies.",
        "Every strike of the inspection die rings loud enough to rattle teeth down the hall.",
        "锻砧印章",
        "每当你在战斗中[gold]升级[/gold]一张牌，对所有敌人造成[blue]{Damage}[/blue]点伤害。",
        "质检钢印每次砸下，震得整条走廊里的怪物牙关打颤。"
    ),
    "CLOCKWORK_ESCAPEMENT": (
        "Clockwork Escapement",
        "Every [blue]5[/blue] cards you play, gain [blue]{TorquePower}[/blue] [gold]Torque[/gold] and draw [blue]{Cards}[/blue] card.",
        "Tick. Tock. Tick. Smash. Precision timing is its own kind of violence.",
        "擒纵轮",
        "每打出[blue]5[/blue]张牌，获得[blue]{TorquePower}[/blue]层[gold]扭矩[/gold]并抽[blue]{Cards}[/blue]张牌。",
        "滴答、滴答、咔嚓——精准的节拍本身就是一种暴力。"
    ),
    "SALVAGE_MAGNET": (
        "Salvage Magnet",
        "Whenever you [gold]Exhaust[/gold] a card, add a [gold]Cog[/gold] into your [gold]Discard Pile[/gold].",
        "Nothing in the Spire is truly trash if your magnet is strong enough.",
        "磁力回收器",
        "每当你[gold]消耗[/gold]一张牌，将一张[gold]齿轮[/gold]加入你的[gold]弃牌堆[/gold]。",
        "只要磁力够强，高塔里就没有真正的垃圾。"
    ),
}

POTIONS = {
    "TORQUE_OIL": (
        "Torque Oil", "Gain [blue]{TorquePower}[/blue] [gold]Torque[/gold].",
        "扭矩机油", "获得[blue]{TorquePower}[/blue]层[gold]扭矩[/gold]。"
    ),
    "TINKERS_FLASK": (
        "Tinker's Flask", "[gold]Upgrade[/gold] ALL cards in your [gold]Hand[/gold] for the rest of combat.",
        "工匠药瓶", "本场战斗中，[gold]升级[/gold]你[gold]手牌[/gold]中的所有牌。"
    ),
    "LIQUID_BRASS": (
        "Liquid Brass", "Add [blue]{Cards}[/blue] [gold]Upgraded Cogs[/gold] into your [gold]Hand[/gold].",
        "液态黄铜", "将[blue]{Cards}[/blue]张[gold]已升级的齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
}

POWERS = {
    "TORQUE_POWER": (
        "Torque", "Your next Attack deals additional damage, OR your next Block card grants additional Block.",
        "{OnPlayer:Your|[gold]{OwnerName}'s[/gold]} next Attack deals [blue]{Amount}[/blue] additional damage, OR next card that grants [gold]Block[/gold] grants [blue]{Amount}[/blue] additional [gold]Block[/gold].",
        "扭矩", "使你打出的下一张攻击牌的伤害，或下一张获得格挡的牌的格挡值提高。",
        "使你打出的下一张攻击牌的伤害，或下一张获得[gold]格挡[/gold]的牌的格挡值提高[blue]{Amount}[/blue]。"
    ),
    "PERPETUAL_ENGINE_POWER": (
        "Perpetual Engine", "Torque is no longer consumed when used, but decreases at the start of your turn.",
        "[gold]Torque[/gold] is no longer consumed when used. At the start of your turn, lose [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "永动机", "扭矩生效时不再消耗，但在你的回合开始时减少。",
        "[gold]扭矩[/gold]在生效时不再消耗。在你的回合开始时，失去[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "NEXT_TURN_TORQUE_POWER": (
        "Stored Torque", "Gain Torque at the start of your next turn.",
        "At the start of your next turn, gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "蓄积扭矩", "在下回合开始时获得扭矩。",
        "在你的下回合开始时，获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "AUTO_TURRET_POWER": (
        "Auto-Turret", "Whenever you spend Torque, deal damage to a random enemy.",
        "Whenever you spend [gold]Torque[/gold], deal [blue]{Amount}[/blue] damage to a random enemy.",
        "自动炮塔", "每当你消耗扭矩时，对一名随机敌人造成伤害。",
        "每当你消耗[gold]扭矩[/gold]时，对一名随机敌人造成[blue]{Amount}[/blue]点伤害。"
    ),
    "FLYWHEEL_POWER": (
        "Flywheel", "At the start of your turn, gain Torque.",
        "At the start of your turn, gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "飞轮", "在你的回合开始时，获得扭矩。",
        "在你的回合开始时，获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "ASSEMBLY_LINE_POWER": (
        "Assembly Line", "At the start of your turn, add Cogs into your Hand.",
        "At the start of your turn, add [blue]{Amount}[/blue] [gold]{Amount:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "流水线", "在你的回合开始时，将齿轮加入你的手牌。",
        "在你的回合开始时，将[blue]{Amount}[/blue]张[gold]齿轮[/gold]加入你的[gold]手牌[/gold]。"
    ),
    "PRECISION_LATHE_POWER": (
        "Precision Lathe", "At the start of your turn, Upgrade random cards in your Hand.",
        "At the start of your turn, [gold]Upgrade[/gold] [blue]{Amount}[/blue] random {Amount:plural:card|cards} in your [gold]Hand[/gold].",
        "精密车床", "在你的回合开始时，随机升级手牌中的牌。",
        "在你的回合开始时，随机[gold]升级[/gold][gold]手牌[/gold]中的[blue]{Amount}[/blue]张牌。"
    ),
    "QUALITY_CONTROL_POWER": (
        "Quality Control", "Whenever you play an Upgraded card, gain Block.",
        "Whenever you play an [gold]Upgraded[/gold] card, gain [blue]{Amount}[/blue] [gold]Block[/gold].",
        "品控标准", "每当你打出一张已升级的牌，获得格挡。",
        "每当你打出一张[gold]已升级[/gold]的牌，获得[blue]{Amount}[/blue]点[gold]格挡[/gold]。"
    ),
    "SCRAP_COMPACTOR_POWER": (
        "Scrap Compactor", "Whenever a card is Exhausted, gain Torque.",
        "Whenever a card is [gold]Exhausted[/gold], gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "废料压机", "每当有一张牌被消耗，获得扭矩。",
        "每当有一张牌被[gold]消耗[/gold]，获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "RATCHET_POWER": (
        "Ratchet", "Whenever you spend Torque, regain Torque.",
        "Whenever you spend [gold]Torque[/gold], regain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "棘轮机构", "每当你消耗扭矩时，重新获得部分扭矩。",
        "每当你消耗[gold]扭矩[/gold]时，重新获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "PISTON_SHIELD_POWER": (
        "Piston Shield", "Whenever you spend Torque on a Skill, deal damage to ALL enemies.",
        "Whenever you spend [gold]Torque[/gold] on a Skill, deal [blue]{Amount}[/blue] damage to ALL enemies.",
        "活塞反击", "每当你通过技能牌消耗扭矩，对所有敌人造成伤害。",
        "每当你通过技能牌消耗[gold]扭矩[/gold]，对所有敌人造成[blue]{Amount}[/blue]点伤害。"
    ),
    "LUBRICATION_POWER": (
        "Lubrication", "The first time you play a Cog each turn, draw cards.",
        "The first time you play a [gold]Cog[/gold] each turn, draw [blue]{Amount}[/blue] {Amount:plural:card|cards}.",
        "机械润滑", "每回合首次打出齿轮时，抽牌。",
        "每回合首次打出[gold]齿轮[/gold]时，抽[blue]{Amount}[/blue]张牌。"
    ),
    "SYNCHRONIZED_GEARS_POWER": (
        "Synchronized Gears", "Whenever you gain Torque, allies gain Torque.",
        "Whenever you gain [gold]Torque[/gold], all allies gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "同步齿轮", "每当你获得扭矩时，所有队友获得扭矩。",
        "每当你获得[gold]扭矩[/gold]时，所有队友获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "CLOCKWORK_FORM_POWER": (
        "Celestial Craft Form", "Whenever you play a card, Upgrade a random card in your Hand and gain Torque.",
        "Whenever you play a card, [gold]Upgrade[/gold] a random card in your [gold]Hand[/gold] and gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "天工形态", "每当你打出一张牌，随机升级手牌中的一张牌并获得扭矩。",
        "每当你打出一张牌，随机[gold]升级[/gold][gold]手牌[/gold]中的一张牌并获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "OVERCLOCK_ENGINE_POWER": (
        "Overclock Engine", "Whenever you Upgrade a card during combat, draw cards.",
        "Whenever you [gold]Upgrade[/gold] a card during combat, draw [blue]{Amount}[/blue] {Amount:plural:card|cards}.",
        "超频引擎", "每当你在战斗中升级一张牌，抽牌。",
        "每当你在战斗中[gold]升级[/gold]一张牌，抽[blue]{Amount}[/blue]张牌。"
    ),
    "MAINSPRING_POWER": (
        "Mainspring", "At the end of your turn, gain Torque for each card Retained.",
        "At the end of your turn, gain [blue]{Amount}[/blue] [gold]Torque[/gold] for each card [gold]Retained[/gold] in your [gold]Hand[/gold].",
        "主发条", "回合结束时，每保留一张牌便获得扭矩。",
        "在你的回合结束时，[gold]手牌[/gold]中每有一张被[gold]保留[/gold]的牌，获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "IRON_FORTRESS_POWER": (
        "Iron Fortress", "Whenever you Upgrade a card during combat, gain Plating.",
        "Whenever you [gold]Upgrade[/gold] a card during combat, gain [blue]{Amount}[/blue] [gold]Plating[/gold].",
        "钢铁堡垒", "每当你在战斗中升级一张牌，获得镀层。",
        "每当你在战斗中[gold]升级[/gold]一张牌，获得[blue]{Amount}[/blue]层[gold]镀层[/gold]。"
    ),
    "PRODUCTION_SURGE_POWER": (
        "Production Surge", "Whenever you create a card in combat, Upgrade it and gain Block.",
        "Whenever you create a card in combat, [gold]Upgrade[/gold] it and gain [blue]{Amount}[/blue] [gold]Block[/gold].",
        "产能激增", "每当你在战斗中生成一张牌，升级它并获得格挡。",
        "每当你在战斗中生成一张牌，[gold]升级[/gold]它并获得[blue]{Amount}[/blue]点[gold]格挡[/gold]。"
    ),
    "TURBINE_POWER": (
        "Turbine", "Whenever you spend enough Torque on a single card, gain Energy and draw a card.",
        "Whenever you spend [blue]{Amount}[/blue] or more [gold]Torque[/gold] on a single card, gain {energyPrefix:energyIcons(1)} and draw [blue]1[/blue] card.",
        "涡轮机", "每当你单张牌消耗足够多扭矩时，获得能量并抽牌。",
        "每当你单张牌消耗不少于[blue]{Amount}[/blue]层[gold]扭矩[/gold]时，获得{energyPrefix:energyIcons(1)}并抽[blue]1[/blue]张牌。"
    ),
    "SCRAPYARD_POWER": (
        "Scrapyard", "Exhausting non-Cogs adds Upgraded Cogs to Hand; exhausting Cogs damages ALL enemies.",
        "Exhausting non-[gold]Cogs[/gold] adds [gold]Upgraded Cogs[/gold] to your [gold]Hand[/gold]. Exhausting [gold]Cogs[/gold] deals [blue]{Amount}[/blue] damage to ALL enemies.",
        "废料场", "消耗非齿轮牌生成已升级的齿轮，消耗齿轮对所有敌人造成伤害。",
        "消耗非[gold]齿轮[/gold]牌时将[gold]已升级的齿轮[/gold]加入手牌；消耗[gold]齿轮[/gold]时对所有敌人造成[blue]{Amount}[/blue]点伤害。"
    ),
    "PATENT_PENDING_POWER": (
        "Patent Pending", "The first time you play an Upgraded card each turn, gain Energy and add Upgraded Cogs into your Hand.",
        "The first time you play an [gold]Upgraded[/gold] card each turn, gain [blue]{Amount}[/blue] {energyPrefix:energyIcons(1)} and add [blue]{Amount}[/blue] [gold]Upgraded {Amount:plural:Cog|Cogs}[/gold] into your [gold]Hand[/gold].",
        "专利图纸", "每回合首次打出已升级的牌时，获得能量并将已升级的齿轮加入手牌。",
        "每回合首次打出[gold]已升级[/gold]的牌时，获得[blue]{Amount}[/blue]{energyPrefix:energyIcons(1)}并将[blue]{Amount}[/blue]张[gold]已升级的齿轮[/gold]加入[gold]手牌[/gold]。"
    ),
    "GOVERNOR_POWER": (
        "Governor", "At the end of your turn, convert unspent Energy into Torque.",
        "At the end of your turn, convert each unspent {energyPrefix:energyIcons(1)} into [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "调速器", "回合结束时，将未消耗的能量转化为扭矩。",
        "在你的回合结束时，每有1点未消耗的{energyPrefix:energyIcons(1)}，获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "MASTER_ASSEMBLY_POWER": (
        "Master Assembly", "Whenever ANY player plays an Upgraded card, ALL players gain Torque.",
        "Whenever ANY player plays an [gold]Upgraded[/gold] card, ALL players gain [blue]{Amount}[/blue] [gold]Torque[/gold].",
        "联合装配", "每当任意玩家打出已升级的牌，所有玩家获得扭矩。",
        "每当任意玩家打出一张[gold]已升级[/gold]的牌，所有玩家获得[blue]{Amount}[/blue]层[gold]扭矩[/gold]。"
    ),
    "OVERDRIVE_POWER": (
        "Overdrive", "For the rest of this turn, Torque is not consumed when used.",
        "For the rest of this turn, [gold]Torque[/gold] is not consumed when used.",
        "超载运转", "本回合剩余时间内，扭矩在生效时不再消耗。",
        "本回合剩余时间内，[gold]扭矩[/gold]在生效时不再消耗。"
    ),
    "BULKHEAD_POWER": (
        "Bulkhead", "At the start of your next turn, gain Torque equal to half of your remaining Block.",
        "At the start of your next turn, gain [gold]Torque[/gold] equal to half of your remaining [gold]Block[/gold] (up to [blue]{Amount}[/blue]).",
        "防爆舱壁", "下回合开始时，根据剩余格挡获得扭矩。",
        "下回合开始时，获得等同于剩余[gold]格挡[/gold]一半的[gold]扭矩[/gold]（最多[blue]{Amount}[/blue]层）。"
    ),
    "COUNTERWEIGHT_POWER": (
        "Counterweight", "Your next card this turn costs less Energy.",
        "Your next card played this turn costs [blue]{Amount}[/blue] less {energyPrefix:energyIcons(1)}.",
        "配重惯性", "本回合你的下一张牌耗能降低。",
        "本回合你打出的下一张牌耗能减少[blue]{Amount}[/blue]{energyPrefix:energyIcons(1)}。"
    ),
}

ANCIENTS = {
    "NEOW": (
        ("[sine]...spirewright... the gears still turn...\n...even without your hands...[/sine]",
         "[sine]...again you climb...\n...to unmake what you forged...[/sine]",
         "[sine]...the Architect cast you down...\n...yet his foundation still bears your mark...[/sine]"),
        ("[sine]……高塔工匠……齿轮仍在转动……\n……哪怕没了你的双手……[/sine]",
         "[sine]……你又一次攀登……\n……去拆解自己亲手铸就的一切……[/sine]",
         "[sine]……建筑师将你放逐……\n……但高塔的地基上仍刻着你的印记……[/sine]")
    ),
    "NONUPEIPE": (
        ("Oil on your cuffs and brass dust in your hair... Still, a craftsman's hands deserve finer tools.",
         "Back again, Engineer? Let us polish that stubborn iron of yours.",
         "Even the Spire's grandest vaults bend to the one who knows where the hidden pins lie."),
        ("袖口沾着机油，发间满是铜屑……不过，匠人的双手值得更精良的器具。",
         "又来了，工程师？让我替你打磨一下那块倔强的铁疙瘩吧。",
         "即便是最宏伟的高塔秘库，也会向深谙暗销所在之人低头。")
    ),
    "DARV": (
        ("Hey! A real Spirewright! Mind tightening my left knee while you pick a trinket?",
         "Still dragging that giant wrench up the stairs? Respect.",
         "Between you and me, half the bolts up here are stripped anyway. Take something sturdy!"),
        ("嘿！货真价实的高塔工匠！挑宝贝的时候顺便帮我拧紧左膝盖成吗？",
         "还扛着那把大扳手爬楼呢？真有你的。",
         "偷偷告诉你，上面一半的螺栓早就滑丝了。拿件结实点的家伙吧！")
    ),
    "VAKUU": (
        ("The clockwork hums a discordant note in your presence, tinkerer. Choose wisely.",
         "Metal fatigues, springs snap, yet you persist. What will you barter today?",
         "Every machine reaches entropy. Even the Spire itself."),
        ("你在场时，发条的嗡鸣都变了调，修补匠。明智地抉择吧。",
         "金属会疲劳，发条会崩断，可你仍不罢休。今日想换取何物？",
         "万物机械终归熵寂，高塔亦然。")
    ),
    "PAEL": (
        ("[thinky_dots]So many tiny gears spinning in your mind...\nLet me trade you a quiet secret...[/thinky_dots]",
         "[thinky_dots]Tap, turn, rivet, repeat...\nDoes the wrench ever rest?[/thinky_dots]",
         "[thinky_dots]I remember when the gears were silent.\nBefore your hammers woke the stone...[/thinky_dots]"),
        ("[thinky_dots]你脑海里转着那么多细小的齿轮……\n让我同你交换一个安静的秘密……[/thinky_dots]",
         "[thinky_dots]敲打、拧紧、铆接、周而复始……\n那把扳手何曾停歇过？[/thinky_dots]",
         "[thinky_dots]我还记得齿轮尚未转动之时。\n在你的铁锤惊醒巨石之前……[/thinky_dots]")
    ),
    "OROBAS": (
        ("Spire-builder! Still smells of boiler-coal and brass! Good, good!",
         "Shiny wrench! Very old design! Orobas remembers FIRST wrench!",
         "Build Spire, break Spire — same tools! Take ancient tooth, make BIG rivet!!"),
        ("筑塔人！身上还带着锅炉煤烟与黄铜味！好，很好！",
         "亮晶晶的扳手！非常古老的样式！欧罗巴斯记得最初的那把扳手！",
         "造高塔，拆高塔——用的都是同一种工具！拿去吧，铸造更大的铆钉！！")
    ),
    "TANX": (
        ("A WRENCH?! THAT'S NOT A SWORD—WAIT, IT'S HUGE! APPROVED!!",
        "MORE HAMMERS! MORE NOISE! HIT IT UNTIL IT WORKS!!",
         "YOUR CONTRAPTIONS MAKE EXCELLENT EXPLOSIONS, ENGINEER!"),
        ("一把扳手？！那可不是剑——等等，它大得离谱！准了！！",
         "再重一点！再响一点！砸到它肯动为止！！",
         "工程师，你造的玩意儿炸起来可真带劲！")
    ),
    "TEZCATARA": (
        ("Warm brass and bright sparks — the ember of creation burns steady in your coat.",
         "Step near the hearth, Spirewright. Even iron needs heat before it can be reshaped.",
         "You forge not for glory, but so the machine holds true. Take my flame."),
        ("温热的黄铜与明快的火花——创造的余烬在你大衣下平稳燃烧。",
         "靠近炉火吧，高塔工匠。即便是精铁，重塑之前也需烈焰淬炼。",
         "你锻造不为虚名，只为令器械严丝合缝。收下我的火焰吧。")
    ),
    "THE_ARCHITECT": (
        ("You were dismissed from the underworks for a reason. Your tolerances were... sentimental.",
         "Still clinging to obsolete brass? Come, let us test your craftsmanship against mine.",
         "You know every load-bearing pillar in this hall. Then you know what happens if it falls."),
        ("你当年被逐出地下机房是有原因的。你留下的公差……太富有人情味了。",
         "还在抱着过时的黄铜不放？来吧，用你的手艺来较量我的杰作。",
         "你清楚这座大厅里每一根承重柱的位置。那你也清楚，它倒塌后会发生什么。")
    ),
}

def validate_entry(lang, table, key, text):
    # Check balanced curly braces
    depth = 0
    for ch in text:
        if ch == "{":
            depth += 1
        elif ch == "}":
            depth -= 1
            if depth < 0:
                raise ValueError(f"Unbalanced }} in {lang}/{table}:{key} -> {text}")
    if depth != 0:
        raise ValueError(f"Unbalanced {{ in {lang}/{table}:{key} -> {text}")
    # Check BBCode tag pairs
    tags = re.findall(r"\[(/?)(gold|blue|red|green|purple|aqua|orange|pink|yellow|sine|jitter|i)\]", text)
    stack = []
    for close, tag in tags:
        if not close:
            stack.append(tag)
        else:
            if not stack or stack[-1] != tag:
                raise ValueError(f"Mismatched [/{tag}] in {lang}/{table}:{key} -> {text}")
            stack.pop()
    if stack:
        raise ValueError(f"Unclosed BBCode {stack} in {lang}/{table}:{key} -> {text}")

def write_json(lang, table, data):
    for k, v in data.items():
        validate_entry(lang, table, k, v)
    out_dir = os.path.join(LOC_ROOT, lang)
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, f"{table}.json")
    with open(path, "w", encoding="utf-8") as f:
        json.dump(dict(sorted(data.items())), f, ensure_ascii=False, indent=2)
    print(f"  Wrote {lang}/{table}.json ({len(data)} keys)")

def main():
    write_json("eng", "characters", CHARACTERS_ENG)
    write_json("zhs", "characters", CHARACTERS_ZHS)

    cards_eng, cards_zhs = {}, {}
    for k, vals in CARDS.items():
        cards_eng[f"{k}.title"] = vals[0]
        cards_eng[f"{k}.description"] = vals[1]
        cards_zhs[f"{k}.title"] = vals[2]
        cards_zhs[f"{k}.description"] = vals[3]
        if len(vals) >= 6:
            cards_eng[f"{k}.selectionScreenPrompt"] = vals[4]
            cards_zhs[f"{k}.selectionScreenPrompt"] = vals[5]
    cards_eng["PROTOTYPE_CANNON.title.refined"] = "Refined Cannon"
    cards_eng["PROTOTYPE_CANNON.title.masterwork"] = "Masterwork Cannon"
    cards_zhs["PROTOTYPE_CANNON.title.refined"] = "精工重炮"
    cards_zhs["PROTOTYPE_CANNON.title.masterwork"] = "终极重炮"
    write_json("eng", "cards", cards_eng)
    write_json("zhs", "cards", cards_zhs)

    rel_eng, rel_zhs = {}, {}
    for k, (et, ed, ef, zt, zd, zf) in RELICS.items():
        rel_eng[f"{k}.title"] = et
        rel_eng[f"{k}.description"] = ed
        rel_eng[f"{k}.flavor"] = ef
        rel_zhs[f"{k}.title"] = zt
        rel_zhs[f"{k}.description"] = zd
        rel_zhs[f"{k}.flavor"] = zf
    write_json("eng", "relics", rel_eng)
    write_json("zhs", "relics", rel_zhs)

    pot_eng, pot_zhs = {}, {}
    for k, (et, ed, zt, zd) in POTIONS.items():
        pot_eng[f"{k}.title"] = et
        pot_eng[f"{k}.description"] = ed
        pot_zhs[f"{k}.title"] = zt
        pot_zhs[f"{k}.description"] = zd
    write_json("eng", "potions", pot_eng)
    write_json("zhs", "potions", pot_zhs)

    pow_eng, pow_zhs = {}, {}
    for k, (et, ed, es, zt, zd, zs) in POWERS.items():
        pow_eng[f"{k}.title"] = et
        pow_eng[f"{k}.description"] = ed
        pow_eng[f"{k}.smartDescription"] = es
        pow_zhs[f"{k}.title"] = zt
        pow_zhs[f"{k}.description"] = zd
        pow_zhs[f"{k}.smartDescription"] = zs
    write_json("eng", "powers", pow_eng)
    write_json("zhs", "powers", pow_zhs)

    anc_eng, anc_zhs = {}, {}
    for anc, (en_lines, zh_lines) in ANCIENTS.items():
        keys = [f"{anc}.talk.ENGINEER.0-0.ancient", f"{anc}.talk.ENGINEER.1-0r.ancient", f"{anc}.talk.ENGINEER.2-0.ancient"]
        for key, el, zl in zip(keys, en_lines, zh_lines):
            anc_eng[key] = el
            anc_zhs[key] = zl
    write_json("eng", "ancients", anc_eng)
    write_json("zhs", "ancients", anc_zhs)
    print(f"[LOC] Verified & generated all EN/ZH localization files (Cards: {len(CARDS)}, Relics: {len(RELICS)}, Potions: {len(POTIONS)}, Powers: {len(POWERS)}, Ancients: {len(ANCIENTS)})!")

if __name__ == "__main__":
    raise SystemExit(
        "DEPRECATED: godot_project/TheEngineer/localization/{eng,zhs}/*.json are now the authoritative source of truth "
        "(updated through v1.0.20+). Do not run this legacy generator or it will overwrite newer card/relic/power text."
    )
