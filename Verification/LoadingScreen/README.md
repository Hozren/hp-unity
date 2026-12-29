# Оригинальный экран загрузки HP2 PC и его восстановление в Unity

> **Текущая сборка — `2026-12-28 19:19:11 +01:00`.** Поверх статичной
> `FELoadingScreen` подключены 11 анимированных роликов по заклинаниям,
> случайный выбор и локализуемая подпись с точками; статичная версия осталась
> fallback и используется на WebGL. Внизу экрана показывается полоса прогресса
> с процентом ([LoadingProgress](../LoadingProgress/README.md)). Фиксированной выдержки экрана нет:
> загрузка карты идёт по кадрам, поэтому ролик и подпись продолжают
> обновляться до её завершения. См. [LoadingClips](../LoadingClips/README.md).
>
> **Этап статичной версии — `2026-12-28 17:51:42 +01:00`.** Экран загрузки
> реализован и проверен на `17:41:00`; в `17:51:42` добавлены UI-HD-изменения
> меню/настроек/фолианта и полные гербы ([UiUpscale](../UiUpscale/README.md)).
> На итоговой сборке экран загрузки повторно проверен регрессом
> `ui4-loading-regression-1080`: `Map loading screen shown → hidden → shown`,
> `DRV LOADING visible`, `DRV MAP Grandstaircase_hub`, ошибок 0.

Проверено по локальной установке `hp2_orig` (движок UE2, `hgame.u` версии 115).
Первый раздел фиксирует найденный оригинал, ниже — реализация и проверка
экрана в Windows-сборке кампании.

## Что найдено в оригинале

- В `hp2_orig/System/hgame.u` есть текстура **`FELoadingScreen`** (экспорт 15077,
  `Texture`, внешний пакет `LoadingScreen`, палитра `Palette1787`).
  Её размер — **1024×1024**, она полностью непрозрачная, с чёрным фоном.
- В классе `baseConsole` переменная `LoadingBackground` по умолчанию ссылается
  на эту текстуру (`LoadingBackground` → `FELoadingScreen`). Именно она
  рисуется в ветке `LEVACT_Loading` функции отрисовки консоли:
  `C.DrawIcon(LoadingBackground, fScaleFactor)`.
- В том же скрипте остались закомментированные импорты старых
  `FELoadingBackground1…6`; в установленной версии используется один файл
  `Textures\LoadingScreen\LoadingScreen.png`, импортированный как
  `FELoadingScreen`. Кадры `1…6` в итоговой ветке не участвуют.
- Подпись задаётся `Localize("all","Options_0058","HPMenu")`. В
  `hp2_orig/System/HPMenu.rus` это **«Загрузка игры»**.
- Шрифт подписи для русского языка — `HugeInkFont`
  (`TrueTypeFontFactory`, Times New Roman, Height=24); в скрипте цвет подписи
  остаётся белым. Подпись рисуется поверх чёрного экрана и текстуры.

## Как оригинал собирает кадр

Из `baseConsole` (JScript-подобный UnrealScript, переменные `FrameX=W`,
`FrameY=H`):

```text
HScale       = (4/3) / (W/H)
fScaleFactor = (W/640) * HScale          (= H/480)
x0           = W/2 - (W/2)*HScale
```

1. Экран заливается чёрным (`BlackBG`).
2. `FELoadingScreen` рисуется из точки `(x0, 0)` в масштабе `fScaleFactor`,
   то есть с размером `1024*fScaleFactor` по обеим осям.
3. Подпись «Загрузка игры» центрируется по
   `x = W/2 - (W/2 - W/4)*HScale`, `y = H/4.5`.

Для 640×480 это масштаб 1.0 и позиция текстуры `(0,0)`; для 1920×1080 —
масштаб 2.25 и позиция `(240,0)`. В широком окне справа остаётся чёрное поле,
а подпись находится левее центра, над синим шлейфом заклинания.

## Реализация в Unity

- Добавлен [MapLoadingScreen.cs](../../Unity/Assets/Scripts/Player/MapLoadingScreen.cs):
  при старте он читает `FELoadingScreen` прямо из `GameData/System/hgame.u`
  через `SurfaceTextures`/`BeanRoomTimer.ReadIcon(masked: false)`, а подпись —
  из `GameData/System/HPMenu.rus` (`Options_0058`, fallback «Загрузка игры»).
- `OnGUI` рисует полноэкранный чёрный фон, оригинальную текстуру через
  `BeanRoomTimer.DrawIcon` (с учётом верхней строки Unreal) и подпись по
  формулам `baseConsole`. На Windows используется динамический Times New Roman
  24, на WebGL — шрифт `GUI.skin` (собранный кириллический Noto Sans).
- `MapLoadingScreen.ShowForMinimum()` сначала даёт Unity отрисовать кадр
  загрузки, выдерживает не менее 0.25 с реального времени и только потом
  запускает синхронную загрузку карты. На время показа `MapLoadingScreen.Active`
  блокирует движение, заклинания, паузу, F1-отладку и повторные триггеры
  перехода.
- Точки входа:
  - `CampaignPlayer.StartSlot` — «Новая игра» из главного меню;
  - `CampaignPlayer.LoadSlotFromMenu` — «Загрузить игру» из меню;
  - `CampaignPlayer.LoadSlotAtStartup` — запуск с `--load-slot`;
  - `MapPreview.TravelAfterLoadingScreen` — переходы между картами через
    `TriggerChangeLevel`/`SendTrigger`.

  Прямые отладочные запуски `--map` и `--new-game` оставлены синхронными, чтобы
  не менять поведение существующих capture-проверок.

## Файлы

