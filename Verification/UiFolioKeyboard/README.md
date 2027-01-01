# Клавиатурная навигация в фолианте карточек

> **Иконки и заглушки.** В сборке `2026-12-29 18:58:16 +01:00` медальоны золотой/серебряной/бронзовой серий и стрелки страниц сохранены (геометрическая перерисовка без ступенек), а пустые карточки-заглушки возвращены к прежним Lanczos-версиям; загрузчик HD-текстур с mipmaps сохранён, свечение фокуса — по силуэту иконки — см. [UiVisualPass](../UiVisualPass/README.md). Кадры этого отчёта сняты на сборке `14:19:33` и сохранены как история навигации; логика не менялась.

## Что изменено и зачем

До этого фолиант (страница «Карточки волшебников» в паузе) с клавиатуры умел только возвращаться назад и листать страницы PageUp/PageDown. Серию и карточки можно было выбрать только мышью. Теперь владение фокусом в фолианте:

- **стрелки влево/вправо** — перебирают собранные карточки текущей страницы; выбор сразу показывает карточку крупно и её описание, подсветка — прежнее свечение `CardGlow`;
- **стрелки вверх/вниз** — переключают серию (Бронзовые → Серебряные → Золотые и обратно) и переводят на первую страницу;
- **PageUp/PageDown** — листают страницы, как и раньше;
- **Escape** и **Enter на кнопке «Назад»** — возврат в паузу, как и раньше;
- отдельная **«Карточка Гарри»** в золотой серии входит в правый край цикла стрелок: вправо с последней обычной карточки открывает её, влево возвращает к последней обычной. Если обычных золотых карточек ещё нет, стрелки остаются на карточке Гарри и не уводят на пустой слот.

При смене страницы выбранный слот зажимается до реально существующих карточек страницы, поэтому после PageDown/PageUp не остаётся выбора на пустом месте. Мышиный выбор серий, карточек и страниц сохранён; изменилось только это зажатие слота при перелистывании.

QA-команда `pausekey` теперь пишет в журнал состояние фолианта:

```text
DRV PAUSEKEY LeftArrow focus=back folio=series=2 page=0 slot=0 special=1
```

где `series`: 0 — бронзовые, 1 — серебряные, 2 — золотые; `special=1` — выбрана отдельная карточка Гарри.

Затронутые файлы:

- [WizardCardFolio.cs](../../Unity/Assets/Scripts/Player/WizardCardFolio.cs) — `HandleKey`, `KeyboardState`, `MoveCard`, `ChangeSeries`, `RegularCapacity`, зажатие слота в `ChangePage`; обработка `KeyDown` в `Draw` теперь делегирует в `HandleKey`.
- [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs) — `FolioState` и передача стрелок/PageUp/PageDown в фолиант из `NavigateFocus` (через `HandleKey`, когда открыта страница 2).
- [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs) — в журнал `pausekey` добавлено состояние фолианта.
- [tools/ui_inventory.py](../../tools/ui_inventory.py) — 4 новые привязки ввода (`bind-folio-left/right/up/down`), обновлены описания и строки-якоря; привязок стало 24.
- [folio-keys.input](folio-keys.input) — маршрут проверки серий и карточек (слот `folio-slot.json`: золотые — только карточка Гарри, серебряные — 2, бронзовые — 8).
- [folio-pages.input](folio-pages.input) — маршрут проверки страниц (синтетический слот [folio-40-slot.json](folio-40-slot.json): 44 карточки, бронзовых 32, серебряных 11, золотых 1).

## Сборка

Windows-плеер пересобран через `Hp2.Player.Editor.CampaignBuild.Windows` **2026-12-29 14:19:33 +01:00**.

- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Assembly-CSharp.dll` — SHA-256 `3C24CCBFF06E608FC2943620C455200AAB1DCF51C6796E2E4A8DF2E1AFD6E175`;
- `resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

Журнал сборки: [build-2.log](build-2.log). Промежуточная сборка `2026-12-29 14:18:26 +01:00` (DLL `4266D4B4…`) содержала дефект: стрелка влево с карточки Гарри при отсутствии обычных золотых карточек уводила на пустой слот; журнал [build.log](build.log), первый неудачный прогон — `Verification/Routes/ui-folio-keys-1080` (сохранён как история).

## Проверка

Во всех прогонах ниже — exit 0, в журналах нет `Exception`, `NullReference`, `MissingMethod`, `UIHD failed`, `HDTEX failed`, `ERROR`.

