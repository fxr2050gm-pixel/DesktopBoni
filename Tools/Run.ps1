[CmdletBinding()]
param(
    [ValidateRange(240, 1920)] [int]$Width = 480,
    [ValidateRange(320, 2160)] [int]$Height = 640,
    [switch]$PreviewWalk,
    [switch]$InputTest,
    [switch]$ChatPreview,
    [switch]$AiPreview,
    [switch]$LowQuality,
    [string]$ImportAnimations = ''
)

$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$playerPath = Join-Path $projectRoot 'Artifacts\Windows\DesktopBoni.exe'
if (-not (Test-Path -LiteralPath $playerPath -PathType Leaf)) {
    throw 'Primero generá el ejecutable con Tools\Unity.ps1 -Action Build.'
}
$existingPlayer = Get-Process -Name DesktopBoni -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $playerPath }
if ($existingPlayer) { Write-Output 'Desktop Boni ya está ejecutándose.'; return }

$tempPath = Join-Path $projectRoot '.cache\temp'
$verificationPath = Join-Path $projectRoot 'Verification'
New-Item -ItemType Directory -Path $tempPath -Force | Out-Null
New-Item -ItemType Directory -Path $verificationPath -Force | Out-Null
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TEMP = $tempPath
    $env:TMP = $tempPath
    $logPath = Join-Path $verificationPath 'Player.log'
    $playerArguments = @('-logFile', ('"' + $logPath + '"'), '-screen-width', $Width, '-screen-height', $Height, '-screen-fullscreen', '0')
    if ($PreviewWalk) { $playerArguments += '-desktopBoniPreviewWalk' }
    if ($InputTest) { $playerArguments += '-desktopBoniInputTest' }
    if ($ChatPreview) { $playerArguments += '-desktopBoniChatPreview' }
    if ($AiPreview) { $playerArguments += '-desktopBoniAiPreview' }
    if ($LowQuality) { $playerArguments += '-desktopBoniLowQuality' }
    if ($ImportAnimations) {
        if (-not (Test-Path -LiteralPath $ImportAnimations -PathType Leaf)) { throw 'No se encuentra el archivo de animaciones.' }
        $playerArguments += @('-desktopBoniImportAnimations', ('"' + [IO.Path]::GetFullPath($ImportAnimations) + '"'))
    }
    $playerArguments += @('-desktopBoniSettings', ('"' + (Join-Path $projectRoot 'UserData\settings.json') + '"'))
    Start-Process -FilePath $playerPath -WorkingDirectory (Split-Path -Parent $playerPath) `
        -ArgumentList $playerArguments -WindowStyle Normal
    Write-Output 'Desktop Boni abierto. Para cerrar: Ctrl+Alt+Q.'
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
}