- [original-FELoadingScreen.png](original-FELoadingScreen.png) — точная
  извлечённая текстура 1024×1024, SHA-256
  `4FB11B27E44B6BE389B82DACEB83A31F4292C117D91A13E3841F5D6B30C920C4`.
- [original-loading-640x480.png](original-loading-640x480.png) — реконструкция
  кадра 4:3 по приведённым формулам.
- [original-loading-1280x720.png](original-loading-1280x720.png) — реконструкция
  16:9.
- [original-loading-1920x1080.png](original-loading-1920x1080.png) —
  реконструкция 16:9 Full HD.

Реконструкции сделаны из оригинальной текстуры и формул `baseConsole`;
шрифт подписи — Times New Roman 24 с масштабированием, как у `HugeInkFont`.
Реконструкции в этом разделе — не живой кадр оригинальной игры; живые кадры
уже реализованного экрана в Unity приведены ниже.

## Команда извлечения

Текстура декодирована тем же `SurfaceTextures` из проекта, что читает
оригинальные пакеты:

```text
dotnet run --project hp2_campaign/tools/LoadingExtract -- \
  hp2_orig/System/hgame.u FELoadingScreen
```

Временный инструмент `tools/LoadingExtract` после извлечения удалён.

## Проверка в Windows-сборке

Историческая проверенная сборка этапа: **`2026-12-28 17:41:00 +01:00`**, установлена в
`Builds/Windows/Campaign.exe`. Из-за запущенной игры сборка была сделана в
`Builds/Staging/LoadingScreen/Campaign.exe`, затем проверенные
`Campaign_Data/Managed/Assembly-CSharp.dll`, `build-time.txt` и `boot.config`
синхронизированы с постоянным путём; `Campaign.exe` побитово совпадает
(SHA-256 ниже). После синхронизации сценарии повторены уже на постоянном
`Builds/Windows/Campaign.exe`.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Assembly-CSharp.dll` — SHA-256 `70AD60E20C31AF27B408A7F069954B6F5CAA5DB4CF62878A41E2329E9295EFF1`.
- Сводка финальных прогонов: [summary.csv](summary.csv).
- Сборка выполнена через `Hp2.Player.Editor.CampaignBuild.Windows` с
  `-campaignBuildPath Builds/Staging/LoadingScreen/Campaign.exe`
  ([журнал](build.log)); установленная метка в постоянной сборке —
  [build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).

Сценарий перехода: слот `Entryhall_hub` (`GState020`, слой
`Verification/InterfacePolish/entryhall-points-slot.json`) →
`trigger ChangeLevelGStaircase` → `Grandstaircase_hub`.

| Разрешение | Прогон | Результат |
|---|---|---|
| 960×540 | [loading-final-960x540-a](../Routes/loading-final-960x540-a/player.log) | код 0; `Map loading screen shown`, `DRV LOADING visible`, `DRV MAP Grandstaircase_hub`; [кадр загрузки](../Routes/loading-final-960x540-a/loading-screen.png) · [после загрузки](../Routes/loading-final-960x540-a/after-loading.png) |
| 1024×768 | [loading-final-1024x768](../Routes/loading-final-1024x768/player.log) | код 0; повтор сценария в 4:3; [кадр загрузки](../Routes/loading-final-1024x768/loading-screen.png) |
| 1280×720 | [loading-final-1280x720](../Routes/loading-final-1280x720/player.log) | код 0; [кадр загрузки](../Routes/loading-final-1280x720/loading-screen.png) |
| 1920×1080 | [loading-final-1920x1080](../Routes/loading-final-1920x1080/player.log) | код 0; [кадр загрузки](../Routes/loading-final-1920x1080/loading-screen.png) |

Загрузка слота при старте (`--load-slot 6`):

- [loading-final-startup](../Routes/loading-final-startup/player.log): код 0;
  в журнале `Map loading screen shown` → `Loaded campaign slot 6` →
  `Map loading screen hidden`, затем `DRV READY`. Ранее тот же путь дважды
  проверен на staging-сборке:
  [loading-startup-a](../Routes/loading-startup-a/player.log) и
  [loading-startup-b](../Routes/loading-startup-b/player.log).
- Контроль существующего меню паузы после перехода на асинхронный старт:
  [loading-regression-quit-final](../Routes/loading-regression-quit-final/player.log) —
  код 0 на установленной сборке, модал выхода отрисован.

Команды воспроизведения:

```powershell
python hp2_campaign/tools/run_route.py loading-final-1920x1080 `
  hp2_campaign/Verification/InterfacePolish/entryhall-points-slot.json `
  --input hp2_campaign/Verification/LoadingScreen/loading-test.input `
  --width 1920 --height 1080 --timeout 90 `
  --require-build '2026-12-28 17:41:00 +01:00' `
  --assert-regex 'DRV LOADING visible' --assert-regex 'DRV MAP Grandstaircase_hub'
```

Первые прогоны `loading-screen-*` (включая пять разрешений) и
`loading-screen-a` выполнены на staging-копии до синхронизации постоянного
пути; они остаются историческими, итоговые ссылки выше — уже на постоянной
сборке.

Для этапа статичной версии показ был статическим (как и оригинальная
текстура), минимальная выдержка 0.25 с добавлена намеренно, чтобы кадр
гарантированно успел отрисоваться. В текущей сборке `19:19:11` показ
анимированный и без фиксированной выдержки: загрузка разбита на кадровые
порции, экран закрывается по её завершении, а внизу рисуется полоса прогресса
([LoadingProgress](../LoadingProgress/README.md)); подробности и ограничения —
в [LoadingClips](../LoadingClips/README.md). Живой запуск оригинала и
сравнение пикселей с ним не делались. Wide-разрешения и 1024×768 проверены на
переходах, 1440p окно не проверялось.
