using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.InspectScreens;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using TheEngineer.Cards.BasicAndAncient;
using TheEngineer.Cards.Common;
using TheEngineer.Cards.Rare;
using TheEngineer.Cards.Uncommon;
using TheEngineer.Character;
using TheEngineer.Potions;
using TheEngineer.Relics;

namespace TheEngineer.Core;

/// <summary>
/// Opt-in automated in-game trailer choreographer &amp; 60fps 2K-supersampled capture tool for Slay the Spire 2 mods.
/// Excluded from default builds; compile explicitly with:
///   dotnet build -c Release -p:IncludeShowcaseDirector=true
/// and launch the game with THE_ENGINEER_SHOWCASE_DIR=/path/to/output.
/// </summary>
[HarmonyPatch(typeof(NMainMenu), "_Ready")]
internal static class EngineerShowcaseMainMenuPatch
{
    private static bool _started;

    private static void Postfix(NMainMenu __instance)
    {
        if (_started) return;
        string? outDir = System.Environment.GetEnvironmentVariable("THE_ENGINEER_SHOWCASE_DIR");
        if (string.IsNullOrWhiteSpace(outDir)) return;

        _started = true;
        Log.Info($"[ShowcaseV2] Armed! Output dir -> {outDir}");
        EngineerShowcaseDirectorV2.Start(outDir, __instance);
    }
}

internal static class EngineerShowcaseDirectorV2
{
    private const int TargetFps = 60;
    private const int MaxTotalFrames = TargetFps * 160; // 160s hard safety ceiling for unhurried combat showcase

    private static string _outDir = "";
    private static string _assetsDir = "";
    private static NMainMenu? _mainMenu;
    private static SceneTree? _tree;

    private static Process? _ffmpeg;
    private static BlockingCollection<byte[]>? _frameQueue;
    private static Task? _writerTask;
    private static string _currentClipPath = "";
    private static int _capW;
    private static int _capH;
    private static long _clipFrames;
    private static long _totalFrames;
    private static long _simFrame;
    private static bool _recording;
    private static bool _finished;
    private static readonly Stopwatch _clipClock = new();
    private static readonly List<(long TargetFrame, TaskCompletionSource<bool> Tcs)> _frameWaiters = new();

    public static void Start(string outDir, NMainMenu mainMenu)
    {
        _outDir = outDir;
        _assetsDir = Path.Combine(outDir, "assets");
        Directory.CreateDirectory(_outDir);
        Directory.CreateDirectory(_assetsDir);
        _mainMenu = mainMenu;
        _tree = NGame.Instance?.GetTree() ?? mainMenu.GetTree();
        if (_tree != null)
        {
            _tree.ProcessFrame += OnProcessFrame;
        }
        TaskHelper.RunSafely(RunStudioShootAsync());
    }

