# Кнопки, свечение фокуса и иконки фолианта

> **Актуальное состояние — сборка `2026-12-29 18:58:16 +01:00` (`Assembly-CSharp.dll` SHA-256 `9947617D9E41699A2EC428B485D49E18CC297896B7C74495450890B308263C46`).**
> По замечаниям пользователя генерация кнопок и пустых карточек отменена: FrontEnd снова использует готовые оригинальные кнопки игры, заглушки фолианта возвращены к прежним Lanczos+alpha-AA версиям, а `MagicFocus` переписан на свечение по силуэту под иконкой и скруглённое внешнее свечение кнопок с подсветкой при наведении. Актуальные разделы — 7–18; разделы 1–6 сохранены как история предыдущих сборок (в них счётчики и описания на момент тех сборок). В сборке `16:35:20` исправлена прогрессия матчей квиддича, в `16:50:49` — защита от урона падения в повторном интро, в `17:03:19` — защита от падения после победы при возврате в хаб — [QuidditchProgress](../QuidditchProgress/README.md).

## Что изменено и зачем

### 1. (история, сборка 14:49:25) Кнопки FrontEnd: убраны наложенные нижние полосы

Прежняя перерисовка `buttonUp`/`buttonDown`/`buttonHover` дала почти белый верх и четыре контрастные полосы внизу текстуры; 9-slice сжимал их в нижний бортик, и полосы накладывались друг на друга, а верх читался как гранёный кристалл. Теперь:

- сверху — тонкий лавандовый блик (строки 2–4) и плавное затухание в тело кнопки к строке 24; широкой светлой «крышки» больше нет;
- тело — насыщенный тёмно-фиолетовый градиент с мягким фиолетовым свечением в центре (как в оригинальной кнопке FrontEnd);
- снизу — одна тёмная канавка, один тонкий сиреневый бортик и тёмный край (без накладывающихся полос);
- наведение: ярче блик и свечение, тонкая золотая линия снизу; нажатие: приглушённый блик и более тёмное тело.

Генератор — [repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py) (`paint_button`). Размеры прежние: 512×256 (4× от 128×64), 9-slice в FrontEnd не менялся. Обновлены хеши в [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv): `buttonUp 5baf5b5d63af…`, `buttonDown 43d44a244d5d…`, `buttonHover 504fb3d143aa…`.

### 2. Швы на панелях паузы

Причина: торцевые текстуры `FETLeft`/`FETRight`/`FEBLeft`/`FEBRight` имеют служебную кромку по внутреннему краю (у `FETLeft` столбец 471 — белый, у `FETRight` столбец 41 — серый), а прежний `DrawPanel` рисовал торцы поверх растянутого на всю ширину центра, из-за чего на стыке синего поля и золотых реек появлялась вертикальная линия. Первая попытка просто состыковать торцы с центром без наложения оставила видимый шов из-за разницы рисунка (заметно на 720p).

Итоговое решение в `CampaignPauseMenu`:

- выборка торцов сужена до `capSpan = 470/512`, чтобы не захватывать служебную кромку;
- центр снова рисуется на всю ширину, а торцы накладываются поверх с плавным затуханием альфы к внутреннему краю: `FadeInnerEdge` копирует текстуру и применяет smoothstep к последним 150 столбцам (у левого торца — к правому краю, у правого — к левому);
- если текстура недоступна для чтения пикселей, метод возвращает исходный торец (без падения).

Проверено как с UIHD, так и с `HP2_HD_TEXTURES=0` — на исходных текстурах швов тоже нет.

### 3. (история, сборка 14:49:25) Фиолетовое «магическое» свечение клавиатурного фокуса

Плоская золотая рамка фокуса в FrontEnd и паузе заменена на общий эффект `MagicFocus` ([MagicFocus.cs](../../Unity/Assets/Scripts/Player/MagicFocus.cs)):

- мягкая фиолетовая аура по контуру (9-slice текстура 96×96 с прозрачным центром: не заливает кнопку, только окружает её; толщина 10 логических px во FrontEnd и 9 в паузе);
- по периметру — 8 маленьких искр с разными фазами: они мерцают и слегка покачиваются по `Time.unscaledTime`, поэтому анимация работает и в меню, и на паузе с остановленным временем;
- цвет ауры плавно переходит от глубокого фиолетового `(.46,.24,.96)` к светло-сиреневому `(.86,.68,1)`;
- прямоугольный контур и его `Fill`-отрисовка удалены; логика фокуса, Tab/стрелки/Enter и подсказки в нижней панели не менялись.

### 4. Гладкие иконки серий и стрелки фолианта

На скриншоте пользователя были видны ступеньки по краям медальонов золотой/серебряной/бронзовой серий: это AI-апскейл 64×64 → 256×256, у которого рваный край сохранился в самой текстуре. Перерисовал геометрически (4× суперсэмплинг, затем Lanczos) все шесть медальонов `HP2Folio{Gold,Silver,Bronze}{Normal,Hilite}` и обе стрелки страниц `HP2FolioLeftOver`/`HP2FolioRightOver`:

- кольцо — гладкая золотая окружность с бликом сверху-слева и тёмным внешним кантом;
- внутренний диск — тёмно-синий градиент;
- пластина-пятиугольник — металлический градиент с фаской (светлая верхняя-левая грань, тёмная нижняя-правая), тонким контуром и без ступенек;
- `Hilite`-вариант, как и в оригинале, получает светло-кремовый контур вокруг пластины;
- стрелки — чистые золотые стрелки с тёмным контуром, без пиксельных зубцов.

Размер сохранён: 256×256 (4× от 64×64), `ReadIcon(..., trimPadding: true)` по-прежнему обрезает прозрачные поля, поэтому слот 47×47 и позиции не менялись. Генератор — [repaint_folio_icons.py](../../tools/repaint_folio_icons.py) (теперь он пишет только медальоны и стрелки, без заглушек), контактный лист — [folio-icons-redraw-preview.png](folio-icons-redraw-preview.png). В актуальном манифесте 96 строк: **14 `redraw`** (8 медальонов/стрелок + 6 перерисованных элементов управления), 73 `ai4`, 7 `native`, 2 `lanczos4` (возвращённые заглушки).

### 5. Мипмапы для HD-текстур интерфейса

HD-ассеты интерфейса сделаны в 4 раза крупнее логических слотов и рисуются через IMGUI с уменьшением (например, заглушка карточки 512×512 → около 130 px). Загрузчик [UiTextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/UiTextureOverrides.cs) создавал текстуру без мип-уровней и с `FilterMode.Bilinear`, поэтому при уменьшении сэмплировался только базовый уровень — на наклонных краях появлялась «лесенка». Теперь текстура создаётся с mip-цепочкой, после `LoadImage` вызывается `Apply(true, false)`, фильтрация — `Trilinear`. Это общий путь для FrontEnd, паузы, F1-панели, фолианта и HUD-иконок. Меню и пауза после включения мипмапов проверены: кнопки, панели и текст не размылись, ошибок нет.

### 6. (история, отменено в 15:22:49) Гладкие пустые карточки-заглушки фолианта

> **Отменено по замечанию пользователя.** Геометрические заглушки выглядели чужеродно; в сборке `15:22:49` обе текстуры возвращены к прежним Lanczos-версиям (см. раздел 8). Ниже — описание отменённой попытки.

Текстуры `hgame/WizCardMissingSmallTexture` (512×512) и `WizCardMissingBigTexture` (1024×1024) были Lanczos-апскейлом с рваным альфа-краем; на заглушках в полосе карточек и в крупном слоте оставались ступеньки. Обе перерисованы геометрически из одного мастера 2048×2048 и уменьшены Lanczos:

- золотой пятиугольник с градиентом и тёмным внешним кантом;
- оливковое поле с двойной внутренней линией;
- тёмный силуэт-бюст (голова, шея, плечи) и шесть четырёхлучевых звёзд;
- альфа-бокс и отступы сохранены: small — (20, 28, 492, 492), big — (36, 56, 984, 980) в своих размерах, поэтому позиции и размеры в слотах не менялись.

На момент отменённой попытки функция `paint_missing_cards` была добавлена в [repaint_folio_icons.py](../../tools/repaint_folio_icons.py), обе строки манифеста были переведены в `redraw` (`geometric-redraw`), и в манифесте было 99 текстур — **19 `redraw`, 73 `ai4`, 7 `native`** (строк `lanczos4` тогда не было). Контактный лист обновлялся.

Затронутые файлы в этой линии: [CampaignFrontEnd.cs](../../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs), [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs), [MagicFocus.cs](../../Unity/Assets/Scripts/Player/MagicFocus.cs), [BeanRoomTimer.cs](../../Unity/Assets/Scripts/Cutscenes/BeanRoomTimer.cs) (необязательный читаемый кэш иконок), [UiTextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/UiTextureOverrides.cs) (mipmaps + trilinear), [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) (QA-указатель наведения), [tools/repaint_folio_icons.py](../../tools/repaint_folio_icons.py), [tools/repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py), [tools/upscale_folio_empty_cards.py](../../tools/upscale_folio_empty_cards.py), `Unity/Assets/StreamingAssets/UIHD/HP2_Menu/HP2Folio*.png` (8 файлов), `Unity/Assets/StreamingAssets/UIHD/hgame/WizCardMissing{Small,Big}Texture.png` (откат), `Unity/Assets/StreamingAssets/UIHD/FrontEnd/buttonUp.png`, `buttonDown.png`, `buttonHover.png` (удалены вместе с `.meta`), [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv), [tools/ui_inventory.py](../../tools/ui_inventory.py). Привязок и элементов не прибавилось: 48 экранов, 256 позиций, 24 привязки; файлов отрисовки IMGUI — **30**.

## Актуальные изменения (сборка `2026-12-29 15:22:49 +01:00`, дополнено в `15:42:30`)

### 7. Готовые кнопки FrontEnd

Наши сгенерированные кнопки не понравились пользователю. Поиск готового HD-арта в рабочей папке не дал лучшего варианта, поэтому взяты **оригинальные кнопки самой игры**:

