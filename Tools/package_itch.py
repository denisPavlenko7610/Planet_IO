import re
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
WEB_BUILDS = ROOT / "Builds" / "WebGL"
SKIPPED_SUFFIXES = {".log", ".pdb", ".meta"}


def is_web_build(path: Path) -> bool:
    return (path / "index.html").is_file() and (path / "Build").is_dir()


def find_build(argument: str | None) -> Path:
    if argument:
        build = Path(argument)
        if not is_web_build(build):
            raise SystemExit(f"{build} has no index.html and Build folder.")
        return build
    builds = [path for path in WEB_BUILDS.glob("PlanetIO-Web-*") if path.is_dir() and is_web_build(path)]
    if not builds:
        raise SystemExit("No WebGL build found; run Tools/build_web.py first.")
    return max(builds, key=lambda path: (path / "index.html").stat().st_mtime)


def read_version() -> str:
    settings = (ROOT / "ProjectSettings/ProjectSettings.asset").read_text(encoding="utf-8")
    match = re.search(r"^\s*bundleVersion:\s*(\d+\.\d+\.\d+)\s*$", settings, re.MULTILINE)
    if match is None:
        raise SystemExit("bundleVersion must look like 1.2.3.")
    return match.group(1)


def main() -> None:
    build = find_build(sys.argv[1] if len(sys.argv) > 1 else None)
    output = WEB_BUILDS / f"PlanetIO_{read_version()}_itch.zip"
    output.unlink(missing_ok=True)
    count = 0
    with zipfile.ZipFile(output, "w", zipfile.ZIP_STORED) as archive:
        for path in sorted(build.rglob("*")):
            if path.is_file() and path.suffix.lower() not in SKIPPED_SUFFIXES:
                archive.write(path, path.relative_to(build).as_posix())
                count += 1
    print(f"Source build: {build}", flush=True)
    print(f"itch.io package: {output} ({count} files, {output.stat().st_size / 1048576:.1f} MB)", flush=True)


if __name__ == "__main__":
    main()
