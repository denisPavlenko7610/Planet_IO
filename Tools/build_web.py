import json
import os
import re
import shutil
import subprocess
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
UNITY = shutil.which("unity") or str(Path(os.environ["LOCALAPPDATA"]) / "Microsoft/WindowsApps/unity.exe")
BUILD_METHOD = """using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.Build.Reporting;
using UnityEditor.Localization;
using UnityEngine;
using UnityEngine.Localization;

internal static class BuildWebPlayer
{
	public static void Build()
	{
		string[] args = Environment.GetCommandLineArgs();
		string output = args[Array.IndexOf(args, "-buildOutput") + 1];
		ConfigureAddressables();
		PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
		PlayerSettings.WebGL.decompressionFallback = false;
		Directory.CreateDirectory(Path.GetDirectoryName(output));
		BuildReport report = BuildPipeline.BuildPlayer(
			EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
			output, BuildTarget.WebGL, BuildOptions.None
		);

		if (report.summary.result != BuildResult.Succeeded)
		{
			throw new InvalidOperationException($"Web build failed with {report.summary.totalErrors} errors.");
		}
	}
	private static void ConfigureAddressables()
	{
		Locale[] locales = LocalizationEditorSettings.GetLocales().ToArray();
		if (!locales.Any(locale => locale.Identifier.Code == "en"))
		{
			throw new InvalidOperationException("The English locale is missing.");
		}

		foreach (Locale locale in locales.Where(locale => locale.Identifier.Code != "en"))
		{
			LocalizationEditorSettings.RemoveLocale(locale);
		}

		AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
		AddressableAssetGroup audioGroup = settings.groups.FirstOrDefault(group => group != null && group.Name == "PlanetIO_Audio");
		AddressableAssetGroup fastFollowGroup = settings.groups.FirstOrDefault(group => group != null && group.Name == "PlanetIO_Audio_FastFollow");
		if (audioGroup == null || fastFollowGroup == null)
		{
			throw new InvalidOperationException("The platform music groups are missing.");
		}

		AddressableAssetEntry cipher = fastFollowGroup.entries.FirstOrDefault(entry => entry.address == "audio/cipher");
		if (cipher == null)
		{
			throw new InvalidOperationException("The Cipher track is missing from the Fast Follow group.");
		}

		settings.CreateOrMoveEntry(cipher.guid, audioGroup);
		fastFollowGroup.IncludeInBuild = false;
		EditorUtility.SetDirty(fastFollowGroup);

		foreach (AddressableAssetGroup group in settings.groups.Where(group => group != null))
		{
			string name = group.Name;
			if (name == "PlanetIO_Audio")
			{
				ConfigureWebMusic(settings, group);
			}
			else if (name.StartsWith("Localization-String-Tables-", StringComparison.Ordinal))
			{
				group.IncludeInBuild = false;
				EditorUtility.SetDirty(group);
			}
		}

		AssetDatabase.SaveAssets();
	}

	private static void ConfigureWebMusic(AddressableAssetSettings settings, AddressableAssetGroup group)
	{
		foreach (AddressableAssetEntry entry in group.entries.ToArray())
		{
			if (entry.address != "audio/game-theme" && entry.address != "audio/cipher")
			{
				settings.RemoveAssetEntry(entry.guid);
				continue;
			}

			AudioImporter importer = (AudioImporter)AssetImporter.GetAtPath(entry.AssetPath);
			AudioImporterSampleSettings samples = importer.defaultSampleSettings;
			samples.loadType = AudioClipLoadType.CompressedInMemory;
			samples.quality = 0.45f;
			importer.defaultSampleSettings = samples;
			importer.SaveAndReimport();
		}
	}
}
"""


def prepare_project(project: Path) -> None:
    for directory in ("Assets", "Packages", "ProjectSettings"):
        copy_directory(ROOT / directory, project / directory)
    stage_template_sources(project)

    manifest = project / "Packages/manifest.json"
    packages = json.loads(manifest.read_text(encoding="utf-8-sig"))
    # This optional editor integration uses CodeDOM, unavailable in the Unity 7 batch editor.
    if packages["dependencies"].pop("com.coplaydev.unity-mcp", None) is not None:
        manifest.write_text(json.dumps(packages, indent=2) + "\n", encoding="utf-8")

    stage_web_transport(project)
    assets = project / "Assets/_Project"
    stylesheet = assets / "UI/Shared/Common.uss"
    stylesheet.write_text(re.sub(r"(?m)^\.lang-(?:zh|ja|ko) \{[^}]*\}\n\n", "",
                                 stylesheet.read_text(encoding="utf-8")), encoding="utf-8")
    resources = assets / "Resources"
    resources.mkdir(exist_ok=True)
    english = assets / "Localization/Tables/UI_en.asset"
    english.replace(resources / "PlanetIOWebStrings.asset")
    english.with_suffix(".asset.meta").replace(resources / "PlanetIOWebStrings.asset.meta")

    editor = project / "Assets/Editor"
    editor.mkdir(exist_ok=True)
    (editor / "BuildWebPlayer.cs").write_text(BUILD_METHOD, encoding="utf-8")


