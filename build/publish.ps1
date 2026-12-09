# Builds the shippable folder: Swivurl.exe (launcher) + Swivurl.App.exe and its runtime, side by side.
#   ./build/publish.ps1                 -> artifacts/dist (x64)
#   ./build/publish.ps1 -Runtime win-arm64
param(
    [string]$Runtime = "win-x64",
    [string]$Output = (Join-Path $PSScriptRoot "..\artifacts\dist")
)
$ErrorActionPreference = "Stop"
$root = Resolve-Path (Join-Path $PSScriptRoot "..")

if (Get-Process -Name "Swivurl.App" -ErrorAction SilentlyContinue) {
    throw "Swivurl.App is running and locks its files. Exit it from the tray icon first."
}

dotnet publish "$root\src\Swivurl.App" -c Release -r $Runtime -o $Output
if ($LASTEXITCODE -ne 0) { throw "App publish failed" }
dotnet publish "$root\src\Swivurl.Launcher" -c Release -r $Runtime -o $Output
if ($LASTEXITCODE -ne 0) { throw "Launcher publish failed" }

Get-ChildItem $Output -Filter *.pdb | Remove-Item
Write-Host "Published to $Output"
