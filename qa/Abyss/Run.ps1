$ErrorActionPreference='Stop'
node "$PSScriptRoot/CheckTerrain.mjs"
if($LASTEXITCODE){throw 'Pelagos terrain checks failed.'}
