import json
import subprocess
import tempfile
from pathlib import Path

from build_web import ROOT, UNITY, copy_directory, stage_template_sources

BUILD_METHOD = '''using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;

internal static class BuildWindowsPlayer
{
\tpublic static void Build()
\t{
\t\tstring[] args = Environment.GetCommandLineArgs();
\t\tstring output = args[Array.IndexOf(args, "-buildOutput") + 1];
\t\tDirectory.CreateDirectory(Path.GetDirectoryName(output));
\t\tBuildReport report = BuildPipeline.BuildPlayer(
\t\t\tEditorBuildSettings.scenes.Where(scene => scene.enabled).Select(scene => scene.path).ToArray(),
\t\t\toutput, BuildTarget.StandaloneWindows64, BuildOptions.None);

\t\tif (report.summary.result != BuildResult.Succeeded)
\t\t{
\t\t\tthrow new InvalidOperationException($"Windows build failed with {report.summary.totalErrors} errors.");
\t\t}
\t}
}
'''


def main() -> None:
    with tempfile.TemporaryDirectory(prefix="PlanetIO-Windows-", ignore_cleanup_errors=True) as workspace:
        project = Path(workspace)
        output = ROOT / "Builds" / "Windows" / project.name / "Planet IO.exe"
        output.parent.mkdir(parents=True, exist_ok=True)
        for directory in ("Assets", "Packages", "ProjectSettings"):
            copy_directory(ROOT / directory, project / directory)
        stage_template_sources(project)
        manifest = project / "Packages/manifest.json"
        packages = json.loads(manifest.read_text(encoding="utf-8-sig"))
        if packages["dependencies"].pop("com.coplaydev.unity-mcp", None) is not None:
            manifest.write_text(json.dumps(packages, indent=2) + "\n", encoding="utf-8")
        editor = project / "Assets/Editor"
        editor.mkdir(exist_ok=True)
        (editor / "BuildWindowsPlayer.cs").write_text(BUILD_METHOD, encoding="utf-8")
        print(f"Windows build output: {output}", flush=True)
        subprocess.run([UNITY, "run", str(project), "--timeout", "3600",
                        "--log-file", str(output.parent.with_suffix(".log")), "--no-tail", "--",
                        "-nographics", "-buildTarget", "Win64", "-executeMethod", "BuildWindowsPlayer.Build",
                        "-buildOutput", str(output)], check=True)


if __name__ == "__main__":
    main()