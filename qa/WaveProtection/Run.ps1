# Compile the live exemption class and damage routine against deterministic game doubles.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $damage = Get-Content -LiteralPath ../../runtime/CycloneDamage.cs -Raw
    $loose = Get-Content -LiteralPath ../../runtime/LooseWear.cs -Raw
    $method = [regex]::Match($damage, '(?ms)^    private static void AddWear\(.*?^    \}')
    $cap = [regex]::Match($loose, 'internal const float CategoryFiveLimit\s*=\s*[^;]+;')
    $call = [regex]::Match($damage, 'AddWear\(item, \(shell \? [^;]*LooseWear.CategoryFiveLimit\);')
    if (!$method.Success -or !$cap.Success -or !$call.Success) { throw 'Review the live wear code before updating the fixture.' }
    $null = New-Item -ItemType Directory -Path obj -Force
    @"
using System;
static class LooseWear { $($cap.Value) }
static partial class Impact {
    public static void Hit(Thing item, bool shell, float load) {
        $($call.Value)
    }
$($method.Value)
}
"@ | Set-Content -LiteralPath obj/Impact.g.cs -Encoding utf8
    dotnet run --project WaveProtection.csproj -c Release -p:UseSharedCompilation=false
    if ($LASTEXITCODE -ne 0) { throw "Wave protection checks failed ($LASTEXITCODE)" }
} finally { Pop-Location }