| Прогон | Размер | Что проверено | Результат | Журнал |
| --- | --- | --- | --- | --- |
| `ui-folio-keys2-1080` | 1920×1080 | Карточка Гарри остаётся выбранной при влево/вправо без обычных золотых; вниз → серебряные (2 карточки), вправо → вторая карточка; ещё вниз → бронзовые (8 карточек), вправо ×2 → третья; вверх ×2 → золотые (слот 0), вправо → карточка Гарри; PageDown/PageUp не меняют страницу; влево остаётся на Гарри | exit 0; [карточка Гарри](../Routes/ui-folio-keys2-1080/folio-gold-special.png) · [Гарри после влево](../Routes/ui-folio-keys2-1080/folio-gold-special-still.png) · [серебряные](../Routes/ui-folio-keys2-1080/folio-silver.png) · [2-я серебряная](../Routes/ui-folio-keys2-1080/folio-silver-card-2.png) · [бронзовые](../Routes/ui-folio-keys2-1080/folio-bronze.png) · [3-я бронзовая](../Routes/ui-folio-keys2-1080/folio-bronze-card-3.png) · [золотые, слот 0](../Routes/ui-folio-keys2-1080/folio-gold-regular.png) · [Гарри снова](../Routes/ui-folio-keys2-1080/folio-gold-special-again.png) · [финал](../Routes/ui-folio-keys2-1080/folio-gold-special-final.png) · [лог](../Routes/ui-folio-keys2-1080/player.log) |
| `ui-folio-keys-720` | 1280×720 | Та же последовательность на 720p | exit 0; [2-я серебряная](../Routes/ui-folio-keys-720/folio-silver-card-2.png) · [лог](../Routes/ui-folio-keys-720/player.log) |
| `ui-folio-pages-1080` | 1920×1080 | Бронзовые 32 карточки: PageDown → стр. 1, вправо → слот 1; PageDown → стр. 2, вправо → слот 2; PageDown → стр. 3, слот зажат до 1; вправо остаётся на 1; влево → слот 0; PageUp → стр. 2, слот 0 | exit 0; [бронзовые](../Routes/ui-folio-pages-1080/pages-bronze.png) · [стр. 1](../Routes/ui-folio-pages-1080/pages-1.png) · [стр. 1, карточка 2](../Routes/ui-folio-pages-1080/pages-1-card2.png) · [стр. 2, карточка 3](../Routes/ui-folio-pages-1080/pages-2-card3.png) · [стр. 3](../Routes/ui-folio-pages-1080/pages-3.png) · [последняя карточка](../Routes/ui-folio-pages-1080/pages-3-last.png) · [первая на стр. 3](../Routes/ui-folio-pages-1080/pages-3-first.png) · [снова стр. 2](../Routes/ui-folio-pages-1080/pages-2-again.png) · [лог](../Routes/ui-folio-pages-1080/player.log) |
| `ui-folio-pages-720` | 1280×720 | Та же проверка страниц на 720p | exit 0; [стр. 1, карточка 2](../Routes/ui-folio-pages-720/pages-1-card2.png) · [лог](../Routes/ui-folio-pages-720/player.log) |
| `ui-fix12-folio-ultrawide` | 1920×800 | Сборка `17:15:12`: фолиант на 2.4:1 — карточка, описание, медальоны и стрелки страниц помещаются | exit 0; [серебряная серия](../Routes/ui-fix12-folio-ultrawide/folio-silver.png) · [лог](../Routes/ui-fix12-folio-ultrawide/player.log) |
| `ui-folio-regress-pages-1080` | 1920×1080 | Полный прежний маршрут по всем страницам паузы | exit 0; [лог](../Routes/ui-folio-regress-pages-1080/player.log) |
| `ui-folio-regress-hint-1080` | 1920×1080 | Прежний маршрут подсказок клавиатурного фокуса на главной странице и в модалке | exit 0; [лог](../Routes/ui-folio-regress-hint-1080/player.log) |

Ключевые строки журнала `ui-folio-keys2-1080`:

```text
DRV PAUSEKEY LeftArrow focus=back folio=series=2 page=0 slot=0 special=1
DRV PAUSEKEY DownArrow focus=back folio=series=1 page=0 slot=0 special=0
DRV PAUSEKEY RightArrow focus=back folio=series=1 page=0 slot=1 special=0
DRV PAUSEKEY DownArrow focus=back folio=series=0 page=0 slot=0 special=0
DRV PAUSEKEY UpArrow focus=back folio=series=2 page=0 slot=0 special=0
```

Ключевые строки журнала `ui-folio-pages-1080`:

```text
DRV PAUSEKEY DownArrow focus=back folio=series=0 page=0 slot=0 special=0
DRV PAUSEKEY PageDown focus=back folio=series=0 page=1 slot=0 special=0
DRV PAUSEKEY RightArrow focus=back folio=series=0 page=1 slot=1 special=0
DRV PAUSEKEY PageDown focus=back folio=series=0 page=3 slot=1 special=0
DRV PAUSEKEY RightArrow focus=back folio=series=0 page=3 slot=1 special=0
DRV PAUSEKEY LeftArrow focus=back folio=series=0 page=3 slot=0 special=0
DRV PAUSEKEY PageUp focus=back folio=series=0 page=2 slot=0 special=0
```

## Ограничения

- QA-команда `pausekey` вызывает `NavigateFocus`, который для страницы 2 передаёт клавишу в тот же `WizardCardFolio.HandleKey`, что и настоящий обработчик `Draw`; отдельный OS-level прогон реальными нажатиями клавиатуры не выполнялся.
- Прокрутка длинного описания карточки остаётся мышиной (колесо/перетаскивание); с клавиатуры доступны выбор карточки и серия, но не прокрутка текста.
- Плавной анимации перехода между карточками нет: выбор меняется сразу, как и при клике мышью.
- Синтетический слот [folio-40-slot.json](folio-40-slot.json) собран только для проверки многокраничного листания; в игровых сохранениях он не используется.
