param([string[]] $Only)
$ErrorActionPreference = 'Stop'
$repo = 'D:\repos\hp_claude'
Set-Location -LiteralPath $repo
$routeRoot = Join-Path $env:TEMP 'hp2-contact-qa'
$lock = Join-Path $repo 'hp2_campaign\Builds\Verification\.campaign.lock'
$deadline = (Get-Date).AddMinutes(10)
while ($true) {
    try { $handle = [IO.File]::Open($lock, 'CreateNew', 'Write', 'None'); break }
    catch {
        if ((Get-Date) -gt $deadline) { throw 'campaign lock timeout' }
        Start-Sleep -Seconds 2
    }
}
try {
    $stamp = (Get-Content hp2_campaign/Builds/Windows/Campaign_Data/build-time.txt -Raw).Trim()
    $runId = (Get-Date -Format 'yyyyMMdd-HHmmss')
    $matrix = @(
        @{ name='entry-percy-final'; map='Entryhall_hub'; state='GState040'; route='entry-percy-final.input'; seconds=38; pattern='NPC bump Percy0 set=PCY_PercyBumps' },
        @{ name='grounds-hagrid-final'; map='Grounds_hub'; state='GState030'; route='grounds-hagrid-final.input'; seconds=45; pattern='NPC bump Hagrid0 set=HDW_HagridBumps' },
        @{ name='grand-caption'; map='Grandstaircase_hub'; state='GState030'; route='grand-caption.input'; seconds=28; pattern='NPC bump GOldMaleSly0 set=Oms_Hub3Bump' },
        @{ name='grand-bump-state'; map='Grandstaircase_hub'; state='GState030'; route='grand-bump.input'; seconds=30; pattern='NPC bump GOldMaleSly0 set=Oms_Hub3Bump' },
        @{ name='slytherin-alarm-final'; map='Adv7SlythComRoom'; state='GState140'; route='slytherin-alarm.input'; seconds=38; pattern='NPC caught Harry .*event=CallSnape'; exactly=1; secondary='start 12060SnapeCaughtYou.int' },
        @{ name='grand-bump'; map='Grandstaircase_hub'; state='GState020'; route='grand-bump.input'; seconds=30; pattern='NPC bump GOldMaleSly0 set=Oms_Hub2InBumps' },
        @{ name='grand-blocker'; map='Grandstaircase_hub'; state='GState030'; route='grand-blocker.input'; seconds=25; pattern='MECH MOVE end' },
        @{ name='grounds-hagrid'; map='Grounds_hub'; state='GState030'; route='grounds-hagrid.input'; seconds=30; pattern='NPC bump Hagrid0 set=HDW_HagridBumps' },
        @{ name='willow-ron'; map='Adv1Willow'; state='GState000'; route='willow-ron.input'; seconds=40; pattern='NPC bump ron0 set=Ron_WhompBump' },
        @{ name='ground-ambient-lane'; map='Grounds_hub'; state='GState040'; route='grounds-ambient-lane.input'; seconds=52; pattern='NPC bump CreatureGenerator\d+_' },
        @{ name='grand-ambient-lane'; map='Grandstaircase_hub'; state='GState060'; route='grand-ambient-lane.input'; seconds=52; pattern='NPC bump CreatureGenerator\d+_' },
        @{ name='ground-ambient'; map='Grounds_hub'; state='GState040'; route='grounds-ambient.input'; seconds=65; pattern='NPC bump CreatureGenerator\d+_' },
        @{ name='entry-percy'; map='Entryhall_hub'; state='GState040'; route='entry-percy.input'; seconds=34; pattern='NPC bump Percy0 set=PCY_PercyBumps' },
        @{ name='slytherin-alarm'; map='Adv7SlythComRoom'; state='GState120'; route='slytherin-alarm.input'; seconds=42; pattern='NPC caught Harry .*event=CallSnape'; exactly=1; secondary='start 12060SnapeCaughtYou.int' },
        @{ name='grounds-night-spawn'; map='Grounds_Night'; state='GState150'; route='ambient-smoke.input'; seconds=32; pattern='NPC spawn CreatureGenerator0 .*class=SpiderDead' },
        @{ name='privet-spawn'; map='PrivetDr'; state='GState000'; route='ambient-smoke.input'; seconds=32; pattern='NPC spawn CreatureGenerator' },
        @{ name='entryhall-spawn'; map='Entryhall_hub'; state='GState040'; route='ambient-smoke.input'; seconds=34; pattern='NPC spawn CreatureGenerator' }
    )
    "Running contact QA on build $stamp"
    foreach ($case in $matrix) {
        if ($Only -and $case.name -notin $Only) { continue }
        foreach ($attempt in 'A','B') {
            $run = "npc-$($case.name)-$runId-$attempt"
            $route = Join-Path $routeRoot $case.route
            python hp2_campaign/tools/run_mechanics_route.py $run --route $route --map $case.map --state $case.state --timeout $case.seconds
            $status = $LASTEXITCODE
            $log = Join-Path "hp2_campaign/Builds/Verification/Routes/$run" 'player.log'
            if (Test-Path $log) {
                $checks = Select-String -Path $log -Pattern $case.pattern, '^Campaign build ', 'NPC bump ', 'NPC caught Harry ', 'MECH MOVE end'
                $checks | ForEach-Object { $_.Line }
                $needed = $checks | Where-Object { $_.Line -match $case.pattern }
                $matched = @($needed).Count
                $secondMatched = if ($case.secondary) { @(Select-String -Path $log -Pattern $case.secondary).Count } else { 0 }
                $passed = $matched -ge 1 -and (!$case.exactly -or $matched -eq $case.exactly)
                if ($case.secondary) { $passed = $passed -and $secondMatched -eq 1 }
                "NPC QA $run status=$status evidence=$passed matched=$matched secondary=$secondMatched expected=$($case.pattern)"
            }
            else { "NPC QA $run status=$status no-log" }
        }
    }
}
finally {
    $handle.Close()
    Remove-Item -LiteralPath $lock -Force
}





