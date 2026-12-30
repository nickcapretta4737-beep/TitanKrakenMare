$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    function Read-RoutingCode([string]$name, [string]$start, [string]$end) {
        $text = Get-Content -Raw "../../runtime/$name.cs"
        $first = $text.IndexOf($start)
        if ($first -lt 0) { throw "Missing $name section starting at $start" }
        $last = if ($end) { $text.IndexOf($end,$first) } else { $text.Length }
        if ($last -le $first) { throw "Missing $name section ending at $end" }
        $text.Substring($first,$last-$first)
    }
    @(
        'using UnityEngine; using Assets.Scripts.Objects; using Assets.Scripts.Objects.Entities; using AccessBridge=Objects.Pipes.AccessBridge; namespace KrakenMare;'
        'internal static partial class AlienTerrain {'
        Read-RoutingCode AlienTerrain 'internal static bool Step(' 'internal static bool CanBurrow('
        '}'
        Read-RoutingCode AlienSiege 'internal sealed partial class AlienHunter' ''
        Read-RoutingCode AlienLeap 'internal sealed partial class AlienHunter' ''
    ) | Set-Content -LiteralPath Extracted.cs
    dotnet run --project Routing.csproj -c Release
    if ($LASTEXITCODE -ne 0) { throw 'Routing checks failed.' }
} finally { Pop-Location }
