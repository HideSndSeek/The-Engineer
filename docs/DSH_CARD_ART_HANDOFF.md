# The Engineer（《杀戮尖塔2》原创职业 Mod）卡图绘制交接文档（给 DSH）

> **交接日期**：2026-12-27（基于仓库稳定版 **`v1.0.7`**，已建本地与远程双重备份 Tag `backup-pre-dsh-v1.0.7-20261227`）
> **任务目标（双轨并行）**：
> - **任务一（新画 P2 卡图）**：严格遵循日系二次元赛璐璐规范 + 原版《杀戮尖塔2》高可读性构图规律，先试画第 1 批 4 张高优无人物卡，验收后再推进其余 54 张；
> - **任务二（全 92 张存量卡图按原版结论做统一精修）**：以我们实测的《杀戮尖塔2》原版 5 职业 467 张卡图数据为标杆，对全 92 张现有卡图做**分级体检 + 降噪/压底/聚光/分色调精修**（绝不覆盖原目录，全部输出到独立目录并附前后对比板供验收）。

---

## 一、铁律与安全红线（务必 100% 遵守！）

1. **绝不覆盖任何现有成品图与工程文件**：
   - **禁止**写入、修改或删除 `godot_project/images/packed/card_portraits/engineer/` 下任何图片；
   - **禁止**修改任何 C# 代码、`.tscn` 场景、`.json` 本地化或重新打包 `TheEngineer.pck` / 同步 Steam。
2. **独立存放目录（已加入 `.gitignore` 物理隔离）**：
   - 任务一新画原图：`dsh_card_art_candidates/raw/<card_id>_raw.png`
   - 任务一新画成品（`1000×760`）：`dsh_card_art_candidates/final_1000x760/<card_id>.png`
   - **任务二全 92 张精修输出**：`dsh_card_art_candidates/retouched_all_92/<card_id>.png`（标准卡 `1000×760`，2 张先古卡 `titan_rivet` / `perpetual_engine` 保持 `606×852`）
   - 自检对比板（`250×190` 真实卡牌尺寸）：`dsh_card_art_candidates/qa_boards/`
   - 原版调研参考图（已预置供本地直看）：`dsh_card_art_candidates/refs/vanilla_5classes_30cards.png`、`dsh_card_art_candidates/refs/wixel_7_v32_rich_calm_compare.png`
   - 只有经人工验收满意后，才会由主线流程合入正式卡池。
3. **禁止 Git 提交推送与创意工坊操作**：
   - **严禁执行 `git push`、`git commit` 到主分支、`git reset`/`checkout` 改动现有文件**；
   - **严禁操作 Steam 创意工坊或修改 `dist/`**。

---

## 二、项目背景与必读参考文件

本项目为《杀戮尖塔2》（Slay the Spire 2）原创职业 Mod **「工程师 / The Engineer」**，共 92 张职业卡，当前已完成 **34 张定稿**，剩 **58 张 P2 待重绘**（其中 **23 张无人物卡为最高优先级**）。

动笔前请先阅读仓库内现成的专业画图 Skill 与参考图：
1. **画图总规范 Skill**：`.agents/skills/anime-card-art-director/SKILL.md`
2. **主角人设圣经（严格执行）**：`.agents/skills/anime-card-art-director/references/character-bible-engineer.md`
3. **提示词防飘锁与 6 套氛围色板**：`.agents/skills/anime-card-art-director/references/style-clamps.md`
4. **后处理压底精修脚本（如生图模型偏花哨时可选用）**：`.agents/skills/anime-card-art-director/scripts/wixel_calm_retouch.py`

### 必看黄金参考图（Golden Style Anchors — 直接在仓库里读图对齐画风！）
- **主角立绘母版**：`godot_project/images/ui/character_select/engineer_select_bg.png`
- **最高评价定稿标杆（最接近理想手感和清晰度）**：
  - `godot_project/images/packed/card_portraits/engineer/titan_rivet.png`（全画幅先古金卡标杆，动作、描边、构图极佳）
  - `godot_project/images/packed/card_portraits/engineer/wrench_toss.png`（标准卡人物表情、线稿粗细、明暗层次标杆）
  - `godot_project/images/packed/card_portraits/engineer/strike_engineer.png`（干净动作弧线 + 简洁背景标杆）
  - `godot_project/images/packed/card_portraits/engineer/rivet.png`（深炭工坊 + 单一暖橘焦点光标杆）
  - `godot_project/images/packed/card_portraits/engineer/jackhammer.png`（暖石地面高辨识度构图标杆）
  - `godot_project/images/packed/card_portraits/engineer/oil_slick.png` / `drafting.png` / `scrapyard.png`（简洁无人物质感标杆）

