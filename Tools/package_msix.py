import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image

ROOT = Path(__file__).resolve().parents[1]
WINDOWS_BUILDS = ROOT / "Builds" / "Windows"
ICON_DIRECTORY = ROOT / "Assets/_Project/Art/AppIcon"
KITS_BIN = Path(r"C:\Program Files (x86)\Windows Kits\10\bin")

IDENTITY_NAME = "RDragon.PlanetIO"
IDENTITY_PUBLISHER = "CN=3453C4D2-B172-4791-BA2C-11EAB2D8A94A"
PUBLISHER_DISPLAY_NAME = "RDragon"
DISPLAY_NAME = "Planet IO"
EXECUTABLE = "Planet IO.exe"
BACKGROUND_COLOR = "#0B1026"

MANIFEST = """<?xml version="1.0" encoding="utf-8"?>
<Package xmlns="http://schemas.microsoft.com/appx/manifest/foundation/windows10"
         xmlns:uap="http://schemas.microsoft.com/appx/manifest/uap/windows10"
         xmlns:rescap="http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities"
         IgnorableNamespaces="uap rescap">
  <Identity Name="{name}" Publisher="{publisher}" Version="{version}" ProcessorArchitecture="x64" />
  <Properties>
    <DisplayName>{display}</DisplayName>
    <PublisherDisplayName>{publisher_display}</PublisherDisplayName>
    <Logo>Assets\\StoreLogo.png</Logo>
  </Properties>
  <Dependencies>
    <TargetDeviceFamily Name="Windows.Desktop" MinVersion="10.0.17763.0" MaxVersionTested="10.0.26100.0" />
  </Dependencies>
  <Resources>
    <Resource Language="en-us" />
  </Resources>
  <Applications>
    <Application Id="App" Executable="{executable}" EntryPoint="Windows.FullTrustApplication">
      <uap:VisualElements DisplayName="{display}" Description="{display}" BackgroundColor="{background}"
                          Square150x150Logo="Assets\\Square150x150Logo.png" Square44x44Logo="Assets\\Square44x44Logo.png">
        <uap:DefaultTile Wide310x150Logo="Assets\\Wide310x150Logo.png" />
      </uap:VisualElements>
    </Application>
  </Applications>
  <Capabilities>
    <Capability Name="internetClient" />
    <rescap:Capability Name="runFullTrust" />
  </Capabilities>
</Package>
"""


def find_make_appx() -> Path:
    candidates = sorted(KITS_BIN.glob("*/x64/makeappx.exe"), reverse=True)
    if not candidates:
        raise SystemExit("makeappx.exe not found; install the Windows 10/11 SDK.")
    return candidates[0]


def read_version() -> str:
    settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
    match = re.search(r"^\s*bundleVersion:\s*(\d+)\.(\d+)\.(\d+)\s*$", settings, re.MULTILINE)
    if match is None:
        raise SystemExit("bundleVersion must look like 1.2.3.")
    return f"{match.group(1)}.{match.group(2)}.{match.group(3)}.0"


def find_build(argument: str | None) -> Path:
    if argument:
        return Path(argument)
    builds = [path.parent for path in WINDOWS_BUILDS.glob(f"*/{EXECUTABLE}")]
    if not builds:
        raise SystemExit("No Windows build found; run Tools/build_windows.py first.")
    return max(builds, key=lambda path: (path / EXECUTABLE).stat().st_mtime)


def write_icons(assets: Path) -> None:
    background = Image.open(ICON_DIRECTORY / "AppIcon_Background.png").convert("RGBA")
    foreground = Image.open(ICON_DIRECTORY / "AppIcon_Foreground.png").convert("RGBA")
    square = Image.alpha_composite(background, foreground)
    sizes = {"StoreLogo": 50, "Square44x44Logo": 44, "Square150x150Logo": 150, "Square310x310Logo": 310}
    for name, size in sizes.items():
        square.resize((size, size), Image.LANCZOS).save(assets / f"{name}.png")
    for scale in (100, 200, 400):
        size = 44 * scale // 100
        square.resize((size, size), Image.LANCZOS).save(assets / f"Square44x44Logo.targetsize-{size}.png")
    wide = Image.new("RGBA", (310, 150), BACKGROUND_COLOR)
    icon = square.resize((150, 150), Image.LANCZOS)
    wide.alpha_composite(icon, (80, 0))
    wide.save(assets / "Wide310x150Logo.png")


def main() -> None:
    build = find_build(sys.argv[1] if len(sys.argv) > 1 else None)
    version = read_version()
    output = WINDOWS_BUILDS / f"PlanetIO_{version}_x64.msix"
    with tempfile.TemporaryDirectory(prefix="PlanetIO-Msix-", ignore_cleanup_errors=True) as workspace:
        layout = Path(workspace) / "layout"
        shutil.copytree(build, layout, ignore=shutil.ignore_patterns("*BackUpThisFolder*", "*.pdb"))
        assets = layout / "Assets"
        assets.mkdir(exist_ok=True)
        write_icons(assets)
        (layout / "AppxManifest.xml").write_text(MANIFEST.format(
            name=IDENTITY_NAME, publisher=IDENTITY_PUBLISHER, version=version, display=DISPLAY_NAME,
            publisher_display=PUBLISHER_DISPLAY_NAME, executable=EXECUTABLE, background=BACKGROUND_COLOR),
            encoding="utf-8")
        output.unlink(missing_ok=True)
        subprocess.run([str(find_make_appx()), "pack", "/d", str(layout), "/p", str(output), "/o"], check=True)
    print(f"MSIX package: {output}", flush=True)


if __name__ == "__main__":
    main()
