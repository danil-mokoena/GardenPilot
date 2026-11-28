# Merges GardenPilot's catalog entry into the shared Mokoena catalog (FatePilot's pluginmaster.json). Every
# entry is copied verbatim as raw JSON, so other plugins' entries stay byte for byte as they were.
# Usage (pwsh 7):
#   pwsh -File update-shared-catalog.ps1 -Shared <downloaded FatePilot pluginmaster.json> -Output <file to upload>
# Then upload the output to the root of danil-mokoena/FatePilot on main ("Catalog: GardenPilot X.Y.Z").
param(
    [Parameter(Mandatory)][string]$Shared,
    [Parameter(Mandatory)][string]$Output,
    [string]$Own = (Join-Path $PSScriptRoot 'pluginmaster.json')
)
$ErrorActionPreference = 'Stop'
$ownDoc = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($Own))
$sharedDoc = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($Shared))
$mine = [System.Collections.Generic.List[string]]::new()
$ownRaw = [System.Collections.Generic.List[string]]::new()
foreach ($e in $ownDoc.RootElement.EnumerateArray()) { $mine.Add($e.GetProperty('InternalName').GetString()); $ownRaw.Add($e.GetRawText()) }
if ($ownRaw.Count -eq 0) { throw 'No entry in ' + $Own }
$parts = [System.Collections.Generic.List[string]]::new()
$names = [System.Collections.Generic.List[string]]::new()
foreach ($e in $sharedDoc.RootElement.EnumerateArray()) {
    $name = $e.GetProperty('InternalName').GetString()
    if ($mine.Contains($name)) { continue }
    $parts.Add($e.GetRawText()); $names.Add($name)
}
foreach ($raw in $ownRaw) { $parts.Add($raw) }
foreach ($n in $mine) { $names.Add($n) }
$text = "[`n  " + ($parts -join ",`n  ") + "`n]`n"
[System.Text.Json.JsonDocument]::Parse($text) | Out-Null   # must still be valid JSON
[IO.File]::WriteAllText($Output, $text, [Text.UTF8Encoding]::new($false))
Write-Output ('Shared catalog: ' + ($names -join ', '))