---

## 三、核心人设与防翻车铁则（最容易踩的 6 个坑）

### 主角人设硬锚点（一字不可改）
- **身份**：日系二次元猫耳天才工匠少女（Gemini 二次元拟人化灵感）。
- **发色与猫耳**：柔和紫罗兰/薰衣草紫长发，发尾带樱花粉渐变；一对毛绒紫发猫耳 + 顶上翘起的呆毛 + 蓬松紫猫尾。
- **异色瞳**：画面左侧眼睛为**樱花粉红**，画面右侧眼睛为**琥珀蜂蜜金**。
- **服装与义肢**：紫罗兰色短款金边工匠外套、白衬衫配星芒粉领结、深灰皮带束腰与工具腰包、星空紫褶皱短裙；**左手（人物自身左侧）为银白机械臂/机械手套，右手戴棕色露指皮手套**（左右手绝不能画反！）；额头常戴黄铜护目镜。
- **绝对禁色**：**主角身上与整张卡严格零蓝色、零青色、零天蓝/湖蓝**（只允许紫罗兰/深梅紫/樱花粉/香槟金/琥珀橙/暗绯红/暖米白/暖棕/深炭黑）。

### 《杀戮尖塔2》原版 467 张卡图调研定量标杆与 5 条高辨识度铁则（核心！）
> 此前用 Wixel 直接出图暴露的最大问题是：**画面太满、星尘/特效花里胡哨、所有卡全都堆成一团粉紫+金色，摆在手牌里分不清、看着眼花**。我们拆包实测了原版 5 大职业（铁甲战士/静默猎手/故障机器人/亡灵契约师/摄政王，共 467 张）在 `250×190` 真实卡牌尺寸下的定量指标：
>
> | 指标（`250×190` 实测） | 原版 5 职业均值 | 我们已定稿标杆 (Best 10) | 花哨失控反例 (旧 Wixel) |
> |---|---:|---:|---:|
> | **`CALM%`**（低噪视觉留白面积） | **72.5% – 77.4%** | **47% – 67%** | 20% – 27% |
> | **`BUSY%`**（高频杂乱碎细节） | **9.6% – 13.9%** | **8% – 24%** | 38% – 47% |
> | **`FOCAL+`**（中心焦点比外圈亮多少） | **+0.10 ~ +0.17** | **+0.10 ~ +0.18** | +0.01 ~ -0.08 |
> | **`GLARE%`**（刺眼过曝区 `>220`） | **2.0% – 6.0%** | **2% – 5%** | 8% – 27% |
> | **`DARK%`**（深色压底占比） | **38.8% – 55.2%** | **17%** | 18% |
> | **同职业卡间背景色相区分度** | **9–12 种独立氛围** | 偏集中 | 全挤在粉紫/橙金 |
>
> （原版 5 职业 30 张实拍采样图已放在 `dsh_card_art_candidates/refs/vanilla_5classes_30cards.png`，务必先打开看图！）

据此总结出**必须同时用于「任务一新画」与「任务二全量精修」的 5 条铁则**：

1. **60%–75% 的简洁低噪视觉留白**：背景只用 2–3 块干净的大结构/大色块托底；**严禁**塞满哥特城堡、几十个零碎小齿轮、满屏星尘亮片或激光蛛网！
2. **人物配色不变，但“单卡背景色调”必须拉开区分**：绝不能每张卡都用同一种粉紫+金光大爆炸当底！请按卡牌主题从下方 **6 套无蓝暗背景氛围**中错开搭配：
   - **① 铸造暗炭 + 熔岩琥珀**（重击/锻造/压碎类）
   - **② 暗绯红暮空**（火炮/爆破/弹幕类）
   - **③ 冷暮石紫夜空**（护盾/装甲/防壁类）
   - **④ 暖深褐羊皮工坊**（蓝图/调校/精密加工类）
   - **⑤ 午夜丝绒深紫星穹**（能量/发条/超频核心类）
   - **⑥ 暖砂岩/石板工坊地面**（机关/陷阱/工具操作类）
3. **单一巨大主体剪影（中近景，非全身抽卡海报）**：让核心器械/武器 + 主角动作占满画面 50%–65%，做到**不看卡名、缩到 `250×190` 也能 0.1 秒认出是什么牌**。
4. **整图一体日系 2D 赛璐璐 + 强动作融入**：
   - 整张画面（人物、器械、金属、火花、背景）必须是统一的日系 2D 赛璐璐手绘，深梅紫干净墨线（`#221430`），明快 2–3 阶赛璐璐色块；**严禁**欧美暗黑重金属油画、铁锈噪点、3D 渲染感、照片景深虚化；
   - 主角的视线、身体重心、双手必须**紧盯并真实操作器械/发力攻击**，绝不能像贴纸一样摆在角落对着镜头摆拍微笑（防止“两层图层贴图感”）。
