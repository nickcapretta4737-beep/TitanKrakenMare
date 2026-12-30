#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$StationeersPath = 'C:\Program Files (x86)\Steam\steamapps\common\Stationeers'
)

$ErrorActionPreference = 'Stop'
$managed = Join-Path $StationeersPath 'rocketstation_Data/Managed'
$mod = Join-Path $PSScriptRoot '../Mod'
& (Join-Path $PSScriptRoot 'CheckMetadata.ps1')

# Use the installed game's own XML model without starting its Unity player.
Get-ChildItem -LiteralPath $managed -Filter '*.dll' | ForEach-Object {
    if ($_.Name -ne 'mscorlib.dll') {
        try {
            [void][System.Runtime.Loader.AssemblyLoadContext]::Default.LoadFromAssemblyPath($_.FullName)
        } catch [System.IO.FileLoadException] {
            # PowerShell already loaded a runtime-provided copy of this assembly.
        }
    }
}
$game = [AppDomain]::CurrentDomain.GetAssemblies().Where({ $_.GetName().Name -eq 'Assembly-CSharp' })[0]
$xmlEvents = [System.Xml.Serialization.XmlDeserializationEvents]::new()
$unrecognized = [System.Collections.Generic.List[string]]::new()
$xmlEvents.OnUnknownElement = [System.Xml.Serialization.XmlElementEventHandler]{
    param($sender, $eventArgs)
    $unrecognized.Add("element $($eventArgs.Element.Name) at line $($eventArgs.LineNumber)")
}
$xmlEvents.OnUnknownAttribute = [System.Xml.Serialization.XmlAttributeEventHandler]{
    param($sender, $eventArgs)
    $unrecognized.Add("attribute $($eventArgs.Attr.Name) at line $($eventArgs.LineNumber)")
}

