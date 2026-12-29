# Пустые карточки фолианта: причина «острых краёв» и HD-заглушки

Проверено на установленной сборке **`2026-12-29 00:48:35 +01:00`**:
`Assembly-CSharp.dll` —
`184002A1E3E6A8C79F6BB5097550C4AACF8AC3BBFDC13BCC48174A90671FC825`.
На ней выполнены `folio-lanczos-main` и `board-entryhall-main`.
Промежуточная проверка текстур делалась на staged-плеере
`2026-12-29 00:08:08 +01:00` с тестовым хуком паузы (DLL
`A8CBE5E515E2DC539CE48BF2AD56E9EB49561883AE3B7EB732EDD17E6C667486`).
На момент правки установленной была сборка `23:52:15` (DLL
`65E7BB9D109527029B25F307FFC106BFBA80640D4D31B4FE501A16FEFD9D3715`);
итоговая пересборка `00:48:35` включает и эти PNG, и тестовый хук.

## Что было не так

На скриншоте пользователя — экран «Карточки волшебников» с большой пустой
золотой карточкой. Левые иконки серий (`HP2FolioGoldNormal`,
`HP2FolioSilverNormal`, `HP2FolioBronzeNormal`) уже брались из UI-HD-пакета;
в прогоне `folio-lanczos-hd` журнал подтверждает их загрузку:
`UIHD HP2_Menu/HP2FolioGoldNormal 256x256`, `...SilverNormal 256x256` и
`...BronzeNormal 256x256`.

Большая пустая карточка — это не `HP2CardFolio` и не `HP2GoldCardTimerEmpty`.
Она приходит из `FEFolioPage.textureBigEmptyCard`; проверка свойств
`FEFolioPage` (Editor-пробник `FolioTextureProbe`, журнал [probe.log](probe.log))
дала:

- `textureBigEmptyCard = WizCardMissingBigTexture` — **256×256**;
- `textureSmallEmptyCard = WizCardMissingSmallTexture` — **128×128**.

Обеих текстур в `UIHD` не было. `WizardCardFolio.DrawSelected` рисует большую
карточку в `Rect(231, 53, 178, 178)` логических пикселей — при 1080p это
≈400×400 px. Исходные 256×256 растягивались без mipmap-цепочки, с жёсткой
альфа-кромкой; отсюда ступеньки на наклонных краях. Иконки серий слева уже
были HD — их менять не понадобилось.

Важная деталь: `WizCardMissingBigTexture` и `WizCardMissingSmallTexture` —
**palette-masked**. Немаскированный экспорт даёт жёлтый фон с alpha=255
(угол `(224, 200, 16, 255)`); в игре фон должен быть прозрачным. Поэтому
исходники для HD взяты из `TextureSourceExport` с `masked=1`:
[source-masked/](source-masked/) (alpha bbox `(9, 14, 246, 245)` и
`(5, 7, 123, 123)`). Обычный непрозрачный экспорт в пакет класть нельзя.

## Что сделано

В `Unity/Assets/StreamingAssets/UIHD/hgame` добавлены две текстуры:

| Файл | Исходник | Результат | Для чего |
| --- | ---: | ---: | --- |
| `WizCardMissingBigTexture.png` | 256×256 masked | 1024×1024 | большая пустая карточка |
| `WizCardMissingSmallTexture.png` | 128×128 masked | 512×512 | маленькие пустые слоты в полосе |

Генерация — **Lanczos ×4**, RGB после edge-bleed + лёгкое сглаживание
(0.2 px), альфа отдельно Lanczos + сглаживание 0.8 px и обнулением
`alpha < 8`; полный холст и прозрачный фон сохранены. Скрипт:
[tools/upscale_folio_empty_cards.py](../../tools/upscale_folio_empty_cards.py).
Он не перегенерирует остальной `UIHD` (там уже 102 файла после HUD-работ),
а только добавляет две строки в [ui-hd-manifest.csv](../UiUpscale/ui-hd-manifest.csv).