5. **压暗四角、聚光中心、拒绝粉白柔光雾**：高亮只集中在单一打击点/核心上，四周背景深沉干净，不泛白发灰。

---

## 四、技术规格、任务一与任务二执行规范

1. **输出尺寸**：
   - 标准卡（90 张）：统一 **`1000×760` PNG**（横向 ~4:3，干净 Lanczos 缩放，无水印/文字）；
   - 先古全画幅金卡（2 张：`titan_rivet`、`perpetual_engine`）：严格保持 **`606×852` PNG**（底部 25% 保持更沉稳暗底以便承载卡牌文字）。
2. **任务一：新画 P2 卡图（先试画第 1 批 4 张）**：
   - **第 1 批试画（4 张高优无人物卡）**：`masterwork_strike`（匠心重击）、`demolish`（彻底拆除）、`gear_grind`（齿轮碾压）、`prototype_bolt`（原型弩箭）。
   - 每画完一批（4 张），必须生成一张 **`250×190` 真实游戏内卡牌尺寸的并排 QA 对比板**（把新画的 4 张直接放在 `wrench_toss.png`、`rivet.png`、`strike_engineer.png`、`jackhammer.png` 旁边并排展示），存到 `dsh_card_art_candidates/qa_boards/batch_01_qa.png`！
   - 若生成结果画面偏满或反光偏白，可用 `.agents/skills/anime-card-art-director/scripts/wixel_calm_retouch.py` 做轻度压底与描边统一，并把原图与精修图都保留在对应目录。
