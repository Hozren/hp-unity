# Исправление интерфейса: выход из игры, значки подбора и очки факультетов

Проверенная Windows-сборка: **`2026-12-28 02:48:33 +01:00`**, собрана через
`Hp2.Player.Editor.CampaignBuild.Windows` в `Builds/Windows/Campaign.exe`
(Unity `6000.0.73f1`, Direct3D 11). Метка внутри сборки совпадает:
[build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).

- `Assembly-CSharp.dll` — SHA-256 `986A8803CB06DD80017DD3C976E45F480E3AF97FD201F8422CB6CBF398ACECE5`.
- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- Сводка всех финальных прогонов: [summary.csv](summary.csv).

> **Актуально (28.12.2026):** описание ниже — историческая проверка сборки
> `02:48:33`. В сборке `17:51:42` меню паузы, экран настроек, фолиант и
> полные гербы получили UI-HD-пакет (`realesrgan-x4plus-anime`, 61 PNG) и
> загрузчик `UiTextureOverrides` — [UiUpscale](../UiUpscale/README.md); экран
> загрузки — [LoadingScreen](../LoadingScreen/README.md); швы персонажей —
> [SeamFix](../SeamFix/README.md).

## Что было не так и что изменено

### 1. Меню выхода из игры

В `CampaignPauseMenu.QuitPage` было обычное текстовое окно с `GUI.Button`.
В оригинале `FEInGamePage.Notify` создаёт `HPMessageBox` и передаёт ему
`InGameMenu_0026`, «Да» и «Нет». По исходному тексту `HPMessageBox` и
`FEInGamePage` (их `ScriptText` в `hp2_orig/System/hgame.u`) подтверждено:

- окно 246×150 ставится в `((640-246)/2, (480-102)/2)` рабочей области 640×480;
- фон — `HP2confirmload`, текст `RGB(215,0,215)` в области `(26,27,194,48)`;
- обе кнопки используют `Hp2ConfirmYes` / `Hp2ConfirmYes_Highlight`
  (золотые плашки), а не красный `Hp2ConfirmNo`;
- кнопки имеют логические области 92×25 в локальных позициях `(18,78)` и
  `(138,78)`, подпись рисуется по центру белым с тенью.

`CampaignPauseMenu` теперь рисует оригинальный модал поверх основной страницы
паузы, блокирует клики по меню под ним; `Esc` возвращает на основную страницу,
«Да» вызывает `Application.Quit`, «Нет» закрывает модал. Текстуры выводятся
через `BeanRoomTimer.DrawIcon`: прямой `GUI.DrawTexture` переворачивал
Unreal-текстуры по вертикали. Этот дефект был виден на промежуточной сборке
`02:45:13` и исправлен до финальной проверки.

Файл: [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs).

### 2. Значки собираемых предметов и числа

В оригинальном `StatusItem.DrawItem` размер плитки равен `XScale/YScale`.
У `StatusItemWizardCards` это **128×128**, при этом `nActualIconW/H` = 52×64,
а число рисуется по общему якорю `StatusItem` `(50,58)` от левого верхнего угла.
Прежний `PickupBanner` сжимал всю текстуру карточки в 64×64, поэтому картинка
карты и число оказывались в разных местах. Теперь:

- карточка получает плитку 128×128 (`HP2CardFolio` имеет исходный размер
  128×128), остальные счётчики — 64×64;
- число остаётся в оригинальном якоре `(50,58)` внутри своей плитки;
- цель полёта для карточки считается по видимой части 52×64
  (`PickupBanner.FlyTarget`), а не по центру пустой плитки 128×128;
- в `PickupBanner.Load` добавлен `HP2StarCounter` для полного набора
  `Kind` (бои/звёзды используют отдельный счётчик `CutsceneChallenge`).

Проверены все виды с числами: бобы, кора, слизь, рог двурога, шкура бумсланга,
зелье, карточка и звезда. Синтетический QA-показ каждого вида выполняется
командой `banner <Kind> <count>`; дополнительно карточки подбирались
**реальными акторами** `WCOllerton0` в `Adv8Forest`: в журнале
`Collected wizard card WCOllerton0 #57`, на кадре после подбора — карточка и
счётчик `1`. Это проверено на 960×540, 1024×768, 1280×720 и 1920×1080.

Файлы: [PickupBanner.cs](../../Unity/Assets/Scripts/Preview/PickupBanner.cs),
[PickupFlight.cs](../../Unity/Assets/Scripts/Spells/PickupFlight.cs),
[HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs).

### 3. Видимость чисел на панелях очков факультетов

Числа на панелях `Grifpnt/SlythPnt/HuffPnt/RavePnt` в `Entryhall_hub`
рисовались `TextMesh` со стандартным `GUI/Text Shader`: у него `ZTest Always`,
поэтому цифры были видны сквозь стены из любой точки карты. В оригинале это
обычные BSP-поверхности `ScriptedTexture`, закрытые геометрией зала.

