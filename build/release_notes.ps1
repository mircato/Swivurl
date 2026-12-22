# Prints the text of one version from CHANGELOG.md, for its GitHub release.
#   ./build/release_notes.ps1 -Version 2.1.0 [-Output notes.md]
# Fails when the version is missing or still marked as unreleased, so a release never goes out without notes.
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Output
)
$ErrorActionPreference = "Stop"
$lines = [IO.File]::ReadAllLines((Join-Path $PSScriptRoot "../CHANGELOG.md"))   # UTF-8, also in Windows PowerShell

$start = -1
for ($i = 0; $i -lt $lines.Count; $i++) {
    if ($lines[$i] -match "^## $([regex]::Escape($Version))(\s|$)") { $start = $i; break }
}
if ($start -lt 0) { throw "CHANGELOG.md has no section for $Version." }
if ($lines[$start] -notmatch '\(\d{4}-\d{2}-\d{2}\)\s*$') {
    throw "CHANGELOG.md: write the release date after $Version, like '## $Version (2026-12-31)'."
}

# GitHub shows every line break in release notes, so the wrapped lines of a paragraph are joined again.
$notes = [Collections.Generic.List[string]]::new()
for ($i = $start + 1; $i -lt $lines.Count -and $lines[$i] -notmatch '^## '; $i++) {
    $line = $lines[$i].TrimEnd()
    $continues = $line -match '^\s*[^\s#-]' -and $notes.Count -gt 0 -and $notes[$notes.Count - 1] -match '^[^#]'
    if ($continues) { $notes[$notes.Count - 1] += " " + $line.Trim() } else { $notes.Add($line) }
}
$text = ($notes -join "`n").Trim()
if (-not $text) { throw "CHANGELOG.md: the section for $Version is empty." }

if ($Output) { [IO.File]::WriteAllText([IO.Path]::GetFullPath([IO.Path]::Combine((Get-Location).Path, $Output)), "$text`n") }
else { $text }
