param([Parameter(Mandatory = $true)][string] $Action, [string[]] $Arguments)
$project = 'D:\repos\hp_claude\hp2_campaign'
$lockPath = Join-Path $project 'Builds\Verification\.campaign.lock'
$until = (Get-Date).AddMinutes(20)
while ($true) {
    try {
        $lease = [IO.File]::Open($lockPath, 'CreateNew', 'Write', 'None')
        break
    }
    catch [IO.IOException] {
        if ((Get-Date) -gt $until) { throw 'campaign lock timeout' }
        Start-Sleep -Seconds 5
    }
}
try {
    if (Get-Process Campaign -ErrorAction SilentlyContinue) { throw 'Campaign.exe already running' }
    if ($Action -eq 'build') {
        $unity = 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe'
        $name = 'npc-build-' + (Get-Date -Format 'yyyyMMdd-HHmmss') + '.log'
        $buildLog = Join-Path $project "Builds\Verification\$name"
        Write-Output $buildLog
        $process = Start-Process -FilePath $unity -ArgumentList @(
            '-batchmode', '-quit', '-projectPath', "$project\Unity", '-executeMethod',
            'Hp2.Player.Editor.CampaignBuild.Windows', '-logFile', $buildLog
        ) -PassThru -WindowStyle Hidden
        $process.WaitForExit()
        Get-Content $buildLog -Tail 28
        if ($process.ExitCode -ne 0) { exit $process.ExitCode }
        Get-Content (Join-Path $project 'Builds\Windows\Campaign_Data\build-time.txt')
    }
    elseif ($Action -eq 'python') {
        & python @Arguments
        exit $LASTEXITCODE
    }
    else { throw "Unknown campaign action $Action" }
}
finally {
    $lease.Dispose()
    Remove-Item -LiteralPath $lockPath -ErrorAction SilentlyContinue
}