Добавлен [Hp2PlaqueText.shader](../../Unity/Assets/Scripts/Player/Resources/Hp2PlaqueText.shader)
с `ZTest LEqual`, `Cull Back`, `ZWrite Off`, alpha-отсечкой и умножением на
цвет вершины `TextMesh`. Общий материал для четырёх подписей создаётся в
`HousePointPlaques.Install`; атлас шрифта обновляется в `LateUpdate`.
Проверено изнутри зала (видны `100/80/90/140`), из-за стены панели (чисел нет)
и из дальнего угла (чисел нет).

Файл: [HousePointPlaques.cs](../../Unity/Assets/Scripts/Cutscenes/HousePointPlaques.cs).

## Проверочные сценарии

Раннер `tools/run_route.py` получил параметры `--width` и `--height`, чтобы
фиксировать разрешение окна в журнале прогона.

Общие условия: сборка `2026-12-28 02:48:33 +01:00`, окно в оконном режиме,
`-screen-fullscreen 0`, игра загружает сохранение 6. Для модала выхода
используется `Entryhall_hub` (`GState020`), для панелей — тот же слот с
очками факультетов `80/140/100/90`, для карточек — синтетический стартовый
слот `Adv8Forest` (`GState000`) без собранных карточек. Входы и слоты лежат
рядом: [quit-modal.input](quit-modal.input), [badges.input](badges.input),
[plaque-visibility.input](plaque-visibility.input),
[card-pickup.input](card-pickup.input),
[entryhall-points-slot.json](entryhall-points-slot.json),
[forest-card-slot.json](forest-card-slot.json).

### Финальные прогоны

| Сценарий | Разрешение | Прогон | Результат |
|---|---|---|---|
| Модал выхода | 1024×768 | [ui-r1024x768-quit](../Routes/ui-r1024x768-quit/player.log) | код 0; [кадр](../Routes/ui-r1024x768-quit/quit-modal.png) |
| Модал выхода | 1280×720 | [ui-r1280x720-quit](../Routes/ui-r1280x720-quit/player.log) | код 0; [кадр](../Routes/ui-r1280x720-quit/quit-modal.png) |
| Модал выхода | 1920×1080 | [ui-r1920x1080-quit](../Routes/ui-r1920x1080-quit/player.log) | код 0; [кадр](../Routes/ui-r1920x1080-quit/quit-modal.png) |
| Все значки с числами | 960×540 | [ui-r960x540-badges-a](../Routes/ui-r960x540-badges-a/player.log) | код 0; 8 кадров `badge-*.png`, [сводный лист](ui-r960x540-badges-a-badges.png) |
| Все значки с числами, повтор | 960×540 | [ui-r960x540-badges-b](../Routes/ui-r960x540-badges-b/player.log) | код 0; 8 кадров `badge-*.png` |
| Все значки с числами | 1024×768 | [ui-r1024x768-badges](../Routes/ui-r1024x768-badges/player.log) | код 0; [сводный лист](ui-r1024x768-badges-badges.png) |
| Все значки с числами | 1280×720 | [ui-r1280x720-badges](../Routes/ui-r1280x720-badges/player.log) | код 0; 8 кадров `badge-*.png` |
| Все значки с числами | 1920×1080 | [ui-r1920x1080-badges](../Routes/ui-r1920x1080-badges/player.log) | код 0; 8 кадров `badge-*.png` |
| **Реальный подбор карточки** | 960×540 | [ui-real-card-a](../Routes/ui-real-card-a/player.log) | `Collected wizard card WCOllerton0 #57`; [до](../Routes/ui-real-card-a/card-before.png) · [полёт](../Routes/ui-real-card-a/card-flight.png) · [после](../Routes/ui-real-card-a/card-after.png) |
| **Реальный подбор карточки, повтор** | 960×540 | [ui-real-card-960x540-b](../Routes/ui-real-card-960x540-b/player.log) | тот же актор и карточка; [до](../Routes/ui-real-card-960x540-b/card-before.png) · [после](../Routes/ui-real-card-960x540-b/card-after.png) |
| **Реальный подбор карточки** | 1024×768 | [ui-real-card-1024x768](../Routes/ui-real-card-1024x768/player.log) | тот же актор и карточка; [после](../Routes/ui-real-card-1024x768/card-after.png) |
| **Реальный подбор карточки** | 1280×720 | [ui-real-card-1280x720](../Routes/ui-real-card-1280x720/player.log) | тот же актор и карточка; [после](../Routes/ui-real-card-1280x720/card-after.png) |
| **Реальный подбор карточки** | 1920×1080 | [ui-real-card-1920x1080](../Routes/ui-real-card-1920x1080/player.log) | тот же актор и карточка; [после](../Routes/ui-real-card-1920x1080/card-after.png) |
| Панели очков | 960×540 | [ui-r960x540-plaque](../Routes/ui-r960x540-plaque/player.log) | код 0; [в зале](../Routes/ui-r960x540-plaque/plaque-inside.png) · [за стеной](../Routes/ui-r960x540-plaque/plaque-behind-wall.png) · [дальний угол](../Routes/ui-r960x540-plaque/plaque-far-corner.png) |
| Панели очков | 1024×768 | [ui-r1024x768-plaque](../Routes/ui-r1024x768-plaque/player.log) | код 0; [в зале](../Routes/ui-r1024x768-plaque/plaque-inside.png) |
| Панели очков | 1280×720 | [ui-r1280x720-plaque](../Routes/ui-r1280x720-plaque/player.log) | код 0; [в зале](../Routes/ui-r1280x720-plaque/plaque-inside.png) · [за стеной](../Routes/ui-r1280x720-plaque/plaque-behind-wall.png) |

