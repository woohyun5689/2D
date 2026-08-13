[CmdletBinding()]
param(
    [ValidateSet("status", "validate", "rebuild", "preview", "backgrounds", "clear-defaults", "open", "commands", "pipeline")]
    [string] $Action = "status"
)

$ErrorActionPreference = "Stop"

$projectPath = Split-Path -Parent $PSScriptRoot
$editorPath = "C:\Program Files\Unity\Hub\Editor\6000.3.15f1\Editor\Unity.exe"
$installedCliPath = Join-Path $env:LOCALAPPDATA "Unity\bin\unity.exe"
$cliCommand = Get-Command unity -CommandType Application -ErrorAction SilentlyContinue
$unityCliPath = if (Test-Path -LiteralPath $installedCliPath) {
    $installedCliPath
}
elseif ($null -ne $cliCommand) {
    $cliCommand.Source
}
else {
    $installedCliPath
}

function Remove-StalePipelineDescriptor {
    param([string] $RootPath)

    $descriptorPath = Join-Path $RootPath "Library\Pipeline\.unity-pipeline-port"
    if (-not (Test-Path -LiteralPath $descriptorPath)) {
        return
    }

    try {
        $descriptor = Get-Content -LiteralPath $descriptorPath -Raw -Encoding UTF8 | ConvertFrom-Json
        $editorProcess = Get-Process -Id ([int] $descriptor.pid) -ErrorAction SilentlyContinue

        if ($null -ne $editorProcess -and
            $editorProcess.ProcessName -eq "Unity" -and
            $descriptor.mode -eq "batchmode") {
            Wait-Process -Id $editorProcess.Id -Timeout 10 -ErrorAction SilentlyContinue
            $editorProcess = Get-Process -Id ([int] $descriptor.pid) -ErrorAction SilentlyContinue
        }

        if ($null -eq $editorProcess -or $editorProcess.ProcessName -ne "Unity") {
            Remove-Item -LiteralPath $descriptorPath -Force
        }
    }
    catch {
        Write-Verbose "Could not inspect the temporary Pipeline descriptor: $($_.Exception.Message)"
    }
}

if (-not (Test-Path -LiteralPath $unityCliPath)) {
    throw "Unity CLI was not found. Install it from https://unity.com/blog/meet-the-unity-cli"
}

if (-not (Test-Path -LiteralPath $editorPath)) {
    throw "The required Unity Editor was not found: $editorPath"
}

Remove-StalePipelineDescriptor -RootPath $projectPath

$projectCommands = @{
    status = "hanriver_status"
    validate = "hanriver_validate_demo"
    rebuild = "hanriver_rebuild_demo"
    preview = "hanriver_capture_preview"
    backgrounds = "hanriver_prepare_backgrounds"
    "clear-defaults" = "hanriver_clear_default_encounters"
}

if ($Action -eq "open") {
    & $unityCliPath open $projectPath --editor-path $editorPath
    exit $LASTEXITCODE
}

if ($Action -eq "commands") {
    & $unityCliPath command --project-path $projectPath
    exit $LASTEXITCODE
}

if ($Action -eq "pipeline") {
    & $unityCliPath pipeline list --format json
    exit $LASTEXITCODE
}

$commandName = $projectCommands[$Action]
& $unityCliPath run $projectPath `
    --editor-path $editorPath `
    --command $commandName `
    --timeout 240 `
    --format json `
    --non-interactive
$runExitCode = $LASTEXITCODE
Remove-StalePipelineDescriptor -RootPath $projectPath
exit $runExitCode
