# Апскейл текстур интерфейса — реализовано (меню паузы, настройки, фолиант, гербы)

> **Актуальное состояние (сборка `2026-12-29 18:58:16 +01:00`).** В `StreamingAssets/UIHD` — 100 PNG: 96 уникальных HD-текстур и 4 HUD-копии. Готовые оригинальные кнопки FrontEnd (`buttonUp`/`buttonDown` из `Resources/FrontEnd`) используются напрямую — UIHD-подмены этих кнопок и `buttonHover` удалены; чекбоксы, ползунок, ручка и рамки слотов (`buttonThumbUp`/`buttonThumbDown`) остаются перерисованными. Медальоны и стрелки фолианта перерисованы, пустые карточки-заглушки возвращены к прежним Lanczos-версиям; загрузчик UI-текстур получил mipmaps и трилинейную фильтрацию, а свечение фокуса теперь строится по силуэту иконки и внешнему краю кнопки, а в сборке `15:42:30` такое же наведение добавлено кнопкам/вкладкам/флажкам F1 (см. [UiVisualPass](../UiVisualPass/README.md), [UiControls](../UiControls/README.md), [UiFrontEndMenu](../UiFrontEndMenu/README.md)). Остальные AI-апскейлы и HUD-иконки сохранены (см. [HudIcons](../HudIcons/README.md), [FolioHD](../FolioHD/README.md)). Числа 61/44/36/98/102 ниже относятся к историческим сборкам `17:51:42`, `17:28:03` и `00:56:40`.

Историческая проверка на установленной сборке **`2026-12-28 17:51:42 +01:00`**
([Builds/Windows/Campaign.exe](../../Builds/Windows/Campaign.exe)): в неё вошли
и восстановленный экран загрузки (`17:41:00`), и расширенный UI-HD.

- `Assembly-CSharp.dll` — `CC9FF242C923A6250A35252AF213D520B691CBC030C10FF3482BCBD183430885`;
- `Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `resources.assets` — `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

UI-HD-пакет на сборке 17:51:42: **61 PNG** в `StreamingAssets/UIHD` — 54 AI-текстуры
(`realesrgan-x4plus-anime`: 52 ×4 и 2 чекбокса ×8 через AI ×4 + Lanczos ×2)
и 7 крупных `hgame`-панелей в родном разрешении. Раскладка по пакетам:
`HP2_Menu` — 44, `FrontEnd` — 9, `hgame` — 7, `UWindow` — 1.
SHA-256 каждого файла — в [ui-hd-manifest.csv](ui-hd-manifest.csv).

Актуальные журналы и кадры — `Verification/Routes/ui3-*` (staged-сборка
`17:48:28`, HD on/off, 1080p/720p) и `ui4-*` (установленная сборка `17:51:42`).
Прогоны `ui-hd2-*`, `ui-off-*` и `ui2-*` относятся к предыдущим сборкам
`17:28:03` / `17:41:00` и оставлены как история.

## Сборка 17:51:42 — что добавлено к первому пакету

### Экран настроек (`FrontEnd`)

Скриншоты пользователя: экран «Управление» (слайдер чувствительности,
ползунок, чекбоксы, кнопка «Назад») и «Звук и видео». Эти элементы берутся не
из `HP2_Menu`, а из `Resources/FrontEnd`; в UI-HD-пакете `FrontEnd`
появились все 9 PNG:

| Текстура | Исходник | Результат | Режим |
| --- | ---: | ---: | --- |
| `Background` | 480×412 | 1920×1648 | AI ×4 |
| `buttonUp`, `buttonDown` | 128×64 | 512×256 | AI ×4 |
| `buttonThumbUp`, `buttonThumbDown` | 124×94 | 496×376 | AI ×4 |
| `CheckBoxOn`, `CheckBoxOff` | 13×12 | 104×96 | AI ×4 + Lanczos ×2 (×8) |
| `HP2Slider` | 200×24 | 800×96 | AI ×4 |
| `HP2SliderKnob` | 11×21 | 44×84 | AI ×4 |

