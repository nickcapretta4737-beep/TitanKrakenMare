$source = Get-Content ..\..\runtime\VisualSky.cs -Raw
$deck = Get-Content ..\..\runtime\CloudDeck.cs -Raw
@(
'partial class Sphere {'
(Get-Block $source 'private const int SkyColumns' 'private const int DiscBands')
(Get-Block $source 'private struct LightingSample' '// A periodic')
(Get-Block $source 'private void ShadeSky(' 'private void DrawSky(')
(Get-Block $deck 'private const int CloudMapSize' 'private readonly byte[] poolOpacity')
(Get-Block $deck 'private float DeckOpacity' 'private Vector2 DeckOffset')
(Get-Block $deck 'private Vector2 ProjectToDeck' 'private void UpdateMask')
(Get-Block $source 'private const int DiscBands' '// Art-directed')
(Get-Block $source 'private void BuildSaturn()' 'planet = MeshFor')
'} private void DrawSaturn(Vector3 light){'
(Get-Block $source 'for (int k = 0; k < discTint.Length;' 'for (int k = 0; k < ringTint.Length;')
'}}'
) | Set-Content SphereProbe.cs
