$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $source=Get-Content -Raw -LiteralPath '../../runtime/WindInfill.cs'
    function Get-InfillSection([string]$start,[string]$end) {
        $first=$source.IndexOf($start)
        if($first -lt 0){throw "Missing $start"}
        $last=if($end){$source.IndexOf($end,$first)}else{$source.Length}
        if($last -le $first){throw "Missing $end"}
        $source.Substring($first,$last-$first)
    }
    New-Item -ItemType Directory -Path obj -Force | Out-Null
    @(
        'namespace KrakenMare; internal sealed partial class WindInfill {'
        Get-InfillSection 'private const int MaximumWritesPerTick' '// Use the same entry'
        Get-InfillSection 'private static volatile WindInfill active' '// Drill callbacks'
        Get-InfillSection 'internal static void Tick(' 'private IEnumerator<Step> Refill('
        Get-InfillSection 'internal static bool IsSoil(' ''
    ) | Set-Content -LiteralPath obj/InfillMethods.cs
    dotnet run --project Infill.csproj -c Release
    if($LASTEXITCODE -ne 0){throw 'Infill checks failed.'}
} finally {Pop-Location}
