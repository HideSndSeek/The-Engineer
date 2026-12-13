# The Engineer — 工程师职业 Mod（《杀戮尖塔2》v0.115.0）

为《杀戮尖塔2》（Slay the Spire 2）打造的**独立零前置**原创职业 Mod —— **The Engineer（工程师）**。  
严格对标游戏本体全部六个职业（铁甲战士、静默猎手、故障机器人、储君、亡灵契约师、愚者）的数值曲线、牌池配比与设计哲学，导入后即可直接解锁游玩。

## 内容总览
- **全新职业**：**工程师（The Engineer）** — 75 HP / 99 金币 / 3 能量 / 10 张初始牌组（4×打击、4×防御、铆接、校准）/ 默认立即可玩。
- **91 张专属职业牌 + 1 张衍生令牌牌（齿轮 Cog）**：
  - 4 基础 + 20 普通（0 能力牌）+ 38 罕见 + 27 稀有 + 2 先古牌（含 5 张联机协作牌），完美对齐原作 91 张结构。
  - **核心机制**：**扭矩（Torque）**（攻防通用一次性蓄能）、**战中改造与 6 张可无限升级原型机（Prototypes）**、**保留/消耗齿轮零件（Cogs）**、**发条工坊能力引擎**。
- **2 张全画幅先古牌**：
  - **泰坦铆钉（Titan Rivet）** — 通过「古老牙齿」由初始牌「铆接」蜕变获得。
  - **永动机（Perpetual Engine）** — 通过「尘封典籍」获得。
- **9 件专属遗物**：1 初始（袖珍扳手）+ 1 普通 + 2 罕见 + 3 稀有 + 1 商店 + 1 欧罗巴斯先古升级遗物（宗师扳手）。
- **3 瓶专属药水**：扭矩机油（普通）、工匠药瓶（罕见）、液态黄铜（稀有）。
- **完整系统接入**：图鉴筛选器、角色战绩页、9 位先古之民专属对话、5 层旋转机械能量球、全套独立卡面/遗物/药水/能力美术与中英双语本地化（`eng` / `zhs`）。

## 安装与游玩方法（即装即玩）

成品目录位于 `dist/TheEngineer/`，包含以下三个文件：
- `TheEngineer.json`
- `TheEngineer.dll`
- `TheEngineer.pck`

### macOS（Steam）
将整个 `TheEngineer` 文件夹复制到游戏可执行文件旁的 `mods/` 目录：
```text
~/Library/Application Support/Steam/steamapps/common/Slay the Spire 2/SlayTheSpire2.app/Contents/MacOS/mods/TheEngineer/
```
*(本工作流已为您直接部署到位，启动游戏即可在角色选择界面看到 **The Engineer / 工程师**！)*

### Windows（Steam）
将整个 `TheEngineer` 文件夹复制到游戏根目录下的 `mods/` 目录：
```text
<Steam安装路径>\steamapps\common\Slay the Spire 2\mods\TheEngineer\
```

> **无需安装 BaseLib 或任何前置 Mod！** 本 Mod 独立运行，不修改游戏本体文件，且 `.pck` 零 `.godot/` 缓存冲突，可与其他创意工坊 Mod 共存。

## 自行从源码构建
```bash
dotnet build -c Release
python3 scripts/build_pck.py
```
详细设计思路与六职业数据分析见 [DESIGN.md](DESIGN.md)。
