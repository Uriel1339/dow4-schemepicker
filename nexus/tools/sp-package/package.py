"""Packs DoW4 Scheme Picker for Nexus and GitHub: <out>/DoW4-SchemePicker-<version>.zip laid out for the folder with
DawnOfWar4.exe (BepInEx/plugins/DoW4.SchemePicker/{DoW4.SchemePicker.dll, README.txt} and, since 0.2.1, the auto-updater
BepInEx/patchers/DoW4.SchemePicker/DoW4.SchemePicker.Updater.dll), <out>/SHA256.txt and <out>/release-notes.md for the
GitHub release (the updater checks the zip against the SHA-256 in it; the distribute workflow sends the part above
"**Requirements:**" to Nexus as the changelog). Both DLLs must be Release builds made with -p:SkipCopyToGame=true.

  py -I package.py <SchemePicker folder> <README template> <out folder> [<changelog .md>]
"""
import hashlib
import re
import sys
import zipfile
from pathlib import Path

src, readme_tpl, out = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3])
notes = Path(sys.argv[4]) if len(sys.argv) > 4 else None

csproj_version = re.search(r"<Version>([^<]+)</Version>", (src / "SchemePicker.csproj").read_text(encoding="utf-8")).group(1)
plugin_version = re.search(r'Version = "([^"]+)"', (src / "Plugin.cs").read_text(encoding="utf-8")).group(1)
if csproj_version != plugin_version:
  sys.exit(f"Plugin.cs says {plugin_version}, the csproj {csproj_version}")
version = csproj_version
updater_version = re.search(r"<Version>([^<]+)</Version>", (src / "Updater" / "SchemePicker.Updater.csproj").read_text(encoding="utf-8")).group(1)
if updater_version != version:
  sys.exit(f"the updater csproj says {updater_version}, the plugin {version}")

dll = src / "bin" / "Release" / "net6.0" / "DoW4.SchemePicker.dll"
if not dll.exists():
  sys.exit(f"no Release build at {dll}")
updater = src / "Updater" / "bin" / "Release" / "net6.0" / "DoW4.SchemePicker.Updater.dll"
if not updater.exists():
  sys.exit(f"no Release build at {updater}")

readme = readme_tpl.read_text(encoding="utf-8").replace("{{VERSION}}", version)
if any(ord(c) > 126 for c in readme if c not in "\r\n\t"):
  sys.exit("README has non-ASCII characters")
readme = readme.replace("\r\n", "\n").replace("\n", "\r\n")

base = "BepInEx/plugins/DoW4.SchemePicker/"
patchers = "BepInEx/patchers/DoW4.SchemePicker/"
out.mkdir(parents=True, exist_ok=True)
zpath = out / f"DoW4-SchemePicker-{version}.zip"
zpath.unlink(missing_ok=True)
with zipfile.ZipFile(zpath, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
  z.write(dll, base + dll.name)
  z.write(updater, patchers + updater.name)
  info = zipfile.ZipInfo(base + "README.txt", date_time=zipfile.ZipInfo.from_file(dll).date_time)
  info.compress_type = zipfile.ZIP_DEFLATED
  info.external_attr = 0o644 << 16
  z.writestr(info, readme.encode("ascii"))

def sha(p: Path) -> str:
  return hashlib.sha256(p.read_bytes()).hexdigest()

zip_hash, dll_hash, updater_hash = sha(zpath), sha(dll), sha(updater)
(out / "SHA256.txt").write_text(
  f"DoW4 Scheme Picker {version}, SHA-256\r\n\r\n"
  f"{zip_hash}  {zpath.name}\r\n"
  f"{dll_hash}  {base}{dll.name}\r\n"
  f"{updater_hash}  {patchers}{updater.name}\r\n\r\n"
  f"Check in PowerShell: Get-FileHash <file>\r\n",
  encoding="ascii", newline="")

body = (notes.read_text(encoding="utf-8").strip() + "\n\n") if notes else ""
body += f"""**Requirements:** the [BepInEx Pack for Dawn of War IV](https://www.nexusmods.com/warhammer40000dawnofwariv/mods/2). DoW4 Painter is not needed.

**Install:** extract the zip into the folder that contains `DawnOfWar4.exe`. Updating: extract over the old version (your settings stay).

**Auto-update (0.2.1 and later):** before the game starts, the mod checks this page at most every 6 hours and installs a newer release, checked against the SHA-256 below. It only replaces its own files in `BepInEx\\plugins\\DoW4.SchemePicker` and `BepInEx\\patchers\\DoW4.SchemePicker`. To turn it off, set `AutoUpdate = false` in `BepInEx\\config\\com.dow4painter.schemepicker.updater.cfg`.

**SHA-256**
- `{zpath.name}`: `{zip_hash}`
- `{base}{dll.name}`: `{dll_hash}`
- `{patchers}{updater.name}`: `{updater_hash}`

Check a download in PowerShell with `Get-FileHash <file>`.
"""
(out / "release-notes.md").write_text(body, encoding="utf-8", newline="\n")
print("zip", zpath, zpath.stat().st_size, "bytes")
print("sha256 zip", zip_hash)
print("sha256 dll", dll_hash)
print("sha256 updater", updater_hash)
print("notes", out / "release-notes.md")
with zipfile.ZipFile(zpath) as z:
  for i in z.infolist():
    print(" ", i.filename, i.file_size)
