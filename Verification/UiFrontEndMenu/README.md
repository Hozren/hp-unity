# Главное меню, экран сохранений и рамка карточки слота

> **Актуальный вид.** В сборке `2026-12-29 18:58:16 +01:00` кнопки FrontEnd снова готовые оригинальные (`Resources/FrontEnd/buttonUp.png`, `buttonDown.png`), а подсветка фокуса и наведения — `MagicFocus` по силуэту иконки или внешнему краю кнопки (см. [UiVisualPass](../UiVisualPass/README.md)). Кадры этого отчёта сняты на сборке `14:36:29` и сохранены как история проверки меню, рамок слотов и подгонки подписей; логика навигации не менялась.

## Что изменено и зачем

Главное меню и страницы «Новая игра» / «Загрузить игру» до этого раунда не проверялись в UI-прогонах: `run_route.py` всегда запускал игру с `--load-slot`, а QA-драйвер ждал `MapPreview`. В этом раунде:

1. **Добавлен opt-in режим меню для QA.** `HerbWalkQA` при `HERB_QA_MENU=1` и отсутствии карты обрабатывает только `wait`, `shot`, `stop` и `frontkey`; в обычных игровых маршрутах этот путь выключен. `CampaignFrontEnd` получил `QaKey`/`QaFocus`/`QaPage`: присланная клавиша попадает в ту же переменную `key`, что и настоящее нажатие в `Draw`, и проходит обычный `Navigate`. Новый раннер [tools/run_menu_route.py](../../tools/run_menu_route.py) запускает плеер без `--load-slot`, изолирует сохранения через `HP2_CAMPAIGN_SAVE_DIR`, умеет подкладывать тестовые слоты (`--seed-slot N=PATH`) и сохраняет журнал/кадры/`route.input` в `Verification/Routes/<имя>`.
2. **Рамка карточки сохранения перерисована.** `buttonThumbUp` (и неиспользуемый сейчас `buttonThumbDown`) были AI-апскейлом 124×94 → 496×376, растянутым в карточку 168×153; на 1080p шумный каменный орнамент выглядел грубо. Новые ассеты — геометрическая рамка **672×612** (4× от 168×153): бирюзовый каменный бортик, повторяющиеся тёмные зубцы фриза, боковые заклёпки, угловые блоки и тонкая тёплая внутренняя линия. Внутренняя область в игре перекрывается кадром превью и инфо-полосой, поэтому виден именно бортик. Генератор — [repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py), добавлена `paint_slot_frame`, контактный лист обновлён.
3. **Исправлен наезд названия локации на дату.** В карточках сохранений длинные локации («Парадная лестница», «Вестибюль Хогвартса») переносились на две строки внутри 33-пиксельной плашки и перекрывались с датой. Теперь `slotLocationLabel` не переносит текст (`wordWrap = false`, `clipping = Clip`), а `LocationLabel` подбирает кегль от 15 до 11 по `CalcSize` так, чтобы название поместилось в одну строку. Это применено к карточкам слотов и к плашке последнего сохранения на главной странице (там ширина 342, запас больше).

Затронутые файлы:

- [CampaignFrontEnd.cs](../../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs) — `QaKey`, `QaFocus`, `QaPage`, ветка QA-клавиши в `Draw`; `slotLocationLabel`, `LocationLabel`, вызовы для последнего сохранения и карточек.
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) — `MenuTick` и opt-in режим `HERB_QA_MENU=1`, команда `frontkey <Key> [shift]`.
- [tools/run_menu_route.py](../../tools/run_menu_route.py) — новый раннер меню.
- [tools/repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py) — `paint_slot_frame`, `buttonThumbUp`/`buttonThumbDown`, обновлённый контактный лист [control-assets-preview.png](../UiControls/control-assets-preview.png).
- `Unity/Assets/StreamingAssets/UIHD/FrontEnd/buttonThumbUp.png`, `buttonThumbDown.png` — новые ассеты 672×612.
- [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv) — строки `buttonThumbUp`/`buttonThumbDown` переведены в `redraw`, `source_canvas 168x153`, `output_canvas 672x612`, `factor 4`; на момент этой сборки было 9 `redraw`; сейчас 14 `redraw`, 73 `ai4`, 7 `native`, 2 `lanczos4`, всего 96 (кнопки `buttonUp`/`buttonDown`/`buttonHover` из UIHD удалены, заглушки фолианта откачены к Lanczos).
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — якоря `FE` восстановлены по содержимому после вставок QA и `LocationLabel` (61 строка), обновлены описания строк слотов и новостные примечания; количество позиций не менялось.

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 14:36:29 +01:00**.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `BA3D6BE4CF4471BB7F1EFE7A33612619204D85F7666202348C9E61B9BEF6CE42`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал финальной сборки: [build-3.log](build-3.log). Ошибок компиляции и исключений сборки нет.