Команда модала (аналогично для остальных размеров):

```powershell
python tools/run_route.py ui-r1280x720-quit Verification/InterfacePolish/entryhall-points-slot.json --input Verification/InterfacePolish/quit-modal.input --timeout 90 --width 1280 --height 720 --require-build '2026-12-28 02:48:33 +01:00' --assert-regex 'DRV SHOT .*quit-modal\.png'
```

Команда реального подбора карточки:

```powershell
python tools/run_route.py ui-real-card-1280x720 Verification/InterfacePolish/forest-card-slot.json --input Verification/InterfacePolish/card-pickup.input --timeout 90 --width 1280 --height 720 --require-build '2026-12-28 02:48:33 +01:00' --assert-regex 'Collected wizard card WCOllerton0 #57' --assert-regex 'DRV SHOT .*card-after\.png'
```

### Промежуточные прогоны и отличия от финальной сборки

Они оставлены в `Verification/Routes` как история и в таблицу финальных не
входят:

- `ui-exit-modal-a` — первый запуск на промежуточной сборке; `wait` после
  паузы не завершился из-за остановленного `Time.time`, кадр не снят;
- `ui-exit-modal-b` и `ui-quit-1024x768`, `ui-quit-1280x720`,
  `ui-quit-1920x1080` — сборка `02:45:13`, до исправления переворота текстур
  `BeanRoomTimer.DrawIcon`; на `ui-exit-modal-b` был виден исходный дефект;
- `ui-final-quit-a/b`, `ui-final-plaque-a/b` — сборка `02:46:28`, в которой
  ещё не было `HP2StarCounter` в `PickupBanner`; сама разметка модала и
  шейдер панелей уже совпадают с финальной;
- `ui-final-badges-a` — сборка `02:46:28`, поэтому в нём отсутствовал
  синтетический кадр звезды; это и привело к добавлению `HP2StarCounter`
  перед финальной сборкой.

## Ограничения проверки

- Клики мышью по «Да/Нет» в автоматическом QA-раннере не имитировались:
  проверены визуальная компоновка, текст, hover-текстура по коду и тот факт,
  что под модалом заблокированы кнопки основной страницы. «Да» вызывает тот же
  `Application.Quit`, что и прежняя кнопка.
- Для остальных собираемых предметов, кроме карточки, использован QA-показ
  `PickupBanner.Show` с реальными иконками и числами; их подбор в игровом
  процессе остаётся тем же, что был проверен ранее в
  [CardIngredientPickups](../CardIngredientPickups/summary.csv) и
  [PickupFidelity](../PickupFidelity/).
- На 4:3 (1024×768) игровая камера сама выводит 16:9-картинку с чёрными
  полосами сверху и снизу, а HUD и модал позиционируются в полном окне.
  Это поведение одинаково для 1024×768 и не влияет на расположение чисел
  относительно иконок.
- В исходном оригинале `HPMessageBox` использует шрифт и цвет `RGB(215,0,215)`;
  в порте нет оригинального рендерера шрифтов, поэтому текст набран
  системным IMGUI-шрифтом с теми же цветом, переносами и компоновкой.

## Затронутые файлы

- `Unity/Assets/Scripts/Player/CampaignPauseMenu.cs`
- `Unity/Assets/Scripts/Preview/PickupBanner.cs`
- `Unity/Assets/Scripts/Spells/PickupFlight.cs`
- `Unity/Assets/Scripts/Cutscenes/HousePointPlaques.cs`
- `Unity/Assets/Scripts/Player/Resources/Hp2PlaqueText.shader` и `.meta`
- `Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs`
- `tools/run_route.py`
- `Verification/InterfacePolish/*`, новые каталоги `Verification/Routes/ui-*`
