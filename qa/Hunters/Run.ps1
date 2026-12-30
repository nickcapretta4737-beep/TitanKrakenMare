Set-Location -LiteralPath $PSScriptRoot
function Read-TestCode($name,$start,$end) {
    $source=Get-Content -Raw "../../runtime/$name.cs"
    $left=$source.IndexOf($start)
    $right=if($end){$source.IndexOf($end,$left)}else{$source.Length}
    if ($left -lt 0 -or $right -le $left){throw "Missing section in $name"}
    return $source.Substring($left,$right-$left)
}
@(
'using UnityEngine; namespace KrakenMare; internal static partial class AlienTerrain {'
(Read-TestCode AlienTerrain 'internal static bool CrossesSpan' 'private static readonly ConditionalWeakTable')
'} internal static partial class AlienDirector {'
(Read-TestCode SurveyWaves 'private static int LiveRoom()' 'private static bool Broadcasting')
(Read-TestCode AlienSiege 'internal static bool Answered' $null)
(Read-TestCode AlienLeap 'internal sealed partial class AlienHunter' $null)
(Read-TestCode AlienHarvest 'internal static partial class AlienDirector' $null)
'internal sealed partial class AlienHunter {'
(Read-TestCode AlienHunter 'private bool? legacyHQ;' 'internal bool Think(')
'}'
(Read-TestCode AlienLink 'public sealed class BlackwaterHowlVictory' '// A single cosmetic event')
'internal static partial class AlienLink {'
(Read-TestCode AlienLink 'private static BlackwaterHowlVictory victory;' 'internal static void Register()')
(Read-TestCode AlienLink 'internal static void HowlVictory(' 'internal static void SendTrace(')
'} internal static partial class AlienDirector {'
(Read-TestCode AlienDirector 'private static void ClearView(' 'internal static void Reset()')
(Read-TestCode AlienCombat 'private static void WoundHunter(' '// Primary impacts use')
(Read-TestCode AlienHistory 'private const string Header' '// Stationeers can reuse')
(Read-TestCode AlienHistory 'private static void Capture(' '[HarmonyPostfix,HarmonyPatch(typeof(OrbitalSimulation)')
(Read-TestCode AlienHistory 'private static void LoadWildlife(' $null)
'partial class TestRadio {'
(Read-TestCode MissionRadio 'private const int Landed' 'private readonly string root')
(Read-TestCode MissionRadio 'private void HearPack(' 'private void RefreshVolume()')
'}'
) | Set-Content -LiteralPath Extracted.cs
dotnet run --project QA04.csproj
if ($LASTEXITCODE -ne 0) { throw 'Hunter checks failed.' }
