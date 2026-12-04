[CmdletBinding(SupportsShouldProcess = $true)]
param([string] $TemplateProject = '../UnityTemplates')

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$templateProjectRoot = if ([IO.Path]::IsPathRooted($TemplateProject)) {
    [IO.Path]::GetFullPath($TemplateProject)
} else {
    [IO.Path]::GetFullPath((Join-Path $projectRoot $TemplateProject))
}
$revision = (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'UnityTemplates.revision') -Raw).Trim()
git -C $templateProjectRoot merge-base --is-ancestor $revision HEAD
if ($LASTEXITCODE -ne 0) {
    throw "UnityTemplates at '$templateProjectRoot' must contain revision $revision."
}

$destinationAliases = @{
    'Modules/Core/SceneFlow' = 'Modules/Framework/SceneFlow'
    'Modules/Core/Settings' = 'Modules/Framework/Settings'
    'Modules/Core/Save' = 'Modules/Framework/Save'
    'Modules/Core/Startup' = 'Modules/Framework/Startup'
    'Modules/Core/Audio' = 'Modules/Presentation/Audio'
}
$units = @(
    'Foundation',
    'Modules/Core/SceneFlow',
    'Modules/Core/Settings',
    'Modules/Framework/Localization',
    'Modules/Framework/Tutorials/Runtime',
    'Modules/Framework/Addressables',
    'Modules/Core/Save',
    'Modules/Core/Startup',
    'Modules/Framework/Attributes',
    'Modules/Core/Audio',
    'Modules/Presentation/Haptics'
)

$templateRoot = Join-Path $templateProjectRoot 'Assets/UnityTemplates'
$localizationIntegration = Join-Path $templateRoot 'Modules/Framework/Localization/Runtime/UnityIntegration/RD.Localization.Unity.asmdef'
if (-not (Test-Path -LiteralPath $localizationIntegration -PathType Leaf)) {
    throw "UnityTemplates at '$templateProjectRoot' must include the RD.Localization.Unity runtime integration."
}

& (Join-Path $templateProjectRoot 'Tools/Link-UnityTemplates.ps1') -Project $projectRoot -Source $templateRoot -MountName TemplateSources -Folders $units -DestinationAliases $destinationAliases -WhatIf:$WhatIfPreference