function ConvertFrom-GameXml([string]$Type, [System.Xml.XmlElement[]]$Nodes) {
    if ($Nodes.Count -eq 0) { throw "No $Type XML records found." }
    $name = [System.Xml.Serialization.XmlRootAttribute]::new($Nodes[0].LocalName)
    $serializer = [System.Xml.Serialization.XmlSerializer]::new($game.GetType($Type, $true), $name)
    foreach ($node in $Nodes) {
        $reader = [System.Xml.XmlNodeReader]::new($node)
        $unrecognized.Clear()
        try {
            $value = $serializer.Deserialize($reader, $xmlEvents)
        } catch {
            throw "$Type $($node.GetAttribute('Id')) could not be parsed. $($_.Exception.GetBaseException().Message)"
        } finally {
            $reader.Dispose()
        }
        if ($unrecognized.Count -gt 0) {
            throw "$Type $($node.GetAttribute('Id')) has unrecognized XML: $($unrecognized -join ', ')."
        }
        $value
    }
}
[xml]$worldXml = Get-Content "$mod\GameData\Worlds\KrakenMare\KrakenMare.xml" -Raw
[xml]$oresXml = Get-Content "$mod\GameData\KrakenOres.xml" -Raw
[xml]$startXml = Get-Content "$mod\GameData\KrakenStarts.xml" -Raw
[xml]$orbitXml = Get-Content "$mod\GameData\KrakenOrbit.xml" -Raw
[xml]$english = Get-Content "$mod\GameData\Language\English.xml" -Raw
[xml]$stock = Get-Content "$StationeersPath\rocketstation_Data\StreamingAssets\Data\startconditions.xml" -Raw
$worlds = @(ConvertFrom-GameXml 'WorldSettingData' $worldXml.GameData.WorldSettings.World)
if ($worlds.Count -ne 2 -or $worlds[0].Id -ne 'KrakenMare' -or $worlds[1].Id -ne 'KrakenMareDeep') { throw 'Missing world variant' }
$world = $worlds[1]
$veins = @(ConvertFrom-GameXml 'TerrainSystem.VeinGenerationData' $oresXml.GameData.OreVein)
$minables = @(ConvertFrom-GameXml 'TerrainSystem.MinablesGenerationData' $oresXml.GameData.Minables)
$deepMinables = @(ConvertFrom-GameXml 'TerrainSystem.DeepMinablesGenerationData' $oresXml.GameData.DeepMinables)
$spaceMap = ConvertFrom-GameXml 'Objects.Rockets.SpaceMapData' $orbitXml.GameData.SpaceMap
$nativeStarts = @(ConvertFrom-GameXml 'StartConditionData' $startXml.GameData.StartCondition)
$nativeSpawns = @(ConvertFrom-GameXml 'Assets.Scripts.SpawnData' $startXml.GameData.Spawn)
foreach ($node in $worldXml.SelectNodes('//*[@Path]')) {
    $path=$node.GetAttribute('Path')
    if ($path.StartsWith('GameData/') -and !(Test-Path -LiteralPath (Join-Path $mod $path))) { throw "Missing $path" }
}
foreach ($doc in $worldXml,$startXml,$orbitXml) {
 foreach($key in $doc.SelectNodes('//@Key')) {
    if ($key.Value.StartsWith('KrakenMare') -and $key.Value -notin $english.Language.Interface.Record.Key) {throw "Missing string $($key.Value)"}
 }
}
$spawns = @($startXml.GameData.Spawn.Id)+@($stock.GameData.Spawn.Id)
foreach($node in $startXml.SelectNodes('/GameData/*//Spawn')) {
    if ($node.Id -notin $spawns) { throw "Missing spawn $($node.Id)" }
}
foreach($node in $oresXml.SelectNodes('//Minables/OreVein')) {
    if ($node.Id -notin $oresXml.GameData.OreVein.Id) { throw "Missing vein $($node.Id)" }
}
foreach($node in $orbitXml.SelectNodes('//Connection')) {
    if ($node.Id -notin $orbitXml.GameData.SpaceMap.Node.Id) { throw "Missing route $($node.Id)" }
}
if ($world.Gravity -gt -1.35 -or $world.Gravity -lt -1.36) { throw "Unexpected gravity" }
"Loaded $($world.Id) gravity $($world.Gravity), $($veins.Count) veins, $($deepMinables.Count) deep basins, $($nativeStarts.Count) kits, $($nativeSpawns.Count) supply definitions. All paths, routes and local strings resolved."
[xml]$deep=Get-Content "$mod\GameData\KrakenAsteroidDeep.xml" -Raw
[xml]$rocks=Get-Content "$mod\GameData\KrakenAsteroidMineables.xml" -Raw
[xml]$kit=Get-Content "$mod\GameData\KrakenRod.xml" -Raw
$orbitalDeep=@(ConvertFrom-GameXml 'TerrainSystem.DeepMinablesGenerationData' $deep.GameData.DeepMinables)
$orbitalOre=@(ConvertFrom-GameXml 'TerrainSystem.VeinGenerationData' $rocks.GameData.OreVein)
$rod=ConvertFrom-GameXml 'WorldManager+RecipeData' $kit.GameData.AutolatheRecipes.RecipeData
if ($orbitalDeep.Count -ne 48 -or $orbitalOre.Count -lt 9){throw 'Incomplete orbital map'}
"Checked $($orbitalOre.Count) orbital vein definitions, 48 orbital surveys and the rod recipe."
[xml]$missionBoard=Get-Content "$mod\GameData\KrakenMissionBoard.xml" -Raw
[xml]$recovery=Get-Content "$mod\GameData\KrakenRecovery.xml" -Raw
$recipes=@(ConvertFrom-GameXml 'WorldManager+RecipeData' $missionBoard.GameData.ElectronicsPrinterRecipes.RecipeData)
$objectives=@(ConvertFrom-GameXml 'Trading.WorldObjective' $recovery.GameData.Objective)
$collection=ConvertFrom-GameXml 'Trading.WorldObjectiveCollection' $recovery.GameData.WorldObjective
$electronics='ItemKrakenMissionBoard','ItemKrakenPickupGrenade','ItemKrakenSurveyBeacon','ItemKrakenLabKit'
if ($recipes.Count -ne 4 -or (Compare-Object $electronics $recipes.PrefabName -CaseSensitive) -or
    $objectives.Count -ne 3 -or $collection.Id -ne 'KrakenMareRecovery') {throw 'Missing Blackwater data'}
