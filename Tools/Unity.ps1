[CmdletBinding()]
param(
    [ValidateSet('Open', 'Configure', 'SetupAnimations', 'SetupMovement', 'SetupQuality', 'SetupControls', 'SetupPolish', 'SetupWindowHop', 'Test', 'Compile', 'ValidateModel', 'ValidateBooth', 'ReviewAnimations', 'PrepareMomoseyaWalk', 'PrepareMomoseyaIdleFall', 'PrepareMomoseyaDirections', 'PrepareLocalActivities', 'PrepareNigredouWave', 'PrepareFloorRest', 'ImportAnimations', 'Build')]
    [string]$Action = 'Open',
    [string]$UnityPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.27f2\Editor\Unity.exe',
    [string]$OutputPath = '',
    [string]$ModelPath = '',
    [string]$AnimationSource = '',
    [string]$AnimationOutput = ''
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path -LiteralPath $UnityPath -PathType Leaf)) {
    throw "No se encuentra Unity: $UnityPath"
}
$runningEditors = @(Get-Process -Name Unity -ErrorAction SilentlyContinue | Where-Object {
    -not $_.Path -or $_.Path -match '\\Editor\\Unity\.exe$'
})
if ($runningEditors.Count -gt 0) {
    throw 'Cerrá los Editores de Unity antes de usar este lanzador.'
}

$cacheRoot = Join-Path $projectRoot '.cache'
$verificationRoot = Join-Path $projectRoot 'Verification'
foreach ($relativePath in @('upm', 'temp', 'crashes')) {
    New-Item -ItemType Directory -Path (Join-Path $cacheRoot $relativePath) -Force | Out-Null
}
New-Item -ItemType Directory -Path $verificationRoot -Force | Out-Null

# These overrides apply only to this process and its Unity children.
$previousEnvironment = @{}
$overrides = @{
    UPM_CACHE_ROOT = (Join-Path $cacheRoot 'upm')
    TEMP = (Join-Path $cacheRoot 'temp')
    TMP = (Join-Path $cacheRoot 'temp')
}
foreach ($key in $overrides.Keys) {
    $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
    [Environment]::SetEnvironmentVariable($key, $overrides[$key], 'Process')
}

try {
    $unityArguments = @('-projectPath', $projectRoot, '-logFile', (Join-Path $verificationRoot "$Action.log"),
        '-crash-report-folder', (Join-Path $cacheRoot 'crashes'))
    switch ($Action) {
        'Configure' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'ProjectSetup.Configure') }
        'SetupAnimations' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'AnimationSetup.Configure') }
        'SetupWindowHop' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'AnimationSetup.ConfigureWindowHop') }
        'SetupMovement' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'MovementSetup.Configure') }
        'SetupQuality' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'QualitySetup.Configure') }
        'SetupControls' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'ControlsSetup.Configure') }
        'SetupPolish' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'PolishSetup.Configure') }
        'ValidateBooth' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'BoothAnimationValidation.Validate') }
        'ReviewAnimations' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'LocalAnimationReview.PrepareAndValidate') }
        'PrepareMomoseyaWalk' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'MomoseyaWalkSetup.Prepare') }
        'PrepareMomoseyaIdleFall' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'MomoseyaWalkSetup.PrepareIdleAndFall') }
        'PrepareMomoseyaDirections' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'MomoseyaWalkSetup.PrepareDirections') }
        'PrepareLocalActivities' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-buildTarget', 'Win64', '-executeMethod', 'AnimationSetup.PrepareLocalActivities') }
        'PrepareNigredouWave' { $unityArguments += @('-batchmode', '-quit', '-force-d3d11', '-buildTarget', 'Win64', '-executeMethod', 'NigredouWaveSetup.Prepare') }
        'PrepareFloorRest' { $unityArguments += @('-batchmode', '-quit', '-force-d3d11', '-buildTarget', 'Win64', '-executeMethod', 'FloorRestSetup.Prepare') }
        'ImportAnimations' {
            if (-not $AnimationSource -or -not (Test-Path -LiteralPath $AnimationSource -PathType Leaf)) { throw 'Indicá -AnimationSource con un archivo de animaciones local.' }
            if (-not $AnimationOutput) {
                $sourceHash = (Get-FileHash -LiteralPath $AnimationSource -Algorithm SHA256).Hash.ToLowerInvariant()
                $AnimationOutput = Join-Path $projectRoot ('UserData\Animations\' + $sourceHash + '.bonianim')
            }
            $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'AnimationBundleExporter.ImportFromCommandLine',
                '-desktopBoniAnimationSource', [IO.Path]::GetFullPath($AnimationSource), '-desktopBoniAnimationOutput', [IO.Path]::GetFullPath($AnimationOutput))
        }
        'Test' { $unityArguments += @('-batchmode', '-nographics', '-runTests', '-testPlatform', 'EditMode',
            '-testResults', (Join-Path $verificationRoot 'EditMode-results.xml')) }
        'Compile' { $unityArguments += @('-batchmode', '-nographics', '-quit', '-buildTarget', 'Win64',
            '-executeMethod', 'BuildScript.CompileWindowsScripts') }
        'ValidateModel' {
            if (-not $ModelPath) { throw 'Indicá -ModelPath con la ruta a un archivo .vrm local.' }
            $unityArguments += @('-batchmode', '-nographics', '-quit', '-executeMethod', 'LocalVrmValidation.Validate',
                '-desktopBoniModel', [IO.Path]::GetFullPath($ModelPath))
        }
        'Build' {
            $unityArguments += @('-batchmode', '-nographics', '-quit', '-buildTarget', 'Win64', '-executeMethod', 'BuildScript.BuildWindows')
            if ($OutputPath) { $unityArguments += @('-desktopBoniOutput', [IO.Path]::GetFullPath($OutputPath)) }
        }
    }
    $quotedArguments = $unityArguments | ForEach-Object {
        if ($_ -match '"') { throw 'Los argumentos no pueden contener comillas dobles.' }
        '"' + $_ + '"'
    }
    $windowStyle = if ($Action -eq 'Open') { 'Normal' } else { 'Hidden' }
    $runStarted = Get-Date
    $unityProcess = Start-Process -FilePath $UnityPath -ArgumentList $quotedArguments -PassThru -WindowStyle $windowStyle
    if ($Action -eq 'Open') {
        Write-Output "Unity abierto para $projectRoot. Caché de paquetes y temporales: $cacheRoot"
    } else {
        $unityProcess.WaitForExit()
        if ($unityProcess.ExitCode -ne 0) {
            throw "Unity terminó con código $($unityProcess.ExitCode). Revisá Verification\$Action.log."
        }
        if ($Action -eq 'Test') {
            $resultsPath = Join-Path $verificationRoot 'EditMode-results.xml'
            if (-not (Test-Path -LiteralPath $resultsPath) -or (Get-Item -LiteralPath $resultsPath).LastWriteTime -lt $runStarted) {
                throw 'Unity no generó resultados nuevos de tests.'
            }
            [xml]$results = Get-Content -LiteralPath $resultsPath -Raw
            $testRun = $results.'test-run'
            if ($testRun.result -ne 'Passed' -or [int]$testRun.total -eq 0 -or [int]$testRun.failed -gt 0) {
                throw "Los tests no pasaron: $($testRun.result). Revisá $resultsPath."
            }
            Write-Output "$($testRun.passed) tests aprobados."
        }
        Write-Output "$Action completado. Resultados en $verificationRoot"
    }
} finally {
    foreach ($key in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process')
    }
}