История: [build.log](build.log) — сборка `14:33:47` с QA-режимом меню (DLL `64F7B522…`); [build-2.log](build-2.log) — сборка `14:35:16` с новыми рамками (DLL тот же, правка ассетная); [build-3.log](build-3.log) — `14:36:29` с подгонкой названий локаций. Старые кадры `ui-frontend-empty-1080` и `ui-frontend-filled-1080` сохранены как история до перерисовки рамок и исправления наезда.

## Проверка

Маршруты:

- [main-empty.input](main-empty.input) — главная без сохранений → «Новая игра» → вправо по пустым слотам → назад → «Загрузить игру» без сохранений → назад.
- [main-filled.input](main-filled.input) — главная с двумя сохранениями (слоты 1 и 2) → «Новая игра» с занятыми и свободными слотами → назад → «Загрузить игру» → выбор слота 2 стрелкой → назад → «Настройки» из меню → «Назад».

Тестовые слоты для заполненного профиля: `Verification/UiPolish/quidditch-results-slot.json` (слот 1, кадр превью — однотонная серая тестовая картинка 205,205,205 из фикстуры, не дефект рендера) и `Verification/UiUpscale/folio-slot.json` (слот 2, без превью → «Нет кадра»).

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-frontend-empty3-1080` | 1920×1080 | Пустое меню: фокус «Новая игра», все шесть пустых слотов, пустая загрузка | exit 0; [главная](../Routes/ui-frontend-empty3-1080/main-empty.png) · [новая игра](../Routes/ui-frontend-empty3-1080/newgame-empty.png) · [слот 2 по стрелке](../Routes/ui-frontend-empty3-1080/newgame-empty-slot-2.png) · [загрузка пустая](../Routes/ui-frontend-empty3-1080/loadgame-empty.png) · [лог](../Routes/ui-frontend-empty3-1080/player.log) |
| `ui-frontend-filled2-1080` | 1920×1080 | Меню с двумя сохранениями, «Продолжить» и плашка последнего слота, занятые/пустые карточки, загрузка, выбор слота 2, настройки из меню | exit 0; [главная](../Routes/ui-frontend-filled2-1080/main-filled.png) · [новая игра](../Routes/ui-frontend-filled2-1080/newgame-filled.png) · [загрузка](../Routes/ui-frontend-filled2-1080/loadgame-filled.png) · [выбор слота 2](../Routes/ui-frontend-filled2-1080/loadgame-filled-slot-2.png) · [настройки из меню](../Routes/ui-frontend-filled2-1080/options-from-menu.png) · [лог](../Routes/ui-frontend-filled2-1080/player.log) |
| `ui-frontend-filled2-720` | 1280×720 | То же на 720p | exit 0; [главная](../Routes/ui-frontend-filled2-720/main-filled.png) · [загрузка](../Routes/ui-frontend-filled2-720/loadgame-filled.png) · [лог](../Routes/ui-frontend-filled2-720/player.log) |
| `ui-frontend-filled-hdoff-1080` | 1920×1080 | HD off: исходные рамки и текстуры, подгонка названий локаций в одну строку | exit 0; [загрузка](../Routes/ui-frontend-filled-hdoff-1080/loadgame-filled.png) · [лог](../Routes/ui-frontend-filled-hdoff-1080/player.log) |
| `ui-fe-regress-pages-1080` | 1920×1080 | Полный прежний маршрут по всем страницам паузы | exit 0; [лог](../Routes/ui-fe-regress-pages-1080/player.log) |
| `ui-fe-regress-debug-1080` | 1920×1080 | Панель F1: открытие, вкладки, закрытие | exit 0; [лог](../Routes/ui-fe-regress-debug-1080/player.log) |
| `ui-fe-regress-folio-1080` | 1920×1080 | Клавиатурная навигация в фолианте | exit 0; [лог](../Routes/ui-fe-regress-folio-1080/player.log) |

Во всех журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed`, `ERROR`. В HD-меню-прогонах есть `UIHD FrontEnd/buttonThumbUp 672x612` (ассет загружается); в HD-off прогоне `UIHD`-строк 0, страницы открываются на исходных текстурах. Инвентарь перегенерирован и проверен: 48 экранов, 256 позиций, 24 привязки, 29 файлов отрисовки.

