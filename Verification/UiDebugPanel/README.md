# Панель F1 в едином стиле игры

> **Актуальное состояние (сборка `2026-12-29 18:58:16 +01:00`).** Панель F1 использует готовые оригинальные `Resources/FrontEnd/buttonUp.png` и `buttonDown.png`; UIHD-подмена `buttonHover` удалена, но наведение на кнопки, вкладки и флажки подсвечивается скруглённым свечением `MagicFocus`. Вкладки переключаются клавишами ←/→, когда фокус не находится в поле ввода. Высота списка карт адаптируется к высоте окна (см. раздел ниже). Актуальные кадры F1 — [UiVisualPass](../UiVisualPass/README.md) (`ui-fix7-debug-1080`, `ui-fix7-debug-800x600`); кадры этого отчёта исторические (`14:30:13`).

## Что изменено и зачем

Панель «Дебаг кампании» (открывается по F1) имела собственную тёмную подложку, но почти все её элементы управления — кнопки, вкладки, поля ввода, флажки и полосы прокрутки — рисовались стандартным серым `GUISkin` Unity и выбивались из оформления игры. Теперь панель использует те же материалы, что и FrontEnd/настройки:

- **Подложка:** тёмно-синяя полупрозрачная заливка `rgba(0.045, 0.06, 0.11, 0.95)`, тонкая золотая рамка `rgba(1, 0.87, 0.54, 0.55)` и золотая акцентная линия сверху; максимальный размер увеличен до 880×700, фон вокруг затемнён сильнее (0.62).
- **Шрифты и цвета:** заголовок 24 px золотой, названия секций 15 px золотые, обычные подписи 15 px белые, пояснения 14 px приглушённые; вкладки и кнопки — 15 px полужирные.
- **Кнопки:** те же игровые текстуры `FrontEnd/buttonUp` и `buttonDown`, что и в настройках; рамка 9-slice и отступы как у FrontEnd, белый текст с золотым при наведении (на момент этого отчёта использовалась отдельная `buttonHover`, позже удалена).
- **Вкладки («Уровень», «Гарри», «Заклинания», «Прогресс»), режимы заклинаний, страницы прогресса и группы карточек:** стандартный `GUILayout.Toolbar` заменён на собственные сегментированные кнопки `Segments`; выбранный сегмент — текстура наведения и золотой текст. В этой версии Unity у `GUISkin` нет полей `toolbar`/`toolbarButton`, поэтому стилизовать штатный Toolbar напрямую нельзя.
- **Поля ввода:** тёмная заливка, тонкая золотая рамка (золотая ярче при фокусе), белый текст 15 px.
- **Флажки:** игровые `CheckBoxOn`/`CheckBoxOff` размером 24×24, кликабельна и подпись; заменены все три `GUILayout.Toggle` (запуск сюжета, «Неуязвимость», список карточек).
- **Полоса прокрутки:** тёмный трек и коричнево-золотой бегунок 12 px, кнопки-стрелки скрыты.
- **Список карт:** строки увеличены до 30 px, область прокрутки — 216 px (шесть полных строк без обрезанного края); стрелки выбора состояния/старта — 34×28 px.

Все элементы и их поведение сохранены: те же поля, кнопки, команды и порядок вкладок. Стили строятся один раз как **отдельная копия `GUISkin`** (`ScriptableObject.CreateInstance<GUISkin>()`), которая подменяет нужные поля и устанавливается только на время `CampaignDebugPanel.Draw`; глобальный `GUI.skin` паузы и FrontEnd не затрагивается, восстановление — в `finally`. Текстуры грузятся через `UiTextureOverrides.TryLoad("FrontEnd", ...)` (HD on) с откатом на `Resources/FrontEnd/...` (HD off).

Затронутые файлы:

- [CampaignDebugPanel.cs](../../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs) — стили, приватный скин, `ToggleCheck`, `Segments`, `Image`, `Solid`, `Border`, `ShowTab`; подложка, размеры полей и списка карт.
- [CampaignPlayer.cs](../../Unity/Assets/Scripts/Player/CampaignPlayer.cs) — `ToggleDebugPanel` (F1 и QA используют один путь) и `ShowDebugTab`.
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) — QA-команды `debug` (открыть/закрыть панель) и `debugtab <вкладка> [страница прогресса]`.
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — 53 строки-якоря `DBG` перенумерованы по содержимому, исправлены якоря F1/Escape у `PLAYER`, обновлено описание панели; состав и количество позиций не менялись.

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 14:30:13 +01:00**.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `798FC580ECC5CA50313B0C41542BCE49AE820DE3B93A37BBD812BBD851EB7F27`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал финальной сборки: [build-6.log](build-6.log). Ошибок компиляции и исключений сборки нет.