- удалены UIHD-подмены `FrontEnd/buttonUp.png`, `buttonDown.png` и добавленный нами `buttonHover.png` (вместе с их `.meta`);
- `UiTextureOverrides.TryLoad("FrontEnd", ...)` теперь не находит их, и `CampaignFrontEnd`/`CampaignDebugPanel` штатно используют `Resources/FrontEnd/buttonUp.png` и `buttonDown.png` — готовые 128×64 (оригинальный фиолетовый градиент, мягкий бевел, скруглённые углы);
- `buttonHover` в ресурсах отсутствует, поэтому `keyHover = keyUp`; подсветка наведения теперь идёт через новое свечение (раздел 9), а не через отдельную текстуру;
- [repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py) больше не пишет `buttonUp`, `buttonDown`, `buttonHover`; чекбоксы, ползунок и рамки карточек сохранения (`buttonThumbUp`/`buttonThumbDown`) по-прежнему перерисовываются. Контактный лист [control-assets-preview.png](../UiControls/control-assets-preview.png) теперь показывает готовые оригинальные кнопки и подпись «not generated».

Из [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv) удалены три строки кнопок: было 99 текстур, стало **96**; в `StreamingAssets/UIHD` теперь **100 PNG** (96 уникальных + 4 HUD-копии). `buttonThumbUp`/`buttonThumbDown` остаются `redraw`.

### 8. Возврат пустых карточек-заглушек фолианта

Геометрические заглушки из раздела 6 отменены по замечанию пользователя («откати как было»). Обе текстуры возвращены к прежним версиям скриптом [upscale_folio_empty_cards.py](../../tools/upscale_folio_empty_cards.py) из `Verification/FolioHD/source-masked`:

| Файл | Режим | SHA-256 |
| --- | --- | --- |
| `hgame/WizCardMissingSmallTexture.png` (512×512) | `lanczos4`, `lanczos + alpha AA` | `0f80f0fbf0d897461880a4d5c9981d4a5f16a30071e51dfa6740624738c59fb3` |
| `hgame/WizCardMissingBigTexture.png` (1024×1024) | `lanczos4`, `lanczos + alpha AA` | `1bbd925b7447645e7a0d55b09218af8f06efc87ec5ed9b7252dfde455f1ec899` |

[repaint_folio_icons.py](../../tools/repaint_folio_icons.py) больше не содержит `paint_missing_cards` и не пишет заглушки — только медальоны и стрелки. Контактный лист [folio-icons-redraw-preview.png](folio-icons-redraw-preview.png) перегенерирован без секции карточек. Медальоны золото/серебро/бронза и стрелки (раздел 4) оставлены — они пользователю понравились.

Актуальный манифест: **96 строк — 14 `redraw`, 73 `ai4`, 7 `native`, 2 `lanczos4`**.

### 9. Свечение `MagicFocus`: силуэт под иконкой и внешний контур кнопок

Старая прямоугольная 9-slice-аура (раздел 3) удалена полностью. [MagicFocus.cs](../../Unity/Assets/Scripts/Player/MagicFocus.cs) переписан:

- **Иконки.** `Silhouette(rect, texture)` строит из альфа-канала иконки кэшированную размытую текстуру 128×128 и рисует её **до** иконки, то есть слоем ниже. Свечение повторяет силуэт знака, а не прямоугольник слота. Позиция/размер берутся из реального `IconRect`; для иконок паузы и кнопок подтверждения учитывается вертикальный UV-переворот `BeanRoomTimer.DrawIcon` (`flipY: true`). Вокруг иконки — 9 радиально распределённых искр.
- **Кнопки и карточки.** `Rounded(bounds, spread)` — скруглённая 9-slice-аура (радиус 10, затухание 12 px), которая рисуется **до** кнопки и выходит за внешний край всего контрола на `spread` (10 логических px). Она не привязана к контуру текстового поля. Используется для кнопок FrontEnd, карточек слотов сохранения, а также для чекбоксов и ручки ползунка (там свечение вокруг самого знака, `spread 7`).
- **Кнопки подтверждения.** Свечение строится по альфа-силуэту `HP2confirmYes`/`HP2confirmYes_HighLight` в полном видимом прямоугольнике 128×128, поэтому ореол совпадает с золотой пластиной, а не с полем текста 92×25.
- **Наведение.** Подсветка теперь одна: если курсор над контролом, светится только он; если курсора нет — клавиатурный фокус. Для этого перед отрисовкой вычисляется `frameHoverId` по списку контролов прошлого события. Наведение и фокус проходят через один и тот же вызов свечения.
- **QA-указатель.** В [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) добавлены команды `hover x y`, `fehover x y`, `nohover`; `CampaignFrontEnd.QaHover` и `CampaignPauseMenu.QaHover` подменяют координаты мыши для проверки наведения без движения физического курсора. Реальная мышь использует тот же путь (`Event.current.mousePosition`).
- **Читаемость иконок.** `BeanRoomTimer.ReadIcon` получил необязательный параметр `readable`; пауза загружает свои иконки и кнопки подтверждения с `readable: true`, чтобы силуэт можно было построить. Если текстура всё же нечитаема или полностью непрозрачна, используется скруглённое свечение.

- **Панель F1.** В `CampaignDebugPanel` все `GUILayout.Button` заменены обёрткой `Button`: она берёт тот же прямоугольник через `GUILayoutUtility.GetRect`, при наведении рисует `MagicFocus.Rounded(rect, 7f)` под кнопкой и вызывает `GUI.Button`. Это вернуло визуальный отклик наведения кнопкам, вкладкам и флажкам F1 после удаления `buttonHover`; разметка, стили, действия и `GUI.enabled` сохранены.

Проверено: свечение не образует прямоугольной рамки, у иконок паузы/фолианта повторяет форму знака, у кнопок выходит за внешний край, при наведении мышью (включая физический курсор) и при клавиатурном фокусе выглядит одинаково; в F1 наведение на вкладку подтверждено реальной мышью. Размер/отступы элементов и логика навигации не менялись.

### 10. Клавиатурные вкладки F1

В `CampaignDebugPanel.Draw` обрабатываются `KeyDown` клавиш ←/→: при `GUIUtility.keyboardControl == 0` (фокус не в поле ввода) вкладка циклически меняется, прокрутка сбрасывается, событие помечается `Use()`. В подзаголовок добавлена подсказка `←/→ — вкладки`. Кнопки, поля, флажки и их действия не менялись. Для тестов при остановленном времени в `HerbWalkQA` добавлена команда `waitr <сек>` (ожидание по `realtimeSinceStartup`), не влияющая на обычные прогоны.

### 11. Адаптивная высота панели F1 на 800×600

На 800×600 фиксированный список карт высотой 216 px выталкивал кнопку «Загрузить уровень» и часть подвала за пределы панели. `CampaignDebugPanel.MapListHeight()` теперь возвращает `Mathf.Clamp(Screen.height - 504f, 96f, 216f)`: на 800×600 список занимает 96 px (три строки), на 720p и 1080p — прежние 216 px. Остальные размеры и логика не менялись.

### 12. Прогрессия матчей квиддича

`SnitchLeague.ResolveLeague` записывал результат через `RecordQuidditch(QuidditchMatchIndex, ...)`, но сам индекс никогда не увеличивался, поэтому каждый матч перезаписывал ячейку 0. Теперь после обычного завершения (победа или поражение, не смерть) `QuidditchMatchIndex` увеличивается до максимума 5, а при смерти остаётся прежним — матч переигрывается. Для проверки добавлены QA-команда `quidcatch` и хук `DebugRivalCatch()`, карта `Quidditch` разрешена QA-драйверу. Базовая линия, прогоны и ограничения — [QuidditchProgress](../QuidditchProgress/README.md).

### 13. Защита от урона падения в повторном интро квиддича

При переходе из хаба в следующий матч вступительная сцена для не-первого матча выпускает Гарри над ареной; в сборке `16:35:20` это давало `Harry damaged 60 (raw 50)`. При здоровье 40 (обычном после матча) Гарри погибал и интро перезагружалось по кругу. Теперь `SnitchLesson.Update()` при `phase == Phase.Idle && league != null` продлевает защиту от урона падения через `PreviewMovement.ProtectFromFall()`, а после старта матча защита истекает. Подробности и прогоны — [QuidditchProgress](../QuidditchProgress/README.md).

### 14. Падение после победы при возврате в хаб

После победы в матче 1 (`00308QuidditchWIN.int` → `LoadGrounds`) на сборке `16:50:49` во время загрузки `Grounds_hub` срабатывало `Harry damaged 120 (raw 100), health 0`: защита от падения в `SnitchLesson.Update` стояла после раннего выхода `BlocksDebugInput`, который истинен при активном экране загрузки. После освобождения Гарри в победной сцене гравитация сбрасывала его с высоты до смены карты, происходил respawn, и результат матча терялся (слот снова с индексом 1). Теперь блок продления защиты перенесён выше проверки `BlocksDebugInput`, поэтому защита действует и во время загрузки хаба. Подробности и прогоны — [QuidditchProgress](../QuidditchProgress/README.md).

### 15. QA-драйвер: чистое подключение к загружаемой карте

При `--verify-npc-ground` драйвер `HerbWalkQA` подключался к карте до появления `CutsceneDirector`/`SpellInteraction` и писал десятки `NullReferenceException` в журнал во время каждой загрузки. Теперь `Tick()` ждёт готовности этих компонентов; игровая логика не менялась. На сборке `17:15:12` прогоны `ui-quid-next7-1080` и `ui-quid-page2-1080` с этим флагом не содержат ни одного исключения. Подробности — [QuidditchProgress](../QuidditchProgress/README.md).

### 16. Защита от падения на всех фазах лиги (финальная траншея)