## Дополнительная проверка (сборки `2026-12-29 15:01:27`–`17:59:29 +01:00`)

Проверены ранее не снимавшиеся диалоги меню и реальная загрузка сохранения из главного меню.

| Прогон | Что проверено | Результат | Журнал |
| --- | --- | --- | --- |
| `ui-visual-dialogs-1080` | Tab до «Выход» → Return открывает подтверждение выхода, Escape возвращает в меню; затем «Новая игра», стрелки до занятого слота 1 → Return открывает «Перезаписать сохранение?», Escape возвращает в меню | exit 0; [фокус на «Выход»](../Routes/ui-visual-dialogs-1080/main-focus-quit.png) · [подтверждение выхода](../Routes/ui-visual-dialogs-1080/quit-page.png) · [перезапись сохранения](../Routes/ui-visual-dialogs-1080/overwrite-page.png) · [лог](../Routes/ui-visual-dialogs-1080/player.log) |
| `ui-fix11-dialogs-800x600` | 800×600 на сборке `17:03:19`: подтверждение выхода и «Перезаписать сохранение?» — кнопки и текст помещаются без обрезки | exit 0; [подтверждение выхода](../Routes/ui-fix11-dialogs-800x600/quit-page.png) · [перезапись](../Routes/ui-fix11-dialogs-800x600/overwrite-page.png) · [лог](../Routes/ui-fix11-dialogs-800x600/player.log) |
| `ui-fix19-options-sound-800x600` | 800×600 на сборке `17:59:29`: страница «Настройка звука» (ползунки громкости и музыки) и возврат в «Настройки» | exit 0; [звук](../Routes/ui-fix19-options-sound-800x600/sound-page.png) · [возврат](../Routes/ui-fix19-options-sound-800x600/options-back.png) · [лог](../Routes/ui-fix19-options-sound-800x600/player.log) |
| `ui-fix19-options-controls-800x600` | 800×600 на сборке `17:59:29`: страница «Управление» главного меню — ползунок, 6 переключателей, «Назад»/«Сбросить» помещаются | exit 0; [управление](../Routes/ui-fix19-options-controls-800x600/controls-page.png) · [лог](../Routes/ui-fix19-options-controls-800x600/player.log) |
| `ui-fix19-options-video-confirm` | Страница «Настройка изображения» → смена разрешения → «Применить»: диалог «Сохранить параметры экрана?» с таймером 12 с (кадр 960×540 — применённое разрешение); Escape отменяет и возвращает 800×600 | exit 0; [диалог](../Routes/ui-fix19-options-video-confirm/confirm-video.png) · [после отмены](../Routes/ui-fix19-options-video-confirm/after-cancel.png) · [лог](../Routes/ui-fix19-options-video-confirm/player.log) |
| `ui-fix20-menu-quit2-1080` | Главное меню на сборке `17:59:29`: «Выход» → страница подтверждения (фокус по умолчанию «Назад») → `UpArrow` на «Выйти» → `Return` штатно завершает приложение | exit 0; [фокус на «Выйти»](../Routes/ui-fix20-menu-quit2-1080/quit-focus-button.png) · [лог](../Routes/ui-fix20-menu-quit2-1080/player.log) |
| `ui-visual-continue2-1080` | Главное меню с одним сохранением; фокус по умолчанию на «Продолжить»; Return → загрузка карты → `Loaded campaign slot 1: Grandstaircase_hub.unr` → игровой кадр | exit 0; [меню до нажатия](../Routes/ui-visual-continue2-1080/main-before-continue.png) · [карта после загрузки](../Routes/ui-visual-continue2-1080/after-continue.png) · [лог](../Routes/ui-visual-continue2-1080/player.log) |

