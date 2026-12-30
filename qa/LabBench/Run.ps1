# Exercise the live gates without loading Unity or any game save.
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $bench=Get-Content -LiteralPath ../../runtime/LabBench.cs -Raw
    $data=[xml](Get-Content -LiteralPath ../../Mod/GameData/KrakenMissionBoard.xml -Raw)
    $recipes=@($data.GameData.ElectronicsPrinterRecipes.RecipeData | Where-Object {$_.PrefabName -eq 'ItemKrakenLabKit'})
    if ($recipes.Count -ne 1) {throw 'Expected one lab recipe on the Electronics Printer.'}
    $recipe=$recipes[0].Recipe
    if ($recipe.Steel -ne '8' -or $recipe.Copper -ne '4' -or $recipe.Silicon -ne '4' -or $recipe.Gold -ne '2' -or
        $recipe.Time -ne '40' -or $recipe.Energy -ne '4000') {throw 'Review lab recipe.'}
    foreach($expected in @('ToolEntry = screwdriver, ToolEntry2 = FindSource<Item>(Analyzer)',
        'EntryQuantity2 = 1, EntryTime = 4f', 'ToolEntry2 = FindSource<Item>("ItemCableCoil")',
        'EntryQuantity2 = 2, EntryTime = 3f', 'bench.UsedPower = Watts',
        'NetworkType.Power, ConnectionRole.Input', 'new Reagents.Recipe(steel:8,copper:4,silicon:4,gold:2)')) {
        if (!$bench.Contains($expected)) { throw "Check hardware requirement $expected" }
    }
    $constants=[regex]::Match($bench,'(?ms)^    internal const string BenchId = .*?const float Watts = [^;]+;')
    $ready=[regex]::Match($bench,'(?ms)^    internal static bool IsReady\(.*?^    \}')
    $empty=[regex]::Match($bench,'(?ms)^    private static bool CheckAnalyzer\(.*?^    \}')
    if (!$constants.Success -or !$ready.Success -or !$empty.Success) {throw 'Review lab gate extraction.'}
    $null=New-Item -ItemType Directory -Force -Path obj
    @"
static partial class Check {
$($constants.Value)
$($ready.Value)
$($empty.Value)
}
"@ | Set-Content -LiteralPath obj/Gates.g.cs -Encoding utf8
    dotnet run --project LabBench.csproj -c Release -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) {throw "Lab fixture failed ($LASTEXITCODE)"}
} finally {Pop-Location}
