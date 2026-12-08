# Проверки Windows-сборки

Записывайте каждый прогон в новую папку внутри `Verification`. Раннеры маршрутов по умолчанию используют `Verification/Routes/<имя>` и сохраняют журнал, код выхода, исходный сценарий, начальное и итоговое сохранения при наличии, метку сборки из журнала и кадры. Скрипт проверки загрузки карт создаёт отдельную папку `Verification/WindowsMaps` с отметкой времени. В Git коммитятся входные файлы и результаты прогонов. Изображения и аудио в этом каталоге хранятся через Git LFS.

`Routes` и каталоги аудитов содержат предыдущие прогоны, включая неудачные попытки. `LegacyDrivers` хранит использованные временные сценарии. В исторических файлах могут встречаться локальные пути и ссылки на конкретные сборки. Раннеры маршрутов при загрузке старого сохранения ищут его карту в рабочем `GameData/Maps`, если указанный путь недоступен.

## Повторяемый прогон

Команда ниже запускается из корня `hp2_campaign` на Windows. Она проверяет, что оригинальная сцена в холле назначила цель про спальню Гриффиндора, и сохраняет кадр игрового HUD и меню паузы.

```powershell
$lockDirectory = New-Item -ItemType Directory -Path Builds/Verification -Force
$lockPath = Join-Path $lockDirectory.FullName '.campaign.lock'
$lock = [IO.File]::Open($lockPath, 'CreateNew', 'Write', 'None')
try {
    $run = 'dorm-hud-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')
    python tools/run_route.py $run Verification/Fixtures/dorm-hud.json --input Verification/Fixtures/dorm-hud.input --assert-regex 'Campaign objective PC_Hry_GoToGCR_01' --assert-regex 'DRV PAUSE now open=True'
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally {
    $lock.Dispose()
    Remove-Item -LiteralPath $lockPath
}
```

Для GitHub Actions понадобится Windows-раннер с графической сессией для проверок с кадрами и подготовленной сборкой `Campaign.exe`. Раннеры принимают `--exe` или `--player` для её пути и `--output` для каталога результатов. Исторические кадры можно пропускать при checkout с `GIT_LFS_SKIP_SMUDGE=1`. Для просмотра уже записанных кадров нужен Git LFS.
