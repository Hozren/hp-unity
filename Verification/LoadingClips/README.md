# Анимированные экраны загрузки: 11 роликов по заклинаниям

> **Текущая сборка — `2026-12-28 19:19:11 +01:00`.** Добавлена нижняя полоса
> прогресса загрузки с процентом; см. [LoadingProgress](../LoadingProgress/README.md).
> Генератор роликов, случайный выбор клипа, локализуемая подпись с точками и
> непрерывная анимация не менялись. Описанные ниже проверки и хеши относятся к
> сборке **`2026-12-28 18:42:20 +01:00`**, на которой был проверен этот блок
> работы. Прежняя сборка `18:26:35` и прототип одного Alohomora-ролика остались
> историческими в [LoadingClip](../LoadingClip/README.md).

![Галерея запечённых роликов](gallery-poster.png)

Живой кадр установленной сборки, 1280×720 (случайно выбран `Spongify`,
подпись с тремя точками):

![Экран загрузки в игре](<../Routes/loadingclips-continuity-random-720/loading-dots-1.png>)

## Что сделано

- 3D-студия из прототипа обобщена на профили заклинаний: у каждого свой набор
  частиц, палитра, динамика, свечение и цвет подсветки Гарри. Модель,
  анимация `Cast` и камера остались общими для всех роликов.
- Генератор [bake_loading_clip.py](../../tools/bake_loading_clip.py) одной
  командой снимает и запекает **11 роликов**, делает постеры, контактный лист и
  публикует MP4/PNG в `StreamingAssets/LoadingClips`.
- [MapLoadingScreen.cs](../../Unity/Assets/Scripts/Player/MapLoadingScreen.cs)
  при каждом открытии случайно выбирает один из 11 MP4, не повторяя клип
  подряд. Затем проигрывает видео и рисует поверх него живую подпись.
- Подпись читается из `HPMenu.rus` (`Options_0058`) и локализуется штатно;
  после локализованного текста циклически добавляются `.`, `..`, `...` с шагом
  0.3 с. В самом MP4 подписи нет.
- Фиксированной выдержки экрана больше нет. Загрузка карты разбита на
  кадровые порции; `VideoPlayer` зациклен и продолжает играть, пока идёт
  фактическая сборка карты.

## Непрерывная анимация во время загрузки

В сборке `18:26:35` экран сначала ждал 1.5 с, а затем синхронный
`MapPreview.Load` блокировал главный поток на 3.5–4.1 с. В это время кадры
видео и подписи не обновлялись — визуально была пауза.

Теперь загрузка разбита на кадровые порции:

- [MapPreview.cs](../../Unity/Assets/Scripts/Preview/MapPreview.cs) выполняет
  установку подсистем как `LoadRoutine` и отдаёт управление после порций
  работы; синхронный `Load` остался обёрткой для старых вызовов;
- [MapSceneContents.cs](../../Unity/Assets/Scripts/Preview/MapSceneContents.cs)
  строит BSP, мир, коллизии, персонажей и свет по частям;
- [WorldCharacterModels.cs](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs)
  и [WorldGeometry.cs](../../Unity/Assets/Scripts/Geometry/WorldGeometry.cs)
  отдают кадр после ~18 мс работы, не дожидаясь конца всего списка;
- [MapLoadingScreen.cs](../../Unity/Assets/Scripts/Player/MapLoadingScreen.cs)
  больше не использует `ShowForMinimum`: `Run` открывает экран, продвигает
  вложенные корутины загрузки и закрывает экран только после их завершения.

На одном экране загрузки `Lumos` сняты четыре разных кадра в процессе
загрузки (ввод [loading-long.input](loading-long.input)):

![Непрерывная загрузка: четыре кадра до скрытия экрана](continuity-strip.png)

Лог этого же прогона показывает смену `dots=0 → 1 → 2 → 3 → 0` до скрытия
экрана и `Map loading clip ready`; после четвёртого снимка экран ещё открыт.

## Каталог роликов

Палитры взяты из исходных классов `*_fly` в `HPParticle.u`; это не ручные
цвета «по мотивам». У дуэльных вариантов исходная палитра совпадает с базовым
заклинанием, поэтому для них дополнительно изменены слои и динамика частиц.

