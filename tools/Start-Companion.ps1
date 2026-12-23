param([string]$ProfileDirectory)
$ErrorActionPreference = 'Stop'
$env:PSModulePath = (Join-Path $PSHOME 'Modules') + ';' + $env:PSModulePath
$taskRoot = Split-Path -Parent $PSScriptRoot
$receiptPath = Join-Path $taskRoot 'local/evidence/companion-receipt.json'
if (Test-Path -LiteralPath $receiptPath) {
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    $binary = Join-Path $taskRoot 'local/companion/Secret of the Stars Companion.exe'
    if (!$receipt.qualified -or !(Test-Path -LiteralPath $binary) -or (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $receipt.executable_sha256) {
        throw 'Companion differs from its qualified receipt. Retain settings and requalify the changed artifact.'
    }
} elseif (Test-Path -LiteralPath (Join-Path $taskRoot 'portable-companion.json')) {
    $receipt = Get-Content -LiteralPath (Join-Path $taskRoot 'portable-companion.json') -Raw | ConvertFrom-Json
    $binary = Join-Path $taskRoot 'Secret of the Stars Companion.exe'
    if ($receipt.schema -ne 1 -or $receipt.component -ne 'Companion' -or $receipt.status -ne 'compiled_unqualified' -or
        $receipt.executable -ne 'Secret of the Stars Companion.exe' -or $receipt.game_data_included -ne $false -or $receipt.native_game_included -ne $false -or
        !(Test-Path -LiteralPath $binary -PathType Leaf) -or (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $receipt.executable_sha256) {
        throw 'Portable Companion differs from its package receipt. Preserve your local profile and extract a fresh package into a new folder.'
    }
    $manifest = Join-Path $taskRoot 'Companion/authored-files.json'
    if (!(Test-Path -LiteralPath $manifest) -or (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant() -ne $receipt.source_manifest_sha256) {
        throw 'Portable source snapshot changed. Preserve local profiles and use a matching package or the source build route.'
    }
} else {
    $receiptPath = Join-Path $taskRoot 'local/public-companion/source-companion-receipt.json'
    if (!(Test-Path -LiteralPath $receiptPath)) {
        $builder = Join-Path $taskRoot 'tools/build_public_companion.py'
        if (!(Test-Path -LiteralPath $builder)) { throw 'Public Companion build helper is missing. Restore the source checkout; profiles are preserved.' }
        & python -u $builder
        if ($LASTEXITCODE -ne 0) { throw 'Public Companion build failed. Install the .NET 8 SDK and inspect the builder diagnostics; profiles are preserved.' }
    }
    $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
    $binary = [IO.Path]::GetFullPath([string]$receipt.executable)
    $allowed = [IO.Path]::GetFullPath((Join-Path $taskRoot 'local/public-companion')).TrimEnd('\') + '\'
    if (!$binary.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Public Companion receipt points outside its isolated build folder.' }
    if ($receipt.status -ne 'compiled_unqualified' -or !$receipt.public_build -or $receipt.component -ne 'Companion' -or
        !(Test-Path -LiteralPath $binary -PathType Leaf) -or (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $receipt.executable_sha256) {
        throw 'Public Companion differs from its source compilation receipt. Build a fresh candidate; existing profiles are preserved.'
    }
    $manifest = Join-Path $taskRoot 'Companion/authored-files.json'
    if (!(Test-Path -LiteralPath $manifest)) { throw 'Companion authored source manifest is missing. Existing builds and profiles are preserved.' }
    if ($receipt.source_manifest_sha256 -ne (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant()) {
        Write-Output 'Companion source snapshot changed. Building a new isolated GUI; the previous executable and profiles are preserved.'
        & python -u (Join-Path $taskRoot 'tools/build_public_companion.py')
        if ($LASTEXITCODE -ne 0) { throw 'Updated Companion source did not build. Inspect diagnostics; previous builds and profiles are preserved.' }
        $receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
        $binary = [IO.Path]::GetFullPath([string]$receipt.executable)
        if (!$binary.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase) -or $receipt.status -ne 'compiled_unqualified' -or
            !(Test-Path -LiteralPath $binary -PathType Leaf) -or (Get-FileHash -LiteralPath $binary -Algorithm SHA256).Hash.ToLowerInvariant() -ne $receipt.executable_sha256 -or
            $receipt.source_manifest_sha256 -ne (Get-FileHash -LiteralPath $manifest -Algorithm SHA256).Hash.ToLowerInvariant()) {
            throw 'Updated Companion source receipt could not be verified. Existing profiles are preserved.'
        }
    }
}
$arguments = @('--root', ('"' + $taskRoot + '"'))
if ($ProfileDirectory) { $arguments += @('--profile', ('"' + [IO.Path]::GetFullPath($ProfileDirectory) + '"')) }
$process = Start-Process -FilePath $binary -ArgumentList $arguments -WorkingDirectory $taskRoot -PassThru
$null = $process.Handle
$deadline = (Get-Date).AddSeconds(20)
do {
    Start-Sleep -Milliseconds 100
    $process.Refresh()
    if ($process.HasExited) { throw "Companion exited before its window was ready ($($process.ExitCode))." }
} while ($process.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline)
if ($process.MainWindowHandle -eq 0) { throw 'Companion is running but its interactive window did not become visible. Inspect local/companion-public/logs.' }
Write-Output "Companion window ready (PID $($process.Id))."