Позже, 29.12.2026, `CheckBoxOn`, `CheckBoxOff`, `HP2Slider`, `HP2SliderKnob`, `buttonThumbUp` и `buttonThumbDown` были заменены геометрической перерисовкой; `buttonUp`/`buttonDown`/`buttonHover` сначала тоже перерисовывались, но в сборке `15:22:49` возвращены готовые оригинальные кнопки, а эти три строки удалены из UIHD и манифеста. Актуальные размеры и хеши — в [манифесте](ui-hd-manifest.csv), [отчёте UiControls](../UiControls/README.md) и [отчёте UiFrontEndMenu](../UiFrontEndMenu/README.md). Таблица выше описывает исходный апскейл сборки `17:51:42`.

`UiTextureOverrides` получил перегрузку
`TryLoad(string packageName, string textureName, out Texture2D texture)`, а
`CampaignFrontEnd.Image(string name)` сначала пробует
`UiTextureOverrides.TryLoad("FrontEnd", name, out var hd)`, затем
`Resources.Load`. При `HP2_HD_TEXTURES=0` обе ветки возвращают оригинал.

Заголовки, подписи, числа и подсказки рисуются IMGUI-шрифтом и в пакет не
входят. Экран «Управление» и «Звук и видео» проверялся тестовой командой
`settings controls` / `settings sound` (см. [HerbWalkQA.cs](../../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs));
в обычной игре это те же экраны, открываемые с меню паузы.

### Иконки фолианта, серий и карточек

В `UIHD/HP2_Menu` добавлены 16 ×4-текстур (`x4plus-anime`):

| Текстура | Исходник | Результат |
| --- | ---: | ---: |
| `HP2FolioGold/Silver/BronzeNormal` и `…Hilite` (6 шт.) | 64×64 | 256×256 |
| `HP2FolioLeftOver`, `HP2FolioRightOver` | 64×64 | 256×256 |
| `HP2CardFolio` | 128×128 | 512×512 |
| `HP2GoldCardTimerEmpty`, `HP2GoldCardTimerFull` | 256×256 | 1024×1024 |
| `HP2MagicStrengthSlider` | 128×128 | 512×512 |
| `HP2Slider`, `HP2SliderBar` | 256×256 | 1024×1024 |
| `HP2VendorBronzeCard`, `HP2VendorSilverCard` | 64×64 | 256×256 |

Это иконки серий (золото/серебро/бронза), стрелки, значок фолианта, таймеры,
слайдеры и карты торговцев. Сами иллюстрации волшебников (`WizardCard*Tex0`,
`WizCard*BigTexture`, в том числе слоистые `…Layer0..2`) **не апскейлились**:
их родные размеры 128×128 и 256×256; это отдельный возможный проход (см.
ограничения). В прогоне фолианта загружены, например, `HP2FolioGoldHilite`,
`HP2FolioSilverNormal`, `HP2FolioBronzeNormal`, `HP2CardFolio`,
`HP2VendorBronzeCard` и `HP2VendorSilverCard` — 46 строк `UIHD` без ошибок.

### Гербы факультетов на странице очков

Причина «плохих» Пуффендуя, Когтеврана и Слизерина — не AI-апскейл, а
исходники: страница очков брала `HP2HufflepuffCrestSM`,
`HP2RavenclawCrestSM`, `HP2SlytherinCrestSM` (64×64, видимая область 31×46),
тогда как у Гриффиндора уже был полный `HP2GriffindorCrest` 128×128. В
`CampaignPauseMenu.Load` переключено на полные
`HP2HufflepuffCrest`, `HP2RavenclawCrest`, `HP2SlytherinCrest` — те же
128×128, что и у Гриффиндора. Все четыре полных герба прогоняются через
`x4plus-anime` ×4 (512×512); малые `*CrestSM` из пакета удалены, поэтому
страница очков больше не использует их. HD off показывает полные исходники,
HD on — их AI-версии. Перерисовка «с нуля» не понадобилась: в исходных
пакетах нашлись полноразмерные гербы, совпадающие по стилю с Гриффиндором.

