# Чистые чекбоксы, ползунок и рамки FrontEnd; кнопки — оригинальные

> **Актуальное состояние (сборка `2026-12-29 18:58:16 +01:00`).** Кнопки FrontEnd больше не генерируются: используются готовые оригинальные [buttonUp.png](../../Unity/Assets/Scripts/Player/Resources/FrontEnd/buttonUp.png) и [buttonDown.png](../../Unity/Assets/Scripts/Player/Resources/FrontEnd/buttonDown.png) из ресурсов игры, а UIHD-подмены `buttonUp`/`buttonDown`/`buttonHover` удалены (`buttonHover` в ресурсах отсутствует, поэтому `keyHover = keyUp`; наведение подсвечивает `MagicFocus`). Чекбоксы, ползунок, ручка и рамки слотов `buttonThumbUp`/`buttonThumbDown` остаются перерисованными. В манифесте сейчас 96 строк (14 `redraw`, 73 `ai4`, 7 `native`, 2 `lanczos4`), в `UIHD` — 100 PNG (96 уникальных + 4 HUD-копии). Свечение фокуса и наведения — [UiVisualPass](../UiVisualPass/README.md). Разделы ниже описывают сборку `14:10:26` и сохранены как история.

## История: что было изменено в сборке `14:10:26`

Прежние HD-кнопки, чекбоксы и ползунок были AI-апскейлом маленьких исходников: кнопки (`buttonUp`, `buttonDown`) из 128×64, чекбоксы (`CheckBoxOn`, `CheckBoxOff`) из 13×12 с растяжением до 104×96, ползунок (`HP2Slider`) из 200×24 с растяжением до 800×96, ручка (`HP2SliderKnob`) из 11×21 до 44×84. Отсюда мягкие края, неровная заливка и «грубый» вид на 1080p.

Теперь:

- `buttonUp`, `buttonDown` и новый `buttonHover` были нарисованы геометрически заново в том же тёмно-фиолетовом стиле. Первая версия имела слишком светлый верх и накладывающиеся нижние полосы; в версии той сборки — тонкий лавандовый блик сверху, фиолетовое тело с мягким свечением, один нижний бортик и отдельное состояние наведения. Размер сохранён: 512×256 (4× от 128×64), поэтому 9-slice и логические размеры FrontEnd не менялись; подробности — в [UiVisualPass](../UiVisualPass/README.md).
- `CheckBoxOn` и `CheckBoxOff` перерисованы как аккуратные прозрачные RGBA-иконки 96×96 и отображаются в логическом размере 24×24. Вместо мутного квадрата с растянутой галочкой теперь золотая рамка, тёмная вдавленная середина и чистая кремовая галочка с тенью.
- `HP2Slider` и `HP2SliderKnob` перерисованы под точный логический размер: дорожка 700×64 (4× от 175×16) с тёмным жёлобом, золотой рамкой и зелёной шкалой; ручка 52×80 (4× от 13×20) с золотым корпусом и внутренней насечкой. Пропорции больше не искажаются растяжением, поэтому элементы не выглядят размытыми рядом с новыми кнопками.
- `buttonThumbUp` и `buttonThumbDown` (рамка карточки сохранения) перерисованы геометрически в 672×612 под точные логические 168×153: бирюзовый каменный бортик, повторяющиеся тёмные зубцы, боковые заклёпки, угловые блоки и тёплая внутренняя линия. В игре внутренняя область перекрывается превью и инфо-полосой, поэтому виден бортик; подробности и проверка — в [UiFrontEndMenu](../UiFrontEndMenu/README.md).
- Тогда `CampaignFrontEnd` загружал `buttonHover` и использовал его для `hover` и `focused`; если файла нет или HD выключен, оставался прежний `buttonUp`.
- Все ассеты рисуются с 4× суперсэмплингом и уменьшаются Lanczos; процедурный генератор сохранён в [tools/repaint_frontend_controls.py](../../tools/repaint_frontend_controls.py).

Контактный лист новых ассетов: [control-assets-preview.png](control-assets-preview.png).

Затронутые файлы:

- [buttonUp.png](../../Unity/Assets/Scripts/Player/Resources/FrontEnd/buttonUp.png) и [buttonDown.png](../../Unity/Assets/Scripts/Player/Resources/FrontEnd/buttonDown.png) — готовые оригинальные кнопки, используются напрямую; UIHD-файлы `buttonUp`, `buttonDown`, `buttonHover` удалены. [CheckBoxOn.png](../../Unity/Assets/StreamingAssets/UIHD/FrontEnd/CheckBoxOn.png), [CheckBoxOff.png](../../Unity/Assets/StreamingAssets/UIHD/FrontEnd/CheckBoxOff.png), [HP2Slider.png](../../Unity/Assets/StreamingAssets/UIHD/FrontEnd/HP2Slider.png), [HP2SliderKnob.png](../../Unity/Assets/StreamingAssets/UIHD/FrontEnd/HP2SliderKnob.png) — перерисованные контролы.
- [CampaignFrontEnd.cs](../../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs) — тогда загрузка и применение `buttonHover`; актуально — загрузка оригинальных `buttonUp`/`buttonDown` и свечение `MagicFocus`.
- [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv) — на сборке `14:10:26` девять строк были переведены в `redraw` (кнопки, чекбоксы, ползунок, ручка, две рамки слотов), была добавлена строка `buttonHover`; сейчас три строки кнопок удалены, в манифесте 96 текстур, в `UIHD` — 100 PNG (96 уникальных + 4 HUD-копии).
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — сдвинуты строки-якоря FrontEnd; состав элементов не изменился.

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 14:10:26 +01:00** (предыдущая сборка этого отчёта — `2026-12-29 14:05:16 +01:00`, в ней были только кнопки и чекбоксы).

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `8BCD65704EA06C19D4CE55716B88C5B82276A2C150C1B5EA8D285EA29CAD9ED9`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал сборки: [build-slider.log](build-slider.log); предыдущая — [build.log](build.log). Ошибок компиляции и исключений сборки нет.

## Проверка

Маршрут [pages-and-settings.input](../UiPolish/pages-and-settings.input) открывает паузу, квиддич, страницу «Управление» и страницу «Настройки».

| Прогон | Размер | Режим | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-controls-1080` | 1920×1080 | HD on | exit 0; [управление](../Routes/ui-controls-1080/controls-panel.png) · [настройки](../Routes/ui-controls-1080/options-panel.png) | [лог](../Routes/ui-controls-1080/player.log) |
| `ui-controls-720` | 1280×720 | HD on | exit 0; [управление](../Routes/ui-controls-720/controls-panel.png) · [настройки](../Routes/ui-controls-720/options-panel.png) | [лог](../Routes/ui-controls-720/player.log) |
| `ui-fix12-pause-settings-800x600` | 800×600 | Сборка `17:15:12`: подложки «Управление» и «Настройки» в паузе — ползунок, флажки, «Назад»/«Сбросить» помещаются | exit 0; [управление](../Routes/ui-fix12-pause-settings-800x600/controls-panel.png) · [настройки](../Routes/ui-fix12-pause-settings-800x600/options-panel.png) · [лог](../Routes/ui-fix12-pause-settings-800x600/player.log) |
| `ui-fix13-pause-settings-4x3` | 1024×768 | Сборка `17:15:12`: подложки «Управление» и «Настройки» в паузе на 4:3 — всё помещается | exit 0; [управление](../Routes/ui-fix13-pause-settings-4x3/controls-panel.png) · [настройки](../Routes/ui-fix13-pause-settings-4x3/options-panel.png) · [лог](../Routes/ui-fix13-pause-settings-4x3/player.log) |
| `ui-controls-hdoff-1080` | 1920×1080 | HD off | exit 0; [управление](../Routes/ui-controls-hdoff-1080/controls-panel.png) · [настройки](../Routes/ui-controls-hdoff-1080/options-panel.png) | [лог](../Routes/ui-controls-hdoff-1080/player.log) |
| `ui-controls-slider-1080` | 1920×1080 | HD on | exit 0; [управление](../Routes/ui-controls-slider-1080/controls-panel.png) · [настройки](../Routes/ui-controls-slider-1080/options-panel.png) | [лог](../Routes/ui-controls-slider-1080/player.log) |
| `ui-controls-slider-720` | 1280×720 | HD on | exit 0; [управление](../Routes/ui-controls-slider-720/controls-panel.png) · [настройки](../Routes/ui-controls-slider-720/options-panel.png) | [лог](../Routes/ui-controls-slider-720/player.log) |
| `ui-controls-slider-hdoff-1080` | 1920×1080 | HD off | exit 0; [управление](../Routes/ui-controls-slider-hdoff-1080/controls-panel.png) · [настройки](../Routes/ui-controls-slider-hdoff-1080/options-panel.png) | [лог](../Routes/ui-controls-slider-hdoff-1080/player.log) |

В HD-прогонах в журнале есть `UIHD FrontEnd/buttonHover 512x256` и `UIHD FrontEnd/HP2Slider 700x64` / `HP2SliderKnob 52x80`, а количество `UIHD`-строк одинаково на 1080p и 720p. В HD-off прогоне `UIHD`-строк нет, страницы открываются на исходных текстурах. Ошибок `Exception`, `UIHD failed`, `HDTEX failed`, `NullReference`, `MissingMethod` нет.

До/после для страницы управления: [старый вид](../Routes/ui-keyboard-final2-1080/controls-page.png) → [вид с новыми кнопками, чекбоксами и ползунком](../Routes/ui-controls-slider-1080/controls-panel.png).

## Ограничения

- Состояния `hover` и `pressed` проверены по ассетам и загрузке `buttonHover` в журнале, но отдельный кадр с реальным наведением/удержанием мыши не снимался.
- Перерисованы кнопки, чекбоксы, ползунок и ручка ползунка. Фоновая текстура FrontEnd и декоративные панели остались прежними.
- Размеры и позиции элементов не менялись; это визуальная замена ассетов и добавление состояния наведения.
