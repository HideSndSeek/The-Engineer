# EngineerShowcaseDirector — Automated Slay the Spire 2 Trailer Choreographer

> Opt-in in-game director script used to capture crisp, 2K-supersampled 1080p60 trailer clips and promotional screenshots directly from *Slay the Spire 2* — **100% excluded from production builds by default**.

## What It Does / 功能简介

- **Non-destructive in-memory 16:9 2K capture**: Forces `ContentScaleSize = (1920, 1080)` and probes exact 16:9 HiDPI window dimensions (`2560×1440` where available) in memory without touching `settings.save`, then pipes raw RGBA frames into `ffmpeg` at locked 60fps (`h264_videotoolbox` on macOS, `libx264` on Windows/Linux).
- **Zero-save sandbox run (`shouldSave: false`)**: Boots a clean singleplayer run with deterministic seed (`SHOWCASE2`) without modifying player save slots.
- **Choreographed showcase scenes**:
  1. Character Select roster dump + live Engineer select clip (`clip_01_charselect.mp4`)
  2. Scripted combat encounters with staged hands, interleaved real in-game `NInspectCardScreen` popups right before key card plays, custom potion usage, and `NInspectRelicScreen` relic showcases (`clip_02`–`clip_04`, `clip_06`)
  3. Merchant Shop & Campfire Rest Site (`clip_05_shop_campfire.mp4`)

## Usage / 使用方法

By default, `TheEngineer.csproj` excludes `tools/**/*.cs` so the production `TheEngineer.dll` never contains any capture code. To build a temporary showcase DLL:

```bash
# 1. Opt-in compile with ShowcaseDirector enabled
dotnet build -c Release -p:IncludeShowcaseDirector=true

# 2. Copy the temporary DLL into your local StS2 mods/TheEngineer/ folder, then run StS2 with env vars:
THE_ENGINEER_SHOWCASE_DIR=/path/to/output \
THE_ENGINEER_FFMPEG=/path/to/ffmpeg \
SteamAppId=2868840 SteamGameId=2868840 \
"/path/to/Slay the Spire 2"
```

Optional environment switches:
- `THE_ENGINEER_CHARSELECT_ONLY=1` — capture only the Character Select clip (`clip_01_charselect.mp4`)
- `THE_ENGINEER_CAMPFIRE_ONLY=1` — jump straight to Shop + Campfire (`clip_05_shop_campfire.mp4`)

After recording, rebuild normally (`dotnet build -c Release`) to restore the clean production DLL.