### Проверка текущей сборки

Все прогоны выполнены через `tools/run_route.py` с `--require-build`;
HD off включался `HP2_HD_TEXTURES=0`.

| Прогон | Сборка | Разрешение | Сцена / режим | UIHD строк | Ошибки | Журнал |
| --- | --- | ---: | --- | ---: | ---: | --- |
| `ui3-hd-settings-1080` | staged `17:48:28` | 1920×1080 | настройки: `controls` и `sound`, HD on | 43 | 0 | [player.log](../Routes/ui3-hd-settings-1080/player.log) |
| `ui3-off-settings-1080` | staged `17:48:28` | 1920×1080 | те же экраны, HD off | 0 | 0 | [player.log](../Routes/ui3-off-settings-1080/player.log) |
| `ui3-hd-folio-1080` | staged `17:48:28` | 1920×1080 | фолиант, HD on | 46 | 0 | [player.log](../Routes/ui3-hd-folio-1080/player.log) |
| `ui3-off-folio-1080` | staged `17:48:28` | 1920×1080 | фолиант, HD off | 0 | 0 | [player.log](../Routes/ui3-off-folio-1080/player.log) |
| `ui3-hd-pages-1080` | staged `17:48:28` | 1920×1080 | главная пауза, очки факультетов, испытания, дуэль, квиддич, карта, возврат | 43 | 0 | [player.log](../Routes/ui3-hd-pages-1080/player.log) |
| `ui3-off-pages-1080` | staged `17:48:28` | 1920×1080 | те же страницы, HD off | 0 | 0 | [player.log](../Routes/ui3-off-pages-1080/player.log) |
| `ui3-hd-settings-720` | staged `17:48:28` | 1280×720 | настройки, HD on | 43 | 0 | [player.log](../Routes/ui3-hd-settings-720/player.log) |
| `ui3-hd-folio-720` | staged `17:48:28` | 1280×720 | фолиант, HD on | 46 | 0 | [player.log](../Routes/ui3-hd-folio-720/player.log) |
| `ui3-hd-pages-720` | staged `17:48:28` | 1280×720 | страницы паузы, HD on | 43 | 0 | [player.log](../Routes/ui3-hd-pages-720/player.log) |
| `ui4-hd-settings-1080` | установленная `17:51:42` | 1920×1080 | настройки, HD on | 43 | 0 | [player.log](../Routes/ui4-hd-settings-1080/player.log) |
| `ui4-hd-folio-1080` | установленная `17:51:42` | 1920×1080 | фолиант, HD on | 46 | 0 | [player.log](../Routes/ui4-hd-folio-1080/player.log) |
| `ui4-hd-pages-1080` | установленная `17:51:42` | 1920×1080 | страницы паузы/гербы, HD on | 43 | 0 | [player.log](../Routes/ui4-hd-pages-1080/player.log) |
| `ui4-loading-regression-1080` | установленная `17:51:42` | 1920×1080 | регресс экрана загрузки (вошёл в сборку) | — | 0 | [player.log](../Routes/ui4-loading-regression-1080/player.log) |

Во всех HD-прогонах настройки загружаются 9 текстур `FrontEnd` (включая
`CheckBoxOn/Off`, `HP2Slider`, `HP2SliderKnob`, `buttonUp/Down`,
`buttonThumbUp/Down`, `Background`); на странице очков — все четыре полных
герба; в фолианте — иконки серий и стрелки. Все прогоны завершились кодом 0,
без `UIHD failed`/`HDTEX failed`/исключений; HD off — 0 строк `UIHD`/`HDTEX`.
В run-логе `ui4-hd-settings-1080` обе команды `settings` выполнились
(`DRV SETTINGS controls` и `DRV SETTINGS sound`). Регресс загрузки на итоговой
сборке прошёл `Map loading screen shown → hidden → shown`, `DRV LOADING visible`,
`DRV MAP Grandstaircase_hub`.

