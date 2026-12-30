#requires -Version 7.0
[CmdletBinding()]
param(
    [Xml.Linq.XElement]$Metadata = [Xml.Linq.XElement]::Load((Join-Path $PSScriptRoot '../Mod/About/About.xml')),
    [switch]$Quiet
)
$ErrorActionPreference='Stop'
# Measure what the XML reader gives LaunchPad. Include BBCode and line breaks.
# The local Workshop uploader also rejects a field at 8,000 UTF-8 bytes.
$problems = foreach ($key in 'Description','ChangeLog') {
    $elements = @($Metadata.Elements([Xml.Linq.XName]$key))
    if ($elements.Count -ne 1) { "Expected exactly one $key"; continue }
    $value = $elements[0].Value
    $bytes = [Text.Encoding]::UTF8.GetByteCount($value)
    $measurement = "$key $($value.Length) characters / $bytes UTF-8 bytes"
    if (!$Quiet) { Write-Host $measurement }
    if ([string]::IsNullOrWhiteSpace($value)) { "$key is empty" }
    elseif ($value.Length -ge 8000 -or $bytes -ge 8000) { "$measurement. Keep both counts below 8,000." }
    elseif ($bytes -ge 7000) { Write-Warning "$measurement. Shorten the text before the next release." }
}
if ($problems) { throw ($problems -join [Environment]::NewLine) }