На сборке `17:15:12` финальный матч при здоровье 40 погибал после входа в траншею: `00308Quidditch_EnterTrenchRun.int` выпускал Гарри с высоты — `Harry damaged 60 (raw 50), health 0`, respawn. Защита в `SnitchLesson.Update` была ограничена фазой `Idle`. Теперь она продлевается при `league != null` в любой фазе загруженной лиги. На сборке `17:33:59` финальный матч выигран автопилотом 160–120 (`LeaveTrenchRun`, `WonQuidditch`), возврат в хаб без урона, все шесть результатов заполнены. Подробности — [QuidditchProgress](../QuidditchProgress/README.md).

### 17. Русские названия изученных заклинаний в паузе

Страница паузы «Изученные заклинания» выводила внутренние идентификаторы (`Alohomora`, `Lumos`, `Flipendo`, `Skurge`, `Rictusempra`, `Diffindo`), хотя «Испытания» и F1 уже использовали русские названия. В `CampaignPauseMenu.SpellTitle` добавлено отображение по идентификатору эффекта: «Алохомора», «Люмос», «Флипендо», «Диффиндо», «Скурж», «Спонгифай», «Риктусемпра», «Эктоплазма», «Мимблвимбл», «Экспеллиармус», «Снаряд меча». Написания «Скурж» и «Спонгифай» сверены с `HPMenu.rus`. Проверено на 800×600 и 1080p (`ui-fix17-pages-800x600`, `ui-fix17-pages-1080`): все семь изученных заклинаний на русском, переносов и обрезки нет. Подробности — [UiLabels](../UiLabels/README.md).

### 18. Единые написания заклинаний в F1

После исправления страницы паузы в панели F1 оставались «Скурдж» и «Спонджифай». В `CampaignDebugDraft` подписи приведены к официальным «Скурж» и «Спонгифай» (как в `HPMenu.rus` и на странице паузы); в `tools/ui_inventory.py` обновлены подписи строк `dbg-spells-wand-skurge`/`dbg-spells-wand-spongify`, реестр перегенерирован. Проверено `ui-fix18-debug-800x600` и `ui-fix18-debug-1080` — вкладка «Заклинания» показывает «Скурж» и «Спонгифай», остальные подписи и вёрстка без изменений.

## Сборка

Сборка, на которой выполнена описанная ниже UI-проверка (историческая): **`2026-12-29 17:59:29 +01:00`**, собрана через `Hp2.Player.Editor.CampaignBuild.Windows`. Текущая сборка — `2026-12-29 18:37:20 +01:00`; в ней изменены только кат-сцены (`CutsceneMarks`/`CharacterModel`), UI-код не менялся.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `30362BD6143F95C7E33B798FE4F1D3FF0C2C5F4C04D4576138C5A83C72538CBD`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал финальной сборки: [build-25.log](build-25.log) — `17:59:29` (единые написания «Скурж»/«Спонгифай» в F1); [build-24.log](build-24.log) — `17:57:36` (русские названия изученных заклинаний в паузе, финальные написания «Скурж»/«Спонгифай»); [build-23.log](build-23.log) — `17:56:00` (промежуточный вариант названий); [build-22.log](build-22.log) — `17:33:59` (защита от падения на всех фазах лиги, включая финальную траншею); [build-21.log](build-21.log) — `17:15:12` (QA-драйвер ждёт готовности компонентов карты); [build-20.log](build-20.log) — `17:03:19` (защита от падения после победы при возврате в хаб); [build-19.log](build-19.log) — `16:50:49` (защита от урона падения в повторном интро квиддича); [build-18.log](build-18.log) — `16:35:20` (прогрессия матчей квиддича и QA-команда `quidcatch`); [build-17.log](build-17.log) — `16:30:17` (QA-драйвер остаётся на `Quidditch`, игровой код не менялся); [build-16.log](build-16.log) — `16:22:31` (адаптивная высота списка карт F1); история: [build-15.log](build-15.log) — `15:58:13` (вкладки F1 клавишами ←/→, QA-команда `waitr`); [build-14.log](build-14.log) — `15:50:48` (QA-драйвер остаётся на `PrivetDr`, игровой код не менялся); [build-13.log](build-13.log) — `15:42:30` (свечение наведения на кнопках/вкладках F1); [build-12.log](build-12.log) — неудачная компиляция из-за статического `Choice` в F1. История этой линии: [build-8.log](build-8.log) — `15:18:39` (первый вариант силуэта, готовые кнопки, откат заглушек), [build-9.log](build-9.log) — `15:20:17` (взаимоисключающая подсветка наведения), [build-10.log](build-10.log) — `15:21:50` (переворот UV силуэта для паузы и подтверждения), [build-11.log](build-11.log) — `15:22:49` (скруглённое свечение чекбоксов/ползунка). История предыдущих итераций: [build-3.log](build-3.log) — `14:49:25` (сгенерированные кнопки, швы, прямоугольное свечение), [build-4.log](build-4.log) — `14:55:40` (иконки фолианта), [build-5.log](build-5.log) — `14:58:53` (mipmaps), [build-6.log](build-6.log) — `15:01:27` (перерисовка заглушек), [build-7.log](build-7.log) — `15:10:49` (тайминг QA).

## Проверка