В `overwrite-page.png` длинное название «Парадная лестница» помещается в одну строку и не перекрывает дату. В журнале загрузки есть `Map loading screen shown`, `Loaded campaign slot 1: Grandstaircase_hub.unr` и `DRV SHOT ...after-continue.png` с координатами карты. Входы: [main-dialogs.input](main-dialogs.input), [main-continue-short.input](main-continue-short.input).

Первая попытка загрузки (`ui-visual-continue-1080`, вход `main-continue.input` с длинными `wait`) завершилась таймаутом QA-маршрута: игра карту загрузила (`Loaded campaign slot 1`, `DRV TRAVEL`), но длинное ожидание после передачи из меню-режима в карту не завершилось. Короткий маршрут `ui-visual-continue2-1080` прошёл штатно; это ограничение тестового драйвера, а не игры. Каталог `ui-visual-continue-1080` сохранён как история.

## Проверка реальной мышью (сборка `2026-12-29 15:22:49 +01:00`)

Физический системный курсор переставлялся на кнопку меню и удерживался до снимка; после прогона возвращался на прежнее место. Для клика отправлялось реальное нажатие/отпускание левой кнопки мыши.

| Прогон | Что проверено | Результат | Журнал |
| --- | --- | --- | --- |
| `ui-realhover-menu2-1080` | Реальное наведение на «Новая игра»: подсвечена только наведённая кнопка, свечение «Продолжить» погасло | exit 0; [кадр](../Routes/ui-realhover-menu2-1080/real-hover.png) | [лог](../Routes/ui-realhover-menu2-1080/player.log) |
| `ui-realclick-menu-1080` | Реальный клик по «Новая игра» открыл экран выбора слотов; под курсором подсвечен слот 2 | exit 0; [кадр после клика](../Routes/ui-realclick-menu-1080/real-after-click.png) | [лог](../Routes/ui-realclick-menu-1080/player.log) |

## Запуск новой игры из меню (сборки `2026-12-29 15:50:48`–`17:59:29 +01:00`)

Пустой профиль, клавиатурный путь меню: `Return` на «Новая игра» → страница слотов → `RightArrow` на свободный слот 2 → `Return`. Игра прошла экран загрузки, загрузила стартовую карту `PrivetDr.unr` в `GState000` и осталась на ней. В сборках `15:50:48` и `15:58:13` QA-драйвер включает `PrivetDr` в `Allowed()`, поэтому он не завершает процесс на стартовой карте, обрабатывает оставшиеся команды `wait`/`shot` и снимает кадр уже загруженного старта. Ошибок в журнале нет.