**Замечание о пересборке.** Пока запущена игра, Unity может обновить
`Campaign.exe`/`build-time.txt`, но не заменить занятый
`Campaign_Data/Managed/Assembly-CSharp.dll`; после закрытия игры итоговый
player-ассембли из `Unity/Library/Bee/PlayerScriptAssemblies/Assembly-CSharp.dll`
был скопирован в `Builds/Windows` вручную и сверен по SHA-256
(`CC9FF2…0885`). Перед проверкой всегда сверяйте хеш DLL, а не только метку
`build-time.txt`.

Основные кадры: [controls HD on](../Routes/ui4-hd-settings-1080/controls.png) ·
[controls HD off](../Routes/ui3-off-settings-1080/controls.png) ·
[options HD on](../Routes/ui4-hd-settings-1080/options.png) ·
[folio HD on](../Routes/ui4-hd-folio-1080/folio.png) ·
[house-points HD on](../Routes/ui4-hd-pages-1080/house-points.png).

![Настройки: слайдер, ползунок, чекбоксы — HD off/on](ui-hd-settings-controls-crop-before-after.png)

![Кнопка «Назад» в настройках: HD off/on](ui-hd-settings-back-before-after.png)

![Фолиант: иконки серий — HD off/on](ui-hd-folio-icons-before-after.png)

![Очки факультетов: полные гербы — HD off/on](ui-hd-house-points-full-crests-before-after.png)

## Как устроено меню паузы

`CampaignPauseMenu` рисует меню через IMGUI в логическом поле 640×480. Масштаб
`scale = min(Width/640, Height/480)`:

| Экран | scale | 64 логических px | 46 логических px | 90 логических px | 136×168 логических |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1280×720 | 1.5 | 96 | 69 | 135 | 204×252 |
| 1920×1080 | 2.25 | 144 | 103.5 | 202.5 | 306×378 |
| 2560×1440 | 3.0 | 192 | 138 | 270 | 408×504 |
| 3840×2160 | 4.5 | 288 | 207 | 405 | 612×756 |

Текстуры берутся из трёх пакетов:

- [HP2_Menu.utx](../../Builds/Windows/GameData/Textures/HP2_Menu.utx) — иконки,
  баджи, плашки и фон подтверждения;
- [hgame.u](../../Builds/Windows/GameData/System/hgame.u) — `FEBack`, верхние
  и нижние панели `FETop/FETBottom/FETLeft/FETRight`;
- [UWindow.u](../../Builds/Windows/GameData/System/UWindow.u) — курсор
  `MouseCursor`.

`BeanRoomTimer.ReadIcon()` читает `Texture` в RGBA32 без mipmap; для иконок
включён `trimPadding: true` — прозрачные поля обрезаются до альфа-границы,
после чего `DrawCenteredIcon` вписывает картинку в фиксированный слот. Для
плашек подтверждения используется `trimPadding: false`, а размер отрисовки
берётся из `texture.width/height`. **В сборках с 17:28:03 подмены HD для UI
включены через `UiTextureOverrides`; логические слоты при этом сохранены.**

## Инвентарь исходников

Полные размеры, альфа-границы и видимая область пакета сборки 17:51:42 (61 текстура) — в [inventory.csv](inventory.csv) (обновлён под 61 строку), источники —
в [source/](source/). Там же лежат три архивных оригинала `*CrestSM` от
первого 36-текстурного пакета, всего 64 PNG. Первая версия инвентаря на 36
текстур сохранена как [inventory-17-28.csv](inventory-17-28.csv). Экспорт
сделан Editor-скриптом [UiTextureInventory.cs](../../Unity/Assets/Editor/UiTextureInventory.cs)
(в собранный плеер не входит); 9 исходников `FrontEnd` взяты из
`Unity/Assets/Scripts/Player/Resources/FrontEnd/`.

Таблица ниже — исторический инвентарь первого 36-текстурного пакета. Размеры
новых 9 текстур настроек, 16 иконок фолианта и полных гербов 128×128
приведены в разделе «Сборка 17:51:42» выше.

