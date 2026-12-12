param(
    [Parameter(Mandatory=$true)][string]$UpstreamIni,
    [string[]]$ReviewedIni = @((Join-Path $PSScriptRoot 'rules/Winapp2-reviewed.ini'), (Join-Path $PSScriptRoot 'rules/Winapp2-v04-narrowed.ini'),
        (Join-Path $PSScriptRoot 'rules/Cleanup-v05.ini'), (Join-Path $PSScriptRoot 'rules/Winapp2-v05-narrowed.ini')),
    [string]$OutputCsv,
    [string]$CandidateCsv
)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot 'rule-ini.ps1')

$upstream = @(Read-IniSections $UpstreamIni)
$reviewed = @($ReviewedIni | ForEach-Object { Read-IniSections $_ })
$sources = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($section in $reviewed) {
    foreach ($key in $section.Keys) {
        if ($key.Key -eq 'Source' -and $key.Value -match '^Winapp2 (.+)$') { [void]$sources.Add($Matches[1]) }
    }
}
$signatures = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$audit = foreach ($section in $upstream) {
    $files = @($section.Keys | Where-Object Key -Match '^FileKey\d*$')
    $exclude = @($section.Keys | Where-Object Key -Match '^ExcludeKey\d*$')
    $reasons = [Collections.Generic.List[string]]::new()
    if ($files.Count -eq 0) { $reasons.Add('no-file-targets') }
    if ($exclude.Count -gt 0) { $reasons.Add('review-all-exclusions') }
    if ($section.Keys.Key -match '^(RegKey|Command|Shell|Run|Script)') { $reasons.Add('registry-write-or-command') }
    if ($files.Value -match '(?i)\|(?:REMOVESELF|REMOVEDIR|REMOVEEMPTYFOLDERS)') { $reasons.Add('directory-removal') }
    if ($files.Value -match '(?i)\|RECURSE(?:\||$)') { $reasons.Add('requires-bounded-depth') }
    if ($files.Value | Where-Object { ($_ -split '\|')[0] -match '[*?]' }) { $reasons.Add('directory-glob-requires-narrowing') }
    if ($files.Value -match '(?i)\\(WinSxS|SoftwareDistribution|Installer|DriverStore|tdata|IndexedDB|Local Storage|userdata)\\') {
        $reasons.Add('protected-or-sensitive-path')
    }
    if ($files.Count -gt 0) {
        $signature = ($section.Keys | Where-Object Key -Match '^(FileKey|ExcludeKey|Detect)' |
            ForEach-Object { $_.Key -replace '\d+$','' ; $_.Value }) -join '|'
        if (!$signatures.Add($signature)) { $reasons.Add('duplicate-target-signature') }
    }
    $title = $section.Name -replace ' \*$',''
    [pscustomobject]@{
        Section = $section.Name
        FileKeys = $files.Count
        ExclusionKeys = $exclude.Count
        Review = if ($sources.Contains($title)) { 'narrowed-derivative' } else { 'upstream-only' }
        Flags = $reasons -join ';'
    }
}
if ($OutputCsv) { $audit | Export-Csv -LiteralPath $OutputCsv -Encoding UTF8 -NoTypeInformation }
[pscustomobject]@{
    UpstreamSHA256 = (Get-FileHash -LiteralPath $UpstreamIni -Algorithm SHA256).Hash
    UpstreamSections = $audit.Count
    UpstreamFileKeys = ($audit | Measure-Object -Property FileKeys -Sum).Sum
    ReviewedSections = $reviewed.Count
    NarrowedUpstreamSections = @($audit | Where-Object Review -eq 'narrowed-derivative').Count
    ExclusionSections = @($audit | Where-Object ExclusionKeys -gt 0).Count
    DuplicateTargetSignatures = @($audit | Where-Object Flags -Match 'duplicate-target-signature').Count
}
$audit | ForEach-Object { if ($_.Flags) { $_.Flags -split ';' } } | Group-Object | Sort-Object Count -Descending |
    Select-Object Name, Count
if ($CandidateCsv) {
    & (Join-Path $PSScriptRoot 'convert-winapp2.ps1') -UpstreamIni $UpstreamIni -DiscoveryOnly -CandidateCsv $CandidateCsv
}