    private static void OnProcessFrame()
    {
        _simFrame++;
        for (int i = _frameWaiters.Count - 1; i >= 0; i--)
        {
            if (_simFrame >= _frameWaiters[i].TargetFrame)
            {
                var tcs = _frameWaiters[i].Tcs;
                _frameWaiters.RemoveAt(i);
                tcs.TrySetResult(true);
            }
        }

        if (!_recording || _finished) return;
        if (_totalFrames >= MaxTotalFrames)
        {
            Log.Warn("[ShowcaseV2] Max frame ceiling reached; stopping.");
            TaskHelper.RunSafely(ShutdownAndQuitAsync());
            return;
        }

        try
        {
            Viewport? vp = NGame.Instance?.GetViewport() ?? _tree?.Root;
            Image? img = vp?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;
            if (img.GetFormat() != Image.Format.Rgba8)
            {
                img.Convert(Image.Format.Rgba8);
            }
            int w = img.GetWidth();
            int h = img.GetHeight();
            if (_ffmpeg == null)
            {
                StartFfmpegClip(_currentClipPath, w, h);
                _clipClock.Restart();
            }
            if (w != _capW || h != _capH)
            {
                img.Resize(_capW, _capH, Image.Interpolation.Bilinear);
            }
            if (_frameQueue != null && !_frameQueue.IsAddingCompleted)
            {
                _frameQueue.Add(img.GetData());
                _clipFrames++;
                _totalFrames++;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[ShowcaseV2] Capture frame error: {ex.Message}");
        }
    }

    private static void StartFfmpegClip(string mp4Path, int w, int h)
    {
        _capW = w;
        _capH = h;
        _clipFrames = 0;

        string ffmpegBin = System.Environment.GetEnvironmentVariable("THE_ENGINEER_FFMPEG") ?? "ffmpeg";
        string encoderArgs = RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? "-c:v h264_videotoolbox -b:v 35M -profile:v high"
            : "-c:v libx264 -preset fast -crf 16 -profile:v high";

        string scaleArg = (w == 1920 && h == 1080)
            ? ""
            : "-vf \"scale=1920:1080:flags=lanczos+accurate_rnd+full_chroma_int\" ";
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegBin,
            Arguments = $"-y -f rawvideo -pixel_format rgba -video_size {w}x{h} -framerate {TargetFps} -i pipe:0 {scaleArg}{encoderArgs} -pix_fmt yuv420p -movflags +faststart \"{mp4Path}\"",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        _ffmpeg = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start ffmpeg");
        _frameQueue = new BlockingCollection<byte[]>(16);
        var proc = _ffmpeg;
        var q = _frameQueue;
        _writerTask = Task.Run(() =>
        {
            try
            {
                Stream stdin = proc.StandardInput.BaseStream;
                foreach (byte[] frame in q.GetConsumingEnumerable())
                {
                    stdin.Write(frame, 0, frame.Length);
                }
                stdin.Flush();
                proc.StandardInput.Close();
            }
            catch (Exception ex)
            {
                Log.Error($"[ShowcaseV2] Writer error: {ex.Message}");
            }
        });
        Log.Info($"[ShowcaseV2] Recording clip {Path.GetFileName(mp4Path)} ({w}x{h} @ 60fps)");
    }

    private static void BeginClip(string fileName)
    {
        _currentClipPath = Path.Combine(_outDir, fileName);
        _recording = true;
    }

    private static async Task EndClipAsync()
    {
        _recording = false;
        if (_ffmpeg == null) return;
        try
        {
            _frameQueue?.CompleteAdding();
            if (_writerTask != null) await _writerTask;
            _ffmpeg.WaitForExit(15000);
            string err = _ffmpeg.StandardError.ReadToEnd();
            Log.Info($"[ShowcaseV2] Finished {Path.GetFileName(_currentClipPath)}: exit={_ffmpeg.ExitCode}, frames={_clipFrames} ({_clipFrames / (double)TargetFps:F2}s), wall={_clipClock.Elapsed.TotalSeconds:F1}s");
            if (_ffmpeg.ExitCode != 0) Log.Error($"[ShowcaseV2] FFmpeg stderr: {err}");
        }
        catch (Exception ex)
        {
            Log.Error($"[ShowcaseV2] EndClip error: {ex}");
        }
        finally
        {
            _ffmpeg = null;
            _frameQueue = null;
            _writerTask = null;
        }
    }

    private static void SaveSnapshotPng(string fileName)
    {
        try
        {
            Viewport? vp = NGame.Instance?.GetViewport() ?? _tree?.Root;
            Image? img = vp?.GetTexture()?.GetImage();
            if (img == null || img.IsEmpty()) return;
            if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
            string dest = Path.Combine(_assetsDir, fileName);
            img.SavePng(dest);
            Log.Info($"[ShowcaseV2] Saved snapshot {fileName} ({img.GetWidth()}x{img.GetHeight()})");
        }
        catch (Exception ex)
        {
            Log.Warn($"[ShowcaseV2] Snapshot {fileName} error: {ex.Message}");
        }
    }

    private static Task WaitFrames(int frames)
    {
        if (frames <= 0) return Task.CompletedTask;
        var tcs = new TaskCompletionSource<bool>();
        _frameWaiters.Add((_simFrame + frames, tcs));
        return tcs.Task;
    }

    private static Task WaitSim(double sec) => WaitFrames((int)Math.Round(sec * TargetFps));

    private static async Task EnsureCrisp16x9CaptureWindowAsync()
    {
        try
        {
            int screenIdx = DisplayServer.WindowGetCurrentScreen();
            Vector2I screenSize = DisplayServer.ScreenGetSize(screenIdx);
            Vector2I screenPos = DisplayServer.ScreenGetPosition(screenIdx);
            float screenScale = DisplayServer.ScreenGetScale(screenIdx);

            // Force live root Window content scale to true 16:9 in-memory without modifying settings.save
            Window? rootWin = _tree?.Root;
            if (rootWin != null)
            {
                rootWin.ContentScaleSize = new Vector2I(1920, 1080);
                rootWin.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
                rootWin.Unresizable = false;
            }

            DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
            DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
            await WaitFrames(4);

            // Build candidate exact 16:9 window sizes targeting >= 1920x1080 physical capture (preferring 2560x1440 2K supersampling)
            var candidates = new List<Vector2I>();
            if (screenSize.X >= 2560 && screenSize.Y >= 1500)
            {
                candidates.Add(new Vector2I(2560, 1440));
            }
            if (screenScale >= 1.5f)
            {
                candidates.Add(new Vector2I(1280, 720));
            }
            candidates.Add(new Vector2I(1920, 1080));
            if (screenScale >= 1.5f)
            {
                candidates.Add(new Vector2I(960, 540));
            }
            candidates.Add(new Vector2I(1600, 900));

            int bestW = 0;
            int bestH = 0;
            foreach (Vector2I target in candidates)
            {
                int wx = screenPos.X + Math.Max(0, (screenSize.X - target.X) / 2);
                int wy = screenPos.Y + Math.Max(48, (screenSize.Y - target.Y) / 2);
                DisplayServer.WindowSetSize(target);
                DisplayServer.WindowSetPosition(new Vector2I(wx, wy));
                if (rootWin != null)
                {
                    rootWin.ContentScaleSize = new Vector2I(1920, 1080);
                    rootWin.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
                }
                await WaitFrames(8);

                Image? probe = (NGame.Instance?.GetViewport() ?? _tree?.Root)?.GetTexture()?.GetImage();
                if (probe == null || probe.IsEmpty()) continue;

                int pw = probe.GetWidth();
                int ph = probe.GetHeight();
                bool is16x9 = Math.Abs(pw * 9 - ph * 16) <= 16;
                Log.Info($"[ShowcaseV2] Display probe target={target} (screen={screenSize}, scale={screenScale:F2}) -> viewport={pw}x{ph} (16:9={is16x9})");

                if (pw >= 1920 && ph >= 1080 && is16x9)
                {
                    bestW = pw;
                    bestH = ph;
                    break;
                }
                if (pw > bestW)
                {
                    bestW = pw;
                    bestH = ph;
                }
            }

            Log.Info($"[ShowcaseV2] Locked crisp 16:9 capture viewport: {bestW}x{bestH} (screen={screenSize}, scale={screenScale:F2})");
        }
        catch (Exception ex)
        {
            Log.Warn($"[ShowcaseV2] EnsureCrisp16x9CaptureWindow warning: {ex.Message}");
        }
    }

    private static async Task RunStudioShootAsync()
    {
        try
        {
            // Wait for Common preload & StS2 startup display settings to finish FIRST
            await WaitSim(4.5);

            // Force true 16:9 razor-sharp >= 1920x1080 (preferring 2560x1440 2K) capture AFTER startup
            await EnsureCrisp16x9CaptureWindowAsync();

            // =========================================================================
            // PART A: Capture all playable character icons & screens + Record Clip 01 (Character Select)
            // =========================================================================
            bool campfireOnly = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("THE_ENGINEER_CAMPFIRE_ONLY"));
            if (!campfireOnly && _mainMenu != null && GodotObject.IsInstanceValid(_mainMenu))
            {
                NSingleplayerSubmenu sp = _mainMenu.OpenSingleplayerSubmenu();
                await WaitSim(0.4);
                MethodInfo? openCharSel = typeof(NSingleplayerSubmenu).GetMethod("OpenCharacterSelect", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                openCharSel?.Invoke(sp, new object?[] { null });
                await WaitSim(0.8);

                NCharacterSelectScreen? charSel = FindNodeRecursive<NCharacterSelectScreen>(NGame.Instance);
                if (charSel != null)
                {
                    var buttons = FindAllNodesRecursive<NCharacterSelectButton>(charSel);
                    FieldInfo? iconField = typeof(NCharacterSelectButton).GetField("_icon", BindingFlags.Instance | BindingFlags.NonPublic);

                    if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("THE_ENGINEER_CHARSELECT_ONLY")))
                    {
                        foreach (var btn in buttons)
                        {
                            if (btn.Character == null) continue;
                            string key = btn.Character.Id.Entry.ToLowerInvariant();
                            try
                            {
                                if (iconField?.GetValue(btn) is TextureRect tr && tr.Texture != null)
                                {
                                    Image? iconImg = tr.Texture.GetImage();
                                    if (iconImg != null && !iconImg.IsEmpty())
                                    {
                                        if (iconImg.GetFormat() != Image.Format.Rgba8) iconImg.Convert(Image.Format.Rgba8);
                                        iconImg.SavePng(Path.Combine(_assetsDir, $"icon_{key}.png"));
                                    }
                                }
                                charSel.SelectCharacter(btn);
                                await WaitSim(0.45);
                                SaveSnapshotPng($"screen_{key}.png");
                            }
                            catch (Exception ex)
                            {
                                Log.Warn($"[ShowcaseV2] Asset dump warning for {key}: {ex.Message}");
                            }
                        }
                    }

                    bool charSelectOnly = !string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("THE_ENGINEER_CHARSELECT_ONLY"));
                    NCharacterSelectButton? engBtn = buttons.FirstOrDefault(b => b.Character is Engineer);
                    if (engBtn != null)
                    {
                        charSel.SelectCharacter(engBtn);
                        await WaitSim(0.65);
                        await EnsureCrisp16x9CaptureWindowAsync();
                        SaveSnapshotPng("screen_engineer.png");
                        BeginClip("clip_01_charselect.mp4");
                        await WaitSim(8.0);
                        await EndClipAsync();
                    }
                    if (charSelectOnly)
                    {
                        await ShutdownAndQuitAsync();
                        return;
                    }
                }
            }