$sequence = 'KrakenRestoreBlackwater','KrakenMissionComputer','KrakenCarbonHarvest'
if (($recovery.GameData.WorldObjective.Objective.Id -join ',') -ne ($sequence -join ',') -or
    ($objectives.Id -join ',') -ne ($sequence -join ',') -or
    $objectives[1].TriggerConditions.Conditions[0].ObjectiveId -ne $sequence[0] -or
    $objectives[1].Conditions[0].PrefabName -ne 'ItemKrakenMissionBoard' -or
    $objectives[2].TriggerConditions.Conditions[0].ObjectiveId -ne $sequence[1]) {throw 'Invalid Blackwater mission order'}
foreach ($map in $worldXml.GameData.WorldSettings.World) {
    $starts=@($map.StartCondition)
    if ($starts.Count -ne 8 -or $starts[0].Id -ne 'KrakenMareStandard' -or $starts[0].IsDefault -ne 'true' -or
        @($starts | Where-Object Id -like '*Free').Count -ne 4) {throw "Incorrect default or missing mode on $($map.Id)"}
}
'Checked Story/Free starts, four electronics recipes and native habitat, computer and harvest objectives.'

[xml]$arms=Get-Content "$mod\GameData\KrakenArms.xml" -Raw
[xml]$aid=Get-Content "$mod\GameData\KrakenFirstAid.xml" -Raw
$wrap=@(ConvertFrom-GameXml 'WorldManager+RecipeData' $aid.GameData.ToolManufactoryRecipes.RecipeData)
$scrap=@(ConvertFrom-GameXml 'WorldManager+RecipeData' $aid.GameData.RecycleRecipes.RecipeData)
if ($wrap.Count -ne 1 -or $wrap[0].PrefabName -cne 'ItemKrakenBandage' -or
    $wrap[0].RecipeTier -ne 'TierOne' -or $wrap[0].Recipe.Silicon -ne 1 -or
    $aid.SelectNodes('//ToolManufactoryRecipes/RecipeData/Recipe/*[not(self::Time or self::Energy or self::Silicon)]').Count -or
    $scrap.Count -ne 1 -or $scrap[0].PrefabName -cne 'ItemKrakenBandage' -or $scrap[0].Recipe.Silicon -ne 0.25 -or
    $english.Language.Things.RecordThing.Key -cnotcontains 'ItemKrakenBandage') {
    throw 'Incorrect Silicone Bandage cost, printer, recycling or display name'
}
Write-Output 'Verified Silicone Bandage in the Tier One Tool Printer, silicon cost, recycling and localization.'
$security=@(ConvertFrom-GameXml 'WorldManager+RecipeData' $arms.GameData.SecurityPrinterRecipes.RecipeData)
$ammunition='ItemKrakenMagazine','ItemKrakenSMGMagazine','ItemKrakenSlugMagazine','ItemKrakenRifleMagazine','ItemKrakenGuardRounds'
$products=@('ItemKrakenHandgun','ItemKrakenSMG','ItemKrakenShotgun','ItemKrakenSniper','ItemKrakenAmmoBox',
    'ItemKrakenGuardKit','ItemKrakenShockStripKit') + $ammunition
if ((Compare-Object $products $security.PrefabName -CaseSensitive) -or $arms.GameData.ToolManufactoryRecipes) {
    throw 'Incorrect Blackwater Security Printer recipes'
}
foreach ($ammo in $ammunition) {
    $magazine=$arms.SelectSingleNode("/GameData/SecurityPrinterRecipes/RecipeData[PrefabName='$ammo']/Recipe")
    $recycle=$arms.SelectSingleNode("/GameData/RecycleRecipes/RecipeData[PrefabName='$ammo']/Recipe")
    $batch=if($ammo -eq 'ItemKrakenGuardRounds'){25}else{10}
    if ([double]$magazine.Iron -ne 4 -or [double]$magazine.Copper -ne 1 -or
        [double]$recycle.Iron -ne (2/$batch) -or [double]$recycle.Copper -ne (.5/$batch)) { throw "Incorrect costs or recycling for $ammo" }
}
foreach ($defenceKit in 'ItemKrakenGuardKit','ItemKrakenShockStripKit') {
    $defenceRecipe=$arms.SelectSingleNode("/GameData/SecurityPrinterRecipes/RecipeData[PrefabName='$defenceKit']/Recipe")
    $defenceCost=if($defenceKit -eq 'ItemKrakenGuardKit'){'8/3/2'}else{'4/2/1'}
    if (($defenceRecipe.Iron,$defenceRecipe.Copper,$defenceRecipe.Silicon -join '/') -ne $defenceCost) {throw "Incorrect kit cost for $defenceKit"}
}
foreach ($i in 1..3) {
    if (!(Test-Path -LiteralPath "$mod\Audio\Field\Pump$i.wav" -PathType Leaf)) { throw "Missing pump clip $i" }
}

