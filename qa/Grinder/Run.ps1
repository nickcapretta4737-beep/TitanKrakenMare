$ErrorActionPreference='Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $source=Get-Content -Raw -LiteralPath '../../runtime/AlienGrinder.cs'
    function Get-GrinderSection([string]$start,[string]$end) {
        $first=$source.IndexOf($start)
        if($first -lt 0){throw "Missing $start"}
        $last=if($end){$source.IndexOf($end,$first)}else{$source.Length}
        if($last -le $first){throw "Missing $end"}
        $source.Substring($first,$last-$first)
    }
    New-Item -ItemType Directory -Path obj -Force | Out-Null
    @(
        'namespace KrakenMare;'
        Get-GrinderSection 'public sealed class BlackwaterGrind' 'internal sealed partial class AlienVisuals'
        Get-GrinderSection 'internal static partial class AlienDirector' '[HarmonyPatch]'
        Get-GrinderSection 'internal static class AlienGrinder' 'private static AngleGrinder grinder'
        'private static int bodyId; private static void Local()=>throw new Exception(); private static void Stop(){}'
        Get-GrinderSection 'private static bool Ready(' 'private static bool Playing('
        Get-GrinderSection 'private static void Complete(' ''
    ) | Set-Content -LiteralPath obj/GrinderMethods.cs
    dotnet run --project Grinder.csproj -c Release
    if($LASTEXITCODE -ne 0){throw 'Grinder checks failed.'}
} finally {Pop-Location}