История промежуточных сборок этой темы (сохранены журналы): `build.log` — неудачная компиляция первой версии из-за отсутствующих у `GUISkin` полей `toolbar`; [build-2.log](build-2.log) — первый удачный вариант (`14:27:07`, DLL `ACBD2E0C…`); [build-3.log](build-3.log) — увеличены строки списка карт (`14:28:31`); [build-4.log](build-4.log) и [build-5.log](build-5.log) — промежуточные варианты высоты списка и объединение F1/QA-пути (`14:29:25`, DLL `810339E8…`). Финальные кадры сняты только с `14:30:13`.

## Проверка

Вход [debug-panel.input](debug-panel.input): открыть панель, снять вкладку «Уровень», переключиться на «Гарри», «Заклинания», «Прогресс», страницу «Карточки», вернуться на «Уровень», закрыть панель, подождать 0.5 с (проверка, что время игры снова идёт) и снять игровой кадр.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-debug-panel-final-1080` | 1920×1080 | Все четыре вкладки, страница карточек, закрытие панели и возврат в игру | exit 0; [Уровень](../Routes/ui-debug-panel-final-1080/debug-level.png) · [Гарри](../Routes/ui-debug-panel-final-1080/debug-harry.png) · [Заклинания](../Routes/ui-debug-panel-final-1080/debug-spells.png) · [Прогресс](../Routes/ui-debug-panel-final-1080/debug-progress.png) · [Карточки](../Routes/ui-debug-panel-final-1080/debug-cards.png) · [после закрытия](../Routes/ui-debug-panel-final-1080/after-debug.png) · [лог](../Routes/ui-debug-panel-final-1080/player.log) |
| `ui-debug-panel-final-720` | 1280×720 | То же на 720p | exit 0; [Уровень](../Routes/ui-debug-panel-final-720/debug-level.png) · [Карточки](../Routes/ui-debug-panel-final-720/debug-cards.png) · [лог](../Routes/ui-debug-panel-final-720/player.log) |
| `ui-debug-regress-pages-1080` | 1920×1080 | Полный прежний маршрут по всем страницам паузы после подмены скина | exit 0; [лог](../Routes/ui-debug-regress-pages-1080/player.log) |
| `ui-debug-regress-hint-1080` | 1920×1080 | Прежний маршрут подсказок клавиатурного фокуса | exit 0; [лог](../Routes/ui-debug-regress-hint-1080/player.log) |
| `ui-debug-regress-folio-1080` | 1920×1080 | Прежний маршрут клавиатурной навигации в фолианте | exit 0; [лог](../Routes/ui-debug-regress-folio-1080/player.log) |

Во всех прогонах в журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed`, `ERROR`. Закрытие панели подтверждено завершившейся командой `wait 0.5` (при `Time.timeScale = 0` она бы не завершилась) и кадром `after-debug.png` с обычной игрой. Инвентарь: 48 экранов, 256 позиций, 24 привязки, 29 файлов отрисовки; аудит без ошибок.

## Свечение при наведении (сборка `2026-12-29 15:42:30 +01:00`)

