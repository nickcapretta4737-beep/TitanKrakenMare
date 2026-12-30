$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
function Read-WeaponSection([string]$FileName,[string]$Start,[string]$Stop) {
  $source=Get-Content "../../runtime/Alien$FileName.cs" -Raw
  $first=$source.IndexOf($Start)
  if($first -lt 0){throw $Start}
  $last=if($Stop){$source.IndexOf($Stop,$first)}else{$source.LastIndexOf('}')}
  if($last -lt 0){throw $Stop}
  $source.Substring($first,$last-$first)
}
@(
'using System.Runtime.CompilerServices; namespace KrakenMare; internal static partial class AlienArms {'
Read-WeaponSection Arms 'private const string Pistol' 'private static bool Owned'
Read-WeaponSection Arms 'private static void Printed(' '// SwapSlots'
Read-WeaponSection Arms 'private static bool WeaponSlotConflict' '[HarmonyPostfix'
Read-WeaponSection Arms 'private sealed class Cycle' '[HarmonyPostfix'
Read-WeaponSection Arms 'private static void Fire(' 'private static async'
Read-WeaponSection Reload 'private static Stackable Spare' 'private static bool AimInput'
Read-WeaponSection Reload 'private static void Auto' ''
Read-WeaponSection ArcCell 'internal const string ArcCell' 'private static Sprite arcCellIcon'
Read-WeaponSection ArcCell 'private static bool IsArcCell' 'private static void Configure'
Read-WeaponSection ArcCell 'internal static void PrepareArcCell' '// DynamicThing.MoveToSlot'
Read-WeaponSection ArcGroups 'private static bool CanGroup' '[HarmonyPostfix'
Read-WeaponSection ArcGroups 'private static bool CanCombine' '[HarmonyPostfix'
Read-WeaponSection ArcGroups 'private static bool CombineCells' ''
Read-WeaponSection ArcCell 'private static float CellCharge' 'private static Sprite ArcCellIcon'
Read-WeaponSection ShotgunHands 'private static bool TwoHands' '[HarmonyPostfix'
Read-WeaponSection ShotgunHands 'private static Slot SwapSlot' '[HarmonyPrefix'
Read-WeaponSection ShotgunHands 'private static bool RequestHandSwap' '[HarmonyPrefix'
'}'
'internal static partial class AlienDirector {'
Read-WeaponSection Combat 'private const int Pellets' 'private static ContactPoint FindImpact'
'}'
$guard=Get-Content "../../runtime/GuardAmmo.cs" -Raw
$guard.Substring($guard.IndexOf('internal static class GuardAmmo'),$guard.IndexOf('internal static void Attach')-$guard.IndexOf('internal static class GuardAmmo'))
'}'
) | Set-Content -LiteralPath Methods.cs
dotnet run --project QA07.csproj