| Группа | Холст | Видимая область (alpha bbox) | Как рисуется | Нужно на 1080p |
| --- | ---: | ---: | --- | ---: |
| Статусные баджи `HP2MenuWPotion/FMucus/WBark/Jellybeans/Secrets` | 64×64 | 58×56…63×59 | слот 56 логических | 126×126 |
| Кнопки `Challenges/WizardDuel/Quidditch/Maps/Quit/SoundOptions/Options/BackToGame` | 64×64 | 44×43…64×64 | слот 64 или 46 | 144 или 104 |
| Малые гербы `HP2{Hufflepuff,Ravenclaw,Slytherin}CrestSM` | 64×64 | 31×46 | слот 90 (`HousePoints`) | ≈136×202 |
| `HP2GriffindorCrest` | 128×128 | 62×93 | слот 84 | ≈126×189 |
| `HP2MenuFolioButtonIdle` | 256×256 | 137×168 | 136×168 логических | 306×378 |
| `HP2confirmYes` / `_HighLight` | 128×128 | 91×25 | плашка 92×25 логических | 207×56 |
| `HP2confirmload` | 256×256 | 247×127 (с прозрачным полем) | модалка 246×127 | 553×286 |
| `HP2ChallengeScore` | 128×128 | 124×76 | страница испытаний | — |
| `HP2TopLeft/Middle/Right`, `HP2Bottom*` | 256×256 | — | fallback-плитки фона (при рабочем `FEBack` не видны) | — |
| `FETop/FEBottom` | 2048×512 | — | панели 101 логической высоты | уже хватает |
| `FETLeft/FETRight/FEBLeft/FEBRight` | 512×512 | — | торцы панелей | уже хватает |
| `FEBack` | 2048×2048 | — | фон 640×480 | уже хватает |

Ключевой вывод: **полезная картинка у большинства баджей 44–64 px, у малых
гербов — 31×46 px**, а на 1080p/1440p их слотам нужно 104–270 px. Это
реальный дефицит разрешения, а не просто «мелкий холст с полями». У панелей
и фона `hgame` запас уже большой: `2048×512` для полосы 101 логической
высоты и `2048×2048` для фона; их апскейлить не нужно.

## Оценка апскейла

| Что | Рекомендация | Почему |
| --- | --- | --- |
| 64×64 баджи/кнопки с видимой областью 44–64 px | **×4** (256×256) | на 1080–1440p закрывает слоты; на 4K чуть меньше нужного (×6 — запас) |
| Малые гербы 31×46 px | **×8** (248×368) | при ×4 (124×184) уже на 1080p видимая область меньше слота ≈136×202 |
| `HP2GriffindorCrest` (62×93) | ×4 | даёт 248×372, хватает до 1440p и почти до 4K |
| Плашки подтверждения (91×25) | ×4 | 364×100 против 207×56 на 1080p и 276×75 на 1440p |
| `HP2confirmload` (247×127) | ×4 | 988×508 против 553×286 на 1080p и 738×381 на 1440p |
| Фолиант (137×168) | ×4; ×6 для 4K | 548×672 против 306×378 на 1080p |
| `FETop/FEBottom/FET*`, `FEBack` | **не апскейлить** | уже высокое исходное разрешение, апскейл ничего не добавит |
| `MouseCursor` 64×64 | ×4 — опционально | рисуется ~86 px на 1080p, выигрыш небольшой |
| Текст/подписи | не трогать | рисуется Unity IMGUI, это не текстуры меню |

## Пилот ×4 (исторический, до внедрения)

Выполнен на 7 исходниках: `HP2MenuWPotion`, `HP2MenuQuidditch`,
`HP2MenuQuit`, `HP2HufflepuffCrestSM`, `HP2confirmYes`, `HP2confirmload`,
`HP2MenuFolioButtonIdle`. Использованы локальные
`realesrgan-ncnn-vulkan` и модели `realesrgan-x4plus` и
`realesrgan-x4plus-anime`. RGB апскейлилось после заливки краевых цветов в
прозрачную область (edge bleed), альфа — отдельно Lanczos ×4; затем результат
вписывался в размер слота для 1080p. Исходник в таблице — Lanczos/bilinear до
размера 1080p.

