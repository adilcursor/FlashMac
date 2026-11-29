# Automated checks on a real Windows machine (GitHub Actions). Nothing here deletes anything:
# Mole commands run as --list / --json / --dry-run, and the app is opened only in screenshot mode.
$ErrorActionPreference = 'Continue'
$pkg = Join-Path $PSScriptRoot 'out\FlashMac'
$shots = Join-Path $PSScriptRoot 'out\shots'
New-Item -ItemType Directory $shots -Force | Out-Null
$mole = Join-Path $pkg 'mole\mole.ps1'

function Run-Mole([string]$argsText, [string]$file) {
    $cmd = "[Console]::OutputEncoding=[System.Text.Encoding]::UTF8; & '$mole' $argsText"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    powershell.exe -NoProfile -ExecutionPolicy Bypass -Command $cmd *> (Join-Path $shots $file)
    "{0,-28} exit={1} {2:n1}s" -f $argsText, $LASTEXITCODE, $sw.Elapsed.TotalSeconds | Tee-Object -Append (Join-Path $shots 'summary.txt')
}

"== Mole engine checks" | Tee-Object (Join-Path $shots 'summary.txt')
& (Join-Path $pkg 'mole\bin\status.exe') --json *> (Join-Path $shots 'status.json'); "status.exe --json exit=$LASTEXITCODE" | Tee-Object -Append (Join-Path $shots 'summary.txt')
Run-Mole 'uninstall --list' 'uninstall-list.json'
Run-Mole 'clean --dry-run' 'clean-dry-run.txt'
Run-Mole 'optimize --dry-run' 'optimize-dry-run.txt'

# Uninstall helper in plan (dry-run) mode for the first listed app.
try {
    $first = (Get-Content (Join-Path $shots 'uninstall-list.json') -Raw | ConvertFrom-Json) | Select-Object -First 1
    if ($first) {
        $ids = Join-Path $shots 'ids.txt'
        Set-Content $ids $first.id -Encoding UTF8
        powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $pkg 'flashmac-uninstall.ps1') -MoleDir (Join-Path $pkg 'mole') -Mode plan -IdsFile $ids *> (Join-Path $shots 'uninstall-plan.txt')
        "uninstall plan ($($first.name)) exit=$LASTEXITCODE" | Tee-Object -Append (Join-Path $shots 'summary.txt')
    }
} catch { "uninstall plan failed: $_" | Tee-Object -Append (Join-Path $shots 'summary.txt') }

"== App screenshots" | Tee-Object -Append (Join-Path $shots 'summary.txt')
$exe = Join-Path $pkg 'FlashMac.exe'
$runs = @(
    @{ name = 'home';      args = @();                                   wait = 6 },
    @{ name = 'status';    args = @('--screen', 'status');               wait = 10 },
    @{ name = 'analyze';   args = @('--screen', 'analyze');              wait = 45 },
    @{ name = 'uninstall'; args = @('--screen', 'uninstall');            wait = 30 },
    @{ name = 'clean';     args = @('--screen', 'clean', '--auto-preview');    wait = 120 },
    @{ name = 'optimize';  args = @('--screen', 'optimize', '--auto-preview'); wait = 90 },
    @{ name = 'clean-idle'; args = @('--screen', 'clean');               wait = 4 }
)
foreach ($r in $runs) {
    $png = Join-Path $shots "$($r.name).png"
    $argList = @($r.args) + @('--screenshot', "`"$png`"", '--wait', "$($r.wait)")
    $p = Start-Process -FilePath $exe -ArgumentList $argList -PassThru
    if (-not $p.WaitForExit(($r.wait + 90) * 1000)) { $p.Kill(); "$($r.name): timed out" | Tee-Object -Append (Join-Path $shots 'summary.txt') }
    $ok = Test-Path $png
    "{0,-10} screenshot={1} exit={2}" -f $r.name, $ok, $p.ExitCode | Tee-Object -Append (Join-Path $shots 'summary.txt')
}
$err = Join-Path $env:TEMP 'FlashMac-error.log'
if (Test-Path $err) { Copy-Item $err $shots }
Get-ChildItem $shots | Format-Table Name, Length -AutoSize | Out-String | Write-Host
