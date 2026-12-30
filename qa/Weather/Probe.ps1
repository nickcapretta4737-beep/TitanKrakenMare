$ErrorActionPreference = 'Stop'
$source = Get-Content ..\..\runtime\Visuals.cs -Raw
$deck = Get-Content ..\..\runtime\CloudDeck.cs -Raw
function Get-Block([string]$source, [string]$start, [string]$end) {
  $i = $source.IndexOf($start)
  return $source.Substring($i,$source.IndexOf($end,$i)-$i)
}
$blocks = @(
  'partial class Visuals {'
  (Get-Block $source 'private void Draw(Camera camera)' 'eye = camera.transform.position;')
  'if(viewing) EndCamera(viewing); }'
  (Get-Block $source 'private void EndCamera(Camera camera)' 'public void Dispose()')
  (Get-Block $source 'private void LeavingSurface()' 'private T Own')
  ((Get-Block $deck 'partial void EndClouds()' 'partial void ClearClouds').Replace('partial void','void'))
  '}'
)
$blocks | Set-Content Probe.cs
. .\Sphere.ps1
dotnet run --project Weather.csproj -c Release
