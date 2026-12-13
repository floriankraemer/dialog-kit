# Builds the project and takes the README screenshots with windowed Godot runs (editor + demo). Output: docs/images/*.png
# Usage: pwsh tools/screenshots/take.ps1 [-Godot <path to the GUI exe>]
param(
    [string]$Godot = $(if ($env:GODOT_GUI) { $env:GODOT_GUI } else { 'M:/Godot_v4.8-rc2_mono_win64/Godot_v4.8-rc2_mono_win64.exe' }),
    [int]$TimeoutSeconds = 180
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '../..')
$out = Join-Path $root 'docs/images'
New-Item -ItemType Directory -Force $out | Out-Null
Push-Location $root
try {
    dotnet build DialogKit.csproj --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'build failed' }

    function Invoke-Windowed([string[]]$GodotArgs) {
        $p = Start-Process -FilePath $Godot -ArgumentList $GodotArgs -WorkingDirectory $root -PassThru
        if (-not $p.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $p.Id -Force
            throw "Godot timed out after $TimeoutSeconds s"
        }
    }

    # Demo scene (own window, 1280x720).
    Invoke-Windowed @('--path', $root, '--resolution', '1280x720', 'res://tools/screenshots/demo_shot.tscn', '--', "--shot=$out/demo-line.png")
    Move-Item -Force "$out/demo-line-choice.png" "$out/demo-choice.png"
    Remove-Item -ErrorAction SilentlyContinue "$out/demo-line-after.png"

    # Editor with the Dialog main screen (the plugin hook reads these variables, saves, then quits the editor).
    $env:DIALOGKIT_EDITOR_SHOT = "$out/editor-graph.png"
    $env:DIALOGKIT_EDITOR_SHOT_GRAPH = 'mara_main'
    try {
        Invoke-Windowed @('--editor', '--path', $root, '--resolution', '1600x900')
    } finally {
        Remove-Item Env:DIALOGKIT_EDITOR_SHOT, Env:DIALOGKIT_EDITOR_SHOT_GRAPH -ErrorAction SilentlyContinue
    }
    Move-Item -Force "$out/editor-graph-preview.png" "$out/editor-preview.png"
} finally {
    Pop-Location
}
Get-ChildItem $out -Filter *.png | ForEach-Object { "$($_.Name) $($_.Length) bytes" }
