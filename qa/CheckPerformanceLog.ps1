# Exercise the actual build scanner with both FrameWatch formats.
$ErrorActionPreference='Stop'
$scan=Join-Path $PSScriptRoot '../tools/CheckPerformance.ps1'
$fixture=Join-Path $PSScriptRoot '../obj/test-frame-windows.log'
[void][IO.Directory]::CreateDirectory((Split-Path $fixture))
@(
    'An unrelated game log line'
    'Titan performance 1/3  940 frames at 94.0 FPS  mean 10.64 ms  p95 16.88 ms  worst 41.17 ms  Titan CPU per frame (LateUpdate 0.09 ms, surface setup 4.07 ms)  1920x1080  60.0 Hz  VSync 1  target 120'
    'Titan performance cyclone Near  1230 frames at 123,0 FPS  mean 8,13 ms  p95 11,01 ms  worst 18,10 ms  Titan CPU per frame (LateUpdate 0,16 ms, surface setup 2,20 ms)  2560x1440  144,0 Hz  VSync 0  target -1  surface passes 1230  eye at end 44 m  build 0.5.28  weather 11/2  setup 0,201  sky 0,500  snow 0,100  water 1,301  effects 0,098 ms'
    'Titan performance 2/3  500 frames at '
) | Set-Content -LiteralPath $fixture
$record=& $scan -LogPath $fixture -Report '' -Quiet
if ($record.windowCount -ne 2 -or $record.skipped -ne 1) {throw 'Performance sample count'}
$old,$new=$record.windows
if ($old.build -ne 'unverified' -or $old.fps -ne 94 -or $old.p95Ms -ne 16.88 -or $old.surfacePartsMs) {throw 'Legacy window attribution'}
if ($new.build -ne '0.5.28' -or $new.phase -ne 'cyclone Near' -or $new.surfacePartsMs.water -ne 1.301 -or
    $new.limit -ne -1 -or $new.weatherAtEnd -ne '11/2' -or $new.vsync -ne 0) {throw 'Detailed cyclone sample'}
$missing=& $scan -LogPath "$fixture.missing" -Report '' -Quiet
if ($missing.windowCount -ne 0) {throw 'Missing logs must never reuse old samples'}
Write-Output 'PASS performance scan, historical and current logs, decimal separators, missing and partial data.'