3. **任务二：按原版调研结论精修全 92 张现有卡图（分级处理，严禁“一刀切修坏好图”！）**：
   - **读取源**：只读 `godot_project/images/packed/card_portraits/engineer/*.png`（**绝不原位修改**）；
   - **输出地**：全部写入 `dsh_card_art_candidates/retouched_all_92/<card_id>.png`；
   - **第一步（先全量体检打分）**：在 `250×190` 尺寸下统计 92 张现图的 `CALM%`、`BUSY%`、`FOCAL+`、`GLARE%`、`DARK%` 与主色相分布，把 92 张分成三档处理：
     - **A 档（本就干净清晰的高标杆，如 `oil_slick`、`drafting`、`scrapyard`、`rivet`、`wrench_toss`、`jackhammer`、`strike_engineer`、`titan_rivet` 等，满足 `CALM% >= 45%`、`FOCAL+ >= +0.08`、`GLARE% <= 5%`）**：**只做极轻度统一或原样保留**，绝不要过度压暗、不要涂抹模糊、不要破坏原图 crisp 质感！
     - **B 档（画面偏杂乱、边缘过亮、焦点不突出或色彩糊成一团的卡，包含 7 张 Wixel 卡及任何 `BUSY% > 24%` / `FOCAL+ < +0.08` / `GLARE% > 6%` 的卡）**：参考 [wixel_calm_retouch.py](file:///Users/liluxin/.gemini/antigravity/scratch/The-Engineer/.agents/skills/anime-card-art-director/scripts/wixel_calm_retouch.py) 思路做**无模糊的乘法深色氛围压底 + 局部中心聚光 + 消细碎星尘杂点 + 深梅紫 `#221430` 暗侧描边强化**；若 Wixel 7 张用更精细的前景分割/重绘去繁（减少背景碎元素、压实大块暗留白）能比当前 v3.2 更清爽，欢迎直接发挥！
     - **C 档（同牌组相邻卡颜色撞车导致“放一起分不清”）**：按 6 套无蓝暗背景色板对背景氛围做温和色温拉开（**保持主角发色/紫衣/银左臂不变**），提升整套 92 张卡在牌库与手牌扇形排列时的瞬时区分度！
   - **验收交付**：
     - 输出全 92 张精修前后指标汇总表（`dsh_card_art_candidates/qa_boards/all_92_metrics_report.md`）；
     - 输出分批 **`250×190` 精修前 vs 精修后并排对比板**（`dsh_card_art_candidates/qa_boards/retouch_compare_p1.png` 等）+ 一张**模拟手牌/牌库总览拼图**，方便我们一眼挑出满意的再合入正式卡池！

---

## 五、完整待画队列（共 58 张，按优先级排序）

### 【最高优先】队列 A：原紫框无人物卡（23 张 — 请全部自然融入主角操作/发力动作！）

| # | `card_id` | 中文名 (EN) | 卡牌机制摘要 | 建议构图剪影（0.1s 辨识点） | 建议背景氛围 |
|---:|---|---|---|---|---|
| 1 | `masterwork_strike` | **匠心重击** (Masterwork Strike) | 战中每有一张已升级牌额外增伤的重击 | 中近景：主角紧咬下唇全力挥动镶金精密重锤斜斩，锤头迸发一道干脆弧形金光 | ① 铸造暗炭+熔岩琥珀 |
| 2 | `demolish` | **彻底拆除** (Demolish) | 破全敌格挡并群攻，破防/击杀产扭矩与齿轮 | 主角挥舞巨型破甲撬棍/攻城锤砸碎面前厚重石盾，碎块向两侧飞溅 | ② 暗绯红暮空 |
| 3 | `gear_grind` | **齿轮碾压** (Gear Grind) | 手牌每有已升级牌额外增伤 | 主角俯身猛拉操纵杆，驱动两枚巨大啮合的黄铜锯齿巨轮向前碾压 | ⑥ 暖砂岩工坊地面 |
| 4 | `prototype_bolt` | **原型弩箭** (Prototype Bolt) | 战中每次升级牌永久成长伤害 | 主角半蹲单眼眯起瞄准，拉满一把精致可模块化升级的黄铜发条重弩，箭头蓄满金光 | ③ 冷暮石紫夜空 |
| 5 | `shrapnel_blast` | **破片轰击** (Shrapnel Blast) | 群体伤害，每击中一名敌人往弃牌堆塞齿轮 | 主角单膝着地引爆一筒黄铜破片装药，扇形齿轮与铆钉弹片呼啸飞出 | ② 暗绯红暮空 |
| 6 | `overpressure` | **过压爆裂** (Overpressure) | 群攻，手牌已升级牌越多费用越低 | 主角急退侧身护脸，眼前一只压力表指针爆表的黄铜锅炉猛然喷出炽热橙金气浪 | ① 铸造暗炭+熔岩琥珀 |
| 7 | `chain_reaction` | **连锁反应** (Chain Reaction) | 消耗手牌全部齿轮，每张多打 1 次 | 主角手指拨动第一枚齿轮，引发一串弧形排列的黄金齿轮接力爆燃撞击前方 | ⑤ 午夜丝绒深紫星穹 |
| 8 | `prototype_shield` | **原型护盾** (Prototype Shield) | 在手牌中每打齿轮永久成长格挡 | 主角用银色机械左臂举起一面可展开花瓣状黄铜装甲片的模块化圆盾挡住前方 | ③ 冷暮石紫夜空 |
| 9 | `shock_absorber` | **减震器** (Shock Absorber) | 获格挡与覆甲，升级牌越多覆甲越多 | 主角双手压在一对粗壮压缩到底的黄铜螺旋液压弹簧减震筒上稳稳卸力 | ⑥ 暖砂岩工坊地面 |
| 10 | `counterweight` | **配重撞击** (Counterweight) | 获格挡+伤害，耗扭矩下张牌减费 | 主角借力荡开一块悬吊在滑轮绳索上的巨大黄铜铅锤摆钟，攻守一体撞向前方 | ④ 暖深褐羊皮工坊 |
| 11 | `supply_drop` | **空投补给** (Supply Drop) | 抽牌并升级手牌所有牌 | 主角仰头接住一具挂着暖白降落伞、印有齿轮徽记的精巧黄铜补给箱落入工坊 | ② 暗绯红暮空（暖霞） |
| 12 | `overclock_engine` | **超频引擎** (Overclock Engine) | 战中每升级一张牌就抽牌 | 主角扳下炽红拉杆，身旁一台精致黄铜双缸核心引擎剧烈旋转喷出明快金焰 | ① 铸造暗炭+熔岩琥珀 |
| 13 | `turbine` | **涡轮机** (Turbine) | 单牌耗大量扭矩时回能抽牌 | 主角俯身调节高速旋转的巨大黄铜涡轮叶片进气阀，螺旋暖金气流卷起她的长发 | ⑤ 午夜丝绒深紫星穹 |
| 14 | `flywheel` | **飞轮** (Flywheel) | 每回合开始稳定获得扭矩 | 主角用手转动一枚沉重厚实的黄金惯性飞轮边缘，飞轮带出简洁流畅的圆形旋转残影 | ④ 暖深褐羊皮工坊 |
| 15 | `mainspring` | **主发条** (Mainspring) | 回合末手牌每保留一张获得扭矩 | 主角用大号发条钥匙稳稳盘紧一只硕大的螺旋盘绕黄金主发条卷簧 | ⑤ 午夜丝绒深紫星穹 |
| 16 | `governor` | **调速器** (Governor) | 回合末每有剩余能量获得扭矩 | 主角专注盯着一具旋转张开双金球的古典瓦特离心调速器，伸手微调配重环 | ④ 暖深褐羊皮工坊 |
| 17 | `spring_load` | **弹簧蓄力** (Spring-Load) | 获得扭矩，下回合加能 | 主角整个人压在巨型压缩发条弹射踏板上蓄势待发，弹簧紧绷闪烁简洁金芒 | ⑥ 暖砂岩工坊地面 |
| 18 | `wind_up` | **上紧发条** (Wind Up) | 获格挡+扭矩 | 主角单手举盾护身、另一只手紧握大发条扳手咔嗒上弦 | ③ 冷暮石紫夜空 |
| 19 | `spark_plug` | **火花塞** (Spark Plug) | 伤害，耗扭矩抽牌 | 主角将一把巨大的瓷质黄铜火花塞向前戳击，电极尖端爆出一道锐利樱粉金电弧 | ⑤ 午夜丝绒深紫星穹 |
| 20 | `precision_lathe` | **精密车床** (Precision Lathe) | 回合初随机升级手牌 | 主角戴上护目镜俯身操作精密黄铜车床，车刀削出一条优雅明亮的金色金属卷屑 | ④ 暖深褐羊皮工坊 |
| 21 | `production_surge` | **产能激增** (Production Surge) | 生成牌时自动升级并获格挡 | 主角站在工坊总控台前拉下双闸，传送轨上三枚崭新发光的金齿轮齐刷刷冲出 | ① 铸造暗炭+熔岩琥珀 |
| 22 | `jury_rig` | **临时拼装** (Jury-Rig) | 生成已升级工程师牌，齿轮越多越便宜 | 主角嘴里叼着一颗螺丝，双手麻利地用扳手和皮带把几块零件拼成一件新奇小装置 | ⑥ 暖砂岩工坊地面 |
| 23 | `scrap_compactor` | **废料压机** (Scrap Compactor) | 每消耗一张牌获得扭矩 | 主角推动侧面杠杆，一台厚重方正的黄铜压块机把一堆废零件咔嚓压成整齐闪亮的金块 | ① 铸造暗炭+熔岩琥珀 |

---

### 【次优先】队列 B：其余待统一重绘卡（35 张，已有旧版赛璐璐化图兜底，队列 A 验收通过后再顺次推进）

`auto_turret`（自动炮塔）、`chain_saw`（链锯）、`clamp`（虎钳夹紧）、`gearbox`（变速箱）、`heavy_wrench`（重型扳手）、`iron_plating`（铁板加装）、`pressure_lock`（锁压）、`prototype_drill`（原型钻头）、`prototype_mortar`（原型迫击炮）、`prototype_vault`（原型金库）、`ratchet`（棘轮机构）、`rivet_gun`（铆钉枪）、`safety_valve`（安全阀）、`scrap_cannon`（废料加农炮）、`smelt`（熔炼）、`steam_vent`（蒸汽喷射）、`toolbelt`（工具腰带）、`wrecking_ball`（拆楼铁球）、`assembly_line`（流水线）、`backup_generator`（备用发电机）、`blueprint`（蓝图规划）、`fine_tune`（微调击打）、`polish`（抛光打磨）、`quick_patch`（应急修补）、`retrofit`（翻新改造）、`salvage`（拆解回收）、`share_schematics`（共享图纸）、`teardown`（拆机分解）、`lubrication`（机械润滑）、`spare_parts`（备用零件）、`patent_pending`（专利图纸）、`bulkhead`（防爆舱壁）、`emergency_bulkhead`（紧急隔舱）、`piston_shield`（活塞反击）、`scrap_shot`（废料射击）。

---

### 【严禁重画】已定稿保留清单（34 张 — 切勿浪费额度！）

`titan_rivet`、`strike_engineer`、`defend_engineer`、`rivet`、`prototype_cannon`、`master_blueprint`、`overdrive`、`torque_converter`、`twin_piston`、`calibrate`、`cog`、`field_repair`、`quality_control`、`overhaul`、`master_assembly`、`jackhammer`、`wrench_toss`、`oil_slick`、`gyro_slash`、`precision_cut`、`synchronized_gears`、`rebound_wrench`、`discharge`、`clockwork_reset`、`thermal_lance`、`perpetual_engine`、`clockwork_form`、`hydraulic_press`、`iron_fortress`、`siege_engine`、`reverse_engineer`、`hammer_down`、`drafting`、`scrapyard`。