| ID | Заклинание | Оригинальный fly-эффект и палитра | Ролик |
|---:|---|---|---|
| 1 | Alohomora | `Aloh_Fly`, `#FD9800 → #FFCA28` | Синее облако и красно-золотое свечение — по утверждённой правке пользователя |
| 4 | Lumos | `Lumos_fly`, `#FFED0F → #FFBF3C` | Золотые лучи и яркое ядро |
| 13 | Flipendo | `Flip_fly`, `#FE8E3D → #C9552E` | Оранжево-красное турбулентное облако |
| 19 | Diffindo | `Diffindo_Fly`, `#79FF0B → #000000` | Зелёные вытянутые «росчерки» |
| 20 | Skurge | `Skurge_fly`, `#2243FF → #7106A4` | Сине-фиолетовые пузыри и блики |
| 21 | Spongify | `Spongify_Fly`, `#8F3FC0 → #2B3E8A` | Крупные фиолетовые пузыри |
| 22 | Rictusempra | `Rictusempra_fly`, `#CF2E32 → #FF6F37` | Красно-оранжевые искры |
| 23 | Ecto | `Ecto_fly`, `#68A74E → #42A725` | Зелёные медленные капли |
| 25 | DuelRictusempra | `duelRictusempra_fly`, та же палитра | Более яркие красно-золотые лучи |
| 26 | DuelMimblewimble | `duelMimblewimble_fly`, та же сине-фиолетовая палитра | Плотные сине-фиолетовые искры |
| 27 | DuelExpelliarmus | `duelExpelliarmus_fly`, золотая палитра | Быстрые золотисто-белые полосы |

Это **11 заклинаний/вариантов, для которых в проекте есть собственный
визуальный эффект**. Остальные имена перечисления `ESpellType` без реализации
не выдумывались. `SwordFire` — огонь меча, а не отдельное заклинание, поэтому
своего ролика у него нет.

## Как устроен генератор

Исходник сцены — [LoadingClipCapture.cs](../../Unity/Assets/Scripts/Player/LoadingClipCapture.cs).
В нём теперь есть каталог `SpellProfiles` и общий `CreateSpellField`:

- Гарри: `skharryMesh`, штатная костяная анимация `Cast` на `bip01 Spine1`;
- эмиттеры привязаны к реальной точке палочки `TryWandTip`;
- три слоя частиц на ролик (основной поток, блики/искры и ядро) плюс отдельное
  свечение у палочки;
- стили `Cloud`, `Light`, `Streaks`, `Bubbles`, `Sparks`, `Globs` дают разную
  форму эффекта, а палитра и параметры берутся из профиля;
- **ни в одном ролике не рисуется значок, глиф или ключ заклинания**. У
  Alohomora, как и в прототипе, остались только мягкое красно-золотое свечение
  и синее облако.

Полный бейк из `hp2_campaign`:

```powershell
python tools\bake_loading_clip.py
```

Скрипт для каждого заклинания:

1. запускает capture-плеер с `--clip-spell <Имя>`;
2. снимает 6.5 с при 30 fps (195 кадров) после прогрева 2.5 с;
3. оставляет 180 кадров (6 с) и смешивает первые 15 кадров с хвостом для
   бесшовного цикла;
4. кодирует `loading-clip.webm` (VP9) и `loading-clip.mp4` (H.264), делает
   `loading-poster.png` с локализованной подписью;
5. копирует MP4 и PNG-постер в `Unity/Assets/StreamingAssets/LoadingClips`;
6. пересобирает общий `gallery-poster.png`.

Получается структура:

```text
Verification/LoadingClips/
  01-Alohomora/
    loading-clip.mp4
    loading-clip.webm
    loading-poster.png
    render.log
  04-Lumos/
  ...
  27-DuelExpelliarmus/
  gallery-poster.png
  caption-overlay.png
  summary.csv
  README.md
```

Полезные режимы:

- `--spell Lumos` — пересобрать только один ролик (например, после правки его
  профиля);
- `--gif` — дополнительно сделать GIF-превью с подписью;
- `--keep-frames` — сохранить сырые и склеенные кадры;
- `--runtime-only` — не пересобирать ролики, только обновить публикацию
  существующих MP4/постеров в `StreamingAssets`;
- `--no-runtime` — не трогать `StreamingAssets`.

Чтобы изменить модель, анимацию или добавить заклинание:

1. поправить профиль/сцену в `LoadingClipCapture.cs` (для нового заклинания —
   также добавить запись в `SPELLS` в `bake_loading_clip.py`);
2. пересобрать capture-плеер;
3. заново выполнить `python tools\bake_loading_clip.py`.

Ассеты `GameData/System/HPModels.u` и `hgame.u` читаются при каждом запуске
сцены. Для нового заклинания сцена сама подхватит новую модель, если в
`LoadingClipCapture.cs` обновлены имя анимации/точки испускания. Ручная правка
готовых кадров не требуется.

Команда пересборки capture-плеера (staging-путь, используемый генератором по
умолчанию):

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe' `
  -batchmode -quit -projectPath 'D:\repos\hp_claude\hp2_campaign\Unity' `
  -executeMethod Hp2.Player.Editor.CampaignBuild.Windows `
  -campaignBuildPath 'D:\repos\hp_claude\hp2_campaign\Builds\Staging\LoadingClip\Campaign.exe' `
  -logFile 'D:\repos\hp_claude\hp2_campaign\Verification\LoadingClips\build.log'
```

Для видео-плеера в `Unity/Packages/manifest.json` добавлен встроенный модуль
`com.unity.modules.video`.

## Экран загрузки

[MapLoadingScreen.cs](../../Unity/Assets/Scripts/Player/MapLoadingScreen.cs):

- `Run` открывает экран, выполняет переданную корутину загрузки по кадрам и
  закрывает экран после её завершения; отдельной выдержки или таймера
  окончания нет;
- при инициализации находит `*.mp4` в `StreamingAssets/LoadingClips`;
- при каждом начале показа выбирает случайный индекс, по возможности не
  повторяя предыдущий;
- сразу рисует постер выбранного заклинания как fallback, а когда `VideoPlayer`
  готов — плавно переключает на воспроизводимый MP4; при ошибке подготовки
  остаётся постер, а при отсутствии всех клипов — исходная статичная
  `FELoadingScreen`;
- проигрывает видео в `RenderTexture` с сохранением 16:9 (на 4:3 получаются
  чёрные поля сверху и снизу), `isLooping = true`: 6-секундный ролик повторяется
  столько раз, сколько длится загрузка;
- рисует поверх кадра подпись `caption + точка(и)`; текст берётся из
  `HPMenu.rus` (`Options_0058`), точки — `""`, `"."`, `".."`, `"..."` с шагом
  0.3 с по `Time.unscaledTime`;
- на WebGL клипы не сканируются, остаётся статичный fallback: `VideoPlayer`
  там не используется;
- для автоматических проверок можно принудительно выбрать клип:
  `--loading-clip Lumos` (имя, ID или имя файла). Без этого параметра работает
  случайный выбор.

В журнал пишутся выбранный файл, готовность видео и смена числа точек:

```text
Map loading clips: 11 available
Map loading screen shown
Map loading clip 04-Lumos
Map loading caption dots=0
Map loading clip ready 04-Lumos
```

## Сборка и результаты

Установленная Windows-сборка: **`2026-12-28 18:42:20 +01:00`**,
[Builds/Windows/Campaign.exe](../../Builds/Windows/Campaign.exe).

- `Campaign.exe` — SHA-256
  `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Campaign_Data/Managed/Assembly-CSharp.dll` — SHA-256
  `B42E687D69F78052615BA975B2DABB6F020DA439A35861B06C8A8F47E9308373`.