Все вызовы `GUILayout.Button` в панели заменены обёрткой `Button`: она получает тот же прямоугольник через `GUILayoutUtility.GetRect`, при наведении рисует `MagicFocus.Rounded(rect, 7f)` **под** кнопкой и затем вызывает `GUI.Button`. Разметка, размеры, стили, действия и `GUI.enabled` сохранены; `Choice` переведён из статического в обычный метод, чтобы использовать обёртку. Свечение появляется у кнопок, вкладок и флажков при наведении и не зависит от того, выбрана ли вкладка.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | ---: | --- | --- | --- |
| `ui-fix4-debug-1080` | 1920×1080 | Все вкладки и страницы F1 после добавления обёртки; вёрстка не изменилась | exit 0; [вкладка «Уровень»](../Routes/ui-fix4-debug-1080/debug-level.png) · [лог](../Routes/ui-fix4-debug-1080/player.log) |
| `ui-fix4-debug-720` | 1280×720 | То же на 720p | exit 0; [вкладка «Уровень»](../Routes/ui-fix4-debug-720/debug-level.png) · [лог](../Routes/ui-fix4-debug-720/player.log) |
| `ui-fix5-debug-4x3` | 1024×768 | 4:3: панель F1 целиком помещается, вкладки/поля/кнопки не обрезаны | exit 0; [вкладка «Уровень»](../Routes/ui-fix5-debug-4x3/debug-level.png) · [лог](../Routes/ui-fix5-debug-4x3/player.log) |
| `ui-fix5-debug-ultrawide` | 1920×800 | 2.4:1: панель F1 по центру, все вкладки и поля видны | exit 0; [вкладка «Уровень»](../Routes/ui-fix5-debug-ultrawide/debug-level.png) · [лог](../Routes/ui-fix5-debug-ultrawide/player.log) |
| `ui-fix4-debughover3-1080` | 1920×1080 | Физическая мышь заранее переставлена на вкладку «Гарри»; панель открылась с подсвеченной вкладкой, остальные без свечения | exit 0; [наведение на «Гарри»](../Routes/ui-fix4-debughover3-1080/debug-level.png) · [лог](../Routes/ui-fix4-debughover3-1080/player.log) |
| `ui-fix4-menu-1080` | 1920×1080 | Регресс главного меню на новой сборке | exit 0; [главная](../Routes/ui-fix4-menu-1080/main-filled.png) · [лог](../Routes/ui-fix4-menu-1080/player.log) |
| `ui-fix4-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы на новой сборке | exit 0; [карта под курсором](../Routes/ui-fix4-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix4-pause-hover-1080/player.log) |
| `ui-fix4-pages-1080` | 1920×1080 | Полный регресс страниц паузы на новой сборке | exit 0; [лог](../Routes/ui-fix4-pages-1080/player.log) |

`Assembly-CSharp.dll` в этой сборке — SHA-256 `9CD653C9A3F04873248E18D66F59FEB7B3D55DC42265FF8C5916F8F740E0D152`; журнал [build-13.log](../UiVisualPass/build-13.log). Предыдущая попытка [build-12.log](../UiVisualPass/build-12.log) не скомпилировалась из-за статического `Choice` при обращении к обёртке; исправлено.

## Клавиатурные вкладки (сборка `2026-12-29 15:58:13 +01:00`)

В `CampaignDebugPanel.Draw` перед отрисовкой обрабатываются `KeyDown` клавиш ←/→. Переключение происходит только при `GUIUtility.keyboardControl == 0`, то есть когда фокус не находится в поле ввода; при переключении сбрасывается прокрутка и событие помечается `Use()`. В подзаголовок панели добавлена подсказка `←/→ — вкладки`. Кнопки, поля, флажки и их действия не менялись.

Для проверки при открытой F1 (время игры остановлено, `Time.timeScale = 0`) в [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) добавлена тестовая команда `waitr <сек>` — ожидание по `Time.realtimeSinceStartup`. Она не влияет на обычные прогоны.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | ---: | --- | --- | --- |
| `ui-fix6-debug-keys-1080` | 1920×1080 | Физические клавиши Right: `Уровень` → `Гарри` → `Заклинания`; кадры до/после каждого нажатия | exit 0; [Уровень](../Routes/ui-fix6-debug-keys-1080/debug-tab0.png) · [Гарри](../Routes/ui-fix6-debug-keys-1080/debug-tab1.png) · [Заклинания](../Routes/ui-fix6-debug-keys-1080/debug-tab2.png) · [лог](../Routes/ui-fix6-debug-keys-1080/player.log) |
| `ui-fix6-debug-wrap-1080` | 1920×1080 | Физический Left с первой вкладки: переход на последнюю «Прогресс» (циклическое переключение) | exit 0; [«Прогресс» после Left](../Routes/ui-fix6-debug-wrap-1080/wrap-after.png) · [лог](../Routes/ui-fix6-debug-wrap-1080/player.log) |
| `ui-fix6-debug-field-1080` | 1920×1080 | Физический клик в поле «Поиск карты» и Right при фокусе в поле: вкладка остаётся «Уровень» | exit 0; [вкладка не сменилась](../Routes/ui-fix6-debug-field-1080/field-after.png) · [лог](../Routes/ui-fix6-debug-field-1080/player.log) |
| `ui-fix6-debug-click-1080` | 1920×1080 | Физический клик мышью по вкладке «Гарри» через обёртку `Button`: вкладка открывается | exit 0; [«Гарри» после клика](../Routes/ui-fix6-debug-click-1080/click-after.png) · [лог](../Routes/ui-fix6-debug-click-1080/player.log) |
| `ui-fix6-debug-checkbox2-1080` | 1920×1080 | Физический клик по флажку «Неуязвимость»: флажок переключился, внизу «Изменено полей 1»; применять не стали | exit 0; [флажок включён](../Routes/ui-fix6-debug-checkbox2-1080/checkbox-after.png) · [лог](../Routes/ui-fix6-debug-checkbox2-1080/player.log) |
| `ui-fix6-debug-maprow-1080` | 1920×1080 | Физический клик по строке `Adv11aCorridor` в прокручиваемом списке: карта выбрана, кнопка стала «Загрузить Adv11aCorridor»; без применения | exit 0; [карта выбрана](../Routes/ui-fix6-debug-maprow-1080/map-after.png) · [лог](../Routes/ui-fix6-debug-maprow-1080/player.log) |
| `ui-fix6-debug-1080` | 1920×1080 | Все вкладки/страницы F1 после добавления клавиатурного переключения | exit 0; [Уровень](../Routes/ui-fix6-debug-1080/debug-level.png) · [лог](../Routes/ui-fix6-debug-1080/player.log) |
| `ui-fix6-debug-720` | 1280×720 | То же на 720p | exit 0; [Уровень](../Routes/ui-fix6-debug-720/debug-level.png) · [лог](../Routes/ui-fix6-debug-720/player.log) |
| `ui-fix6-debug-4x3` | 1024×768 | 4:3: подсказка `←/→ — вкладки` и шапка F1 помещаются без переноса и обрезки | exit 0; [Уровень](../Routes/ui-fix6-debug-4x3/debug-level.png) · [лог](../Routes/ui-fix6-debug-4x3/player.log) |
| `ui-fix6-debug-hdoff-1080` | 1920×1080 | `HP2_HD_TEXTURES=0`: все вкладки/страницы F1 на исходных текстурах, строк `UIHD` в журнале 0 | exit 0; [Уровень](../Routes/ui-fix6-debug-hdoff-1080/debug-level.png) · [лог](../Routes/ui-fix6-debug-hdoff-1080/player.log) |
| `ui-fix6-menu-1080` | 1920×1080 | Регресс главного меню | exit 0; [главная](../Routes/ui-fix6-menu-1080/main-filled.png) · [лог](../Routes/ui-fix6-menu-1080/player.log) |
| `ui-fix6-pages-1080` | 1920×1080 | Полный регресс страниц паузы | exit 0; [лог](../Routes/ui-fix6-pages-1080/player.log) |

`Assembly-CSharp.dll` — SHA-256 `AAA4616D0A3881DC422C19532D454C230967B2021538F208AA792E55D5CCDC99`; журнал [build-15.log](../UiVisualPass/build-15.log). Ошибок в журналах нет.

## Адаптивная высота F1 (сборка `2026-12-29 16:22:31 +01:00`)

На 800×600 панель обрезала кнопку «Загрузить уровень» и часть подвала: список карт имел фиксированную высоту 216 px, и весь столбец не помещался в окно. Теперь `MapListHeight() = Mathf.Clamp(Screen.height - 504f, 96f, 216f)`: на 800×600 список получает 96 px (три строки), на 720p и 1080p — прежние 216 px. Остальные размеры и логика не менялись.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | ---: | --- | --- | --- |
| `ui-fix7-debug-800x600` | 800×600 | Список карт 96 px (3 строки); кнопка «Загрузить Grandstaircase_hub» и весь подвал видны | exit 0; [F1 800×600](../Routes/ui-fix7-debug-800x600/debug-level.png) · [лог](../Routes/ui-fix7-debug-800x600/player.log) |
| `ui-fix7-debug-scroll-800x600` | 800×600 | Колесо мыши над списком карт: прокрутка работает, после четырёх щелчков видны `Adv7SlythComRoom`–`Adv9Aragog` | exit 0; [до](../Routes/ui-fix7-debug-scroll-800x600/scroll-before.png) · [после](../Routes/ui-fix7-debug-scroll-800x600/scroll-after.png) · [лог](../Routes/ui-fix7-debug-scroll-800x600/player.log) |
| `ui-fix15-debug-scroll-spells-800x600` | 800×600 | Колесо мыши на вкладке «Заклинания»: прокрутка работает, после четырёх щелчков видны «Меч», «Снаряд меча» и «Все по сюжету» | exit 0; [до](../Routes/ui-fix15-debug-scroll-spells-800x600/spells-before.png) · [после](../Routes/ui-fix15-debug-scroll-spells-800x600/spells-after.png) · [лог](../Routes/ui-fix15-debug-scroll-spells-800x600/player.log) |
| `ui-fix18-debug-800x600` | 800×600 | Вкладка F1 «Заклинания»: подписи «Скурж» и «Спонгифай» приведены к официальной локализации | exit 0; [вкладка](../Routes/ui-fix18-debug-800x600/debug-spells.png) · [лог](../Routes/ui-fix18-debug-800x600/player.log) |
| `ui-fix18-debug-1080` | 1920×1080 | То же на 1080p | exit 0; [вкладка](../Routes/ui-fix18-debug-1080/debug-spells.png) · [лог](../Routes/ui-fix18-debug-1080/player.log) |
| `ui-fix7-debug-1080` | 1920×1080 | Список карт по-прежнему 216 px; вёрстка не изменилась | exit 0; [F1 1080p](../Routes/ui-fix7-debug-1080/debug-level.png) · [лог](../Routes/ui-fix7-debug-1080/player.log) |
| `ui-fix7-debug-720` | 1280×720 | То же на 720p | exit 0; [F1 720p](../Routes/ui-fix7-debug-720/debug-level.png) · [лог](../Routes/ui-fix7-debug-720/player.log) |
| `ui-fix8-menu-1080` | 1920×1080 | Регресс главного меню | exit 0; [главная](../Routes/ui-fix8-menu-1080/main-filled.png) · [лог](../Routes/ui-fix8-menu-1080/player.log) |
| `ui-fix8-pause-hover-1080` | 1920×1080 | Регресс наведения/фокуса паузы | exit 0; [карта под курсором](../Routes/ui-fix8-pause-hover-1080/pause-hover-map.png) · [лог](../Routes/ui-fix8-pause-hover-1080/player.log) |
| `ui-fix8-pages-1080` | 1920×1080 | Полный регресс страниц паузы | exit 0; [лог](../Routes/ui-fix8-pages-1080/player.log) |

`Assembly-CSharp.dll` — SHA-256 `E2FCA44C41DF877696B308A1149C0B143A1942A5AEE2BF27F754FBC956DD27CA`; журнал [build-16.log](../UiVisualPass/build-16.log). Ошибок в журналах нет.

## Ограничения

- QA-команды `debug`/`debugtab` вызывают те же методы, что и обработчик F1/`ShowTab`, но не кликают мышью по вкладкам и кнопкам. На сборке `15:42:30` наведение на вкладку «Гарри» проверено физической мышью (`ui-fix4-debughover3-1080`). На сборке `15:58:13` физический клик по вкладке «Гарри» прошёл через обёртку `Button` (`ui-fix6-debug-click-1080`), клик по флажку «Неуязвимость» переключил его (`ui-fix6-debug-checkbox2-1080`; первый прогон `ui-fix6-debug-checkbox-1080` кликнул мимо из-за неверной координаты), клик по строке `Adv11aCorridor` выбрал карту (`ui-fix6-debug-maprow-1080`). Остальные кнопки F1 реальной мышью не перещёлкивались.
- В панели F1 клавишами ←/→ переключаются только вкладки; кнопки, поля, флажки и списки по-прежнему требуют мыши. Стрелки в поле ввода остаются редактированием текста.
- Скин и сгенерированные служебные текстуры (фон полей, полоса прокрутки) создаются один раз за жизнь панели и не освобождаются; объём — несколько маленьких `Texture2D`, на геймплей не влияет.
- Панель остаётся отладочной: её элементы не входят в обычное прохождение и не заменяют игровые экраны.
