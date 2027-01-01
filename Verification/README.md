# Проверки Windows-сборки

Записывайте каждый прогон в новую папку внутри `Verification`. Раннеры маршрутов по умолчанию используют `Verification/Routes/<имя>` и сохраняют журнал, код выхода, исходный сценарий, начальное и итоговое сохранения при наличии, метку сборки из журнала и кадры. Скрипт проверки загрузки карт создаёт отдельную папку `Verification/WindowsMaps` с отметкой времени. В Git коммитятся входные файлы, журналы, коды выхода и отчёты; автосохранения слотов (`campaign-slot-*.json`, `initial-slot-*.json`, `start-slot.json`, `result-*-slot.json`) — локальные промежуточные файлы и исключены `.gitignore`. Исключение — 23 уже отслеживаемых слота, на которые ссылаются отчёты и скрипты; их не удалять. `bin/` и `obj/` аудит-утилит тоже локальные. Подробности очистки — [RepositoryCleanup](RepositoryCleanup/README.md). Изображения и аудио в этом каталоге хранятся через Git LFS.

`Routes` и каталоги аудитов содержат предыдущие прогоны, включая неудачные попытки. `LegacyDrivers` хранит использованные временные сценарии. В исторических файлах могут встречаться локальные пути и ссылки на конкретные сборки. Раннеры маршрутов при загрузке старого сохранения ищут его карту в рабочем `GameData/Maps`, если указанный путь недоступен.

## Отчёты по темам

У каждого законченного исправления или переделки должен быть отчёт
`Verification/<тема>/README.md`: что и зачем изменено, затронутые файлы, метка
проверенной сборки и SHA-256, результаты прогонов со ссылками на журналы и
кадры, ограничения. Актуальные счётчики, манифесты и метки сборок обновляются
вместе с изменением; устаревшие данные явно помечаются как исторические.
Текущие отчёты по переделке декоративных картин зала:
[PortraitOverhaul](PortraitOverhaul/README.md),
[PortraitUpscale](PortraitUpscale/README.md),
[PortraitCropFix](PortraitCropFix/README.md),
[PortraitLighting](PortraitLighting/README.md).
Текущий отчёт по возврату конфет из сундуков и рыцарей по кулдауну, награде
за переход `GState` (конфета и общая попытка удара по рыцарям):
[CandyRespawn](CandyRespawn/README.md).
Текущий отчёт по исправлению подъёма на уступ и лестницы в `Grounds_hub`:
[MountSettle](MountSettle/README.md).
Текущий отчёт по спуску по лестницам и прыжку на бегу: [StairsTraversal](StairsTraversal/README.md).
Текущий отчёт по исправлению меню выхода, значков подбора и видимости чисел очков факультетов: [InterfacePolish](InterfacePolish/README.md).
Текущий отчёт по твёрдости предметов и проходимости световых лучей: [SolidProps](SolidProps/README.md).
Текущий отчёт по HD-баджам индикаторов HUD: [HdIndicators](HdIndicators/README.md).
Текущий отчёт по HD-иконкам HUD: [HudIcons](HudIcons/README.md).
Текущий отчёт по восстановлению оригинального экрана загрузки: [LoadingScreen](LoadingScreen/README.md).
Текущий отчёт по HD-апскейлу школьных досок и разным меловым сюжетам: [BlackboardHD](BlackboardHD/README.md).
Текущий отчёт по HD-заглушкам пустых карточек фолианта и причине «острых краёв»: [FolioHD](FolioHD/README.md).
Текущий отчёт по упаковке HD-текстур в DXT `.utx` и загрузчику TextureOverrides: [TextureUtx](TextureUtx/README.md).
Текущий отчёт по анимированным экранам загрузки и генератору роликов для всех заклинаний: [LoadingClips](LoadingClips/README.md).
Текущий отчёт по полосе прогресса загрузки для Windows и WebGL: [LoadingProgress](LoadingProgress/README.md).
Текущий отчёт по индикации сохранения на книге и звуку/анимации подбора карточки: [SaveCardNotice](SaveCardNotice/README.md).
Текущий отчёт по дыму, пару и звуку кипения у котлов для зелий: [CauldronSmoke](CauldronSmoke/README.md).
Исторический прототип одного Alohomora-ролика: [LoadingClip](LoadingClip/README.md).
Инвентаризация локализаций оригинала: [LocalizationInventory](LocalizationInventory/README.md).
Инвентаризация экранного интерфейса Unity-порта: [UiInventory](UiInventory/README.md).
Текущий отчёт по результатам квиддича и подложке настроек: [UiPolish](UiPolish/README.md).
Текущий отчёт по масштабируемым субтитрам и подписи пропуска: [UiTypography](UiTypography/README.md).
Текущий отчёт по локализованным названиям карт и испытаний: [UiLabels](UiLabels/README.md).
Текущий отчёт по кнопке сброса параметров управления: [UiSettingsReset](UiSettingsReset/README.md).
Текущий отчёт по клавиатурной навигации в меню паузы: [UiKeyboard](UiKeyboard/README.md).
Текущий отчёт по перерисовке кнопок и чекбоксов FrontEnd: [UiControls](UiControls/README.md).
Текущий отчёт по клавиатурной навигации в фолианте карточек: [UiFolioKeyboard](UiFolioKeyboard/README.md).
Текущий отчёт по перерисовке панели F1 в стиле игры: [UiDebugPanel](UiDebugPanel/README.md).
Текущий отчёт по главному меню, экрану сохранений и рамке карточки слота: [UiFrontEndMenu](UiFrontEndMenu/README.md).
Текущий отчёт по доработке кнопок, швов панелей и фиолетовому свечению фокуса: [UiVisualPass](UiVisualPass/README.md).
Анализ enhanced-текстур из HP2 Extended Mod: [EnhancedTextureAnalysis](EnhancedTextureAnalysis/README.md).
Текстуры сундуков и котлов, HD-апскейл ×4: [ChestAndCauldronTextures](ChestAndCauldronTextures/README.md).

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
