# Regenerates pt-BR.json (source keys) from every L.T("...") in src, and merges new English texts into en.json.
# Usage: pwsh -File update-translations.ps1 [-Merge path-to-json-with-new-english-texts]
# Case-sensitive on purpose ("Jardim" and "JARDIM" are different keys), so it uses System.Text.Json, not PowerShell hashtables.
param([string]$Merge)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot 'src'
$loc = Join-Path $root 'GardenPilot/Localization'
$options = [System.Text.Json.JsonSerializerOptions]::new()
$options.WriteIndented = $true
$options.Encoder = [System.Text.Encodings.Web.JavaScriptEncoder]::UnsafeRelaxedJsonEscaping
function Read-Catalog([string]$path) {
    $map = [System.Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
    if (Test-Path -LiteralPath $path) {
        $doc = [System.Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($path))
        foreach ($p in $doc.RootElement.EnumerateObject()) { $map[$p.Name] = $p.Value.GetString() }
    }
    return , $map
}
function Write-Catalog([string]$path, $map) {
    [IO.File]::WriteAllText($path, [System.Text.Json.JsonSerializer]::Serialize($map, $options) + "`n", [Text.UTF8Encoding]::new($false))
}
$keys = [System.Collections.Generic.SortedSet[string]]::new([StringComparer]::Ordinal)
Get-ChildItem $root -Recurse -Filter *.cs | Where-Object FullName -notmatch '[\\/](obj|bin)[\\/]' | ForEach-Object {
    foreach ($m in [regex]::Matches([IO.File]::ReadAllText($_.FullName), 'L\.T\("((?:[^"\\]|\\.)*)"')) { [void]$keys.Add([regex]::Unescape($m.Groups[1].Value)) }
}
$pt = [System.Collections.Generic.SortedDictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($k in $keys) { $pt[$k] = $k }
Write-Catalog (Join-Path $loc 'pt-BR.json') $pt
$en = Read-Catalog (Join-Path $loc 'en.json')
if ($Merge) { $new = Read-Catalog $Merge; foreach ($k in $new.Keys) { $en[$k] = $new[$k] } }
foreach ($k in @($en.Keys)) { if (-not $keys.Contains($k)) { [void]$en.Remove($k) } }
Write-Catalog (Join-Path $loc 'en.json') $en
$missing = @($keys | Where-Object { -not $en.ContainsKey($_) })
Write-Output "keys: $($keys.Count); english missing: $($missing.Count)"
$missing | ForEach-Object { Write-Output "  missing: $_" }
