$ErrorActionPreference='Stop'
# Exercise the host action and production device matcher against synthetic hardware.
function Read-ObjectiveMethod([string]$file,[string]$signature) {
    $src=Get-Content -LiteralPath "../../runtime/$file.cs" -Raw
    $start=$src.IndexOf($signature)
    if ($start -lt 0) { throw "Missing $signature" }
    if ($signature.EndsWith('=>')) {
        $end=$src.IndexOf(';',$start)
        if ($end -lt 0) { throw "Incomplete $signature" }
        return $src.Substring($start,$end-$start+1)
    }
    $end=$src.IndexOf("`n    }",$start)
    if ($end -lt 0) { throw "Incomplete $signature" }
    return $src.Substring($start,$end-$start+6)
}
$test=Get-Content -LiteralPath Fixture.txt -Raw
$test=$test.Replace('/* surface */',(Read-ObjectiveMethod StationGoals 'private static bool Surface(Thing thing)=>'))
$test=$test.Replace('/* online */',(Read-ObjectiveMethod StationGoals 'private static bool Online(Device device)=>'))
$test=$test.Replace('/* matches */',(Read-ObjectiveMethod StationGoals 'internal static bool Matches('))
$test=$test.Replace('/* turbine */',(Read-ObjectiveMethod StationGoals 'internal static string TurbineIssue('))
$test=$test.Replace('/* crops */',(Read-ObjectiveMethod FieldObjectives 'private static bool Crops('))
$test=$test.Replace('/* check */',(Read-ObjectiveMethod FieldObjectives 'internal static bool Check('))
$test=$test.Replace('/* weather */',(Read-ObjectiveMethod FieldObjectives 'private static bool Weather('))
$test=$test.Replace('/* reserve */',(Read-ObjectiveMethod FieldObjectives 'private static bool Reserve('))
$test=$test.Replace('/* grid */',(Read-ObjectiveMethod FieldObjectives 'private static bool Grid('))
$test=$test.Replace('/* mine */',(Read-ObjectiveMethod FieldObjectives 'private static bool Mine('))
Add-Type -TypeDefinition $test
[QA09]::Run()
Write-Output 'Passed 100 m terminal and HQ boundaries, 1024 wheat pairs, 512 turbine circuit states, independent weather and battery checks, cobalt mining and centrifuge checks, host authority and scan counts.'
