$ErrorActionPreference = 'Stop'
$lockPath = Join-Path $PSScriptRoot '.campaign.lock'
$cutoff = (Get-Date).AddMinutes(5)
while ($true) {
    try {
        $lock = [IO.FileStream]::new($lockPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write,
            [IO.FileShare]::None, 4096, [IO.FileOptions]::DeleteOnClose)
        break
    } catch [IO.IOException] {
        if ((Get-Date) -ge $cutoff) { throw }
        Start-Sleep -Seconds 2
    }
}
try {
    python (Join-Path $PSScriptRoot 'run-loot-checks.py') @args
    exit $LASTEXITCODE
} finally {
    $lock.Dispose()
}