Почему не AI: для этой плоской векторной иконки `realesrgan-x4plus-anime`
добавлял тёмный контур и усиливал линии, а альфа-край оставался ступенчатым.
Сравнение четырёх вариантов (AI, AI с более сильной альфой, Lanczos и
Lanczos с альфой) — [missing-big-smoothing.png](missing-big-smoothing.png);
увеличенный край — [missing-big-smoothing-zoom.png](missing-big-smoothing-zoom.png).
Lanczos сохраняет исходные градиенты и даёт более чистый край; AI-прогоны
`folio-empty-hd` / `folio-empty-off` / `folio-empty-hd-720` оставлены как
исторические и в итоговую проверку не входят.

Загрузка уже поддерживается существующим кодом:
[WizardCardFolio.Image](../../Unity/Assets/Scripts/Player/WizardCardFolio.cs)
вызывает `BeanRoomTimer.ReadIcon`, а тот — `UiTextureOverrides.TryLoad`.
Для `emptyLarge`/`emptySmall` используется `trimPadding=false`: HD-файл
берётся целиком с сохранённой альфой. Никаких изменений в игровом коде для
этой правки нет.

## Проверка

Установленная сборка `23:52:15` не давала QA-команде `pause` открыть паузу:
после асинхронной загрузки карты `pauseMenu` в `HerbWalkQA` не переискивался
(`DRV TRAVEL` без `DRV READY`). Для проверки собран staged-плеер `00:08:08`,
в котором тестовый хук `pause`/`menupage`/`settings` заново находит
`CampaignPauseMenu`. Это изменение только в `HerbWalkQA`, игрового поведения
не меняет.

| Прогон | Разрешение | Режим | UIHD-заглушки | Ошибки | Журнал |
| --- | ---: | --- | ---: | ---: | --- |
| `folio-lanczos-main` | 1920×1080 | HD on, установленная сборка `00:48:35` | 2 (`Big 1024`, `Small 512`) | 0 | [player.log](../Routes/folio-lanczos-main/player.log) |
| `folio-lanczos-hd` | 1920×1080 | HD on, staged `00:08:08` | 2 (`Big 1024`, `Small 512`) | 0 | [player.log](../Routes/folio-lanczos-hd/player.log) |
| `folio-lanczos-off` | 1920×1080 | HD off, та же коллекция | 0 | 0 | [player.log](../Routes/folio-lanczos-off/player.log) |
| `folio-lanczos-hd-720` | 1280×720 | HD on | 2 | 0 | [player.log](../Routes/folio-lanczos-hd-720/player.log) |

`folio-lanczos-hd` дополнительно загрузил HD-иконки серий
`HP2FolioGoldNormal`, `HP2FolioSilverNormal`, `HP2FolioBronzeNormal`,
`HP2FolioRightOver` и `HP2CardFolio`; в HD-off — ни одной строки `UIHD`.
На установленной сборке `00:48:35` журнал `folio-lanczos-main` подтверждает
обе заглушки (`1024x1024` и `512x512`), 0 ошибок; `board-entryhall-main`
подтверждает `BoardHD` из 6 файлов. Кадры: [HD on, основная](../Routes/folio-lanczos-main/folio-empty.png),
[HD on, staged](../Routes/folio-lanczos-hd/folio-empty.png),
[HD off](../Routes/folio-lanczos-off/folio-empty.png),
[HD on 720p](../Routes/folio-lanczos-hd-720/folio-empty.png).

![Большая пустая карточка: HD off/on](empty-card-before-after.png)

![Иконки серий: HD off/on](folio-icons-before-after.png)

Файлы лежат в `Builds/Windows/Campaign_Data/StreamingAssets/UIHD/hgame`
итоговой сборки `00:48:35`. Запустите `Campaign.exe`; если экран фолианта уже
открывался в старом процессе, тот держит прежние текстуры в кэше до перезапуска.

## Ограничения

- Это правка только пустых карточек. Иллюстрации самих волшебников
  (`WizardCard*Tex0` 128×128, `WizCard*BigTexture` 256×256 и слоистые
  варианты) по-прежнему не апскейлены — отдельный проход.
- `CardGlow*` не входят в UIHD: в `BeanRoomTimer.ReadIcon` они помечены
  `luminous` и идут по особому пути; свечение остаётся исходным (мягким).
- Итоговая сборка `00:48:35` уже включает тестовый хук паузы и обычные
  изменения исходников; пересборка из текущего дерева включит эти PNG.
