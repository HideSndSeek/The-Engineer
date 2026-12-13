#!/usr/bin/env python3
"""
Builds TheEngineer.pck (Godot 4.5.1 PCK v3) with ZERO .godot/ namespace collisions.
Steps:
1. Runs Godot 4.5.1 headless (--import) on godot_project/ to generate valid .ctex & .import files.
2. Collects all project resources (scenes, materials, localization JSONs, .import files, and .ctex files),
   remapping .godot/imported/ -> TheEngineer/_imported/ inside every .import file so we never touch
   the base game's or other mods' .godot/ caches.
3. Packs a spec-compliant Godot 4.5.1 PCK v3 binary (magic GDPC, ver 3, Godot 4.5.1, flags 2, dir at end).
"""
import hashlib
import os
import shutil
import struct
import subprocess
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GODOT_PROJ = os.path.join(ROOT, "godot_project")
OUT_PCK = os.path.join(ROOT, "build", "TheEngineer.pck")
GODOT_BIN = (
    os.environ.get("GODOT_BIN")
    or shutil.which("godot")
    or shutil.which("godot4")
    or "/Applications/Godot_mono.app/Contents/MacOS/Godot"
)

def align(n, a=16):
    return (n + a - 1) & ~(a - 1)

def run_godot_import():
    if not os.path.exists(GODOT_BIN):
        print(f"ERROR: Godot binary not found at {GODOT_BIN}", file=sys.stderr)
        sys.exit(1)
    print("[PCK] Running Godot 4.5.1 --headless --import ...")
    cmd = [GODOT_BIN, "--headless", "--path", GODOT_PROJ, "--import"]
    res = subprocess.run(cmd, capture_output=True, text=True)
    if res.returncode != 0:
        print(res.stdout[-2000:])
        print(res.stderr[-2000:], file=sys.stderr)
        # Note: Godot --import may emit warnings for external res:// references from main game (sts2 scripts/shaders)
        # which is expected because those live in Slay the Spire 2.pck! Only fail if .godot/imported wasn't created.
    imported_dir = os.path.join(GODOT_PROJ, ".godot", "imported")
    if not os.path.isdir(imported_dir) or not os.listdir(imported_dir):
        print("ERROR: .godot/imported is empty after Godot import!", file=sys.stderr)
        sys.exit(1)
    print(f"[PCK] Godot imported {len(os.listdir(imported_dir))} .ctex/import blobs.")

def collect_entries():
    """Return list of (pck_path, bytes_data)."""
    entries = {}

    # 1. All .ctex files from .godot/imported -> TheEngineer/_imported/<filename>
    imported_dir = os.path.join(GODOT_PROJ, ".godot", "imported")
    for fn in sorted(os.listdir(imported_dir)):
        if fn.endswith(".ctex"):
            full = os.path.join(imported_dir, fn)
            with open(full, "rb") as f:
                entries[f"TheEngineer/_imported/{fn}"] = f.read()

    # 2. Walk godot_project excluding .godot/, project.godot, raw .png (since .import + .ctex provide CompressedTexture2D)
    for dirpath, dirnames, filenames in os.walk(GODOT_PROJ):
        dirnames[:] = [d for d in dirnames if not d.startswith(".")]
        for fn in sorted(filenames):
            if fn.startswith(".") or fn == "project.godot":
                continue
            full = os.path.join(dirpath, fn)
            rel = os.path.relpath(full, GODOT_PROJ).replace("\\", "/")

            if fn.endswith(".png.import"):
                with open(full, "r", encoding="utf-8") as f:
                    txt = f.read()
                txt = txt.replace("res://.godot/imported/", "res://TheEngineer/_imported/")
                entries[rel] = txt.encode("utf-8")
            elif fn.endswith(".png"):
                # Skip raw pngs when .png.import exists (Godot loads via .import -> .ctex)
                if os.path.exists(full + ".import"):
                    continue
                with open(full, "rb") as f:
                    entries[rel] = f.read()
            elif fn.endswith((".tscn", ".tres", ".json", ".gdshader", ".ogg", ".wav")):
                with open(full, "rb") as f:
                    entries[rel] = f.read()

    return sorted(entries.items(), key=lambda kv: kv[0])

def write_pck_v3(entries, out_path):
    """
    Godot 4.5.1 PCK format v3 with PACK_REL_FILEBASE (flags=2):
    Header (108 bytes -> aligned to 128 bytes file_base):
      4B magic 'GDPC'
      4B pack_version = 3
      4B godot_major = 4
      4B godot_minor = 5
      4B godot_patch = 1
      4B flags = 2 (PACK_REL_FILEBASE)
      8B file_base = 128
      8B dir_offset = <offset of file_count after all file payloads>
      64B reserved (16 uint32 zeros) -> total header = 4+16+4+8+8+64 = 104 bytes; pad to 128
    Payloads at file_base (each padded to 16 bytes), offsets stored RELATIVE to file_base.
    Directory at dir_offset:
      4B file_count
      For each file:
        4B path_len (padded to 4-byte boundary with \x00)
        path_bytes
        8B rel_offset
        8B size
        16B md5
        4B flags (0)
    """
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    file_base = 128
    payload_buf = bytearray()
    dir_records = []

    for pck_path, data in entries:
        rel_offset = len(payload_buf)
        payload_buf.extend(data)
        pad = align(len(payload_buf), 16) - len(payload_buf)
        if pad:
            payload_buf.extend(b"\x00" * pad)
        md5 = hashlib.md5(data).digest()
        dir_records.append((pck_path, rel_offset, len(data), md5))

    dir_offset = file_base + len(payload_buf)

    header = bytearray()
    header.extend(b"GDPC")
    header.extend(struct.pack("<IIII", 3, 4, 5, 1))
    header.extend(struct.pack("<I", 2))          # flags = PACK_REL_FILEBASE
    header.extend(struct.pack("<Q", file_base))  # file_base
    header.extend(struct.pack("<Q", dir_offset)) # dir_offset
    header.extend(b"\x00" * 64)                  # 16 reserved uint32
    assert len(header) == 104
    header.extend(b"\x00" * (file_base - len(header)))

    directory = bytearray()
    directory.extend(struct.pack("<I", len(dir_records)))
    for pck_path, rel_offset, size, md5 in dir_records:
        pb = pck_path.encode("utf-8")
        # Pad path length to 4-byte multiple (at least 1 null terminator if needed or Godot style align 4)
        padded_len = (len(pb) + 3) & ~3
        if padded_len == len(pb):
            padded_len += 4
        pb_padded = pb + b"\x00" * (padded_len - len(pb))
        directory.extend(struct.pack("<I", len(pb_padded)))
        directory.extend(pb_padded)
        directory.extend(struct.pack("<QQ", rel_offset, size))
        directory.extend(md5)
        directory.extend(struct.pack("<I", 0))

    with open(out_path, "wb") as f:
        f.write(header)
        f.write(payload_buf)
        f.write(directory)

    print(f"[PCK] Wrote {out_path} ({len(dir_records)} files, {os.path.getsize(out_path):,} bytes).")

if __name__ == "__main__":
    run_godot_import()
    entries = collect_entries()
    write_pck_v3(entries, OUT_PCK)
