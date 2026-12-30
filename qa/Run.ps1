# Offline release checks. Nothing is copied to a game or mod installation.
$ErrorActionPreference='Stop'
$prior=$env:UseSharedCompilation
$env:UseSharedCompilation='false'
$global:LASTEXITCODE=0
function Assert-TestExit([string]$name) {
    if ($LASTEXITCODE -ne 0) { throw "$name failed with exit code $LASTEXITCODE" }
}
Push-Location (Split-Path $PSScriptRoot)
try {
    & .\qa\CheckMetadataLimits.ps1
    & .\qa\CheckPerformanceLog.ps1
    & .\Build.ps1
    Assert-TestExit 'Build'
    & .\tools\CheckWorld.ps1
    Assert-TestExit 'World XML'
    node tools/terrain/BuildWorld.mjs --verify
    Assert-TestExit 'World terrain'
    dotnet run --project tests/Check.csproj -c Release
    Assert-TestExit 'Shared regression checks'
    $suites='Survey','Weather','Contracts','Hunters','Assault','Routing','Sentry','Printer','Grinder','Cargo','Ocean','Weapons','Models','Pose','Optics','WeaponAudio','Store','Objectives','Landing','Basin','Flow','Pressure','Orbit','Rescue','Seal','Drive','Gear','Ambience','Infill'
    $suites+='Wayfarer','LongNight','Blackout','Abyss','Helmet','Archive','ChartSurvey','ChartBuildings'
    $suites+='Uniform','UniformArt','Bathroom','ChartInput','WaveProtection'
    $suites+='LabBench','IndustryPerks','FieldBook'
    foreach ($suite in $suites) {
        Write-Output "=== $suite ==="
        Push-Location (Join-Path $PSScriptRoot $suite)
        try {
            if ($suite -eq 'Weather') { & .\Probe.ps1 }
            elseif (Test-Path -LiteralPath '.\Run.ps1') { & .\Run.ps1 }
            else { dotnet run -c Release }
            Assert-TestExit $suite
        }
        finally { Pop-Location }
    }
    Write-Output "PASS build, world, terrain, core and $($suites.Count) offline suites."
}
finally {
    $env:UseSharedCompilation=$prior
    Pop-Location
}