            // =========================================================================
            // Start non-saving Engineer run (shouldSave: false — never touches player saves)
            // =========================================================================
            Player player = Player.CreateForNewRun(ModelDb.Character<Engineer>(), UnlockState.all, 1UL);
            await NGame.Instance!.StartNewSingleplayerRun(
                player,
                shouldSave: false,
                ActModel.GetDefaultList(),
                Array.Empty<ModifierModel>(),
                seed: "SHOWCASE2",
                gameMode: GameMode.Standard,
                isCustomGame: false,
                ascensionLevel: 0,
                dailyTime: null);
            await WaitSim(0.5);

            async Task<(CombatState? cs, Player? rp)> EnterFreshCombatAndWaitAsync(int enemyHp)
            {
                await RunManager.Instance.EnterRoomDebug(RoomType.Monster, MapPointType.Monster, null, showTransition: true);
                for (int i = 0; i < 120; i++)
                {
                    if (CombatManager.Instance.IsInProgress && !CombatManager.Instance.PlayerActionsDisabled && !CombatManager.Instance.IsEnemyTurnStarted)
                        break;
                    await WaitFrames(5);
                }
                await WaitSim(1.0);
                RunState? rs = RunManager.Instance.DebugOnlyGetState();
                CombatRoom? cr = rs?.CurrentRoom as CombatRoom;
                CombatState? cs = cr?.CombatState;
                Player? rp = rs?.Players.FirstOrDefault();
                if (cs != null && rp != null)
                {
                    foreach (Creature e in cs.HittableEnemies.ToList())
                    {
                        e.SetMaxHpInternal(enemyHp);
                        e.SetCurrentHpInternal(enemyHp);
                    }
                    var oldHand = PileType.Hand.GetPile(rp).Cards.ToList();
                    foreach (var c in oldHand) await CardPileCmd.Add(c, PileType.Draw);
                    await PlayerCmd.GainEnergy(6, rp);
                }
                return (cs, rp);
            }

