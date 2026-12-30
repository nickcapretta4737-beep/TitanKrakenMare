$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    # The cargo and store flights both enter through MissionControl.Guidance.
    # Compile the shipping and depot range checks against a small offline scene.
    function Read-CargoGateSource([string]$file,[string]$signature) {
        $src=Get-Content -LiteralPath "../../runtime/$file.cs" -Raw
        $start=$src.IndexOf($signature)
        if ($start -lt 0) {throw "Missing $signature"}
        $end=$src.IndexOf("`n    }",$start)
        if ($end -lt 0) {throw "Incomplete $signature"}
        return $src.Substring($start,$end-$start+6)
    }
    $source=Get-Content -LiteralPath Terminal.txt -Raw
    $source=$source.Replace('/* depot */',(Read-CargoGateSource Campaign 'private int Stored('))
    $source=$source.Replace('/* smoke */',(Read-CargoGateSource PickupSignal 'internal static bool Find('))
    $source=$source.Replace('/* guidance */',(Read-CargoGateSource MissionControl 'internal static Vector3 Guidance('))
    Add-Type -TypeDefinition $source
    [TitanCargoChecks.Scene]::Run()
    dotnet run -c Release -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {throw "Cargo suite failed ($LASTEXITCODE)"}
} finally {Pop-Location}
