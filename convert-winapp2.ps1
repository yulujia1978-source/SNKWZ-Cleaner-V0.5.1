param(
    [Parameter(Mandatory=$true)][string]$UpstreamIni,
    [string]$SelectionPath=(Join-Path $PSScriptRoot 'rules/winapp2-v05-selection.json'),
    [string]$OutputPath=(Join-Path $PSScriptRoot 'rules/Winapp2-v05-narrowed.ini'),
    [string]$CandidateCsv,
    [string]$FixtureJson,
    [switch]$DiscoveryOnly
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'rule-ini.ps1')

$hash=(Get-FileHash -LiteralPath $UpstreamIni -Algorithm SHA256).Hash
if ($hash -ne '0F0004013B7AE30C2DC1A592099B75F2C06C1E1D025E158BB04C3D4B8AD2B8F2') {
    throw 'Source differs from the audited Winapp2 snapshot.'
}
$upstream = @{}
foreach ($section in Read-IniSections $UpstreamIni) { $upstream[$section.Name] = $section }
$allowedRoot = '^%(LocalAppData|AppData|WinDir|ProgramData|UserProfile|LocalAppDataLow)%\\'
if ($CandidateCsv -or $DiscoveryOnly) {
    $candidates = foreach ($section in $upstream.Values | Sort-Object Name) {
        foreach ($selector in $section.Keys | Where-Object Key -Match '^FileKey\d*$') {
            $path, $mask, $verb = $selector.Value -split '\|'
            $category = if ($path -match '(?i)\\(temp|stemp|tmp)(\\|$)' -or $mask -match '\.tmp') { 'temporary' }
                elseif ($path -match '(?i)\\[^\\]*cache[^\\]*(\\|$)') { 'cache' }
                elseif ($path -match '(?i)\\[^\\]*log[^\\]*(\\|$)' -or $mask -match '(?i)\.(log|dmp)') { 'diagnostics' }
                else { 'other' }
            $flags = @(
                if ($category -eq 'other') { 'outside-cleanup-categories' }
                if ($path -notmatch $allowedRoot) { 'unsupported-root' }
                if ($path -match '[?*]') { 'directory-glob' }
                if ($path -match '(?i)\\(WinSxS|System32|SysWOW64|Installer|DriverStore|db_storage|nt_db|MsgAttach|Local Storage|drafts)(\\|$)') { 'protected-path' }
                if ($verb -and $verb -ne 'RECURSE') { 'unsupported-operation' }
                if ($verb -eq 'RECURSE') { 'needs-depth-bound' }
                if ($mask -eq '*' -or !$mask) { 'needs-specific-mask' }
                if ($section.Keys.Key -match '^(RegKey|Command|Shell|Run|Script)') { 'non-file-operation-in-section' }
                if ($section.Keys.Key -match '^ExcludeKey') { 'must-retain-exclusions' }
            )
            [pscustomobject]@{ Section = $section.Name; Category = $category; Key = $selector.Key; Original = $selector.Value
                Disposition = if ($flags.Count) { 'needs-narrowing-or-rejection' } else { 'review-candidate' }
                Reason = $flags -join ';' }
        }
    }
    if ($CandidateCsv) { $candidates | Export-Csv -LiteralPath $CandidateCsv -Encoding utf8 -NoTypeInformation }
    $candidates | Group-Object Category,Disposition | Sort-Object Name | Select-Object Name,Count
    if ($DiscoveryOnly) { return }
}
$used = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$output = [Collections.Generic.List[string]]::new()
$fixtures = [Collections.Generic.List[object]]::new()
$output.Add('; Version=0.5.0')
$output.Add('; Generated from Winapp2 f967330a5cf0e701954fb51726e85722d0d36487 (CC BY-SA 4.0).')
foreach ($item in (Get-Content -Raw -Encoding UTF8 -LiteralPath $SelectionPath | ConvertFrom-Json)) {
    $source = $upstream[$item.Section]
    if ($null -eq $source -or !$used.Add($item.Name)) { throw "Invalid or duplicate selection: $($item.Name)" }
    $keys = @($source.Keys | Where-Object Key -eq $item.Key)
    if ($keys.Count -ne 1 -or $keys[0].Value -cne $item.Expected) { throw "Upstream changed: $($item.Section) $($item.Key)" }
    $originalPath, $originalMasks, $originalVerb = $item.Expected -split '\|'
    $targetPath, $targetMasks, $targetVerb = $item.Target -split '\|'
    $detectors = @($item.DetectFile)
    $minDepth = [int]$item.MinDepth
    if ($targetPath -notlike $originalPath -or $targetPath -notmatch $allowedRoot -or $targetPath -match '[?*]' -or
        !$targetMasks -or ($targetVerb -and ($targetVerb -ne 'RECURSE' -or $originalVerb -ne 'RECURSE')) -or
        ($targetMasks -split ';' | Where-Object { $_ -in '*','*.*' -or ($originalMasks -ne '*' -and $_ -notin ($originalMasks -split ';')) }) -or
        $minDepth -lt 0 -or $minDepth -gt $item.Depth -or $item.Depth -lt 0 -or $item.Depth -gt 8 -or
        $item.MinAge -lt 2 -or $item.Tier -notin 'B','C') {
        throw "Unbounded selection: $($item.Name)"
    }
    if (($item.Target -match '\|RECURSE$') -ne ($item.Depth -gt 0)) { throw "Invalid depth for $($item.Name)" }
    $output.Add('')
    $output.Add("; Reviewed selector: $($item.Key), $($item.Section)")
    $output.Add("[$($item.Name)]")
    for ($i = 0; $i -lt $detectors.Count; $i++) { $output.Add("DetectFile$($i + 1)=$($detectors[$i])") }
    $output.Add("FileKey1=$($item.Target)")
    $exclusions = @($source.Keys | Where-Object Key -Match '^ExcludeKey\d*$' | ForEach-Object Value) + @($item.Exclusions | Where-Object { $_ })
    for ($i = 0; $i -lt $exclusions.Count; $i++) {
        $type, $folder, $names = $exclusions[$i] -split '\|'
        if ($type -cnotin 'FILE','PATH' -or $folder -notmatch $allowedRoot -or $folder -match '[?*]' -or !$names -or
            ($type -eq 'PATH' -and $names -ne '*') -or
            !($detectors | Where-Object { $folder -ieq $_ -or $folder.StartsWith($_ + '\', [StringComparison]::OrdinalIgnoreCase) })) {
            throw "Cannot preserve exclusion in $($item.Section): $($exclusions[$i])"
        }
        $output.Add("ExcludeKey$($i + 1)=$($exclusions[$i])")
    }
    if ($minDepth) { $output.Add("MinDepth=$minDepth") }
    if ($item.Depth) { $output.Add("MaxDepth=$($item.Depth)") }
    if ($item.Process) { $output.Add("Process=$($item.Process)") }
    $output.Add("Source=Winapp2 $($item.Section -replace ' \*$','')")
    $output.Add("MinAge=$($item.MinAge)")
    $output.Add("Default=0")
    $output.Add($(if ($item.Tier -eq 'B') { 'Level=Safe' } else { 'Level=Review' }))
    $fixtures.Add([pscustomobject]@{ Rule = $item.Name; Target = $targetPath
        PositiveName = ($targetMasks -split ';')[0].Replace('*','fixture').Replace('?','x')
        NegativeName = 'AGENTS.md'; MinAge = $item.MinAge; MinDepth = $minDepth
        MaxDepth = $item.Depth; Exclusions = $exclusions; Process = $item.Process })
}
[IO.File]::WriteAllLines([IO.Path]::GetFullPath($OutputPath), $output, [Text.UTF8Encoding]::new($false))
if ($FixtureJson) { $fixtures | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $FixtureJson -Encoding utf8 }
"Converted $($used.Count) audited selectors from the pinned source."