Основные прогоны (разделы 7–9, включая реальную мышь) выполнены на сборке `2026-12-29 15:22:49 +01:00`; свечение F1 и регрессы после него — на сборке `2026-12-29 15:42:30 +01:00`; запуск новой игры с кадром старта и регресс меню — на сборке `2026-12-29 15:50:48 +01:00`; клавиатурные вкладки F1 и регрессы после них — на сборке `2026-12-29 15:58:13 +01:00`; адаптивная высота F1 и регрессы — на сборке `2026-12-29 16:22:31 +01:00`; прогрессия квиддича и регрессы — на сборке `2026-12-29 16:35:20 +01:00`; защита от урона падения в повторном интро квиддича и регрессы — на сборке `2026-12-29 16:50:49 +01:00`; защита от падения после победы и регрессы — на сборке `2026-12-29 17:03:19 +01:00`; чистое подключение QA-драйвера и регрессы — на сборке `2026-12-29 17:15:12 +01:00`; защита финальной траншеи и регрессы — на сборке `2026-12-29 17:33:59 +01:00`; русские названия изученных заклинаний и регрессы страниц — на сборке `2026-12-29 17:57:36 +01:00`; единые написания в F1 и регрессы — на финальной сборке `2026-12-29 17:59:29 +01:00`. В журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed`, `ERROR`. Исключение — прогоны с тестовым флагом `--verify-npc-ground` (`ui-quid-next4-1080`, `ui-quid-next5-1080`, `ui-quid-play1-1080`, `ui-quid-play1b-1080`): в них 70, 73, 70 и 72 `NullReferenceException` в `HerbWalkQA.Tick` во время загрузки карты (шум тестового драйвера, есть и на прежних сборках), ошибок игры нет. Наведение проверено двумя способами: QA-указателем (`hover`/`fehover`) и физической системной мышью (курсор переставлялся на кнопку/иконку и удерживался до снимка; после прогона возвращался на место); оба пути используют одну и ту же подсветку `MagicFocus`.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | ---: | --- | --- | --- |
| `ui-fix3-pause-hover-1080` | 1920×1080 | Наведение на иконки паузы (карта, испытания), отсутствие прямоугольной рамки; фокус-подсветка «Да»/«Нет» в подтверждении выхода; наведение на «Назад» | exit 0; [карта под курсором](../Routes/ui-fix3-pause-hover-1080/pause-hover-map.png) · [«Да» под курсором](../Routes/ui-fix3-pause-hover-1080/quit-hover-yes.png) · [лог](../Routes/ui-fix3-pause-hover-1080/player.log) |
| `ui-fix3-focus-1080` | 1920×1080 | Клавиатурный фокус паузы (Tab/стрелки), подсказки, свечение силуэта на карте и «Нет» | exit 0; [фокус на карте](../Routes/ui-fix3-focus-1080/hint-map.png) · [фокус на «Нет»](../Routes/ui-fix3-focus-1080/hint-quit-no.png) · [лог](../Routes/ui-fix3-focus-1080/player.log) |
| `ui-fix3-menu-hover-1080` | 1920×1080 | Главное меню с оригинальными кнопками; при наведении светится только «Новая игра» (без второго фокуса на «Продолжить») | exit 0; [«Новая игра» под курсором](../Routes/ui-fix3-menu-hover-1080/main-hover-new.png) · [лог](../Routes/ui-fix3-menu-hover-1080/player.log) |
| `ui-fix3-options-hover-1080` | 1920×1080 | Страницы настроек: наведение на кнопки, чекбокс и ручку ползунка; свечение у чекбокса/ручки и только у наведённого элемента | exit 0; [кнопка «Звук»](../Routes/ui-fix3-options-hover-1080/options-hover-sound.png) · [ползунок](../Routes/ui-fix3-options-hover-1080/video-hover-fov.png) · [чекбокс](../Routes/ui-fix3-options-hover-1080/video-hover-toggle.png) · [лог](../Routes/ui-fix3-options-hover-1080/player.log) |
| `ui-realhover-menu2-1080` | 1920×1080 | Физическая мышь: курсор переставлен на «Новая игра»; подсветилась только эта кнопка, фокус «Продолжить» погас (реальный `Event.current.mousePosition`) | exit 0; [реальный курсор на «Новой игре»](../Routes/ui-realhover-menu2-1080/real-hover.png) · [лог](../Routes/ui-realhover-menu2-1080/player.log) |
| `ui-realhover-pause-clean-1080` | 1920×1080 | Физическая мышь в паузе: курсор на иконке «Испытания»; свечение по силуэту и подсказка «Испытания» в нижней панели | exit 0; [реальный курсор на «Испытаниях»](../Routes/ui-realhover-pause-clean-1080/real-hover.png) · [лог](../Routes/ui-realhover-pause-clean-1080/player.log) |
| `ui-real-drag-slider-1080` | 1920×1080 | Реальное перетаскивание ползунка «Чувствит. мыши»: значение 1,0× → 1,7×; изолированный `--config-dir`, в его `User.ini` — `MouseSensitivity=8.5` | exit 0; [до](../Routes/ui-real-drag-slider-1080/slider-before.png) · [после](../Routes/ui-real-drag-slider-1080/slider-after.png) · [лог](../Routes/ui-real-drag-slider-1080/player.log) |
| `ui-realclick-settings-checkbox3-1080` | 1920×1080 | Реальный клик по подписи «Прицел» в настройках: флажок включился; прогон с изолированным `--config-dir`, в его `User.ini` записалось `Crosshair=1` | exit 0; [флажок включён](../Routes/ui-realclick-settings-checkbox3-1080/checkbox-after.png) · [лог](../Routes/ui-realclick-settings-checkbox3-1080/player.log) |
| `ui-realclick-settings-back-1080` | 1920×1080 | Реальные клики: «Управление» → страница настроек → «Назад» возвращает в паузу | exit 0; [страница настроек](../Routes/ui-realclick-settings-back-1080/settings-page.png) · [пауза после «Назад»](../Routes/ui-realclick-settings-back-1080/after-back.png) · [лог](../Routes/ui-realclick-settings-back-1080/player.log) |
| `ui-realclick-controls-1080` | 1920×1080 | Реальный клик мышью по иконке «Управление» в паузе открывает страницу настроек FrontEnd «Управление» | exit 0; [страница «Управление»](../Routes/ui-realclick-controls-1080/real-after-click.png) · [лог](../Routes/ui-realclick-controls-1080/player.log) |
| `ui-realclick-menu-1080` | 1920×1080 | Реальный клик мышью по «Новая игра» открывает экран выбора слотов; под курсором подсвечен слот 2 | exit 0; [кадр после клика](../Routes/ui-realclick-menu-1080/real-after-click.png) · [лог](../Routes/ui-realclick-menu-1080/player.log) |
| `ui-realclick-pause-map2-1080` | 1920×1080 | Реальный клик мышью по иконке «Карта» в паузе открывает страницу «Карта» с текущей и предыдущей локацией | exit 0; [кадр после клика](../Routes/ui-realclick-pause-map2-1080/real-after-click.png) · [лог](../Routes/ui-realclick-pause-map2-1080/player.log) |
| `ui-fix3-menu-filled-1080` | 1920×1080 | Меню с двумя сохранениями: оригинальные кнопки, «Продолжить», новая игра, загрузка, настройки | exit 0; [главная](../Routes/ui-fix3-menu-filled-1080/main-filled.png) · [лог](../Routes/ui-fix3-menu-filled-1080/player.log) |
| `ui-fix3-dialogs-1080` | 1920×1080 | Подтверждение выхода и перезапись сохранения, возврат Escape | exit 0; [подтверждение выхода](../Routes/ui-fix3-dialogs-1080/quit-page.png) · [перезапись](../Routes/ui-fix3-dialogs-1080/overwrite-page.png) · [лог](../Routes/ui-fix3-dialogs-1080/player.log) |
| `ui-fix3-continue-long2-1080` | 1920×1080 | «Продолжить» реально загружает сохранение и переходит на карту (`Loaded campaign slot 1: Grandstaircase_hub.unr`) | exit 0; [кадр после загрузки](../Routes/ui-fix3-continue-long2-1080/after-continue.png) · [лог](../Routes/ui-fix3-continue-long2-1080/player.log) |
| `ui-fix3-folio-1080` | 1920×1080 | Фолиант: откат пустых карточек к прежним Lanczos-версиям, медальоны и стрелки сохранены, свечение фокуса на «Назад» | exit 0; [серебряная серия](../Routes/ui-fix3-folio-1080/folio-silver.png) · [лог](../Routes/ui-fix3-folio-1080/player.log) |
| `ui-fix3-debug-1080` | 1920×1080 | Панель F1 с оригинальными кнопками FrontEnd | exit 0; [вкладка «Уровень»](../Routes/ui-fix3-debug-1080/debug-level.png) · [лог](../Routes/ui-fix3-debug-1080/player.log) |
| `ui-fix3-pages-1080` | 1920×1080 | Полный маршрут по всем страницам паузы | exit 0; [главная паузы](../Routes/ui-fix3-pages-1080/pause-main.png) · [лог](../Routes/ui-fix3-pages-1080/player.log) |
| `ui-fix3-pause-hover-720` | 1280×720 | То же наведение/подсветка паузы на 720p | exit 0; [карта под курсором](../Routes/ui-fix3-pause-hover-720/pause-hover-map.png) · [лог](../Routes/ui-fix3-pause-hover-720/player.log) |
| `ui-fix3-menu-hover-720` | 1280×720 | Наведение в меню на 720p | exit 0; [«Новая игра»](../Routes/ui-fix3-menu-hover-720/main-hover-new.png) · [лог](../Routes/ui-fix3-menu-hover-720/player.log) |
| `ui-fix3-folio-720` | 1280×720 | Фолиант на 720p: заглушки, медальоны, свечение | exit 0; [серебряная серия](../Routes/ui-fix3-folio-720/folio-silver.png) · [лог](../Routes/ui-fix3-folio-720/player.log) |
| `ui-fix3-hdoff-settings-1080` | 1920×1080 | `HP2_HD_TEXTURES=0`: оригинальные кнопки/Контролы, загрузка страниц настроек | exit 0; [управление](../Routes/ui-fix3-hdoff-settings-1080/controls-panel.png) · [настройки](../Routes/ui-fix3-hdoff-settings-1080/options-panel.png) · [лог](../Routes/ui-fix3-hdoff-settings-1080/player.log) |

| `ui-fix4-debug-1080` | 1920×1080 | F1-панель на сборке `15:42:30`: все вкладки и страницы, вёрстка не изменилась | exit 0; [«Уровень»](../Routes/ui-fix4-debug-1080/debug-level.png) · [лог](../Routes/ui-fix4-debug-1080/player.log) |
| `ui-fix4-debug-720` | 1280×720 | То же на 720p | exit 0; [«Уровень»](../Routes/ui-fix4-debug-720/debug-level.png) · [лог](../Routes/ui-fix4-debug-720/player.log) |
| `ui-fix4-debughover3-1080` | 1920×1080 | Физическая мышь на вкладке «Гарри» в F1: вкладка подсвечена скруглённым свечением | exit 0; [наведение на «Гарри»](../Routes/ui-fix4-debughover3-1080/debug-level.png) · [лог](../Routes/ui-fix4-debughover3-1080/player.log) |
| `ui-fix7-options-hover-1080` | 1920×1080 | Регресс финальной сборки: наведение в настройках, чекбокс/ползунок, оригинальные кнопки | exit 0; [кнопка «Звук»](../Routes/ui-fix7-options-hover-1080/options-hover-sound.png) · [чекбокс](../Routes/ui-fix7-options-hover-1080/video-hover-toggle.png) · [лог](../Routes/ui-fix7-options-hover-1080/player.log) |
| `ui-fix7-dialogs-1080` | 1920×1080 | Регресс финальной сборки: подтверждение выхода и перезапись сохранения | exit 0; [выход](../Routes/ui-fix7-dialogs-1080/quit-page.png) · [перезапись](../Routes/ui-fix7-dialogs-1080/overwrite-page.png) · [лог](../Routes/ui-fix7-dialogs-1080/player.log) |
| `ui-fix7-continue-long-1080` | 1920×1080 | Регресс финальной сборки: «Продолжить» загружает сохранение и переходит на карту | exit 0; [карта после загрузки](../Routes/ui-fix7-continue-long-1080/after-continue.png) · [лог](../Routes/ui-fix7-continue-long-1080/player.log) |
| `ui-fix7-folio-1080` | 1920×1080 | Регресс финальной сборки: фолиант, медальоны, карточки, стрелки | exit 0; [серебряная серия](../Routes/ui-fix7-folio-1080/folio-silver.png) · [лог](../Routes/ui-fix7-folio-1080/player.log) |
| `ui-fix7-hdoff-settings-1080` | 1920×1080 | Регресс финальной сборки с `HP2_HD_TEXTURES=0`: страницы настроек и пауза | exit 0; [управление](../Routes/ui-fix7-hdoff-settings-1080/controls-panel.png) · [настройки](../Routes/ui-fix7-hdoff-settings-1080/options-panel.png) · [лог](../Routes/ui-fix7-hdoff-settings-1080/player.log) |
| `ui-fix7-debug-800x600` | 800×600 | F1: список карт 96 px (3 строки), кнопка загрузки уровня и подвал видны | exit 0; [F1 800×600](../Routes/ui-fix7-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix7-debug-800x600/player.log) |
| `ui-fix7-debug-1080` | 1920×1080 | F1 на финальной сборке: список 216 px, вёрстка без изменений | exit 0; [F1 1080p](../Routes/ui-fix7-debug-1080/debug-level.png) · [лог](../Routes/ui-fix7-debug-1080/player.log) |
| `ui-fix7-debug-720` | 1280×720 | F1 на финальной сборке: список 216 px, 720p | exit 0; [F1 720p](../Routes/ui-fix7-debug-720/debug-level.png) · [лог](../Routes/ui-fix7-debug-720/player.log) |
| `ui-fix8-menu-1080` | 1920×1080 | Регресс меню на финальной сборке | exit 0; [главная](../Routes/ui-fix8-menu-1080/main-filled.png) · [лог](../Routes/ui-fix8-menu-1080/player.log) |
| `ui-fix8-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы | exit 0; [карта под курсором](../Routes/ui-fix8-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix8-pause-hover-1080/player.log) |
| `ui-fix8-pages-1080` | 1920×1080 | Полный регресс страниц паузы | exit 0; [лог](../Routes/ui-fix8-pages-1080/player.log) |
| `ui-fix6-debug-keys-1080` | 1920×1080 | Физические клавиши Right в F1: `Уровень` → `Гарри` → `Заклинания`; вкладки переключаются, подсказка ←/→ видна | exit 0; [Уровень](../Routes/ui-fix6-debug-keys-1080/debug-tab0.png) · [Гарри](../Routes/ui-fix6-debug-keys-1080/debug-tab1.png) · [Заклинания](../Routes/ui-fix6-debug-keys-1080/debug-tab2.png) · [лог](../Routes/ui-fix6-debug-keys-1080/player.log) |
| `ui-fix6-debug-1080` | 1920×1080 | F1 на финальной сборке: все вкладки/страницы | exit 0; [Уровень](../Routes/ui-fix6-debug-1080/debug-level.png) · [лог](../Routes/ui-fix6-debug-1080/player.log) |
| `ui-fix6-debug-720` | 1280×720 | F1 на финальной сборке, 720p | exit 0; [Уровень](../Routes/ui-fix6-debug-720/debug-level.png) · [лог](../Routes/ui-fix6-debug-720/player.log) |
| `ui-fix6-menu-1080` | 1920×1080 | Регресс меню на финальной сборке | exit 0; [главная](../Routes/ui-fix6-menu-1080/main-filled.png) · [лог](../Routes/ui-fix6-menu-1080/player.log) |
| `ui-fix6-pages-1080` | 1920×1080 | Полный регресс страниц паузы на финальной сборке | exit 0; [лог](../Routes/ui-fix6-pages-1080/player.log) |
| `ui-fix5-menu-ultrawide` | 1920×800 | Ультраширокая геометрия 2.4:1 (близко к 21:9): главное меню по центру, кнопки и свечение не обрезаны | exit 0; [главная](../Routes/ui-fix5-menu-ultrawide/main-filled.png) · [лог](../Routes/ui-fix5-menu-ultrawide/player.log) |
| `ui-fix5-pause-hover-ultrawide` | 1920×800 | 2.4:1: пауза, наведение на карту, свечение и подсказка | exit 0; [карта под курсором](../Routes/ui-fix5-pause-hover-ultrawide/pause-hover-map.png) · [лог](../Routes/ui-fix5-pause-hover-ultrawide/player.log) |
| `ui-fix5-debug-ultrawide` | 1920×800 | 2.4:1: панель F1 по центру, все вкладки и поля видны | exit 0; [вкладка «Уровень»](../Routes/ui-fix5-debug-ultrawide/debug-level.png) · [лог](../Routes/ui-fix5-debug-ultrawide/player.log) |
| `ui-fix8-options-800x600` | 800×600 | Страницы настроек FrontEnd на 800×600: все поля, кнопка «Назад» и подписи помещаются | exit 0; [настройка изображения](../Routes/ui-fix8-options-800x600/video-hover-toggle.png) · [лог](../Routes/ui-fix8-options-800x600/player.log) |
| `ui-fix7-pages-800x600` | 800×600 | Все страницы паузы на 800×600 без обрезки | exit 0; [квиддич](../Routes/ui-fix7-pages-800x600/quidditch.png) · [лог](../Routes/ui-fix7-pages-800x600/player.log) |
| `ui-fix7-folio-800x600` | 800×600 | Фолиант на 800×600: карточка, описание и стрелки помещаются | exit 0; [серебряная серия](../Routes/ui-fix7-folio-800x600/folio-silver.png) · [лог](../Routes/ui-fix7-folio-800x600/player.log) |
| `ui-fix6-pages-4x3` | 1024×768 | 4:3: все страницы паузы (очки, испытания, дуэль, квиддич, карта) без обрезки | exit 0; [квиддич](../Routes/ui-fix6-pages-4x3/quidditch.png) · [лог](../Routes/ui-fix6-pages-4x3/player.log) |
| `ui-fix6-folio-4x3` | 1024×768 | 4:3: фолиант, медальоны, карточки, описание и стрелки помещаются | exit 0; [серебряная серия](../Routes/ui-fix6-folio-4x3/folio-silver.png) · [лог](../Routes/ui-fix6-folio-4x3/player.log) |
| `ui-fix5-menu-4x3` | 1024×768 | 4:3: главное меню с двумя сохранениями и свечением фокуса, вёрстка не обрезана | exit 0; [главная](../Routes/ui-fix5-menu-4x3/main-filled.png) · [лог](../Routes/ui-fix5-menu-4x3/player.log) |
| `ui-fix5-pause-hover-4x3` | 1024×768 | 4:3: пауза, наведение на карту, свечение по силуэту и подсказка | exit 0; [карта под курсором](../Routes/ui-fix5-pause-hover-4x3/pause-hover-map.png) · [лог](../Routes/ui-fix5-pause-hover-4x3/player.log) |
| `ui-fix5-debug-4x3` | 1024×768 | 4:3: панель F1 целиком помещается, все вкладки и поля видны | exit 0; [«Уровень»](../Routes/ui-fix5-debug-4x3/debug-level.png) · [лог](../Routes/ui-fix5-debug-4x3/player.log) |
| `ui-fix4-menu-1080` | 1920×1080 | Регресс меню на финальной сборке | exit 0; [главная](../Routes/ui-fix4-menu-1080/main-filled.png) · [лог](../Routes/ui-fix4-menu-1080/player.log) |
| `ui-fix4-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix4-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix4-pause-hover-1080/player.log) |
| `ui-fix4-pages-1080` | 1920×1080 | Полный регресс страниц паузы на финальной сборке | exit 0; [лог](../Routes/ui-fix4-pages-1080/player.log) |
| `ui-quid-baseline3-1080` | 1920×1080 | Базовая линия до исправления (сборка `16:30:17`): смерть в полёте, результат записан, `quidditchMatchIndex` остался 0 | exit 0; [F1 в полёте](../Routes/ui-quid-baseline3-1080/flight-debug.png) · [лог](../Routes/ui-quid-baseline3-1080/player.log) |
| `ui-quid-rival-1080` | 1920×1080 | После исправления: соперник ловит снитч (`quidcatch`), `quidditchMatchIndex` стал 1, результат в ячейке 0 | exit 0; [кадр после матча](../Routes/ui-quid-rival-1080/after-quidcatch.png) · [лог](../Routes/ui-quid-rival-1080/player.log) |
| `ui-quid-death-1080` | 1920×1080 | После исправления: смерть в полёте (F1 → «Обнулить HP»), `quidditchMatchIndex` остался 0 | exit 0; [F1 в полёте](../Routes/ui-quid-death-1080/flight-debug.png) · [лог](../Routes/ui-quid-death-1080/player.log) |
| `ui-quid-start-1080` | 1920×1080 | Чистый старт матча без принудительного результата: матч начался, `Quidditch league result` не записан | exit 0; [лог](../Routes/ui-quid-start-1080/player.log) |
| `ui-fix9-menu-1080` | 1920×1080 | Регресс меню на сборке `16:35:20` | exit 0; [главная](../Routes/ui-fix9-menu-1080/main-filled.png) · [лог](../Routes/ui-fix9-menu-1080/player.log) |
| `ui-fix9-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix9-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix9-pause-hover-1080/player.log) |
| `ui-fix9-debug-800x600` | 800×600 | F1 на 800×600 на финальной сборке: список 96 px, кнопка загрузки и подвал видны | exit 0; [F1 800×600](../Routes/ui-fix9-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix9-debug-800x600/player.log) |
| `ui-fix9-pages-1080` | 1920×1080 | Полный регресс всех страниц паузы на сборке `16:35:20` | exit 0; [квиддич](../Routes/ui-fix9-pages-1080/quidditch.png) · [лог](../Routes/ui-fix9-pages-1080/player.log) |
| `ui-fix9-folio-1080` | 1920×1080 | Регресс фолианта (клавиатура, медальоны, карточки, стрелки) на финальной сборке | exit 0; [серебряная серия](../Routes/ui-fix9-folio-1080/folio-silver.png) · [лог](../Routes/ui-fix9-folio-1080/player.log) |
| `ui-fix9-newgame-1080` | 1920×1080 | Регресс новой игры из меню на финальной сборке: `PrivetDr`, старт сцены | exit 0; [кадр старта](../Routes/ui-fix9-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix9-newgame-1080/player.log) |
| `ui-quid-next-title-1080` | 1920×1080 | Попытка дойти до матча 1 с `--verify-npc-ground`: `tp` к `QuidditchKiosk0` переход не запускает | exit 0; [лог](../Routes/ui-quid-next-title-1080/player.log) |
| `ui-quid-next2-1080` | 1920×1080 | До исправления (`16:35:20`), сейв хаба с 40 HP: `ChangeLevelQuiditch`, интро наносит 60 урона, Гарри погибает, две перезагрузки, матч не стартует | exit 0; [лог](../Routes/ui-quid-next2-1080/player.log) |
| `ui-quid-next3-1080` | 1920×1080 | До исправления, тот же переход с 100 HP: урон 60 всё равно наносится, но матч 1 стартует | exit 0; [кадр матча 1](../Routes/ui-quid-next3-1080/quidditch-match.png) · [лог](../Routes/ui-quid-next3-1080/player.log) |
| `ui-quid-next4-1080` | 1920×1080 | После исправления, сейв хаба с 40 HP: матч 1 стартует, урона от падения и перезагрузок нет | exit 0; [кадр матча 1](../Routes/ui-quid-next4-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next4-1080/player.log) |
| `ui-quid-next5-1080` | 1920×1080 | После исправления, тот же переход с 100 HP: матч 1 стартует, урона нет | exit 0; [кадр матча 1](../Routes/ui-quid-next5-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next5-1080/player.log) |
| `ui-quid-health40-first2-1080` | 1920×1080 | Первый матч при 40 HP: стартует без урона (регресс) | exit 0; [кадр](../Routes/ui-quid-health40-first2-1080/match-running-2.png) · [лог](../Routes/ui-quid-health40-first2-1080/player.log) |
| `ui-quid-rival2-1080` | 1920×1080 | Обычное завершение матча 0 на финальной сборке: индекс 1, результат в ячейке 0 | exit 0; [кадр](../Routes/ui-quid-rival2-1080/after-quidcatch.png) · [лог](../Routes/ui-quid-rival2-1080/player.log) |
| `ui-quid-death2-1080` | 1920×1080 | Смерть в полёте на финальной сборке: индекс остался 0 | exit 0; [лог](../Routes/ui-quid-death2-1080/player.log) |
| `ui-fix10-menu-1080` | 1920×1080 | Регресс меню на сборке `16:50:49` | exit 0; [главная](../Routes/ui-fix10-menu-1080/main-filled.png) · [лог](../Routes/ui-fix10-menu-1080/player.log) |
| `ui-fix10-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix10-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix10-pause-hover-1080/player.log) |
| `ui-fix10-debug-800x600` | 800×600 | F1 на 800×600 на финальной сборке | exit 0; [F1 800×600](../Routes/ui-fix10-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix10-debug-800x600/player.log) |
| `ui-quid-play1-1080` | 1920×1080 | До исправления (`16:50:49`), автопилот матча 1: победа 150–110, но `Harry damaged 120 (raw 100)` на переходе в хаб, respawn, итоговый слот с индексом 1 и пустой ячейкой 1 | exit 0; [лог](../Routes/ui-quid-play1-1080/player.log) |
| `ui-quid-play1b-1080` | 1920×1080 | После исправления (`17:03:19`), автопилот матча 1: победа 150–120, возврат в хаб без урона и respawn, слот хаба с `quidditchMatchIndex 2` и результатами 0–1 | exit 0; [полёт матча 1](../Routes/ui-quid-play1b-1080/auto-30.png) · [лог](../Routes/ui-quid-play1b-1080/player.log) |
| `ui-quid-next6-1080` | 1920×1080 | Сейв хаба после победы (`quidditchMatchIndex 2`, здоровье 40): матч 2 стартует без урона и respawn, соперник Слизерин | exit 0; [кадр матча 2](../Routes/ui-quid-next6-1080/quidditch-match2.png) · [лог](../Routes/ui-quid-next6-1080/player.log) |
| `ui-quid-health40-first3-1080` | 1920×1080 | Первый матч при 40 HP на финальной сборке: стартует без урона | exit 0; [лог](../Routes/ui-quid-health40-first3-1080/player.log) |
| `ui-quid-rival3-1080` | 1920×1080 | Обычное завершение матча 0 на финальной сборке: индекс 1 | exit 0; [лог](../Routes/ui-quid-rival3-1080/player.log) |
| `ui-quid-death3-1080` | 1920×1080 | Смерть в полёте на финальной сборке: индекс 0 | exit 0; [лог](../Routes/ui-quid-death3-1080/player.log) |
| `ui-fix11-menu-1080` | 1920×1080 | Регресс меню на сборке `17:03:19` | exit 0; [главная](../Routes/ui-fix11-menu-1080/main-filled.png) · [лог](../Routes/ui-fix11-menu-1080/player.log) |
| `ui-fix11-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix11-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix11-pause-hover-1080/player.log) |
| `ui-fix11-debug-800x600` | 800×600 | F1 на 800×600 на финальной сборке | exit 0; [F1 800×600](../Routes/ui-fix11-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix11-debug-800x600/player.log) |
| `ui-fix11-newgame-1080` | 1920×1080 | Регресс новой игры из меню на финальной сборке: `PrivetDr`, старт сцены | exit 0; [кадр старта](../Routes/ui-fix11-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix11-newgame-1080/player.log) |
| `ui-fix11-folio-1080` | 1920×1080 | Регресс фолианта на финальной сборке: медальоны, карточки, стрелки | exit 0; [серебряная серия](../Routes/ui-fix11-folio-1080/folio-silver.png) · [лог](../Routes/ui-fix11-folio-1080/player.log) |
| `ui-fix11-dialogs-800x600` | 800×600 | Диалоги подтверждения выхода и перезаписи на 800×600: кнопки и текст помещаются, обрезки нет | exit 0; [подтверждение перезаписи](../Routes/ui-fix11-dialogs-800x600/overwrite-page.png) · [лог](../Routes/ui-fix11-dialogs-800x600/player.log) |
| `ui-quid-next7-1080` | 1920×1080 | Матч 1 из сейва хаба на сборке `17:15:12` с `--verify-npc-ground`: старт без урона и respawn, **NRE 0** | exit 0; [лог](../Routes/ui-quid-next7-1080/player.log) |
| `ui-quid-page2-1080` | 1920×1080 | Страница результатов на сборке `17:15:12` с `--verify-npc-ground`: «Сыграно матчей: 2, Побед: 1», **NRE 0** | exit 0; [результаты](../Routes/ui-quid-page2-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page2-1080/player.log) |
| `ui-quid-play2-1080` | 1920×1080 | Автопилот матча 2 (Слизерин): победа 150–110, возврат в хаб без урона, слот с `quidditchMatchIndex 3` и результатами 0–2 | exit 0; [лог](../Routes/ui-quid-play2-1080/player.log) |
| `ui-quid-page3-1080` | 1920×1080 | Страница результатов после двух побед: «Сыграно матчей: 3, Побед: 2», счёт 0:150, 150:120, 150:110 | exit 0; [результаты](../Routes/ui-quid-page3-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page3-1080/player.log) |
| `ui-quid-play3-1080` | 1920×1080 | Автопилот матча 3: победа 150–120, слот с `quidditchMatchIndex 4`, без урона; NRE 0 | exit 0; [лог](../Routes/ui-quid-play3-1080/player.log) |
| `ui-quid-play4-1080` | 1920×1080 | Автопилот матча 4: победа 150–120, слот с `quidditchMatchIndex 5`, без урона; NRE 0 | exit 0; [лог](../Routes/ui-quid-play4-1080/player.log) |
| `ui-quid-play5-1080` | 1920×1080 | До исправления (`17:15:12`), финальный матч при 40 HP: после входа в траншею `Harry damaged 60 (raw 50)`, смерть и respawn, результат не записан | exit 0; [лог](../Routes/ui-quid-play5-1080/player.log) |
| `ui-quid-play5b-1080` | 1920×1080 | После исправления (`17:33:59`), финальный матч при 40 HP: победа 160–120, `LeaveTrenchRun`/`WonQuidditch`, возврат в хаб без урона и respawn, все шесть результатов заполнены | exit 0; [церемония, субтитр](../Routes/ui-quid-play5b-1080/auto-105.png) · [церемония крупно](../Routes/ui-quid-play5b-1080/auto-120.png) · [лог](../Routes/ui-quid-play5b-1080/player.log) |
| `ui-quid-page4-1080` | 1920×1080 | Экран результатов после финала: «Сыграно матчей: 6, Побед: 5», все шесть карточек заполнены | exit 0; [результаты](../Routes/ui-quid-page4-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page4-1080/player.log) |
| `ui-quid-play5c-1080` | 1920×1080 | Повторный финальный матч на финальной сборке: победа 160–120, траншея, `WonQuidditch`, возврат в хаб без урона; NRE 0 | exit 0; [лог](../Routes/ui-quid-play5c-1080/player.log) |
| `ui-quid-loss-final-a-1080` | 1920×1080 | Сцена поражения `00308QuidditchLOSS_Seeker.int` на финальной сборке: start→finish, возврат в `Grounds_hub` | exit 0; [лог](../Routes/ui-quid-loss-final-a-1080/player.log) |
| `ui-quid-loss-final-b-1080` | 1920×1080 | Повтор сцены поражения на финальной сборке | exit 0; [лог](../Routes/ui-quid-loss-final-b-1080/player.log) |
| `ui-quid-death5c-1080` | 1920×1080 | Смерть в полёте на финальной сборке: `event=HarryDie`, `HarryDie`-сцена начата, индекс 0; сцена не завершена до `stop` | exit 0; [лог](../Routes/ui-quid-death5c-1080/player.log) |
| `ui-quid-death5f-1080` | 1920×1080 | Смерть в полёте на финальной сборке: `event=HarryDie`, `HarryDie` start→finish, индекс 0, результат 0–150 | exit 0; [лог](../Routes/ui-quid-death5f-1080/player.log) |
| `ui-quid-death5g-1080` | 1920×1080 | Второй полный прогон смерти на финальной сборке: `HarryDie` start→finish, индекс 0 | exit 0; [лог](../Routes/ui-quid-death5g-1080/player.log) |
| `ui-fix20-pause-quit-1080` | 1920×1080 | Пауза → «Выйти» (подтверждение выхода): стрелка влево переводит фокус на «Да», Return штатно завершает приложение | exit 0; [фокус на «Да»](../Routes/ui-fix20-pause-quit-1080/quit-yes-focus.png) · [лог](../Routes/ui-fix20-pause-quit-1080/player.log) |
| `ui-fix20-menu-quit2-1080` | 1920×1080 | Главное меню → подтверждение выхода: `UpArrow` на «Выйти», `Return` штатно завершает приложение | exit 0; [фокус на «Выйти»](../Routes/ui-fix20-menu-quit2-1080/quit-focus-button.png) · [лог](../Routes/ui-fix20-menu-quit2-1080/player.log) |
| `ui-fix17-pages-800x600` | 800×600 | Страница «Изученные заклинания» на 800×600: 7 русских названий, включая «Скурж» и «Спонгифай», без обрезки | exit 0; [страница](../Routes/ui-fix17-pages-800x600/duel.png) · [лог](../Routes/ui-fix17-pages-800x600/player.log) |
| `ui-fix17-pages-1080` | 1920×1080 | То же на 1080p: «Алохомора», «Люмос», «Флипендо», «Диффиндо», «Скурж», «Спонгифай», «Риктусемпра» | exit 0; [страница](../Routes/ui-fix17-pages-1080/duel.png) · [лог](../Routes/ui-fix17-pages-1080/player.log) |
| `ui-fix18-debug-800x600` | 800×600 | F1 «Заклинания» на 800×600: «Скурж» и «Спонгифай», остальные подписи без изменений | exit 0; [вкладка](../Routes/ui-fix18-debug-800x600/debug-spells.png) · [лог](../Routes/ui-fix18-debug-800x600/player.log) |
| `ui-fix18-debug-1080` | 1920×1080 | То же на 1080p | exit 0; [вкладка](../Routes/ui-fix18-debug-1080/debug-spells.png) · [лог](../Routes/ui-fix18-debug-1080/player.log) |
| `ui-fix19-pages-800x600` | 800×600 | Страница «Изученные заклинания» на финальной сборке: все 7 русских названий, включая «Скурж» и «Спонгифай» | exit 0; [страница](../Routes/ui-fix19-pages-800x600/duel.png) · [лог](../Routes/ui-fix19-pages-800x600/player.log) |
| `ui-fix19-options-sound-800x600` | 800×600 | Страница «Настройка звука» на 800×600: два ползунка и подписи помещаются, возврат в «Настройки» | exit 0; [звук](../Routes/ui-fix19-options-sound-800x600/sound-page.png) · [лог](../Routes/ui-fix19-options-sound-800x600/player.log) |
| `ui-fix19-options-controls-800x600` | 800×600 | Страница «Управление» главного меню на 800×600: все элементы и кнопки помещаются | exit 0; [управление](../Routes/ui-fix19-options-controls-800x600/controls-page.png) · [лог](../Routes/ui-fix19-options-controls-800x600/player.log) |
| `ui-fix19-options-video-confirm` | Смена разрешения с 800×600 на 960×540: диалог «Сохранить параметры экрана?» помещается, Escape возвращает 800×600 | exit 0; [диалог](../Routes/ui-fix19-options-video-confirm/confirm-video.png) · [после отмены](../Routes/ui-fix19-options-video-confirm/after-cancel.png) · [лог](../Routes/ui-fix19-options-video-confirm/player.log) |
| `ui-fix14-menu-1080` | 1920×1080 | Регресс меню на сборке `17:33:59` | exit 0; [главная](../Routes/ui-fix14-menu-1080/main-filled.png) · [лог](../Routes/ui-fix14-menu-1080/player.log) |
| `ui-fix14-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix14-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix14-pause-hover-1080/player.log) |
| `ui-fix14-debug-800x600` | 800×600 | F1 на 800×600 на финальной сборке | exit 0; [F1 800×600](../Routes/ui-fix14-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix14-debug-800x600/player.log) |
| `ui-fix14-newgame-1080` | 1920×1080 | Новая игра из меню на финальной сборке: `PrivetDr`, старт сцены | exit 0; [кадр старта](../Routes/ui-fix14-newgame-1080/after-newgame-start.png) · [лог](../Routes/ui-fix14-newgame-1080/player.log) |
| `ui-quid-play0-1080` | 1920×1080 | Свежий матч 0 автопилотом на финальной сборке: победа 150–130, слот с `quidditchMatchIndex 1`, результат 0 записан, без урона; NRE 0 | exit 0; [лог](../Routes/ui-quid-play0-1080/player.log) |
| `ui-quid-death4-1080` | 1920×1080 | Смерть в полёте на финальной сборке: `event=HarryDie`, индекс остался 0 | exit 0; [лог](../Routes/ui-quid-death4-1080/player.log) |
| `savecaption-800x600c` | 800×600 | Уведомление «Сохранение игры» при входе в save point на 800×600: подпись показана по центру, затем скрыта | exit 0; [во время сохранения](../Routes/savecaption-800x600c/save-caption.png) · [после](../Routes/savecaption-800x600c/save-after.png) · [лог](../Routes/savecaption-800x600c/player.log) |
| `cardfx-800x600` | 800×600 | Подбор карточки волшебника (бронзовая) на 800×600: вспышка, частицы, счётчик в HUD | exit 0; [HUD после подбора](../Routes/cardfx-800x600/card-after.png) · [лог](../Routes/cardfx-800x600/player.log) |
| `ui-fix15-debug-scroll-spells-800x600` | 800×600 | Прокрутка вкладки F1 «Заклинания» колесом мыши на 800×600 работает | exit 0; [после прокрутки](../Routes/ui-fix15-debug-scroll-spells-800x600/spells-after.png) · [лог](../Routes/ui-fix15-debug-scroll-spells-800x600/player.log) |
| `celebrate-bronze-800x600` | 800×600 | Празднование 10-й бронзовой карточки: частицы, счётчик 10, `celebration ended` | exit 0; [празднование](../Routes/celebrate-bronze-800x600/celebrate-1.png) · [лог](../Routes/celebrate-bronze-800x600/player.log) |
| `ui-fix15-newgame-ultrawide` | 1920×800 | Новая игра из меню на 2.4:1: страница слотов и старт `PrivetDr` | exit 0; [слот 2](../Routes/ui-fix15-newgame-ultrawide/newgame-slot2.png) · [старт](../Routes/ui-fix15-newgame-ultrawide/after-newgame-start.png) · [лог](../Routes/ui-fix15-newgame-ultrawide/player.log) |
| `ui-fix15-continue2-800x600` | 800×600 | «Продолжить» загружает самый свежий слот 2 (`Entryhall_hub`), старт без ошибок | exit 0; [после загрузки](../Routes/ui-fix15-continue2-800x600/after-continue.png) · [лог](../Routes/ui-fix15-continue2-800x600/player.log) |
| `ui-fix15-pages-challenges-800x600` | 800×600 | Заполненная страница «Испытания» (5 записей) и «Изученные заклинания» на 800×600 — всё помещается | exit 0; [испытания](../Routes/ui-fix15-pages-challenges-800x600/challenges.png) · [заклинания](../Routes/ui-fix15-pages-challenges-800x600/duel.png) · [лог](../Routes/ui-fix15-pages-challenges-800x600/player.log) |
| `ui-fix12-menu-1080` | 1920×1080 | Регресс меню на сборке `17:15:12` | exit 0; [главная](../Routes/ui-fix12-menu-1080/main-filled.png) · [лог](../Routes/ui-fix12-menu-1080/player.log) |
| `ui-fix12-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на финальной сборке | exit 0; [карта под курсором](../Routes/ui-fix12-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix12-pause-hover-1080/player.log) |
| `ui-fix12-debug-800x600` | 800×600 | F1 на 800×600 на финальной сборке | exit 0; [F1 800×600](../Routes/ui-fix12-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix12-debug-800x600/player.log) |
| `ui-fix12-pause-settings-800x600` | 800×600 | Подложки «Управление» и «Настройки» в паузе на 800×600: ползунок, флажки и кнопки «Назад»/«Сбросить» помещаются | exit 0; [управление](../Routes/ui-fix12-pause-settings-800x600/controls-panel.png) · [настройки](../Routes/ui-fix12-pause-settings-800x600/options-panel.png) · [лог](../Routes/ui-fix12-pause-settings-800x600/player.log) |
| `ui-fix12-pages-ultrawide` | 1920×800 | Страницы паузы на 2.4:1: очки, испытания, дуэль, квиддич, карта без обрезки | exit 0; [квиддич](../Routes/ui-fix12-pages-ultrawide/quidditch.png) · [лог](../Routes/ui-fix12-pages-ultrawide/player.log) |
| `ui-fix12-folio-ultrawide` | 1920×800 | Фолиант на 2.4:1: карточка, описание, медальоны и стрелки страниц помещаются | exit 0; [серебряная серия](../Routes/ui-fix12-folio-ultrawide/folio-silver.png) · [лог](../Routes/ui-fix12-folio-ultrawide/player.log) |
| `ui-fix13-pause-settings-4x3` | 1024×768 | Подложки «Управление» и «Настройки» в паузе на 4:3: ползунок, флажки и кнопки помещаются | exit 0; [управление](../Routes/ui-fix13-pause-settings-4x3/controls-panel.png) · [настройки](../Routes/ui-fix13-pause-settings-4x3/options-panel.png) · [лог](../Routes/ui-fix13-pause-settings-4x3/player.log) |
| `ui-quid-page-1080` | 1920×1080 | Экран результатов квиддича на реальном сейве после победы в матче 1: «Сыграно матчей: 2, Побед: 1», счёт 0:150 и 150:120 | exit 0; [результаты](../Routes/ui-quid-page-1080/quidditch-results.png) · [лог](../Routes/ui-quid-page-1080/player.log) |

