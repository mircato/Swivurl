# Builds what ships:
#   artifacts/dist                        Swivurl.exe (launcher) + Swivurl.App.exe and its runtime, side by side
#   artifacts/SwivurlSetup-<ver>-<arch>.exe   one-file per-user installer with dist embedded
#   ./build/publish.ps1 [-Runtime win-arm64] [-NoSetup] [-Version 2.1.0]
param(
    [string]$Runtime = "win-x64",
    [string]$Version,   # overrides Directory.Build.props (release builds from a tag)
    [string]$Output = (Join-Path $PSScriptRoot "..\artifacts\dist"),
    [switch]$NoSetup
)
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")
$artifacts = Join-Path $root "artifacts"

$outFull = [IO.Path]::GetFullPath($Output).TrimEnd('\') + '\'
$running = Get-Process -Name "Swivurl.App" -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($outFull, [StringComparison]::OrdinalIgnoreCase) }
if ($running) {
    throw "Swivurl.App is running from $Output and locks its files. Exit it from the tray icon first, or pass -Output elsewhere."
}

# No leftovers from older builds, but only ever delete a folder that is empty or holds a previous build:
# a mistyped -Output must not wipe something else.
if (Test-Path $Output) {
    $items = @(Get-ChildItem $Output -Force)
    if ($items.Count -gt 0 -and -not (Test-Path (Join-Path $Output "Swivurl.App.exe"))) {
        throw "$Output is not empty and is not a Swivurl build. Choose an empty folder with -Output."
    }
    Remove-Item $Output -Recurse -Force
}
$versionArgs = @()   # an if-expression would unroll a one-item array into a string
if ($Version) { $versionArgs += "-p:Version=$Version" }
dotnet publish "$root\src\Swivurl.App" -c Release -r $Runtime -o $Output @versionArgs
if ($LASTEXITCODE -ne 0) { throw "App publish failed" }
dotnet publish "$root\src\Swivurl.Launcher" -c Release -r $Runtime -o $Output @versionArgs
if ($LASTEXITCODE -ne 0) { throw "Launcher publish failed" }
Get-ChildItem $Output -Filter *.pdb | Remove-Item

# Windows App SDK ships its own strings in ~90 languages (one folder each). The ones Swivurl does not speak
# (UiLanguages.cs) only cost files to install and scan. WinUI falls back to en-us for any other Windows language.
$keepLanguages = @("en-us", "ar-SA", "de-DE", "es-ES", "es-MX", "fr-FR", "fr-CA", "pt-BR", "pt-PT", "ru-RU", "tr-TR", "zh-CN")
Get-ChildItem $Output -Directory | Where-Object {
    $_.Name -match '^[a-z]{2,3}(-[A-Za-z]{2,8})+$' -and $keepLanguages -notcontains $_.Name -and
    @(Get-ChildItem $_.FullName -File | Where-Object Extension -ne ".mui").Count -eq 0
} | Remove-Item -Recurse -Force
$size = (Get-ChildItem $Output -Recurse | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Published to {0} ({1:N0} MB)" -f $Output, $size)
if ($NoSetup) { return }

$version = if ($Version) { $Version } else { ([xml](Get-Content "$root\Directory.Build.props")).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1 }
$payload = Join-Path $artifacts "payload.zip"
if (Test-Path $payload) { Remove-Item $payload }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path $Output), $payload, [IO.Compression.CompressionLevel]::Optimal, $false)

$setupOut = Join-Path $artifacts "setup-build"
dotnet publish "$root\src\Swivurl.Setup" -c Release -r $Runtime -o $setupOut "-p:PayloadZip=$payload" @versionArgs
if ($LASTEXITCODE -ne 0) { throw "Setup publish failed" }
$arch = $Runtime -replace '^win-', ''
$setup = Join-Path $artifacts "SwivurlSetup-$version-$arch.exe"
Copy-Item (Join-Path $setupOut "SwivurlSetup.exe") $setup -Force
Remove-Item $setupOut -Recurse -Force
Remove-Item $payload
Write-Host ("Setup: {0} ({1:N0} MB)" -f $setup, ((Get-Item $setup).Length / 1MB))
