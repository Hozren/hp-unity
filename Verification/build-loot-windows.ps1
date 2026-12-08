$ErrorActionPreference = 'Stop'
$verification = $PSScriptRoot
$campaign = Split-Path (Split-Path $verification -Parent) -Parent
$lockPath = Join-Path $verification '.campaign.lock'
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
    $unity = 'C:/Program Files/Unity/Hub/Editor/6000.0.73f1/Editor/Unity.exe'
    $project = Join-Path $campaign 'Unity'
    $log = Join-Path $verification ('loot-build-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log')
    Write-Output "Unity build log $log"
    $arguments = @('-batchmode','-nographics','-quit',
        '-projectPath',$project,'-executeMethod','Hp2.Player.Editor.CampaignBuild.Windows','-logFile',$log)
    $process = Start-Process -FilePath $unity -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    Get-Content -LiteralPath $log -Tail 55
    if ($process.ExitCode -ne 0) { exit $process.ExitCode }
    Get-Content (Join-Path $campaign 'Builds/Windows/Campaign_Data/build-time.txt')
} finally {
    $lock.Dispose()
}