| `ui-newgame-start4-1080` | 1920×1080 | Финальная сборка: новая игра из меню (пустой профиль, слот 2) до `PrivetDr.unr GState000` с кадром загруженного старта | exit 0; [меню](../Routes/ui-newgame-start4-1080/main-empty.png) · [слот 2](../Routes/ui-newgame-start4-1080/newgame-slot2.png) · [старт на PrivetDr](../Routes/ui-newgame-start4-1080/after-newgame-start.png) · [лог](../Routes/ui-newgame-start4-1080/player.log) |
| `ui-fix5-menu-1080` | 1920×1080 | Регресс главного меню на финальной сборке | exit 0; [главная](../Routes/ui-fix5-menu-1080/main-filled.png) · [лог](../Routes/ui-fix5-menu-1080/player.log) |

Первый прогон `ui-fix3-continue-long-1080` завершился таймаутом 120 с (карта успела загрузиться, но длинные `wait 40` + `wait 6` не уложились в лимит); повтор `ui-fix3-continue-long2-1080` с лимитом 180 с прошёл. Это ограничение времени прогона, а не дефект игры.

### Прогоны предыдущих сборок (история)

Основные прогоны (кнопки/швы/фокус) выполнены на сборке `14:49:25`, иконок фолианта — на `14:55:40`, mipmaps — на `14:58:53`, финальные прогоны фолианта, паузы, меню и заглушек — на `15:01:27`. В журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed`, `ERROR`.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-visual-final-pause-1080` | 1920×1080 | Пауза: отсутствие швов на шапке/подвале, свечение фокуса на «Продолжить игру», после Tab — на гербе и карте, подсказки фокуса, модалка выхода | exit 0; [фокус на «Продолжить игру»](../Routes/ui-visual-final-pause-1080/hint-before.png) · [фокус на гербе](../Routes/ui-visual-final-pause-1080/hint-houses.png) · [фокус на карте](../Routes/ui-visual-final-pause-1080/hint-map.png) · [модалка, «Нет»](../Routes/ui-visual-final-pause-1080/hint-quit-no.png) · [лог](../Routes/ui-visual-final-pause-1080/player.log) |
| `ui-visual-pause2-720` | 1280×720 | То же на 720p (там шов был заметнее всего) | exit 0; [главная паузы](../Routes/ui-visual-pause2-720/hint-before.png) · [фокус на гербе](../Routes/ui-visual-pause2-720/hint-houses.png) · [лог](../Routes/ui-visual-pause2-720/player.log) |
| `ui-visual-hdoff-pause-720` | 1280×720 | HD off: исходные текстуры паузы, затухание торцов и свечение | exit 0; [главная паузы](../Routes/ui-visual-hdoff-pause-720/hint-before.png) · [лог](../Routes/ui-visual-hdoff-pause-720/player.log) |
| `ui-visual-final-settings-1080` | 1920×1080 | Страницы «Управление» и «Настройки» FrontEnd: новые кнопки, свечение на строке/кнопке, слайдер и чекбоксы | exit 0; [управление](../Routes/ui-visual-final-settings-1080/controls-panel.png) · [настройки](../Routes/ui-visual-final-settings-1080/options-panel.png) · [лог](../Routes/ui-visual-final-settings-1080/player.log) |
| `ui-visual-final-menu-1080` | 1920×1080 | Главное меню с двумя сохранениями: кнопки, «Продолжить» со свечением, «Новая игра», «Загрузить игру», настройки из меню | exit 0; [главная](../Routes/ui-visual-final-menu-1080/main-filled.png) · [новая игра](../Routes/ui-visual-final-menu-1080/newgame-filled.png) · [загрузка](../Routes/ui-visual-final-menu-1080/loadgame-filled.png) · [настройки из меню](../Routes/ui-visual-final-menu-1080/options-from-menu.png) · [лог](../Routes/ui-visual-final-menu-1080/player.log) |
| `ui-visual-final-menu-720` | 1280×720 | То же на 720p | exit 0; [главная](../Routes/ui-visual-final-menu-720/main-filled.png) · [загрузка](../Routes/ui-visual-final-menu-720/loadgame-filled.png) · [лог](../Routes/ui-visual-final-menu-720/player.log) |
| `ui-visual-final-empty-1080` | 1920×1080 | Пустой профиль: главная, «Новая игра», пустая загрузка, свечение на слоте | exit 0; [главная](../Routes/ui-visual-final-empty-1080/main-empty.png) · [новая игра](../Routes/ui-visual-final-empty-1080/newgame-empty.png) · [лог](../Routes/ui-visual-final-empty-1080/player.log) |
| `ui-visual-final-hdoff-menu-1080` | 1920×1080 | HD off: исходные текстуры кнопок/рамок, свечение MagicFocus | exit 0; [главная](../Routes/ui-visual-final-hdoff-menu-1080/main-filled.png) · [лог](../Routes/ui-visual-final-hdoff-menu-1080/player.log) |
| `ui-visual-final-debug-1080` | 1920×1080 | Панель F1 с новыми кнопками FrontEnd | exit 0; [вкладка «Уровень»](../Routes/ui-visual-final-debug-1080/debug-level.png) · [лог](../Routes/ui-visual-final-debug-1080/player.log) |
| `ui-visual-final-pages-1080` | 1920×1080 | Полный прежний маршрут по всем страницам паузы | exit 0; [лог](../Routes/ui-visual-final-pages-1080/player.log) |
| `ui-visual-final-folio-1080` | 1920×1080 | Клавиатурная навигация в фолианте | exit 0; [лог](../Routes/ui-visual-final-folio-1080/player.log) |
| `ui-visual-folio-icons-1080` | 1920×1080 | Новые медальоны серий в фолианте: золото/серебро/бронза, выбранная серия с кремовым контуром | exit 0; [серебряная серия](../Routes/ui-visual-folio-icons-1080/folio-silver.png) · [бронзовая серия](../Routes/ui-visual-folio-icons-1080/folio-bronze.png) · [лог](../Routes/ui-visual-folio-icons-1080/player.log) |
| `ui-visual-folio-icons-720` | 1280×720 | То же на 720p | exit 0; [серебряная серия](../Routes/ui-visual-folio-icons-720/folio-silver.png) · [лог](../Routes/ui-visual-folio-icons-720/player.log) |
| `ui-visual-folio-pages-1080` | 1920×1080 | Новые стрелки страниц (левая и правая) и медальоны на многокраничном листании | exit 0; [бронзовая серия, стр. 1](../Routes/ui-visual-folio-pages-1080/pages-1-card2.png) · [лог](../Routes/ui-visual-folio-pages-1080/player.log) |
| `ui-visual-final2-folio-1080` | 1920×1080 | Финальная сборка: гладкие заглушки в полосе и крупном слоте, медальоны, стрелки | exit 0; [серебряная серия с заглушками](../Routes/ui-visual-final2-folio-1080/folio-silver.png) · [крупная заглушка](../Routes/ui-visual-final2-folio-1080/folio-gold-regular.png) · [лог](../Routes/ui-visual-final2-folio-1080/player.log) |
| `ui-visual-final2-folio-720` | 1280×720 | То же на 720p | exit 0; [серебряная серия](../Routes/ui-visual-final2-folio-720/folio-silver.png) · [лог](../Routes/ui-visual-final2-folio-720/player.log) |
| `ui-visual-final2-folio-pages-1080` | 1920×1080 | Многокраничное листание и обе стрелки на финальной сборке | exit 0; [бронзовая серия, стр. 1](../Routes/ui-visual-final2-folio-pages-1080/pages-1-card2.png) · [лог](../Routes/ui-visual-final2-folio-pages-1080/player.log) |
| `ui-visual-final2-pause-1080` | 1920×1080 | Пауза на финальной сборке: швы, свечение фокуса | exit 0; [главная паузы](../Routes/ui-visual-final2-pause-1080/hint-before.png) · [лог](../Routes/ui-visual-final2-pause-1080/player.log) |
| `ui-visual-final2-menu-1080` | 1920×1080 | Главное меню на финальной сборке: кнопки, свечение, слоты | exit 0; [главная](../Routes/ui-visual-final2-menu-1080/main-filled.png) · [лог](../Routes/ui-visual-final2-menu-1080/player.log) |
| `ui-visual-final2-pages-1080` | 1920×1080 | Полный регресс страниц паузы на финальной сборке | exit 0; [лог](../Routes/ui-visual-final2-pages-1080/player.log) |

