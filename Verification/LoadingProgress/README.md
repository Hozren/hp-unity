# Индикатор прогресса загрузки: Windows и WebGL

> **Актуальная сборка — `2026-12-28 19:19:11 +01:00`.** Внизу экрана загрузки
> появилась полоса прогресса с числовым процентом. Она работает и во время
> загрузки карты в Windows-сборке, и на старте WebGL при загрузке и распаковке
> частей игры.

![Прогресс загрузки карты в Windows](progress-strip.png)

![Загрузка частей игры в WebGL](web-progress-strip.png)

## Референс из Prisoner of Azkaban

Проверена установленная версия в
`D:\R.G. Catalyst\Harry Potter and the Prisoner of Azkaban`.

- `Movies\LoadLevel.bik` — Bink-ролик **128×128**, **50 кадров**, длительность
  **1.67 с** (около 30 fps). В кадре на пергаменте вращаются песочные часы с
  надписями. `Textures\HP3_LoadLevel.utx` содержит `MovieTexture
  LoadLevelMovie`, `Shader LoadLevelS` и `ConstantColor illuminate`: загрузочный
  экран использует закольцованную анимацию, а **не процент выполнения**.

  ![Кадры LoadLevel.bik из Prisoner of Azkaban](reference-poa-hourglass.png)

- `Textures\UDNLevelLoadingTex.utx` — стандартный набор Unreal для полосы
  загрузки: `Background` (256×256, синий градиент с белой прорезью-маской),
  `ProgressBar` (256×256), `TexPanner BarMover` (`PanRate = 1`) и
  `Combiner LoadingBar`. Комбайнер смешивает движущуюся текстуру с фоном по
  маске, то есть заливка полосы анимирована сдвигом UV. Числового процента
  здесь тоже нет.

  ![Текстуры полосы из UDNLevelLoadingTex](reference-udn-bar.png)

Итог по референсу: в PoA найден красивый закольцованный индикатор-часовые
часы, а в стандартном пакете Unreal — полоса с движущейся заливкой. Для нашей
версии я взял **саму идею нижней полосы**, но добавил явный процент, как
просил пользователь. Текстуры и ролик из PoA в игру не копировались — это
только референс.

## Что добавлено

- В [MapLoadingScreen.cs](../../Unity/Assets/Scripts/Player/MapLoadingScreen.cs)
  добавлен API `SetProgress(float value, string status = null)`: значение
  ограничивается `0…1`, показ сглаживается в `Update`, при завершении
  выставляется 100%.
- Внизу экрана рисуется:
  - тёмная дорожка с золотистой рамкой;
  - золотистая заливка на ширину процента;
  - процент справа над полосой (`6%`, `13%`, …);
  - необязательная строка этапа слева (используется при загрузке WebGL).
- `MapLoadingScreen.Run` выставляет 100% и показывает финальный кадр перед
  скрытием экрана. При ошибке загрузки 100% не рисуется, экран закрывается.
- Полоса не является отдельным таймером: проценты приходят из реальных этапов
  загрузки карты и WebGL-архивов. Внутри этапов прогресс обновляется по мере
  обработки мирового меша и списка персонажей.

## Как считается прогресс карты

Для Windows-загрузки карты веса этапов подобраны по замерам времени сборки
сцены. Это не байтовый прогресс, но он двигается по мере реальной работы.

| Этап | Диапазон |
|---|---:|
| BSP, материалы, свет, подготовка сцены | 0–6% |
| Мировой меш (`WorldGeometry.LoadRoutine`) | 6–21% |
| Коллизия и блокеры | 21–23% |
| Муверы | 23–28% |
| Игрок и камера | 28–30% |
| Персонажи (`WorldCharacterModels.Create`) | 30–66% |
| Мировые источники света | 66–68% |
| Основные подсистемы карты | 68–79% |
| Игровые подсистемы | 79–86% |
| Финальная сборка и переключение карты | 86–100% |

Прогресс мира и персонажей передаётся колбэками:

- [WorldGeometry.cs](../../Unity/Assets/Scripts/Geometry/WorldGeometry.cs) —
  `progress` вызывается при каждом кадровом срезе обработки узлов и в конце;
- [WorldCharacterModels.cs](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs) —
  аналогично по списку акторов;
- [MapSceneContents.cs](../../Unity/Assets/Scripts/Preview/MapSceneContents.cs) —
  переводит локальные доли в общие проценты;
- [MapPreview.cs](../../Unity/Assets/Scripts/Preview/MapPreview.cs) — проценты
  подсистем и финального переключения.

На финальной Windows-сборке один экран загрузки `Lumos` (ввод
[loading-long.input](../LoadingClips/loading-long.input)) прошёл через
**6% → 13% → 23% → 44%** на снимках 0.4, 1.3, 2.2 и 3.1 с; после этого он
продолжил загрузку и был скрыт по завершении.

## WebGL: загрузка частей игры

Раньше [CampaignPlayer.cs](../../Unity/Assets/Scripts/Player/CampaignPlayer.cs)
на старте WebGL показывал только строку «Загрузка данных игры…» и счётчик
архивов. Теперь тот же `MapLoadingScreen` устанавливается до распаковки данных
и ведёт `LoadWebData` через `MapLoadingScreen.Run`.

- `archives.txt` читается из `Application.streamingAssetsPath +
  "/CampaignData"` (в сборке это `StreamingAssets/CampaignData`).
- Для каждого архива:
  - скачивание — до 30% доли этого архива; используется
    `UnityWebRequest.downloadProgress`;
  - распаковка — оставшиеся 70%; данные читаются и пишутся блоками по 64 КБ,
    управление отдаётся примерно каждые 18 мс;
  - итоговая доля: `(i + локальная_доля) / archives.Length`;
  - слева показывается `Данные игры i/N`, справа — общий процент.