            async Task PlayCardAsync(CombatState cs, CardModel card, bool needsEnemy, double pauseSec)
            {
                if (!CombatManager.Instance.IsInProgress || CombatManager.Instance.IsOverOrEnding) return;
                if (card.Pile?.Type != PileType.Hand) return;
                bool requiresSingleEnemy = needsEnemy && card.TargetType == TargetType.AnyEnemy;
                Creature? target = requiresSingleEnemy ? cs.HittableEnemies.FirstOrDefault() : null;
                if (requiresSingleEnemy && target == null) return;
                Log.Info($"[ShowcaseV2] Play {card.Id.Entry} -> {target?.Name ?? "Self"}");
                RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new PlayCardAction(card, target));
                await WaitSim(pauseSec);
            }

            async Task InspectCardBrieflyAsync(CardModel card, double holdSec, string? snapName = null)
            {
                try
                {
                    NInspectCardScreen? inspectCard = NGame.Instance?.GetInspectCardScreen();
                    if (inspectCard == null) return;
                    inspectCard.Open(new List<CardModel> { card }, 0, viewAllUpgraded: false);
                    await WaitSim(holdSec);
                    if (!string.IsNullOrEmpty(snapName)) SaveSnapshotPng(snapName);
                    inspectCard.Close();
                    await WaitSim(0.35);
                }
                catch (Exception ex)
                {
                    Log.Warn($"[ShowcaseV2] Brief card inspect ({card.Id.Entry}) warning: {ex.Message}");
                }
            }

            if (!campfireOnly)
            {
                // CLIP 02: Core Axis 1 — Torque x Pressure Lock Combo
                {
                    var (cs, rp) = await EnterFreshCombatAndWaitAsync(140);
                    if (cs != null && rp != null)
                    {
                        CardModel cog1 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(cog1);
                        CardModel cog2 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(cog2);
                        CardModel plock = cs.CreateCard<PressureLock>(rp); CardCmd.Upgrade(plock);
                        CardModel twin = cs.CreateCard<TwinPiston>(rp); CardCmd.Upgrade(twin);
                        CardModel discharge = cs.CreateCard<Discharge>(rp); CardCmd.Upgrade(discharge);
                        CardModel thermal = cs.CreateCard<ThermalLance>(rp); CardCmd.Upgrade(thermal);

                        await CardPileCmd.AddGeneratedCardsToCombat(
                            new List<CardModel> { cog1, cog2, plock, twin, discharge, thermal },
                            PileType.Hand, rp);
                        await WaitSim(0.4);

                        BeginClip("clip_02_torque_lock.mp4");
                        await WaitSim(1.0);
                        await PlayCardAsync(cs, cog1, false, 1.25);
                        await PlayCardAsync(cs, cog2, false, 1.35);
                        await InspectCardBrieflyAsync(plock, 2.5, "inspect_pressure_lock.png");
                        await PlayCardAsync(cs, plock, false, 1.65);
                        SaveSnapshotPng("combat_torque_lock.png");
                        await PlayCardAsync(cs, twin, true, 1.75);
                        await PlayCardAsync(cs, discharge, true, 1.85);
                        await PlayCardAsync(cs, thermal, true, 2.25);
                        await EndClipAsync();
                    }
                }

                // CLIP 03: Core Axis 2 — Clockwork Form + Prototype Cannon In-Combat Evolution
                {
                    var (cs, rp) = await EnterFreshCombatAndWaitAsync(160);
                    if (cs != null && rp != null)
                    {
                        CardModel form = cs.CreateCard<ClockworkForm>(rp); CardCmd.Upgrade(form);
                        CardModel cannon = cs.CreateCard<PrototypeCannon>(rp);
                        CardCmd.Upgrade(cannon); CardCmd.Upgrade(cannon);
                        CardModel siege = cs.CreateCard<SiegeEngine>(rp); CardCmd.Upgrade(siege);
                        CardModel c1 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(c1);
                        CardModel c2 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(c2);
                        CardModel c3 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(c3);
                        CardModel c4 = cs.CreateCard<Cog>(rp); CardCmd.Upgrade(c4);

                        await CardPileCmd.AddGeneratedCardsToCombat(
                            new List<CardModel> { form, c1, c2, c3, c4, cannon, siege },
                            PileType.Hand, rp);
                        await WaitSim(0.4);

                        BeginClip("clip_03_prototype_evo.mp4");
                        await WaitSim(1.0);
                        await InspectCardBrieflyAsync(form, 2.4, "inspect_clockwork_form.png");
                        await PlayCardAsync(cs, form, false, 1.65);
                        await InspectCardBrieflyAsync(cannon, 2.5, "inspect_card_showcase.png");
                        await PlayCardAsync(cs, c1, false, 1.15);
                        await PlayCardAsync(cs, c2, false, 1.15);
                        await PlayCardAsync(cs, c3, false, 1.15);
                        await PlayCardAsync(cs, c4, false, 1.45);
                        SaveSnapshotPng("combat_prototype_masterwork.png");
                        await PlayCardAsync(cs, siege, true, 1.90);
                        await PlayCardAsync(cs, cannon, true, 2.35);
                        await EndClipAsync();
                    }
                }

                // CLIP 04: Core Axis 3 — Scrapyard + Chain Saw Exhaust Loop
                {
                    var (cs, rp) = await EnterFreshCombatAndWaitAsync(150);
                    if (cs != null && rp != null)
                    {
                        for (int k = 0; k < 3; k++)
                        {
                            CardModel exCog = cs.CreateCard<Cog>(rp);
                            await CardPileCmd.Add(exCog, PileType.Exhaust);
                        }
                        CardModel scrapyard = cs.CreateCard<Scrapyard>(rp); CardCmd.Upgrade(scrapyard);
                        CardModel spare = cs.CreateCard<SpareParts>(rp); CardCmd.Upgrade(spare);
                        CardModel chainReact = cs.CreateCard<ChainReaction>(rp); CardCmd.Upgrade(chainReact);
                        CardModel chainSaw = cs.CreateCard<ChainSaw>(rp); CardCmd.Upgrade(chainSaw);

                        await CardPileCmd.AddGeneratedCardsToCombat(
                            new List<CardModel> { scrapyard, spare, chainReact, chainSaw },
                            PileType.Hand, rp);
                        await WaitSim(0.4);

                        BeginClip("clip_04_scrap_loop.mp4");
                        await WaitSim(1.0);
                        await InspectCardBrieflyAsync(scrapyard, 2.4, "inspect_scrapyard.png");
                        await PlayCardAsync(cs, scrapyard, false, 1.50);
                        await PlayCardAsync(cs, spare, false, 1.40);
                        await PlayCardAsync(cs, chainReact, true, 1.95);
                        await InspectCardBrieflyAsync(chainSaw, 2.2);
                        await PlayCardAsync(cs, chainSaw, true, 2.35);
                        await EndClipAsync();
                    }
                }

                // CLIP 06: Custom Potions + Ancient Perpetual Engine + Signature Relics Inspection
                {
                    var (cs, rp) = await EnterFreshCombatAndWaitAsync(180);
                    if (cs != null && rp != null)
                    {
                        var showcaseRelics = new List<RelicModel>();
                        try
                        {
                            showcaseRelics.Add(await RelicCmd.Obtain<MasterworkWrench>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<GreaseCan>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<TensionSpring>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<BlueprintTube>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<PressureValve>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<AnvilStamp>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<ClockworkEscapement>(rp));
                            showcaseRelics.Add(await RelicCmd.Obtain<SalvageMagnet>(rp));
                        }
                        catch (Exception ex)
                        {
                            Log.Warn($"[ShowcaseV2] Relic setup warning: {ex.Message}");
                        }

                        try
                        {
                            foreach (var existing in rp.Potions.ToList())
                            {
                                await PotionCmd.Discard(existing);
                            }
                            await PotionCmd.TryToProcure<LiquidBrass>(rp);
                            await PotionCmd.TryToProcure<TorqueOil>(rp);
                            await PotionCmd.TryToProcure<TinkersFlask>(rp);
                        }
                        catch (Exception ex)
                        {
                            Log.Warn($"[ShowcaseV2] Potion setup warning: {ex.Message}");
                        }

                        CardModel perp = cs.CreateCard<PerpetualEngine>(rp);
                        CardModel titan = cs.CreateCard<TitanRivet>(rp);
                        await CardPileCmd.AddGeneratedCardsToCombat(
                            new List<CardModel> { perp, titan },
                            PileType.Hand, rp);
                        await WaitSim(0.5);

                        BeginClip("clip_06_relics_cards.mp4");
                        await WaitSim(0.7);

                        try
                        {
                            PotionModel? liquidBrass = rp.Potions.FirstOrDefault(p => p is LiquidBrass);
                            if (liquidBrass != null)
                            {
                                Log.Info("[ShowcaseV2] Drinking LiquidBrass potion!");
                                liquidBrass.EnqueueManualUse(rp.Creature);
                                await WaitSim(1.45);
                            }
                            PotionModel? torqueOil = rp.Potions.FirstOrDefault(p => p is TorqueOil);
                            if (torqueOil != null)
                            {
                                Log.Info("[ShowcaseV2] Drinking TorqueOil potion!");
                                torqueOil.EnqueueManualUse(rp.Creature);
                                await WaitSim(1.25);
                            }
                            SaveSnapshotPng("combat_relics_potions.png");
                        }
                        catch (Exception ex)
                        {
                            Log.Warn($"[ShowcaseV2] Potion drink warning: {ex.Message}");
                        }

                        await InspectCardBrieflyAsync(perp, 2.4);
                        await PlayCardAsync(cs, perp, false, 1.65);

                        try
                        {
                            NInspectRelicScreen? inspectRelic = NGame.Instance?.GetInspectRelicScreen();
                            var featuredRelics = new[] { 0, 5, 6 }
                                .Where(idx => idx < showcaseRelics.Count)
                                .Select(idx => showcaseRelics[idx])
                                .ToList();
                            if (inspectRelic != null && featuredRelics.Count > 0)
                            {
                                inspectRelic.Open(featuredRelics, featuredRelics[0]);
                                await WaitSim(1.9);
                                SaveSnapshotPng("inspect_relic_showcase.png");
                                MethodInfo? nextRelic = typeof(NInspectRelicScreen).GetMethod("OnRightButtonPressed", BindingFlags.Instance | BindingFlags.NonPublic);
                                for (int ri = 1; ri < featuredRelics.Count; ri++)
                                {
                                    nextRelic?.Invoke(inspectRelic, new object?[] { null });
                                    await WaitSim(1.85);
                                }
                                inspectRelic.Close();
                                await WaitSim(0.6);
                            }
                        }
                        catch (Exception ex)
                        {
                            Log.Warn($"[ShowcaseV2] Relic inspect warning: {ex.Message}");
                        }

                        await EndClipAsync();
                    }
                }
            }

            if (campfireOnly) await EnsureCrisp16x9CaptureWindowAsync();

            // CLIP 05: Shop + Campfire Rest Site
            RunState? finalRunState = RunManager.Instance.DebugOnlyGetState();
            Player? finalPlayer = finalRunState?.Players.FirstOrDefault();

            await RunManager.Instance.EnterRoomDebug(RoomType.Shop, MapPointType.Shop, null, showTransition: true);
            await WaitSim(0.6);
            BeginClip("clip_05_shop_campfire.mp4");
            await WaitSim(1.6);
            try
            {
                NMerchantRoom? shopRoom = FindNodeRecursive<NMerchantRoom>(NGame.Instance);
                shopRoom?.OpenInventory();
                await WaitSim(1.6);
            }
            catch (Exception ex)
            {
                Log.Warn($"[ShowcaseV2] Shop open warning: {ex.Message}");
            }

            if (finalPlayer != null)
            {
                finalPlayer.Creature.SetCurrentHpInternal(48m);
            }
            await RunManager.Instance.EnterRoomDebug(RoomType.RestSite, MapPointType.RestSite, null, showTransition: true);
            await WaitSim(1.6);
            SaveSnapshotPng("campfire_sleep_lit.png");
            try
            {
                NRestSiteRoom? restRoom = NRestSiteRoom.Instance;
                var options = RunManager.Instance.RestSiteSynchronizer.GetLocalOptions();
                var healOpt = options.FirstOrDefault(o => o.GetType().Name.Contains("Heal", StringComparison.OrdinalIgnoreCase));
                if (restRoom != null && healOpt != null)
                {
                    NRestSiteButton? healBtn = restRoom.GetButtonForOption(healOpt);
                    if (healBtn != null)
                    {
                        Log.Info("[ShowcaseV2] Clicking NRestSiteButton.SelectOption(Heal)!");
                        MethodInfo? selOpt = typeof(NRestSiteButton).GetMethod("SelectOption", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                        if (selOpt?.Invoke(healBtn, new object[] { healOpt }) is Task t)
                        {
                            await t;
                        }
                        else
                        {
                            typeof(NRestSiteButton).GetMethod("OnRelease", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)?.Invoke(healBtn, null);
                        }
                    }
                    await WaitSim(2.0);
                    SaveSnapshotPng("campfire_rest.png");
                }
            }
            catch (Exception ex)
            {
                Log.Warn($"[ShowcaseV2] RestSite warning: {ex}");
            }
            await EndClipAsync();

            await ShutdownAndQuitAsync();
        }
        catch (Exception ex)
        {
            Log.Error($"[ShowcaseV2] Fatal error: {ex}");
            await EndClipAsync();
            await ShutdownAndQuitAsync();
        }
    }

    private static async Task ShutdownAndQuitAsync()
    {
        if (_finished) return;
        _finished = true;
        _recording = false;
        if (_tree != null) _tree.ProcessFrame -= OnProcessFrame;
        await EndClipAsync();
        _tree?.Quit(0);
    }

    private static T? FindNodeRecursive<T>(Node? root) where T : Node
    {
        if (root == null) return null;
        if (root is T match) return match;
        int count = root.GetChildCount();
        for (int i = 0; i < count; i++)
        {
            T? found = FindNodeRecursive<T>(root.GetChild(i));
            if (found != null) return found;
        }
        return null;
    }

    private static List<T> FindAllNodesRecursive<T>(Node? root) where T : Node
    {
        var list = new List<T>();
        if (root == null) return list;
        void Walk(Node n)
        {
            if (n is T t) list.Add(t);
            int count = n.GetChildCount();
            for (int i = 0; i < count; i++) Walk(n.GetChild(i));
        }
        Walk(root);
        return list;
    }
}