# Compare actual packed items, including nested packages, stack sizes and tank contents.
# The green crate wraps one of the stock switchgrass stacks to make room for wheat.
$dropSpawns = @{}
foreach ($spawn in @($stock.GameData.Spawn)+@($startXml.GameData.Spawn)) { $dropSpawns[$spawn.Id]=$spawn }
function Get-ExpeditionInventory([System.Xml.XmlElement]$Container) {
    foreach ($child in $Container.SelectNodes('./Spawn|./Item|./DynamicThing')) {
        if ($child.LocalName -eq 'Spawn') {
            Get-ExpeditionInventory $dropSpawns[$child.Id]
        } else {
            $quantity = if ($child.Quantity) { $child.Quantity.Value } else { '1' }
            $attributes = @("$($child.Id) $quantity")
            if ($child.Charge) { $attributes += "charge=$($child.Charge.State)" }
            foreach ($gas in $child.SelectNodes('./Gas')) {
                $attributes += $gas.GetAttribute('Type')
                foreach ($key in 'Moles','Litres','Celsius') {
                    if ($gas.HasAttribute($key)) { $attributes += "$key=$($gas.GetAttribute($key))" }
                }
            }
            $attributes -join ' '
            Get-ExpeditionInventory $child
        }
    }
}
foreach ($condition in $startXml.GameData.StartCondition) {
    foreach ($event in 'RespawnPlayer','RespawnPlayerKit') {
        $expectedId = if ($event -eq 'RespawnPlayer') { 'LanderCapsuleSmallRespawn' } else { 'KrakenMareRespawnPlayer' }
        $refs = $condition.SelectNodes("./Spawn[@Event='$event']")
        if ($refs.Count -ne 1 -or $refs[0].Id -ne $expectedId) { throw "Incorrect $event for $($condition.Id)" }
    }
}
foreach ($species in 'Human','Robot','Zrilian') {
    $entry = $dropSpawns['KrakenMareRespawnPlayer'].SelectSingleNode("./Spawn[Species/@Id='$species']")
    if (!$entry -or $entry.SelectSingleNode('./Difficulty')) { throw "Missing universal $species respawn" }
    $stockKit = @(Get-ExpeditionInventory $dropSpawns["Default$species"] | Where-Object {$_ -notmatch '^Item(CerealBar|WaterBottle|CreditCard) '})
    if ($species -ne 'Robot') { $stockKit += 'ItemCreditCard 0' }
    $actualKit = @(Get-ExpeditionInventory $dropSpawns[$entry.Id])
    if (Compare-Object $stockKit $actualKit -CaseSensitive) { throw "Incorrect personal equipment for $species respawn" }
}
$baseline = @(Get-ExpeditionInventory $dropSpawns['VulcanLander'] | Where-Object {$_ -notlike 'ItemKitSolarPanel*'})
$nitrogen = @(Get-ExpeditionInventory $dropSpawns['LiquidNitrogenTankInsulated'])
$tankSlot = $baseline.IndexOf($nitrogen[0])
if ($tankSlot -lt 0 -or $nitrogen.Count -ne 1) { throw 'The reference lander tank layout changed' }
$baseline[$tankSlot]='DynamicGasTankAdvanced 1 Hydrogen Moles=1728.64172 Celsius=20 Oxygen Moles=864.32086 Celsius=20'
$baseline[$baseline.IndexOf('ItemGasFilterPollutants 1')]='ItemGasFilterHydrogen 1'
$scrubber = @(Get-ExpeditionInventory $dropSpawns['KrakenMareScrubber'])
if (Compare-Object $scrubber @('ItemPortablesPackage 1','ItemDynamicScrubber 1','ItemBatteryCell 1 charge=Full',
    'ItemGasFilterVolatiles 1','ItemGasFilterHydrogen 1') -CaseSensitive) { throw 'Incorrect portable scrubber set' }