![Пилот: баджи и кнопки](ui-pilot-icons-1080p.png)

![Пилот: плашка подтверждения и фолиант](ui-pilot-buttons-1080p.png)

Что видно:

- **x4plus** даёт более чёткие золотые кольца, блики и границы; на 1080p
  заметно лучше исходника.
- **x4plus-anime** чуть мягче и «площе», меньше пережигает золото; для
  «чтобы не было резко» это хороший кандидат, особенно для мелких иконок.
- Плашка `confirmYes` и фолиант после ×4 читаются хорошо, швов и ступенек
  на них нет.
- **Проблема пилота:** у `HP2HufflepuffCrestSM` на верхней кромке появились
  тёмные рваные фрагменты. Это не текст, а край альфа-маски/матирования:
  для гербов нужен отдельный проход по альфе (нейтральная подложка,
  premultiplied alpha, лёгкое сглаживание кромки) и визуальная приёмка.
  Сырой результат x4plus для малых гербов без этого использовать нельзя.
  В актуальной сборке эта проблема обойдена иначе: страница очков переведена
  на полные гербы 128×128, а малые `*CrestSM` из пакета удалены.

## Сглаживание и защита от «резкости»

Рекомендуемый проход после апскейла:

1. **RGB:** x4plus-anime или смесь 80–85 % x4plus + 15–20 % Lanczos-апскейла
   исходника. Это убирает «пластиковую» резкость AI, сохраняя края.
2. **Альфа:** отдельный Lanczos ×4 + лёгкое сглаживание кромки (0.3–0.6 px в
   целевом размере 1080p), без бинаризации; для гербов — нейтральная подложка
   и проверка на тёмные/светлые ореолы.
3. **Финальный размер:** можно сразу генерировать ×4 и при отрисовке
   уменьшать до слота (Lanczos). Если нужен 4K — генерировать ×8 для мелких
   элементов или ×6 для средних.
4. **Не добавлять** unsharp mask/резкость поверх AI; никаких пороговых
   альфа-операций на полупрозрачных кромках.

## Важно для разметки и кода

- `confirmBackground` и `confirmButton` рисуются размером
  `texture.width × texture.height`. Если просто подменить PNG на ×4, модалка
  и плашки станут в 4 раза больше. Перед UI-подменой нужно **отвязать
  логический размер от пиксельного**: рисовать в фиксированные
  `246×127` / `92×25` (с UV-координатами видимой области), а пиксельный размер
  хранить отдельно.
- Иконки (`Icon()` с `trimPadding: true`) и панели (`DrawPanel` с фиксированными
  UV-долями) к размеру текстуры не привязаны — для них подмена безопасна.
- `FETop/FEBottom/FETLeft/FETRight` и `FEBack` — уже крупные DXT5-исходники.
  Их «резкость» можно лечить только аккуратным декодированием/фильтрацией
  (или перекодированием DXT5 → RGBA), но апскейл им не нужен.
- Текст (заголовки, числа, подписи кнопок) рисуется IMGUI-шрифтом, а не этими
  текстурами; его качество от апскейла PNG не изменится.
- Часть 64×64 баджей используется и вне паузы: `HP2WiggentreeBark`,
  `HP2FlobberwormMucus`, `HP2WiggenwellPotion`, `HP2CardFolio`,
  `HP2beancounter`, `HP2StarCounter`, `HP2BigChallengeScore`,
  `HP2GriffindorCrestSm`. Общий UI-HD-пакет даст выигрыш и HUD-подборам, но
  начинать разумно с паузы и её 23 низкоразрешённых текстур (плюс курсор).

## План внедрения (выполнен)

1. Собрать каталог UI-текстур HP2_Menu/hgame/UWindow с альфой и видимыми
   границами (уже есть `UiTextureInventory.cs` и `inventory.csv`).
2. Прогнать x4plus/x4plus-anime ×4 (малые гербы ×8), добавить сглаживающий
   проход и сохранить отдельный набор `StreamingAssets/UIHD/…` с манифестом.
