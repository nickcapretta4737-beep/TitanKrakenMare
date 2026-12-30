$ErrorActionPreference='Stop'
function Read-SentrySection([string]$FileName,[string]$Start,[string]$Stop) {
    $source=Get-Content -LiteralPath "../../runtime/$FileName.cs" -Raw
    $first=$source.IndexOf($Start)
    if($first -lt 0){throw "Missing $Start in $FileName"}
    $last=$source.IndexOf($Stop,$first)
    if($last -lt 0){throw "Missing $Stop in $FileName"}
    $source.Substring($first,$last-$first)
}
Push-Location -LiteralPath $PSScriptRoot
try {
    New-Item -ItemType Directory -Path obj -Force | Out-Null
    @(
        'namespace KrakenMare;'
        'internal static class AlienVisuals {'
        Read-SentrySection AlienVisuals 'private static float Ease(' 'private T Own<T>'
        '} internal static partial class SentryKit {'
        Read-SentrySection SentryKitAim 'internal static readonly Vector3 Pivot' '// Allocate a view'
        '} internal static class ArcSentry {'
        Read-SentrySection ArcSentry 'internal const string Id' 'internal static void Install()'
        Read-SentrySection ArcSentry 'internal static void Reset()' 'private static void Load'
        Read-SentrySection ArcSentry 'internal static bool Active(' '[HarmonyPostfix'
        '} internal static partial class AlienDirector {'
        Read-SentrySection ArcSentry 'internal static bool SentryContacts()' 'internal static void SentryStrike('
        '}'
    ) | Set-Content -LiteralPath obj/Methods.cs
    dotnet run --project Sentry.csproj -c Release
    if($LASTEXITCODE -ne 0){throw 'Sentry checks failed.'}
}
finally {Pop-Location}