- `Campaign_Data/resources.assets` — SHA-256
  `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
- Журнал сборки: [windows-build.log](windows-build.log).
- В `Campaign_Data/StreamingAssets/LoadingClips` упакованы 11 MP4 и 11 PNG
  (постеры). Общий размер MP4 — 14 218 964 байт.

Capture-плеер, которым пользуется генератор по умолчанию:

- путь `Builds/Staging/LoadingClip/Campaign.exe`;
- метка **`2026-12-28 18:43:53 +01:00`**;
- `Assembly-CSharp.dll` — тот же SHA-256
  `B42E687D69F78052615BA975B2DABB6F020DA439A35861B06C8A8F47E9308373`;
- журнал: [build.log](build.log).

Полный бейк 11 роликов был выполнен на промежуточной staging-сборке
`18:21:05`. Сцена захвата и её параметры после этого не менялись; более
поздние правки касались обычной загрузки карты и QA-обвязки.

Состав и хеши текущего бейка — [summary.csv](summary.csv). Каждый MP4 и WebM
проверен `ffprobe`: 1280×720, 30 fps, длительность 6.0 с; MP4 — H.264,
180 кадров, WebM — VP9. Постеры и `gallery-poster.png` получены из этих же
роликов.

## Проверка

Все финальные прогоны выполнены на установленной сборке
`2026-12-28 18:42:20 +01:00`, каждый включал старт слота (`--load-slot 6`) и
переход `Entryhall_hub → Grandstaircase_hub`. Итог — код 0, все проверяемые
строки журнала найдены.

| Прогон | Ввод | Разрешение | Выбранный ролик | Результат |
|---|---|---|---|---|
| [loadingclips-continuity-lumos-720](../Routes/loadingclips-continuity-lumos-720/player.log) | [loading-long.input](loading-long.input) | 1280×720 | `Lumos`, принудительно | `ready`, `dots=3`; четыре снимка до скрытия экрана, [серия кадров](continuity-strip.png) |
| [loadingclips-continuity-random-720](../Routes/loadingclips-continuity-random-720/player.log) | [loading-dots.input](loading-dots.input) | 1280×720 | случайно: на старте `Ecto`, на переходе `Spongify` | `ready`, `dots=3`; [живой кадр](../Routes/loadingclips-continuity-random-720/loading-dots-1.png) |
| [loadingclips-continuity-expelliarmus-1080](../Routes/loadingclips-continuity-expelliarmus-1080/player.log) | [loading-dots.input](loading-dots.input) | 1920×1080 | `DuelExpelliarmus`, принудительно | `ready`, `dots=3`; [кадр 1080p](../Routes/loadingclips-continuity-expelliarmus-1080/loading-dots-2.png) |
| [loadingclips-continuity-diffindo-1024x768](../Routes/loadingclips-continuity-diffindo-1024x768/player.log) | [loading-dots.input](loading-dots.input) | 1024×768 | `Diffindo`, принудительно | `ready`, `dots=3`; [4:3 с чёрными полями](../Routes/loadingclips-continuity-diffindo-1024x768/loading-dots-2.png) |

В прогоне `Lumos` четыре снимка `loading-progress-0…3` сделаны ещё до
`Map loading screen hidden`: на них видно, что облако, Гарри и подпись
продолжают меняться на всём протяжении загрузки, а не только в первые 1.5 с.
Пятый снимок этого ввода (`loading-progress-4`) сделан уже после скрытия
экрана и относится к загруженной карте.

Разные состояния подписи в одном прогоне (в кадре видны 2, 3, 0 и снова
2 точки; лог подтверждает полный цикл 0→1→2→3→0):

![Точки: разные состояния подписи](dots-cycle.png)

Случайный прогон без `--loading-clip` выбрал два разных заклинания подряд —
защита от немедленного повтора работает. Прежние прогоны `loadingclips-final-*`
на сборке `18:26:35` были выполнены до удаления фиксированной выдержки и
остаются историческими; итоговые — четыре прогона выше на сборке `18:42:20`.

## Ограничения

- WebGL-сборка не проверялась; в ней остаётся статичная `FELoadingScreen`.
  Случайный анимированный клип сейчас работает только через `VideoPlayer` в
  Windows-сборке. Для WebGL понадобится отдельный атлас/секвенция кадров.
- В MP4/WebM нет звука и встроенной подписи: подпись рисуется в реальном
  времени, а на постере она уже припечена.
- Фиксированной выдержки нет: экран закрывается по фактическому окончанию
  загрузки. Работа разбита на порции примерно по 18 мс; это может немного
  увеличивать время загрузки относительно синхронной версии, зато видео и
  подпись продолжают обновляться.
- Проверены 1280×720, 1920×1080 и 1024×768. 1440p, ultrawide и WebGL не
  проверялись.
- Пайплайн воспроизводимо пересобирает ролик, но SHA-256 видеоконтейнеров —
  идентификатор конкретного бейка: как и в прототипе, симуляция частиц может
  давать небольшие различия между запусками. Для сравнения версий смотреть на
  постеры, длительность, число кадров и визуальный результат.
- `/` в именах заклинаний не используется; имена файлов стабильны и служат
  ключом для принудительного выбора `--loading-clip`.