| Прогон | Что проверено | Результат | Журнал |
| --- | --- | --- | --- |
| `ui-newgame-start4-1080` | Пустой профиль: «Новая игра» → слот 2 → запуск; кадр стартовой карты после загрузки | exit 0; [меню](../Routes/ui-newgame-start4-1080/main-empty.png) · [слот 2](../Routes/ui-newgame-start4-1080/newgame-slot2.png) · [старт на PrivetDr](../Routes/ui-newgame-start4-1080/after-newgame-start.png) · [лог](../Routes/ui-newgame-start4-1080/player.log) |
| `ui-mouse-newgame-1080` | Полностью мышиный путь: клик «Новая игра» → клик по свободному слоту 2 → загрузка `PrivetDr` и вступительная сцена | exit 0; [меню](../Routes/ui-mouse-newgame-1080/menu.png) · [слоты](../Routes/ui-mouse-newgame-1080/newgame-page.png) · [старт](../Routes/ui-mouse-newgame-1080/after-newgame-load.png) · [лог](../Routes/ui-mouse-newgame-1080/player.log) |
| `ui-fix6-newgame-720` | Новая игра из меню на сборке `15:58:13`, 720p: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix6-newgame-720/after-newgame-start.png) · [лог](../Routes/ui-fix6-newgame-720/player.log) |
| `ui-fix6-newgame-4x3` | Новая игра из меню на сборке `15:58:13`, 4:3: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix6-newgame-4x3/after-newgame-start.png) · [лог](../Routes/ui-fix6-newgame-4x3/player.log) |
| `ui-fix8-newgame-800x600` | Новая игра из меню на сборке `16:22:31`, 800×600: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix8-newgame-800x600/after-newgame-start.png) · [лог](../Routes/ui-fix8-newgame-800x600/player.log) |
| `ui-fix9-newgame-1080` | Новая игра из меню на сборке `16:35:20`, 1080p: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix9-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix9-newgame-1080/player.log) |
| `ui-fix11-newgame-1080` | Новая игра из меню на финальной сборке `17:03:19`, 1080p: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix11-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix11-newgame-1080/player.log) |
| `ui-fix14-newgame-1080` | Новая игра из меню на финальной сборке `17:33:59`, 1080p: `PrivetDr`, кадр старта снят | exit 0; [кадр старта](../Routes/ui-fix14-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix14-newgame-1080/player.log) |
| `ui-fix15-newgame-ultrawide` | Новая игра из меню на сборке `17:33:59`, 1920×800 (2.4:1): пустой профиль, слот 2, `PrivetDr`, кадр старта снят | exit 0; [слот 2](../Routes/ui-fix15-newgame-ultrawide/newgame-slot2.png) · [кадр старта](../Routes/ui-fix15-newgame-ultrawide/after-newgame-start.png) · [лог](../Routes/ui-fix15-newgame-ultrawide/player.log) |
| `ui-fix15-continue2-800x600` | «Продолжить» на 800×600 со слотами 1 и 2: загружен самый свежий слот 2 (`Entryhall_hub`), кадр после загрузки снят | exit 0; [до нажатия](../Routes/ui-fix15-continue2-800x600/main-before-continue.png) · [после загрузки](../Routes/ui-fix15-continue2-800x600/after-continue.png) · [лог](../Routes/ui-fix15-continue2-800x600/player.log) |
| `ui-newgame-cutscene-1080` | Та же новая игра, кадры через 3, 6, 9, 12, 18 и 24 с: титульная заставка → ночной вид с субтитром → комната с субтитром; `DRV STATE GState000 map=PrivetDr ... scripts=1` | exit 0; [3 с](../Routes/ui-newgame-cutscene-1080/start-03.png) · [12 с](../Routes/ui-newgame-cutscene-1080/start-12.png) · [24 с](../Routes/ui-newgame-cutscene-1080/start-24.png) · [лог](../Routes/ui-newgame-cutscene-1080/player.log) |

История: `ui-newgame-start2-1080` на сборке `15:42:30` подтверждал запуск по журналу (`DRV EXIT ...PrivetDr.unr GState000`), но драйвер тогда сам завершал процесс; `ui-newgame-start-1080` и `ui-newgame-start3-1080` не прошли из-за неверных ассертов (лишний кадр / отсутствующая строка `Loaded campaign slot 2` для новой игры), сам запуск в их журналах подтверждён.

## Ограничения

- QA-команда `frontkey` передаёт клавишу в тот же путь `Draw`/`Navigate`, что и настоящее нажатие, но не отправляет системное событие ОС. На сборке `15:22:49` наведение и клик по кнопке меню отдельно проверены физической мышью (раздел выше); остальные кнопки меню реальной мышью не перещёлкивались.
- На экране «Новая игра» стрелка вправо с выбранного слота 3 не переходит на слот 4: в сетке 3×2 справа от него ничего нет, поэтому фокус остаётся на месте (это существующая пространственная навигация, а не регрессия). Кадр `newgame-filled-slot-4.png` поэтому совпадает с `newgame-filled.png`.
- `buttonThumbDown` в текущем коде FrontEnd не загружается (используется только `buttonThumbUp`); ассет перерисован для единообразия пакета UIHD.
- Тестовая фикстура слота 1 содержит однотонный серый кадр превью; проверка реальных игровых скриншотов в слотах в этом раунде не выполнялась.
- Заполнение профиля выполнялось копированием тестовых JSON-слотов, а не реальным прохождением и сохранением из меню; создание новой игры проверено отдельно (`ui-newgame-start4-1080`) — запуск дошёл до `PrivetDr.unr GState000`, кадр старта снят. Загрузка «Продолжить» проверена отдельно (`ui-visual-continue2-1080`).
- Длинные `wait`-команды сразу после нажатия «Продолжить» в меню-режиме QA могут не завершиться из-за тайминга передачи драйвера из меню в карту; короткий маршрут работает.
