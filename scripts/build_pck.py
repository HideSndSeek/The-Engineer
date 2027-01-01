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
import io
import os
import re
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

def sync_ctex_python_fallback():
    """
    Pure-Python Godot 4.5.1 GST2 (.ctex) updater used when Godot CLI is not installed.
    Re-encodes any modified PNG whose .png.import points to .godot/imported/*.ctex
    as a byte-spec-compliant GST2 v1 lossless-WebP RGBA8 texture (data_format=2, fmt=5).
    """
    from PIL import Image

    imported_dir = os.path.join(GODOT_PROJ, ".godot", "imported")
    if not os.path.isdir(imported_dir):
        print("ERROR: .godot/imported directory missing and Godot binary not found!", file=sys.stderr)
        sys.exit(1)

    # Ensure every .png in godot_project has a valid .png.import pointing to .godot/imported/<fn>-<md5>.ctex
    created_imports = 0
    for dirpath, dirnames, filenames in os.walk(GODOT_PROJ):
        dirnames[:] = [d for d in dirnames if not d.startswith(".")]
        for fn in sorted(filenames):
            if not fn.endswith(".png"):
                continue
            png_path = os.path.join(dirpath, fn)
            imp_path = png_path + ".import"
            if os.path.exists(imp_path):
                continue
            rel_res = os.path.relpath(png_path, GODOT_PROJ).replace("\\", "/")
            path_hash = hashlib.md5(f"res://{rel_res}".encode("utf-8")).hexdigest()
            ctex_name = f"{fn}-{path_hash}.ctex"
            uid_chars = "0123456789abcdefghijklmnopqrstuvwxyz"
            uid_num = int(path_hash[:16], 16)
            uid_str = ""
            for _ in range(12):
                uid_str = uid_chars[uid_num % 36] + uid_str
                uid_num //= 36
            imp_txt = (
                '[remap]\n\n'
                'importer="texture"\n'
                'type="CompressedTexture2D"\n'
                f'uid="uid://{uid_str}"\n'
                f'path="res://.godot/imported/{ctex_name}"\n'
                'metadata={\n'
                '"vram_texture": false\n'
                '}\n\n'
                '[deps]\n\n'
                f'source_file="res://{rel_res}"\n'
                f'dest_files=["res://.godot/imported/{ctex_name}"]\n\n'
                '[params]\n\n'
                'compress/mode=0\n'
                'compress/high_quality=false\n'
                'compress/lossy_quality=0.7\n'
                'compress/uastc_level=0\n'
                'compress/rdo_quality_loss=0.0\n'
                'compress/hdr_compression=1\n'
                'compress/normal_map=0\n'
                'compress/channel_pack=0\n'
                'mipmaps/generate=false\n'
                'mipmaps/limit=-1\n'
                'roughness/mode=0\n'
                'roughness/src_normal=""\n'
                'process/channel_remap/red=0\n'
                'process/channel_remap/green=1\n'
                'process/channel_remap/blue=2\n'
                'process/channel_remap/alpha=3\n'
                'process/fix_alpha_border=true\n'
                'process/premult_alpha=false\n'
                'process/normal_map_invert_y=false\n'
                'process/hdr_as_srgb=false\n'
                'process/hdr_clamp_exposure=false\n'
                'process/size_limit=0\n'
                'detect_3d/compress_to=1\n'
            )
            with open(imp_path, "w", encoding="utf-8") as f:
                f.write(imp_txt)
            created_imports += 1
            print(f"  [IMPORT] Created {rel_res}.import -> {ctex_name}")

    updated = 0
    for dirpath, dirnames, filenames in os.walk(GODOT_PROJ):
        dirnames[:] = [d for d in dirnames if not d.startswith(".")]
        for fn in sorted(filenames):
            if not fn.endswith(".png.import"):
                continue
            imp_path = os.path.join(dirpath, fn)
            png_path = imp_path[:-7]  # strip ".import"
            if not os.path.exists(png_path):
                continue

            txt = open(imp_path, "r", encoding="utf-8").read()
            m = re.search(r'^path="res://\.godot/imported/([^"]+\.ctex)"', txt, re.M)
            if not m:
                continue
            ctex_name = m.group(1)
            ctex_path = os.path.join(imported_dir, ctex_name)
            md5_path = ctex_path[:-5] + ".md5"

            src_md5 = hashlib.md5(open(png_path, "rb").read()).hexdigest()
            existing_src_md5 = None
            if os.path.exists(md5_path):
                mm = re.search(r'source_md5="([0-9a-fA-F]+)"', open(md5_path, "r", encoding="utf-8").read())
                if mm:
                    existing_src_md5 = mm.group(1)

            if os.path.exists(ctex_path) and existing_src_md5 == src_md5:
                continue

            # Preserve existing GST2 flags & mipmap_limit if available (default 0x0d000000, 0xFFFFFFFF)
            flags = 0x0D000000
            miplim = 0xFFFFFFFF
            if os.path.exists(ctex_path) and os.path.getsize(ctex_path) >= 56:
                hdr = open(ctex_path, "rb").read(56)
                if hdr[:4] == b"GST2":
                    _, _, _, flags, miplim = struct.unpack("<IIIII", hdr[4:24])

            im = Image.open(png_path).convert("RGBA")
            w, h = im.size
            buf = io.BytesIO()
            im.save(buf, format="WEBP", lossless=True, exact=True, quality=90)
            webp_bytes = buf.getvalue()

            ctex_hdr = bytearray()
            ctex_hdr.extend(b"GST2")
            ctex_hdr.extend(struct.pack("<IIIIIIIII", 1, w, h, flags, miplim, 0, 0, 0, 2))
            ctex_hdr.extend(struct.pack("<HHIII", w, h, 0, 5, len(webp_bytes)))
            assert len(ctex_hdr) == 56
            ctex_blob = bytes(ctex_hdr) + webp_bytes
            with open(ctex_path, "wb") as f:
                f.write(ctex_blob)

            dest_md5 = hashlib.md5(ctex_blob).hexdigest()
            with open(md5_path, "w", encoding="utf-8") as f:
                f.write(f'source_md5="{src_md5}"\ndest_md5="{dest_md5}"\n')
            updated += 1
            print(f"  [CTEX] Updated {ctex_name} ({w}x{h} RGBA8 lossless WebP, {len(ctex_blob):,} B)")

    print(f"[PCK] Python GST2 fallback synced {updated} modified texture(s).")


def run_godot_import():
    if not os.path.exists(GODOT_BIN):
        print(f"[PCK] Godot binary not found at {GODOT_BIN}; using pure-Python GST2 .ctex updater...")
        sync_ctex_python_fallback()
        return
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