- После распаковки `Initialize` переиспользует тот же экран загрузки и
  перечитывает из `HPMenu.rus`/`hgame.u` настоящую подпись и фон.
- При загрузке карты в WebGL используется та же полоса; видеофон остаётся
  статичной `FELoadingScreen`, поскольку `VideoPlayer` в WebGL не используется.

В тестовой сборке было **26 архивов**. На снимках из headless Chrome видны
**6% (2/26), 30% (8/26), 55% (15/26), 95% (25/26)**; после 100% экран
скрылся и запустилось меню. Консоль WebGL подтверждает полный цикл
`Map loading screen shown → dots → hidden`.

## Сборка и проверка

Установленная Windows-сборка: **`2026-12-28 19:19:11 +01:00`**,
[Builds/Windows/Campaign.exe](../../Builds/Windows/Campaign.exe).

- `Campaign.exe` — SHA-256
  `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Campaign_Data/Managed/Assembly-CSharp.dll` — SHA-256
  `63C0055E920E8CA534516AC2D307A4B9A8A11DD0F3F43A2CD692F292D9FA487B`.
- `Campaign_Data/resources.assets` — SHA-256
  `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
- Журнал сборки: [windows-build.log](windows-build.log).
- В `StreamingAssets/LoadingClips` по-прежнему 11 MP4 и 11 PNG.

WebGL-сборка (staging, не установлена в постоянный путь):

- каталог: [Builds/Staging/WebProgress/Campaign](../../Builds/Staging/WebProgress/Campaign);
- собрана через `Hp2.Player.Editor.CampaignBuild.Web`, журнал:
  [web-build.log](web-build.log);
- в `StreamingAssets/CampaignData` лежат 26 архивов и `archives.txt`;
- проверялась через локальный HTTP-сервер в headless Chrome; полный staging
  содержит HD-текстуры и занимает около 1.54 ГБ, поэтому это **не релизный
  пакет** для GitHub Pages. Штатная упаковка `tools/package_campaign.py web`
  остановилась на защите лимита 1 ГБ уже после создания 26 архивов; для
  браузерной проверки использовались эти архивы.

### Финальные прогоны Windows

Все четыре прогона выполнены на установленной сборке
`2026-12-28 19:19:11 +01:00`, включили загрузку слота при старте и переход
`Entryhall_hub → Grandstaircase_hub`.

| Прогон | Разрешение | Ролик | Результат |
|---|---|---|---|
| [loadingprogress-final-lumos-720](../Routes/loadingprogress-final-lumos-720/player.log) | 1280×720 | `Lumos`, принудительно | код 0; 4 снимка до скрытия с 6/13/23/44%; [серия](progress-strip.png) |
| [loadingprogress-final-random-720](../Routes/loadingprogress-final-random-720/player.log) | 1280×720 | случайно: `Flipendo` на старте, `Lumos` на переходе | код 0; `ready`, `dots=3` |
| [loadingprogress-final-expelliarmus-1080](../Routes/loadingprogress-final-expelliarmus-1080/player.log) | 1920×1080 | `DuelExpelliarmus`, принудительно | код 0; `ready`, `dots=3`; [кадр](../Routes/loadingprogress-final-expelliarmus-1080/loading-dots-2.png) |
| [loadingprogress-final-diffindo-1024x768](../Routes/loadingprogress-final-diffindo-1024x768/player.log) | 1024×768 | `Diffindo`, принудительно | код 0; `ready`, `dots=3`; [4:3](../Routes/loadingprogress-final-diffindo-1024x768/loading-dots-2.png) |

### WebGL-проверка

- Сборка открыта в headless Chrome с `--use-angle=swiftshader`;
- зафиксировано 26 архивов, прогресс 6/30/55/95% на четырёх снимках;
- после 100% `Map loading screen hidden`, запустилась музыка главного меню;
- сырые снимки: [web-load-05.png](web-load-05.png),
  [web-load-07.png](web-load-07.png), [web-load-09.png](web-load-09.png),
  [web-load-12.png](web-load-12.png);
- консольные сообщения WebGL показывают `Map loading screen shown`, смену
  `dots` и `Map loading screen hidden`. Полная сводка — в
  `Verification/LoadingProgress/` и `web-build.log`. Headless-проверка
  подтверждает загрузку и UI, но не заменяет проверку на реальном GPU/устройстве.

## Ограничения

- Проценты — **взвешенная оценка этапов**, а не точный объём прочитанных байт.
  Возможны скачки на границах этапов; плавность обеспечивает визуальное
  сглаживание, но не меняет фактическую оценку.
- На WebGL статус `Данные игры i/N` пока жёстко записан по-русски. Подпись
  `Options_0058` уже локализуется; строку статуса нужно перевести отдельно.
- В WebGL по-прежнему показывается статичная `FELoadingScreen`; видеофон
  доступен только в Windows-сборке.
- Стиль полосы пока минимальный: прямоугольная дорожка, золотая заливка,
  процент над правым краем. Это прототип; форму, свечение и текстуры можно
  подправить позже.
- Проверены 1280×720, 1920×1080 и 1024×768. 1440p, ultrawide, мобильные
  браузеры и реальные GPU WebGL не проверялись.
- Локальная WebGL staging-сборка содержит HD-текстуры и весит около 1.54 ГБ;
  она не предназначена для публикации как GitHub Pages-пакет.
- В прежнем отчёте [LoadingClips](../LoadingClips/README.md) описана сборка
  `18:42:20` с непрерывной анимацией; текущая сборка `19:19:11` добавляет
  поверх неё только индикатор прогресса. Проверки загрузки карты и WebGL
  относятся к текущей сборке.
