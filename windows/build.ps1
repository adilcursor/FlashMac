# Builds the portable FlashMac for Windows package: windows/out/FlashMac-Windows.zip
# Runs on Windows (GitHub Actions windows-latest) with the .NET 8 SDK.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$root = $PSScriptRoot
$out = Join-Path $root 'out'
$MoleVersion = '1.47.0'                  # Mole for Windows release bundled into FlashMac
$tag = "V$MoleVersion-windows"
$base = "https://github.com/tw93/Mole/releases/download/$tag"

if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory $out | Out-Null

# 1. Mole for Windows, checked against its published SHA-256.
$zipName = "mole-$MoleVersion-x64.zip"
$moleZip = Join-Path $out $zipName
Invoke-WebRequest "$base/$zipName" -OutFile $moleZip
Invoke-WebRequest "$base/SHA256SUMS.txt" -OutFile (Join-Path $out 'SHA256SUMS.txt')
$line = Get-Content (Join-Path $out 'SHA256SUMS.txt') | Where-Object { $_ -match [regex]::Escape($zipName) } | Select-Object -First 1
if (-not $line) { throw "No checksum listed for $zipName" }
$expected = ($line -split '\s+')[0]
$actual = (Get-FileHash $moleZip -Algorithm SHA256).Hash
if ($expected -ne $actual) { throw "Checksum mismatch for ${zipName}: expected $expected, got $actual" }
Write-Host "Mole $MoleVersion checksum OK"

# 2. FlashMac itself (self-contained, single file).
dotnet publish (Join-Path $root 'FlashMacWin\FlashMacWin.csproj') -c Release -o (Join-Path $out 'app')
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# 3. Assemble the portable folder.
$pkg = Join-Path $out 'FlashMac'
New-Item -ItemType Directory $pkg | Out-Null
Copy-Item (Join-Path $out 'app\*') $pkg -Recurse
$moleDir = Join-Path $pkg 'mole'
Expand-Archive $moleZip -DestinationPath $moleDir
$inner = @(Get-ChildItem $moleDir)
if ($inner.Count -eq 1 -and $inner[0].PSIsContainer) {
    Get-ChildItem $inner[0].FullName -Force | Move-Item -Destination $moleDir
    Remove-Item $inner[0].FullName -Recurse -Force
}
if (-not (Test-Path (Join-Path $moleDir 'mole.ps1'))) { throw "mole.ps1 not found in the Mole package" }
Copy-Item (Join-Path $root 'THIRD-PARTY-NOTICES.txt') $pkg
Copy-Item (Join-Path $root 'README-FIRST.txt') $pkg

Write-Host "`nPackage contents:"
Get-ChildItem $pkg | Format-Table Name, Length -AutoSize | Out-String | Write-Host
Get-ChildItem (Join-Path $moleDir 'bin') | Format-Table Name, Length -AutoSize | Out-String | Write-Host

# 4. Zip it.
Compress-Archive -Path $pkg -DestinationPath (Join-Path $out 'FlashMac-Windows.zip')
Write-Host "Wrote $(Join-Path $out 'FlashMac-Windows.zip') ($([math]::Round((Get-Item (Join-Path $out 'FlashMac-Windows.zip')).Length / 1MB, 1)) MB)"
