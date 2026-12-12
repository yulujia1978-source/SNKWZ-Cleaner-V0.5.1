function Read-IniSections([string]$Path) {
    $section = $null
    foreach ($line in Get-Content -Encoding UTF8 -LiteralPath $Path) {
        if ($line -match '^\s*\[(.+)\]\s*$') {
            if ($null -ne $section) { $section }
            $section = [pscustomobject]@{ Name = $Matches[1]; Keys = [Collections.Generic.List[object]]::new() }
        } elseif ($null -ne $section -and $line -match '^\s*([A-Za-z][A-Za-z0-9_]*)\s*=(.*)$') {
            $section.Keys.Add([pscustomobject]@{ Key = $Matches[1]; Value = $Matches[2].Trim() })
        }
    }
    if ($null -ne $section) { $section }
}