3. Добавить загрузчик UI-подмен в `BeanRoomTimer.ReadIcon`/`ReadDxt5Icon`
   (отдельный флаг, чтобы можно было сравнивать HD on/off); сохранить
   `trimPadding` и логические слоты.
4. Отвязать размеры `confirmBackground`/`confirmButton` от пикселей.
5. Проверить паузу на 1280×720, 1920×1080 и 2560×1440 в HD on/off, сверить
   совпадение раскладки и отсутствие ореолов; собрать Windows-плеер и
   записать SHA-256, журналы и кадры.

Скрипт экспорта: `Unity.exe -batchmode -quit -projectPath … -executeMethod
Hp2.Editor.UiTextureInventory.Run -logFile Verification\InterfacePolish\ui-inventory.log`.
Пилотные файлы и модели: `_out/ui_pilot` и `_out/ui_inventory` (локально, вне
Git-дерева модуля).

## Историческая сборка 17:28:03 — первый UI-HD-пакет (36 PNG)

**Генерация.** [upscale_ui_textures.py](../../tools/upscale_ui_textures.py)
обошёл все 36 статических текстур паузы из `_out/ui_inventory`:

- **29** низкоразрешённых текстур прогнаны через **`realesrgan-x4plus-anime`**:
  26 — ×4, три малых герба (`HP2HufflepuffCrestSM`, `HP2RavenclawCrestSM`,
  `HP2SlytherinCrestSM`) — AI ×4 + Lanczos ×2 до ×8 (248×368 видимой области);
- RGB апскейлилось после edge-bleed; альфа — отдельно Lanczos; к RGB добавлено
  лёгкое сглаживание (0.3 px при ×4, 0.5 px при ×8), к альфе — 0.6/1.0 px;
  альфа ниже 8 обнуляется, чтобы `trimPadding` не ловил паразитный ореол;
- **7** крупных текстур `hgame` (`FEBack` 2048×2048, `FETop/FEBottom` 2048×512,
  торцы 512×512) скопированы в `UIHD/hgame` в **родном разрешении** и без AI:
  они уже выше экранного разрешения, а загрузка их PNG вместо runtime-DXT5
  убирает лишний DXT5-путь;
- итог: 36 PNG в `UIHD/HP2_Menu` (28), `UIHD/hgame` (7), `UIHD/UWindow` (1);
  SHA-256 каждого файла — в [ui-hd-manifest.csv](ui-hd-manifest.csv).

**Загрузчик.** [UiTextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/UiTextureOverrides.cs)
читает `StreamingAssets/UIHD/{package}/{texture}.png` (RGBA32, Bilinear, Clamp,
без mipmap), отключается тем же `HP2_HD_TEXTURES=0`, что и мировой HD-набор, и
пишет в журнал `UIHD <package>/<name> W×H`. В
[BeanRoomTimer.cs](../../Unity/Assets/Scripts/Cutscenes/BeanRoomTimer.cs)
`ReadIcon`/`ReadDxt5Icon` сначала пробуют UIHD; для иконок при
`trimPadding` альфа-поля обрезаются уже у HD-текстуры. `WandSpark` —
анимированный FireTexture — оставлен оригинальным.

**Логические размеры.** В [CampaignPauseMenu.cs](../../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs):
`HP2confirmload` теперь рисуется в `256×256`, плашки `confirmYes` — в `128×128`
(как исходные холсты), а fallback-плитки `DrawTile` считают UV от логических
256×256, а не от `texture.width/height`. Поэтому ×4-текстуры не раздувают
модалку/кнопки и не обрезают тайлы; иконки и панели, как и раньше,
вписываются в фиксированные слоты/UV-доли.

**Проверка.** Сборка `2026-12-28 17:28:03 +01:00`, 8 прогонов с кадрами:

