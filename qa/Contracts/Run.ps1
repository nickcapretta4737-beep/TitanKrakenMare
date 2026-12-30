$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$control=Get-Content ../../runtime/MissionControl.cs -Raw
$state=Get-Content ../../runtime/MissionLink.cs -Raw
$campaign=Get-Content ../../runtime/Campaign.cs -Raw
$survey=Get-Content ../../runtime/FieldSurvey.cs -Raw
$ledger=Get-Content ../../runtime/MissionLedger.cs -Raw
function Read-SourcePart($source,$from,$to){
  $start=$source.IndexOf($from)
  $source.Substring($start,$source.IndexOf($to,$start)-$start)
}
@(
'using Assets.Scripts; using Assets.Scripts.Networking; using UnityEngine; namespace KrakenMare;'
'internal static class WeatherRelay { internal const string Target="120° horizontal, 40° vertical (±2°)"; }'
(Read-SourcePart $control 'internal static partial class MissionControl' 'internal const double ApproachSeconds')
'internal static MissionState Host; internal static float manifestNoticeUntil;'
(Read-SourcePart $control 'private static bool Final(' 'internal static string Title(')
(Read-SourcePart $control 'private static void Move(' 'internal static void Act(')
'} internal static partial class MissionLedger {'
(Read-SourcePart $ledger 'internal static int Award(' 'internal static void Settle()')
'}'
(Read-SourcePart $state 'internal sealed partial class MissionState' '// V5 tells clients')
(Read-SourcePart $campaign 'internal static partial class MissionControl' 'internal bool Check(')
'}'
(Read-SourcePart $survey 'internal sealed class FieldSurvey' 'internal string Description')
'internal void Tick(MissionState s, float h){} }'
) | Set-Content Extracted.cs
dotnet run --project QA03.csproj
