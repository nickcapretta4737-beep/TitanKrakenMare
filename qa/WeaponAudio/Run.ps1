$ErrorActionPreference='Stop'
dotnet run --project (Join-Path $PSScriptRoot 'Reports.csproj') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Weapon audio checks failed' }