def stage_template_sources(project: Path) -> None:
    copied = False
    for folder, directories, files in (ROOT / "Assets/UnityTemplates").walk():
        for name in directories + files:
            source = folder / name
            if source.is_junction() or source.is_symlink():
                if name in directories:
                    directories.remove(name)
                copy_directory(source.resolve(strict=True), project / source.relative_to(ROOT))
                copied = True

    if not copied:
        raise RuntimeError("Run ../UnityTemplates/Tools/Link-UnityTemplates.ps1 before building WebGL.")


def stage_web_transport(project: Path) -> None:
    # Unity 7 validates the endpoint's field layout during Content Directory builds.
    # Give the staging Editor the same layout as the WebGL player, which uses the field.
    sources = list((ROOT / "Library/PackageCache").glob("com.unity.transport@*/Runtime/NetworkEndpoint.cs"))
    if len(sources) != 1:
        raise RuntimeError("Open Planet_IO in Unity to resolve its Transport package before building WebGL.")
    source = sources[0]
    package = project / "Packages/com.unity.transport"
    copy_directory(source.parents[1], package)
    endpoint = package / "Runtime/NetworkEndpoint.cs"
    text = endpoint.read_text(encoding="utf-8")
    conditional_field = "#if UNITY_WEBGL && !UNITY_EDITOR\n        private FixedString512Bytes m_AddressAsString;"
    if text.count(conditional_field) != 1:
        raise RuntimeError("Review the WebGL Transport serialization workaround for this package version.")
    common_field = "        private FixedString512Bytes m_AddressAsString;\n#if UNITY_WEBGL && !UNITY_EDITOR"
    endpoint.write_text(text.replace(conditional_field, common_field), encoding="utf-8")


def copy_directory(source: Path, destination: Path) -> None:
    result = subprocess.run(["robocopy", str(source), str(destination), "/E", "/XJ", "/MT:8", "/R:1", "/W:1",
                             "/NFL", "/NDL", "/NJH", "/NJS", "/NP"], check=False)
    if result.returncode >= 8:
        raise RuntimeError(f"Could not stage {source}: robocopy returned {result.returncode}.")


def prepare_crazygames_page(output: Path) -> None:
    index = output / "index.html"
    html = index.read_text(encoding="utf-8")
    replacements = (
        (r'(?ms)^      <div id="unity-footer">.*?^      </div>\n', ''),
        (r'(?m)^      let fullscreenContainer = .*?;\n', ''),
        (r'(?ms)      } else \{\n        // Desktop style:.*?\n      }', '      }'),
        (r'(?ms)\s+document\.querySelector\("#unity-fullscreen-button"\)\.onclick = \(\) => \{.*?\};', ''),
    )
    for pattern, replacement in replacements:
        html, count = re.subn(pattern, replacement, html)
        if count != 1:
            raise RuntimeError("Review the CrazyGames page customization for this Unity Web template.")

    index.write_text(html, encoding="utf-8")
    stylesheet = output / "TemplateData/style.css"
    css = stylesheet.read_text(encoding="utf-8")
    css += (
        "\nhtml, body { width: 100%; height: 100%; overflow: hidden; user-select: none; -webkit-user-select: none; }\n"
        "#unity-container.unity-desktop { inset: 0; transform: none; }\n"
        "#unity-fullscreen-container { width: 100%; height: 100%; }\n"
    )
    stylesheet.write_text(css, encoding="utf-8")


def main() -> None:
    with tempfile.TemporaryDirectory(prefix="PlanetIO-Web-", ignore_cleanup_errors=True) as workspace:
        project = Path(workspace)
        # Each build has a fresh output directory so previous builds are available for comparison.
        output = ROOT / "Builds" / "WebGL" / project.name
        output.parent.mkdir(parents=True, exist_ok=True)
        print(f"Staging WebGL at {project}", flush=True)
        print(f"WebGL build output: {output}", flush=True)
        prepare_project(project)
        subprocess.run([UNITY, "run", str(project), "--timeout", "3600",
                        "--log-file", str(output.with_suffix(".log")), "--no-tail", "--",
                        "-nographics", "-buildTarget", "WebGL", "-executeMethod", "BuildWebPlayer.Build",
                        "-buildOutput", str(output)], check=True)
        prepare_crazygames_page(output)


if __name__ == "__main__":
    main()