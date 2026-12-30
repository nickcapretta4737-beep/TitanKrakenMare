$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    # Keep the actual player, pause and hand checks without pulling in networking.
    $source=Get-Content -Raw -LiteralPath '../../runtime/AlienReload.cs'
    $test=[regex]::Match($source,'(?ms)^    private static bool AimInput\(out ProjectileLauncher gun\).*?^    }')
    if(!$test.Success){throw 'Missing AimInput gate'}
    New-Item -ItemType Directory -Path obj -Force | Out-Null
    @('namespace KrakenMare; internal static partial class AlienArms {',$test.Value,'}') |
        Set-Content -LiteralPath obj/AimInput.cs
    dotnet run --project Optics.csproj -c Release
    if($LASTEXITCODE -ne 0){throw 'Optics tests failed.'}
} finally {Pop-Location}