| Прогон | Разрешение | Что | UIHD/ошибки |
| --- | ---: | --- | ---: |
| `ui-hd2-pause-1080` | 1920×1080 | главная, очки факультетов, испытания, дуэль, квиддич, карта, возврат | 32 загрузки / 0 |
| `ui-hd2-quit-1080` | 1920×1080 | модалка выхода | 32 / 0 |
| `ui-hd2-pause-720` | 1280×720 | те же 7 кадров паузы | 32 / 0 |
| `ui-hd2-quit-720` | 1280×720 | модалка выхода | 32 / 0 |
| `ui-hd2-pause-768` | 1024×768 | те же 7 кадров паузы | 32 / 0 |
| `ui-hd2-pause-1440` | запрошено 2560×1440 | фактически кадры 1920×1080 — окно/дисплей ограничили размер; не считать проверкой 1440p | 32 / 0 |
| `ui-off-pause-1080` | 1920×1080 | HD off, 7 кадров паузы | 0 / 0 |
| `ui-off-quit-1080` | 1920×1080 | HD off, модалка выхода | 0 / 0 |

Все прогоны — код 0, без `UIHD failed`/`HDTEX failed`/исключений. В каждом
HD-прогоне 32 строки `UIHD`: 30 уникальных текстур, загруженных при открытии
паузы (6 fallback-плиток `HP2Top*`/`HP2Bottom*` в обычном случае не
запрашиваются, потому что `FEBack` работает; они лежат в пакете). Ошибок
загрузки нет. При `HP2_HD_TEXTURES=0` — ни одной строки `UIHD`/`HDTEX`.
Раскладка (панели, слоты, модалка, кнопки) визуально совпадает с HD off на
всех проверенных разрешениях; подписи/числа рисуются IMGUI-шрифтом и не
меняются.

**Кадры:**

![Пауза 1080p: HD off и HD on](ui-hd-pause-main-before-after.png)

![Верхняя панель 1080p: HD off и HD on](ui-hd-pause-icons-crop-before-after.png)

![Очки факультетов: HD off и HD on](ui-hd-house-points-before-after.png)

![Модалка выхода: HD off и HD on](ui-hd-quit-before-after.png)

Полные кадры: `Verification/Routes/ui-hd2-pause-1080/*.png` и
`ui-off-pause-1080/*.png`; журналы — `player.log` там же.

## Ограничения

- **1440p/4K не проверены**: запрос 2560×1440 дал кадры 1920×1080 (ограничение
  окна/дисплея). Расчёт покрытия для 1440p/4K — оценочный; ×4 хватает для
  большинства иконок до 1440p, чекбоксы сделаны ×8, фолиант и плашки при
  необходимости можно повторить в ×6 для 4K.
- `x4plus-anime` слегка меняет насыщенность/контраст мелких деталей (золото
  становится чище); это принято в пилоте. Попарная приёмка каждого из 61
  файлов на всех разрешениях не проводилась.
- Высокие `hgame`-панели и `FEBack` намеренно не апскейлились (в пакете они
  родного размера); если нужен именно AI-апскейл разметки, это отдельное
  решение с заметным расходом памяти (2048→8192 и т. п.).
- В пакет вошли 61 текстура: 44 `HP2_Menu` (включая 16 иконок фолианта и
  4 полных герба), 9 `FrontEnd` (настройки), 7 `hgame` и курсор. Другие
  HUD-баджи с иными именами (`HP2WiggentreeBark`, `HP2StarCounter`, ...) пока
  нет; общие с паузой имена (`HP2GriffindorCrest`, `HP2ConfirmYes` и др.) уже
  подхватывают HD-версии через общий загрузчик.
- **Иллюстрации карточек не апскейлены**: `WizardCard*Tex0` — 128×128,
  `WizCard*BigTexture` — 256×256 (встречаются и слоистые варианты
  `…Layer0..2`). В текущем проходе HD получили иконки серий, стрелки, фолиант,
  таймеры, слайдеры и карты торговцев, но не портреты волшебников. Если нужны
  именно они — это отдельный пакет с проверкой слоёв/прозрачности и
  соответствия всем ~100 картам.
- Тексты, числовые подписи, анимированный `WandSpark` и шрифтовой атлас не
  входят в UI-HD-пакет.
