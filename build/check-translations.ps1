<#
.SYNOPSIS
  Lists UI texts that are missing (or no longer used) in PASTER\Lang\*.json.
  English and Spanish live in the code: L.T("English", "Español") / L.F(...).
  Other languages are JSON files keyed by the English text. Run after adding new texts.
#>
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$src = Join-Path $root "PASTER"

$nul = [string][char]0
function Unescape([string]$s) { $s.Replace('\\', $nul).Replace('\n', "`n").Replace('\"', '"').Replace($nul, '\') }

$keys = New-Object 'System.Collections.Generic.HashSet[string]'
$lit = '"((?:[^"\\]|\\.)*)"'
foreach ($f in Get-ChildItem $src -Filter *.cs) {
    $c = [IO.File]::ReadAllText($f.FullName)
    foreach ($m in [regex]::Matches($c, "L\.[TF]\(\s*$lit")) { [void]$keys.Add((Unescape $m.Groups[1].Value)) }
    # built-in actions: new("id", "En", "Es", "InstructionEn", "InstructionEs")
    foreach ($m in [regex]::Matches($c, "new\(""[a-z-]+"",\s*$lit,\s*$lit,\s*$lit")) {
        [void]$keys.Add((Unescape $m.Groups[1].Value)); [void]$keys.Add((Unescape $m.Groups[3].Value))
    }
}
"{0} texts in the code" -f $keys.Count

$failed = $false
foreach ($file in Get-ChildItem (Join-Path $src "Lang") -Filter *.json) {
    $json = Get-Content $file.FullName -Raw -Encoding utf8 | ConvertFrom-Json
    $have = @($json.PSObject.Properties.Name)
    $missing = @($keys | Where-Object { $have -notcontains $_ })
    $unused = @($have | Where-Object { -not $keys.Contains($_) })
    "{0}: {1} missing, {2} unused" -f $file.BaseName, $missing.Count, $unused.Count
    $missing | ForEach-Object { "   + $_" }
    $unused | ForEach-Object { "   - $_" }
    if ($missing.Count) { $failed = $true }
}
if ($failed) { exit 1 }
