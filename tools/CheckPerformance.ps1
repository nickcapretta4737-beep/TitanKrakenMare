#requires -Version 7.0
# Local read-only review of short FrameWatch samples. Never start or hook the game.
[CmdletBinding()]
param(
    [string[]]$LogPath,
    [string]$Report = (Join-Path $PSScriptRoot '../obj/performance.json'),
    [switch]$Quiet
)
$ErrorActionPreference='Stop'
$target=120
$version=([xml](Get-Content -LiteralPath (Join-Path $PSScriptRoot '../Mod/About/About.xml') -Raw)).ModMetadata.Version
if (!$LogPath) {
    $folder=Join-Path $env:USERPROFILE 'AppData\LocalLow\Rocketwerkz\rocketstation'
    $LogPath=@((Join-Path $folder 'Player.log'),(Join-Path $folder 'Player-prev.log'))
}
function Convert-FrameNumber([string]$Value) {
    [double]::Parse($Value.Replace(',','.'),[Globalization.CultureInfo]::InvariantCulture)
}
$number='(\d+(?:[.,]\d+)?)'
$linePattern="Titan performance (\d+/\d+|cyclone \w+)\s+(\d+) frames at $number FPS\s+mean $number ms\s+p95 $number ms\s+worst $number ms\s+Titan CPU per frame \(LateUpdate $number ms, surface setup $number ms\)\s+(\d+x\d+)\s+$number Hz\s+VSync (\d+)\s+target (-?\d+)"
$partsPattern="setup $number\s+sky $number\s+snow $number\s+water $number\s+effects $number ms"
$skipped=0
$rows=@(
    foreach ($file in $LogPath) {
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { continue }
        $name=[IO.Path]::GetFileName($file)
        $stamp=(Get-Item -LiteralPath $file).LastWriteTimeUtc.ToString('o')
        try {
            $samples=Select-String -LiteralPath $file -SimpleMatch 'Titan performance '
        } catch {
            if (!$Quiet) {Write-Warning "Could not read $name. Skipping live samples."}
            continue
        }
        foreach ($sample in $samples) {
            $line=$sample.Line
            if ($line -notmatch $linePattern) { $skipped++; continue }
            $m=$Matches
            if ([int]$m[2] -le 0 -or (Convert-FrameNumber $m[4]) -le 0) { $skipped++; continue }
            $build=if ($line -match '\bbuild (\d+\.\d+\.\d+)\b') {$Matches[1]} else {'unverified'}
            $weather=if ($line -match '\bweather (\d+/\d+)') {$Matches[1]} else {'unknown'}
            $parts=$null
            if ($line -match $partsPattern) {
                $parts=[ordered]@{
                    setup=Convert-FrameNumber $Matches[1]
                    sky=Convert-FrameNumber $Matches[2]
                    snow=Convert-FrameNumber $Matches[3]
                    water=Convert-FrameNumber $Matches[4]
                    effects=Convert-FrameNumber $Matches[5]
                }
            }
            [pscustomobject]@{
                log=$name; logUpdatedUtc=$stamp; build=$build; phase=$m[1]; weatherAtEnd=$weather
                frames=[int]$m[2]; fps=Convert-FrameNumber $m[3]; meanMs=Convert-FrameNumber $m[4]
                p95Ms=Convert-FrameNumber $m[5]; worstMs=Convert-FrameNumber $m[6]
                updateMs=Convert-FrameNumber $m[7]; surfaceMs=Convert-FrameNumber $m[8]
                resolution=$m[9]; hz=Convert-FrameNumber $m[10]; vsync=[int]$m[11]; limit=[int]$m[12]
                surfacePartsMs=$parts
            }
        }
    }
)
$result=[ordered]@{
    candidate=$version; targetFps=$target; budgetMs=1000.0/$target
    windowCount=$rows.Count; skipped=$skipped; windows=$rows
}
if ($Report) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Report)))
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $Report -Encoding utf8
}
if ($Quiet) { return $result }
Write-Host ("Titan {0} performance review. Goal {1} FPS, {2:F2} ms per frame." -f $version,$target,$result.budgetMs)
foreach ($r in $rows) {
    $hotspot=if ($r.surfacePartsMs) {
        $high=$r.surfacePartsMs.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1
        "  largest surface cost $($high.Key) $($high.Value) ms"
    } else {''}
    Write-Host "$($r.log) build $($r.build)  $($r.phase)  $($r.fps) FPS  p95 $($r.p95Ms) ms  update $($r.updateMs) ms  surface $($r.surfaceMs) ms$hotspot"
}
if ($skipped) {Write-Warning "Skipped $skipped unreadable Titan performance lines."}
if (!($rows | Where-Object build -eq $version)) {
    Write-Host "No gameplay samples identify version $version. Live FPS remains unverified."
}
if ($Report) {Write-Host "Local performance report saved to $Report"}
