$ErrorActionPreference='Stop'
# Compile the complete production patch and synthetic asset tables together.
$source=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../../runtime/SecurityPrinterCost.cs')
$fixture=Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'Fixture.txt')
$source=$source.Replace('namespace KrakenMare;', 'namespace KrakenMare {')
Add-Type -TypeDefinition ("using System.Collections.Generic;`n"+$source+"`n}`n"+$fixture)
[KrakenMare.PrinterChecks]::Run()