$extra = @('ItemKitWeatherStation 1','ItemKitSecurityPrinter 1','ItemPortablesPackage 1','SeedBag_Wheet 3','ItemBiomass 8',
    'ItemInsulatedCanisterPackage 1','ItemGasCanisterEmpty 1 CarbonDioxide Moles=210.0628 Celsius=20')
$reserve = $dropSpawns['KrakenMareStrandedOxygen']
if (!$reserve.SelectSingleNode("./DynamicThing[@Id='DynamicGasTankAdvanced']/SpawnPosition[@Rule='Radial']") -or
    $startXml.SelectNodes("//Spawn[@Id='KrakenMareStrandedOxygen' and not(parent::GameData)]").Count -ne 2) {
    throw 'The portable Mk II tank belongs only to the two Stranded supply groups'
}
foreach ($suffix in '', 'Free', 'Community', 'CommunityFree') {
    $stranded = 'KrakenMareBrutal'+$suffix
    $event = if ($suffix -like 'Community*') { 'NewPlayer' } else { 'NewWorld' }
    $crate = $startXml.SelectNodes("/GameData/StartCondition[@Id='$stranded']/Spawn[starts-with(@Id,'KrakenMareBrutal') and contains(@Id,'Crate') and @Event='$event']")
    if ($crate.Count -ne 1) { throw "Incorrect survival crate for $stranded" }
    $delivery = $dropSpawns[$crate[0].Id]
    $survival = @(Get-ExpeditionInventory $delivery)
    $tanks = @($survival | Where-Object { $_ -like 'DynamicGasTankAdvanced *' })
    if ($delivery.SelectNodes("./Spawn[@Id='KrakenMareStrandedOxygen']").Count -ne 1 -or
        $tanks.Count -ne 1 -or $tanks[0] -ne 'DynamicGasTankAdvanced 1 Oxygen Moles=2917.08301 Celsius=20') {
        throw "Expected one freestanding 9 MPa oxygen tank beside the $stranded survival crate"
    }
    $lights = @($survival | Where-Object { $_ -like 'ItemKitGrowLight *' })
    if ($lights.Count -ne 1 -or $lights[0] -ne 'ItemKitGrowLight 1') { throw "Expected one grow light in $stranded" }
    $id = 'KrakenMareStandard'+$suffix
    $start = $startXml.SelectSingleNode("/GameData/StartCondition[@Id='$id']")
    $drop = $start.SelectNodes("./Spawn[starts-with(@Id,'KrakenMare') and @Event='$event']")
    if ($drop.Count -ne 1 -or $drop[0].Event -ne $event) { throw "Incorrect supply event for $id" }
    $expected = $baseline + $extra
    if (!$suffix.EndsWith('Free')) { $expected += @('ItemKitComputer 1','ItemKrakenMissionBoard 1') }
    $actual = @(Get-ExpeditionInventory $dropSpawns[$drop[0].Id])
    $delta = Compare-Object $expected $actual -CaseSensitive
    if ($delta) { throw "Unexpected cargo in $id. $($delta | Out-String)" }
}
if ($startXml.SelectNodes("//Item[@Id='ItemKitSecurityPrinter']").Count -ne 1 -or
    !$dropSpawns['KrakenMareElectricalSupplies'].SelectSingleNode("./DynamicThing/Item[@Id='ItemKitSecurityPrinter']")) {
    throw 'Only the Expedition electrical crate should contain a Security Printer kit'
}
'Checked all eight cargo variants, including Stranded oxygen tanks and grow lights, Expedition fuel tanks, Security Printer, ammunition and Story equipment.'
