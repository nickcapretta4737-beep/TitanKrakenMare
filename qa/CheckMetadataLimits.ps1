$ErrorActionPreference = 'Stop'
$validator = Join-Path $PSScriptRoot '../tools/CheckMetadata.ps1'
$cases = @(
    @{Text='x' * 7999; Allowed=$true}
    @{Text='x' * 8000; Allowed=$false}
    @{Text='x' * 8001; Allowed=$false}
    @{Text='é' * 4000; Allowed=$false}
    @{Text='[list][*]' + ('x' * 7984) + '[/list]'; Allowed=$false}
    @{Text='  '; Allowed=$false}
)
foreach ($field in 'Description','ChangeLog') {
    foreach ($case in $cases) {
        $doc = [Xml.Linq.XElement]::Parse('<ModMetadata><Description>test</Description><ChangeLog>[list][*]test[/list]</ChangeLog></ModMetadata>')
        $doc.Element($field).Value = $case.Text
        $allowed = $true
        try { & $validator -Metadata $doc -Quiet -WarningAction SilentlyContinue }
        catch {
            if (!$_.Exception.Message.Contains($field)) { throw }
            $allowed = $false
        }
        if ($allowed -ne $case.Allowed) { throw "Unexpected $field check for $($case.Text.Length) characters." }
    }
}
Write-Output 'PASS 12 Workshop text checks including BBCode and multibyte input.'