Промежуточные кадры сохранены для сравнения: `ui-visual-menu-1080` — первые кнопки с широкой светлой полосой и наложенными нижними линиями; `ui-visual-menu2-1080` — более тонкий блик; `ui-visual-pause-720` — стык торцов без затухания, где шов ещё виден. Аудит инвентаря: `screens=48 elements=256 interactive=117 info=119 decorative=20`, `bindings=24 imgu_sources=30`, `windows_ui=59 pause_ui=65 debug_ui=70`; журналы [audit-1.log](../UiInventory/audit-1.log) и [audit-2.log](../UiInventory/audit-2.log) совпадают.

## Ограничения

- Наведение и фокус проверены через QA-указатель (`hover`/`fehover`), клавиатурную навигацию и физическую системную мышь (`ui-realhover-menu2-1080`, `ui-realhover-pause-clean-1080`). Реальные клики мышью проверены на кнопке «Новая игра», иконках «Карта» и «Управление», кнопке «Назад» в настройках и флажке «Прицел» (`ui-realclick-menu-1080`, `ui-realclick-pause-map2-1080`, `ui-realclick-controls-1080`, `ui-realclick-settings-back-1080`, `ui-realclick-settings-checkbox3-1080`; последний — с изолированным `--config-dir`). Также проверено реальное перетаскивание ползунка чувствительности мыши (`ui-real-drag-slider-1080`, изолированный `--config-dir`, 1,0× → 1,7×, `MouseSensitivity=8.5`). Остальные кнопки и элементы внутри страниц проверялись клавиатурой и по ассетам.
- Искры и «дыхание» свечения анимированы по `Time.unscaledTime`; на статичном кадре видна одна фаза. Позиции элементов не меняются.
- Силуэт иконки строится из читаемой копии текстуры; для иконок паузы и кнопок подтверждения `ReadIcon` теперь вызывается с `readable: true`. Если текстура нечитаема или полностью непрозрачна, `MagicFocus` использует скруглённое свечение вместо силуэта.
- Пустые карточки фолианта намеренно возвращены к прежним Lanczos-версиям (по требованию пользователя), поэтому их ступенчатый вид при HD — ожидаемое состояние, а не регрессия.
- С выключенным HD (`HP2_HD_TEXTURES=0`) берутся исходные ассеты игры: заглушки и иконки фолианта остаются прежними; готовые кнопки FrontEnd одинаковы в обоих режимах, так как это ресурсы игры.
- Реальная проверка велась на кадрах 1080p, 720p, 800×600, 1024×768 (4:3) и 1920×800 (2.4:1). На 800×600 панель F1 показывает три строки списка карт; кнопка загрузки уровня и подвал видны (`ui-fix7-debug-800x600`), все страницы паузы, фолиант и страницы настроек также помещаются (`ui-fix7-pages-800x600`, `ui-fix7-folio-800x600`, `ui-fix8-options-800x600`). Попытки запуска 2560×1080 и 2560×1440 на этом стенде Windows/Unity ограничила окном 1920×1080 (`ui-fix5-menu-21x9`, `ui-fix5-menu-1440p` фактически дали 1920×1080), поэтому настоящие 21:9, 1440p и 4K отдельно не проверены. Ультраширокая геометрия вместо этого проверена окном 1920×800: меню, пауза и F1 — `ui-fix5-*-ultrawide`. На 4:3 дополнительно проверены все страницы паузы и фолиант (`ui-fix6-pages-4x3`, `ui-fix6-folio-4x3`). Размеры свечения масштабируются вместе с логической сеткой IMGUI.
