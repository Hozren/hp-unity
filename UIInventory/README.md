# Инвентарь интерфейса HP2 Campaign

Статический реестр **всего экранного IMGUI-интерфейса Unity-порта** по состоянию исходников на **29.12.2026**. Включены меню, окна подтверждения, настройки, фолиант, пауза, F1-панель разработчика, HUD, субтитры, ролики и экран загрузки. Игровые файлы и сборка этим документом не изменялись.

**Экранов, оверлеев и HUD-компонентов: 48. Позиций: 256** (из них **интерактивных: 117**). **Привязок ввода: 24. Файлов отрисовки: 30.** Позиция — логический элемент или группа однотипных экземпляров; число экземпляров указано в столбце «Кол-во».

Реестр описывает текущие исходники и сам по себе не меняет игру. Последние изменения интерфейса и их проверка — в отчётах [UiPolish](../Verification/UiPolish/README.md), [UiTypography](../Verification/UiTypography/README.md), [UiLabels](../Verification/UiLabels/README.md), [UiSettingsReset](../Verification/UiSettingsReset/README.md), [UiKeyboard](../Verification/UiKeyboard/README.md) и [UiControls](../Verification/UiControls/README.md); статический аудит реестра — в [отчёте UiInventory](../Verification/UiInventory/README.md).

## Что скачивать и как читать

| Файл | Содержимое |
| --- | --- |
| [screens.csv](screens.csv) | Экраны и оверлеи: класс, способ открытия/закрытия, блокировка ввода, органы ввода. |
| [elements.csv](elements.csv) | Полный построчный реестр: экран, тип, подпись, количество, роль, действие, условие, строка исходника. |
| [bindings.csv](bindings.csv) | Клавиши и мышь, которые открывают, закрывают и обслуживают интерфейс. |
| [sources.csv](sources.csv) | Карта всех 30 файлов, которые рисуют IMGUI, на экраны реестра. |

Столбцы `elements.csv`: `id`, `screen_id`, `kind`, `name`, `count`, `role`, `action`, `condition`, `source`. Роль `интерактивный` означает, что элемент принимает ввод; `информационный` — только показывает данные; `декоративный` — фон, рамка, затемнение. `count` — сколько экземпляров этого элемента рисуется одновременно (например, шесть ячеек сохранения или до десяти карточек на странице), а не число строк в таблице.

## Сводка

| Группа | Экранов | Позиций | Интерактивных позиций |
| --- | ---: | ---: | ---: |
| Главное меню | 11 | 59 | 38 |
| Меню паузы | 9 | 65 | 25 |
| F1-отладка | 5 | 70 | 52 |
| HUD и игровые оверлеи | 19 | 56 | 2 |
| Ролики и титры | 4 | 6 | 0 |

По ролям: интерактивный — 117, информационный — 119, декоративный — 20.

| Тип (`kind`) | Позиций |
| --- | ---: |
| `background` | 2 |
| `bar` | 8 |
| `button` | 43 |
| `card` | 1 |
| `checkbox` | 9 |
| `counter` | 1 |
| `credits` | 1 |
| `cursor` | 2 |
| `focus_outline` | 2 |
| `glyph` | 1 |
| `icon` | 4 |
| `icon_button` | 19 |
| `image` | 8 |
| `info_card` | 2 |
| `label` | 56 |
| `message` | 5 |
| `overlay` | 9 |
| `panel` | 3 |
| `portrait` | 1 |
| `reticle` | 1 |
| `row` | 2 |
| `scroll` | 4 |
| `slider` | 4 |
| `slot_card` | 3 |
| `spell_row` | 11 |
| `spell_selector` | 1 |
| `status_badge` | 24 |
| `stepper` | 3 |
| `subtitle` | 2 |
| `tab` | 4 |
| `text_input` | 17 |
| `value` | 1 |
| `window` | 2 |

## Важные границы

- **Только Unity-порт.** Оригинальный интерфейс Unreal (`FE*Page`, `HPMenu*`, `HPMessageBox` и т. п.) используется как историческая опора, но его собственный полный реестр сюда не входит.
- **Только IMGUI.** В `Unity/Assets/Scripts` нет `UnityEngine.UI`, `Canvas`, `GraphicRaycaster` или TextMeshPro; всё перечисленное рисуется через `OnGUI`, `GUI.*`, `GUILayout.*` или вызываемые из них методы. Это проверяет аудитор.
- **Не входят объекты мира:** таблички очков, классные доски, вывески, книги сохранения, Albums/folio как 3D-предметы, HUD-полёты предметов и звук. Они не являются экранными элементами интерфейса. Прицел, fallback-глиф, субтитры и экранные эффекты включены, потому что рисуются в экранных координатах.
- **F1-панель включена и помечена как отладочная.** Это настоящее UI-приложение порта, но не игровой экран для обычного прохождения. С 29.12.2026 она оформлена в стиле игры: тёмно-синяя подложка с золотой рамкой, заголовок и секции золотым, кнопки и вкладки на готовых оригинальных текстурах `Resources/FrontEnd/buttonUp` и `buttonDown`, при наведении подсвечиваются скруглённым свечением `MagicFocus` (отдельная `buttonHover` удалена), вкладки переключаются клавишами ←/→ вне поля ввода, высота списка карт адаптируется к окну (216 px на 1080p/720p, 96 px на 800×600), флажки `CheckBoxOn|CheckBoxOff`, тёмные поля ввода с золотой рамкой и тонированная полоса прокрутки; временный `GUISkin` не меняет глобальный стиль паузы и FrontEnd.
- **Главное меню FrontEnd.** Рамка карточек сохранения (`buttonThumbUp`/`buttonThumbDown`) перерисована геометрически — 672×612 под логические 168×153; название локации в карточке подгоняется по ширине одной строкой (15→11), чтобы не перекрывать дату. Для проверки меню без загрузки слота QA-драйвер поддерживает opt-in режим `HERB_QA_MENU=1` с командами `wait`, `shot`, `stop`, `frontkey`, а также `hover x y` / `nohover` для проверки подсветки наведения; это тестовые входы, не элементы интерфейса. Запуск новой игры из меню проверяется до `PrivetDr`: QA-драйвер включает эту карту в `Allowed()`, поэтому остаётся на ней и обрабатывает `wait`/`shot` для кадра загруженного старта.
- **Клавиатура в паузе.** Главная страница, подстраницы с единственной кнопкой «Назад» и подтверждение выхода поддерживают Tab, стрелки и Enter/Space; фокус подсвечивается фиолетовым свечением с искрами, а нижняя панель на главной странице и в подтверждении выхода показывает название элемента в фокусе. В фолианте стрелки влево/вправо перебирают карточки, вверх/вниз переключают серию, PageUp/PageDown листают страницы, а «Назад» и Enter на нём по-прежнему возвращают в паузу; прокрутка длинного описания колесом мыши остаётся мышиной. Настройки из паузы обслуживает собственная навигация FrontEnd.
- **QA-команды не включены.** Команды `HerbWalkQA` (например, принудительный показ плашки или открытие страницы паузы) — тестовый вход, а не отдельные элементы интерфейса.
- **Фолиант:** каталог содержит 101 карточку — 50 бронзовых, 40 серебряных, 11 золотых (включая отдельную `WCPotter` / «Карточка Гарри»); на странице до 10 плиток. Медальоны серий и стрелки страниц — геометрическая перерисовка без ступенек; пустые карточки-заглушки (`hgame/WizCardMissing{Small,Big}Texture`) возвращены к прежним Lanczos+alpha-AA версиям (по требованию пользователя); HD-текстуры интерфейса загружаются с mipmaps и трилинейной фильтрацией. Это подтверждается объявлениями классов в [HGame.u](../../hp2_orig/System/Decomp/HGame.u) и константами [WizardCardFolio.cs](../Unity/Assets/Scripts/Player/WizardCardFolio.cs).
- **Плашки подбора:** обычный путь показывает `Beans`, `Bark`, `Mucus`, `Bicorn`, `Boomslang`, `Card`; `Star` рисуется отдельным счётчиком испытания, а `Health` и `Potion` в `PickupBanner` служат целями полёта/зарезервированы и не выводятся как временные плашки с числом.
- **Настройки из паузы** — те же страницы `FE-OPTIONS`, `FE-VIDEO`, `FE-CONFIRMVIDEO`, `FE-SOUND`, `FE-CONTROLS`; в таблице экранов они указаны один раз, а возврат ведёт в паузу.
- **Геометрия и текстуры** меняются с разрешением/HD-пакетом; реестр фиксирует логические элементы и условия их появления, а не пиксельные координаты.

## Экраны

| ID | Группа | Экран | Реализация | Открытие | Закрытие | Блокирует игру | Ввод |
| --- | --- | --- | --- | --- | --- | --- | --- |
| FE-MAIN | Главное меню | Главное меню | CampaignFrontEnd.DrawMain | Запуск игры после загрузки | Любая кнопка переводит на дочернюю страницу | да | мышь, клавиатура |
| FE-NEW | Главное меню | Новая игра — выбор ячейки | CampaignFrontEnd.DrawSlots(false) | Главное меню → Новая игра | Назад / Escape → главное меню | да | мышь, клавиатура |
| FE-LOAD | Главное меню | Загрузить игру — выбор ячейки | CampaignFrontEnd.DrawSlots(true) | Главное меню → Загрузить игру | Назад / Escape → главное меню | да | мышь, клавиатура |
| FE-OVERWRITE | Главное меню | Перезаписать сохранение? | CampaignFrontEnd.DrawOverwrite | Новая игра → занятая ячейка | Перезаписать или Назад / Escape | да | мышь, клавиатура |
| FE-OPTIONS | Главное меню | Настройки | CampaignFrontEnd.Draw, Page.Options | Главное меню → Настройки; пауза → звук и видео | Назад / Escape → главное меню или пауза | да | мышь, клавиатура |
| FE-VIDEO | Главное меню | Настройка изображения | CampaignFrontEnd.DrawVideo | Настройки → Изображение | Назад / Escape → Настройки | да | мышь, клавиатура |
| FE-CONFIRMVIDEO | Главное меню | Сохранить параметры экрана? | CampaignFrontEnd.DrawVideoConfirmation | Настройка изображения → Применить | Сохранить, Назад или автоматически через 12 с | да | мышь, клавиатура |
| FE-SOUND | Главное меню | Настройка звука | CampaignFrontEnd.DrawSound | Настройки → Звук | Назад / Escape → Настройки | да | мышь, клавиатура |
| FE-CONTROLS | Главное меню | Управление | CampaignFrontEnd.DrawControls | Настройки → Управление; пауза → Управление | Назад / Escape → Настройки или пауза | да | мышь, клавиатура |
| FE-QUIT | Главное меню | Подтверждение выхода | CampaignFrontEnd.Draw, Page.Quit | Главное меню → Выход | Выйти или Назад / Escape | да | мышь, клавиатура |
| FE-CHROME | Главное меню | Общие слои FrontEnd | CampaignFrontEnd.Draw / Button / Outline | На всех страницах FrontEnd | Вместе со страницей | да | — |
| PAUSE-MAIN | Меню паузы | Пауза — главная страница | CampaignPauseMenu.Main | Escape в активной игре | Escape / Продолжить игру; дочерние страницы по иконкам | да | мышь, клавиатура |
| PAUSE-HOUSES | Меню паузы | Очки факультетов | CampaignPauseMenu.HousePoints | Пауза → герб факультета | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-FOLIO | Меню паузы | Карточки волшебников | WizardCardFolio.Draw + CampaignPauseMenu.Folio | Пауза → корешок фолианта | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-QUIT | Меню паузы | Выйти из игры? | CampaignPauseMenu.QuitPage | Пауза → Выход | Да — завершение игры; Нет / Escape → пауза | да | мышь, клавиатура |
| PAUSE-CHALLENGES | Меню паузы | Испытания | CampaignPauseMenu.ChallengesPage | Пауза → Испытания | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-DUEL | Меню паузы | Изученные заклинания | CampaignPauseMenu.DuelPage | Пауза → Дуэльный клуб | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-QUIDDITCH | Меню паузы | Кубок школы по квиддичу | CampaignPauseMenu.QuidditchPage | Пауза → Квиддич | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-MAP | Меню паузы | Карта | CampaignPauseMenu.MapPage | Пауза → Карта | Назад / Escape → главная страница паузы | да | мышь, клавиатура |
| PAUSE-CHROME | Меню паузы | Общие слои меню паузы | CampaignPauseMenu.OnGUI / DrawBackground | Вместе с любой страницей паузы | Вместе со страницей | да | — |
| DBG-CHROME | F1-отладка | Дебаг кампании — общая оболочка | CampaignDebugPanel.Draw / DrawHeader / DrawFooter | F1 — из игры или главного меню | F1, Escape или Закрыть | да | мышь, клавиатура |
| DBG-LEVEL | F1-отладка | Дебаг → Уровень | CampaignDebugPanel.DrawLevel | F1 → вкладка Уровень | F1 / Escape / Закрыть | да | мышь, клавиатура |
| DBG-HARRY | F1-отладка | Дебаг → Гарри | CampaignDebugPanel.DrawHarry | F1 → вкладка Гарри | F1 / Escape / Закрыть | да | мышь, клавиатура |
| DBG-SPELLS | F1-отладка | Дебаг → Заклинания | CampaignDebugPanel.DrawSpells | F1 → вкладка Заклинания | F1 / Escape / Закрыть | да | мышь, клавиатура |
| DBG-PROGRESS | F1-отладка | Дебаг → Прогресс | CampaignDebugPanel.DrawProgress / DrawCards | F1 → вкладка Прогресс | F1 / Escape / Закрыть | да | мышь, клавиатура |
| LOADING | HUD и игровые оверлеи | Экран загрузки | MapLoadingScreen.OnGUI | Начало загрузки карты или запуск | Окончание загрузки | да | — |
| SAVE-NOTICE | HUD и игровые оверлеи | Сохранение игры | CampaignSaveNotice.OnGUI | Касание книги сохранения | Через 1 с | да | — |
| HUD-HEALTH | HUD и игровые оверлеи | Здоровье Гарри | PlayerHealthDisplay.OnGUI | С началом игры | Скрыт во время дуэли; перекрыт паузой | нет | — |
| HUD-PICKUP | HUD и игровые оверлеи | Плашки подбора | PickupBanner.OnGUI | Подбор конфет, ингредиентов или карточки | Через 3,4 с; карточка — 0,5 + 3 + 0,2 с | нет | — |
| HUD-BREW | HUD и игровые оверлеи | Счётчики у котла при варке | MixingCauldrons.OnGUI | Варка зелья у котла | Окончание варки | нет | — |
| HUD-DUEL | HUD и игровые оверлеи | Дуэльный HUD | DuelHud.OnGUI | Активная дуэль | Окончание дуэли | нет | 1 / 2 / 3 — выбор заклинания |
| HUD-BOSS | HUD и игровые оверлеи | Здоровье боссов | BossHealthDisplay.Draw + Aragog / Basilisk / Peeves | Активная схватка с боссом | Окончание схватки | нет | — |
| HUD-CHALLENGE | HUD и игровые оверлеи | Испытание: счёт, звёзды, итоги | CutsceneChallenge.DrawChallenge | Активное испытание или подведение итогов | Окончание показа | нет | — |
| HUD-QUIDDITCH | HUD и игровые оверлеи | Квиддич: счёт, искатель, соперник | SnitchLesson.OnGUI + SnitchLeague.DrawLeagueScore | Погоня за снитчем; матч лиги | Окончание погони | нет | — |
| HUD-VENDOR | HUD и игровые оверлеи | Предложение торговца | VendorInteractions.OnGUI | Подход к торговцу с предложением | Да / Нет | нет, собственный режим торговца | мышь |
| HUD-SPELL-LESSON | HUD и игровые оверлеи | Анонс раунда урока заклинания | SpellLesson.OnGUI | Фаза Phase.Announce | Конец анонса | нет | — |
| HUD-BEAN-TIMER | HUD и игровые оверлеи | Таймер комнаты с бобами | BeanRoomTimer.OnGUI | Старт таймера в BeanRewardRoom | Истечение времени или остановка сценарием | нет | — |
| HUD-RETICLE | HUD и игровые оверлеи | Прицел | SpellInteraction.OnGUI / DrawReticle | Прицеливание без захваченной цели при включённом прицеле | Отпускание прицеливания или выключение опции | нет | — |
| HUD-GLYPH | HUD и игровые оверлеи | 2D-глиф заклинания (fallback) | SpellVisuals.DrawFallbackGlyph через SpellInteraction.OnGUI | Захвачена цель, 3D-глиф недоступен и включён glyphFallback | Потеря цели или прицеливания | нет | — |
| HUD-CURSOR | HUD и игровые оверлеи | Курсор-палочка меню паузы | CampaignPauseMenu.DrawCursor | Открыта пауза, окно в фокусе | Закрытие паузы или потеря фокуса | да, вместе с паузой | — |
| HUD-SUBTITLE | HUD и игровые оверлеи | Субтитры и подсказки обычной игры | DialoguePlayback.OnGUI | Есть активная реплика или удержанная подсказка | Конец реплики или подсказки | нет | — |
| CUTSCENE | Ролики и титры | Ролик: поля и субтитры | CutsceneDirector.OnGUI + DialoguePlayback.DrawCutsceneText | Идёт кат-сцена | Конец кат-сцены | нет | — |
| CUTSCENE-SKIP | Ролики и титры | Пропуск ролика | CutsceneFastForward.DrawFastForward | Enter / KeypadEnter в разрешённом ролике | Ролик ускоренно завершён или восстановлен | да | Enter |
| CREDITS | Ролики и титры | Титры | CutsceneCredits.DrawCredits | Команда RunCredits | Escape или Space | да | Escape, Space |
| CUTSCENE-MESSAGE | Ролики и титры | Сообщение кат-сцены | CutsceneDirector.ShowMessage / OnGUI | Команда кат-сцены Comment / Message | Через 4 с | нет | — |
| OVERLAY-FADE | HUD и игровые оверлеи | Затемнение и засветка камеры | CutsceneCamera.OnGUI | Активный fade или glow | Окончание эффекта | нет | — |
| OVERLAY-ECTO | HUD и игровые оверлеи | Вспышка урона эктоплазмой | EctoplasmTargets.OnGUI | Получение урона эктоплазмой | Затухание эффекта | нет | — |
| SYSTEM-MESSAGE | HUD и игровые оверлеи | Системное сообщение WebGL | CampaignPlayer.OnGUI | WebGL: нет FrontEnd и загрузки, message не пуст | Снятие message | нет | — |

## Элементы по экранам

### Главное меню

#### FE-MAIN — Главное меню

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `button` | Продолжить | 1 | интерактивный | Загружает самый свежий доступный слот. | Есть доступное сохранение (latest != null). | [CampaignFrontEnd.cs:421](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L421) |
| `button` | Новая игра | 1 | интерактивный | Открывает выбор из шести ячеек. | Всегда. | [CampaignFrontEnd.cs:421](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L421) |
| `button` | Загрузить игру | 1 | интерактивный | Открывает выбор сохранений. | Всегда. | [CampaignFrontEnd.cs:422](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L422) |
| `button` | Настройки | 1 | интерактивный | Открывает страницу настроек. | Всегда. | [CampaignFrontEnd.cs:423](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L423) |
| `button` | Выход | 1 | интерактивный | Открывает подтверждение выхода. | Всегда. | [CampaignFrontEnd.cs:424](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L424) |
| `info_card` | Плашка последнего сохранения | 1 | информационный | Подложка под локацией и датой последнего сохранения. | latest != null. | [CampaignFrontEnd.cs:416](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L416) |
| `label` | Локация последнего сохранения | 1 | информационный | Локализованное имя карты или «Локация неизвестна»; длинное название уменьшается в кегле (15→11) и не переносится на дату. | latest != null. | [CampaignFrontEnd.cs:417](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L417) |
| `label` | Дата и время последнего сохранения | 1 | информационный | Локальные дата и время слота. | latest != null. | [CampaignFrontEnd.cs:418](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L418) |

#### FE-NEW — Новая игра — выбор ячейки

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Новая игра | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:429](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L429) |
| `slot_card` | Шесть ячеек сохранения | 6 | интерактивный | Карточка содержит номер, кадр/надпись «Свободно», локацию и время; рамка — геометрическая `buttonThumbUp` 672×612, название локации в одну строку с автоподбором кегля. Свободная ячейка сразу запускает игру; занятая открывает подтверждение перезаписи. | Все шесть ячеек. | [CampaignFrontEnd.cs:455](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L455) |
| `button` | Назад | 1 | интерактивный | Возврат в главное меню. | Всегда. | [CampaignFrontEnd.cs:464](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L464) |

#### FE-LOAD — Загрузить игру — выбор ячейки

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Загрузить игру | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:429](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L429) |
| `slot_card` | Шесть ячеек сохранения | 6 | интерактивный | Карточка содержит кадр, номер, локацию и время; рамка — геометрическая `buttonThumbUp` 672×612, название локации в одну строку с автоподбором кегля. Клик по доступной ячейке загружает игру; пустые и недоступные не регистрируются как кнопки. | Интерактивны только слоты с save.Available == true. | [CampaignFrontEnd.cs:455](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L455) |
| `button` | Назад | 1 | интерактивный | Возврат в главное меню. | Всегда. | [CampaignFrontEnd.cs:464](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L464) |

#### FE-OVERWRITE — Перезаписать сохранение?

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Перезаписать сохранение? | 1 | информационный | Заголовок подтверждения. | Всегда. | [CampaignFrontEnd.cs:481](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L481) |
| `info_card` | Ячейка N: локация и время | 1 | информационный | Плашка с номером выбранной ячейки, локацией и временем сохранения. | Всегда. | [CampaignFrontEnd.cs:482](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L482) |
| `button` | Перезаписать | 1 | интерактивный | Запускает новую игру в выбранной ячейке. | Всегда. | [CampaignFrontEnd.cs:486](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L486) |
| `button` | Назад | 1 | интерактивный | Возврат к выбору ячейки с сохранением фокуса на ней. | Всегда. | [CampaignFrontEnd.cs:487](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L487) |

#### FE-OPTIONS — Настройки

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Настройки | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:683](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L683) |
| `button` | Изображение | 1 | интерактивный | Открывает настройку изображения. | Всегда. | [CampaignFrontEnd.cs:658](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L658) |
| `button` | Звук | 1 | интерактивный | Открывает настройку звука. | Всегда. | [CampaignFrontEnd.cs:659](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L659) |
| `button` | Управление | 1 | интерактивный | Открывает настройку управления. | Всегда. | [CampaignFrontEnd.cs:660](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L660) |
| `button` | Назад | 1 | интерактивный | Возврат в главное меню или в паузу, откуда открыты настройки. | Всегда. | [CampaignFrontEnd.cs:661](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L661) |

#### FE-VIDEO — Настройка изображения

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Настройка изображения | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:492](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L492) |
| `label` | Режим экрана | 1 | информационный | Подпись выбора полноэкранного или оконного режима. | Всегда. | [CampaignFrontEnd.cs:493](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L493) |
| `button` | Полноэкранный | 1 | интерактивный | Выбирает полноэкранный режим; выбранный режим подчёркнут. | Всегда. | [CampaignFrontEnd.cs:494](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L494) |
| `button` | Оконный | 1 | интерактивный | Выбирает оконный режим; выбранный режим подчёркнут. | Всегда. | [CampaignFrontEnd.cs:495](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L495) |
| `label` | Разрешение экрана | 1 | информационный | Подпись выбора разрешения. | Всегда. | [CampaignFrontEnd.cs:503](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L503) |
| `button` | ‹ | 1 | интерактивный | Предыдущее разрешение по кругу. | Всегда. | [CampaignFrontEnd.cs:497](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L497) |
| `value` | W × H | 1 | информационный | Текущее выбранное разрешение. | Всегда. | [CampaignFrontEnd.cs:500](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L500) |
| `button` | › | 1 | интерактивный | Следующее разрешение по кругу. | Всегда. | [CampaignFrontEnd.cs:501](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L501) |
| `button` | Применить | 1 | интерактивный | Применяет разрешение и режим и открывает обратный отсчёт. | Доступна, если выбор отличается от текущего экрана. | [CampaignFrontEnd.cs:503](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L503) |
| `slider` | Угол обзора | 1 | интерактивный | Ползунок 50…130° с шагом 1°; значение округляется. | Всегда. | [CampaignFrontEnd.cs:505](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L505) |
| `checkbox` | Регулировка расстояния камеры | 1 | интерактивный | Переключает DollyZoomCamera. | Всегда. | [CampaignFrontEnd.cs:507](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L507) |
| `button` | Назад | 1 | интерактивный | Возврат в настройки. | Всегда. | [CampaignFrontEnd.cs:509](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L509) |

#### FE-CONFIRMVIDEO — Сохранить параметры экрана?

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Сохранить параметры экрана? | 1 | информационный | Заголовок подтверждения. | Всегда. | [CampaignFrontEnd.cs:521](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L521) |
| `label` | Возврат к прежним параметрам через N с | 1 | информационный | Обратный отсчёт 12 секунд. | Всегда. | [CampaignFrontEnd.cs:523](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L523) |
| `button` | Сохранить | 1 | интерактивный | Сохраняет разрешение и режим в PlayerSettings. | Всегда. | [CampaignFrontEnd.cs:524](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L524) |
| `button` | Назад | 1 | интерактивный | Отменяет изменение и возвращает прежнее разрешение и режим. | Всегда; Escape делает то же. | [CampaignFrontEnd.cs:532](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L532) |

#### FE-SOUND — Настройка звука

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Настройка звука | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:530](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L530) |
| `slider` | Громкость звука | 1 | интерактивный | Общая громкость звука 0…100% с шагом 1%; сразу применяется к слушателю. | Всегда. | [CampaignFrontEnd.cs:531](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L531) |
| `slider` | Громкость музыки | 1 | интерактивный | Громкость музыки 0…100% с шагом 1%. | Всегда. | [CampaignFrontEnd.cs:536](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L536) |
| `button` | Назад | 1 | интерактивный | Возврат в настройки. | Всегда. | [CampaignFrontEnd.cs:538](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L538) |

#### FE-CONTROLS — Управление

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Управление | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignFrontEnd.cs:543](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L543) |
| `slider` | Чувствит. мыши | 1 | интерактивный | Чувствительность мыши 0,2…2,0× с шагом 0,1. | Всегда. | [CampaignFrontEnd.cs:544](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L544) |
| `checkbox` | Инверсия мыши | 1 | интерактивный | Переключает инверсию мыши. | Всегда. | [CampaignFrontEnd.cs:546](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L546) |
| `checkbox` | Прицел | 1 | интерактивный | Показывать ли прицел при прицеливании. | Всегда. | [CampaignFrontEnd.cs:554](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L554) |
| `checkbox` | Автоприцеливание | 1 | интерактивный | Включает автоприцеливание. | Всегда. | [CampaignFrontEnd.cs:548](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L548) |
| `checkbox` | Автоцентровка камеры | 1 | интерактивный | Переключает автоцентровку камеры; в игре сразу применяется к текущей камере. | Всегда. | [CampaignFrontEnd.cs:551](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L551) |
| `checkbox` | Прицеливание с клавиатуры | 1 | интерактивный | Переключает обзор/прицеливание с клавиатуры. | Всегда. | [CampaignFrontEnd.cs:556](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L556) |
| `button` | Назад | 1 | интерактивный | Возврат в настройки или в паузу. | Всегда. | [CampaignFrontEnd.cs:558](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L558) |
| `button` | Сбросить | 1 | интерактивный | Сбрасывает чувствительность, инверсию, прицел, автоприцел, автоцентровку и прицеливание с клавиатуры к значениям DefUser.ini и сохраняет их в User.ini. | Всегда. | [CampaignFrontEnd.cs:559](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L559) |

#### FE-QUIT — Подтверждение выхода

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Вы действительно хотите выйти из игры? | 1 | информационный | Текст подтверждения. | Всегда. | [CampaignFrontEnd.cs:668](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L668) |
| `button` | Выйти | 1 | интерактивный | Вызывает Application.Quit. | Всегда. | [CampaignFrontEnd.cs:669](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L669) |
| `button` | Назад | 1 | интерактивный | Возврат в главное меню. | Всегда. | [CampaignFrontEnd.cs:670](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L670) |

#### FE-CHROME — Общие слои FrontEnd

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `background` | Фон главного меню + затемнение | 1 | декоративный | Заполняет экран; поверх рисуется текстура FrontEnd/Background. | Любая страница FrontEnd. | [CampaignFrontEnd.cs:637](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L637) |
| `focus_outline` | Фиолетовое свечение фокуса | 1 | информационный | Подсвечивает наведённую или выбранную кнопку скруглённым внешним свечением MagicFocus (оно выходит за внешний край кнопки), а чекбокс и ручку ползунка — свечением вокруг знака; при наведении светится только наведённый элемент. Плоской прямоугольной рамки больше нет. | Фокус на элементе или в списке один элемент. | [CampaignFrontEnd.cs:386](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L386) |
| `panel` | Подложка страниц настроек | 1 | декоративный | Тёмно-синяя панель с тонкой золотой рамкой под заголовком и содержимым; высота зависит от страницы. | Только FE-OPTIONS, FE-VIDEO, FE-CONFIRMVIDEO, FE-SOUND, FE-CONTROLS. | [CampaignFrontEnd.cs:354](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L354) |
| `message` | Ошибка сохранения / переданная ошибка | 1 | информационный | GUI.Box внизу экрана с текстом PlayerSettings.SaveError или error. | Текст ошибки не пуст. | [CampaignFrontEnd.cs:674](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L674) |

### Меню паузы

#### PAUSE-MAIN — Пауза — главная страница

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `status_badge` | Рябиновый отвар | 1 | информационный | Иконка HP2MenuWPotion, число остатков; наведение показывает название в нижней панели. | Главная страница паузы. | [CampaignPauseMenu.cs:336](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L336) |
| `status_badge` | Слизь книжных червей | 1 | информационный | Иконка HP2MenuFMucus, число; наведение показывает название. | Главная страница паузы. | [CampaignPauseMenu.cs:337](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L337) |
| `status_badge` | Кора рябины | 1 | информационный | Иконка HP2MenuWBark, число; наведение показывает название. | Главная страница паузы. | [CampaignPauseMenu.cs:338](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L338) |
| `status_badge` | Конфетки-драже «Берти Боттс» | 1 | информационный | Иконка HP2MenuJellybeans, число; наведение показывает название. | Главная страница паузы. | [CampaignPauseMenu.cs:381](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L381) |
| `status_badge` | Тайники | 1 | информационный | Иконка HP2MenuSecrets без числа; наведение показывает название. Реального счётчика нет. | Главная страница паузы. | [CampaignPauseMenu.cs:340](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L340) |
| `icon_button` | Очки факультетов | 1 | интерактивный | Герб Гриффиндора 84×84; открывает страницу очков. | Главная страница паузы. | [CampaignPauseMenu.cs:341](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L341) |
| `counter` | Очки Гриффиндора | 1 | информационный | Число под гербом. | Главная страница паузы. | [CampaignPauseMenu.cs:342](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L342) |
| `icon_button` | Испытания | 1 | интерактивный | Иконка HP2MenuChallenges; открывает страницу испытаний. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:344](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L344) |
| `icon_button` | Карта | 1 | интерактивный | Иконка HP2Maps; открывает страницу карты. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:345](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L345) |
| `icon_button` | Дуэльный клуб | 1 | интерактивный | Иконка HP2MenuWizardDuel; открывает список изученных заклинаний. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:346](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L346) |
| `icon_button` | Квиддич | 1 | интерактивный | Иконка HP2MenuQuidditch; открывает страницу кубка. | Главная страница паузы. | [CampaignPauseMenu.cs:347](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L347) |
| `icon_button` | Карточки волшебников: N | 1 | интерактивный | Корешок HP2MenuFolioButtonIdle 136×168; открывает фолиант. В подсказке — число карточек. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:348](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L348) |
| `icon_button` | Выход | 1 | интерактивный | Иконка HP2MenuQuit; открывает модальное подтверждение выхода. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:351](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L351) |
| `icon_button` | Управление | 1 | интерактивный | Иконка HP2Options; открывает страницу управления FrontEnd с возвратом в паузу. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:352](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L352) |
| `icon_button` | Звук и видео | 1 | интерактивный | Иконка HP2MenuSoundOptions; открывает страницу настроек FrontEnd с возвратом в паузу. Доступна Tab и стрелками. | Главная страница паузы. | [CampaignPauseMenu.cs:353](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L353) |
| `icon_button` | Продолжить игру | 1 | интерактивный | Иконка HP2MenuBackToGame; закрывает паузу. | Главная страница паузы. | [CampaignPauseMenu.cs:354](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L354) |
| `label` | Задание | 1 | информационный | Подпись над текстом текущего задания. | Есть ObjectiveId и его текст в HPDialog.rus, а курсор не на подсказке. | [CampaignPauseMenu.cs:422](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L422) |
| `message` | Текст текущего задания | 1 | информационный | Текст задания из HPDialog.rus; при нехватке места включается прокрутка. | Есть ObjectiveId и его текст, курсор не на подсказке. | [CampaignPauseMenu.cs:424](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L424) |
| `label` | Карточки: N | 1 | информационный | Запасной текст нижней панели. | Нет подсказки и нет отображаемого задания. | [CampaignPauseMenu.cs:428](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L428) |
| `label` | Подсказка наведённого элемента | 1 | информационный | Временно заменяет задание/счётчик карточек. | Курсор над интерактивной или статусной иконкой. | [CampaignPauseMenu.cs:408](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L408) |
| `scroll` | Прокрутка нижней панели | 1 | интерактивный | Вертикальная полоса появляется, только если текст не помещается даже после уменьшения шрифта. | Все варианты текста не влезают в панель. | [CampaignPauseMenu.cs:452](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L452) |

#### PAUSE-HOUSES — Очки факультетов

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Очки факультетов | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignPauseMenu.cs:459](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L459) |
| `icon` | Гербы четырёх факультетов | 4 | информационный | Гриффиндор, Когтевран, Пуффендуй, Слизерин. | Всегда. | [CampaignPauseMenu.cs:466](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L466) |
| `label` | «Факультет: очки» × 4 | 4 | информационный | Числа очков рядом с гербами. | Всегда. | [CampaignPauseMenu.cs:467](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L467) |
| `icon_button` | Назад | 1 | интерактивный | Иконка возврата в правом нижнем углу; возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:469](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L469) |

#### PAUSE-FOLIO — Карточки волшебников

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Карточки волшебников | 1 | информационный | Заголовок фолианта. | Всегда. | [WizardCardFolio.cs:140](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L140) |
| `label` | Коллекция недоступна | 1 | информационный | Сообщение, если каталог hgame.u не прочитан. | catalog.Count == 0. | [WizardCardFolio.cs:143](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L143) |
| `tab` | Золотые / Серебряные / Бронзовые | 3 | интерактивный | Три вертикальные вкладки серий: иконка, название и найдено/состоит. Переключают серию и сбрасывают страницу на первую; с клавиатуры серия переключается стрелками вверх/вниз. Иконки-медальоны (обычная и подсвеченная) перерисованы геометрически 256×256 (4× от 64×64) вместо AI-апскейла, поэтому края гладкие. | Всегда при доступном каталоге. | [WizardCardFolio.cs:161](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L161) |
| `icon_button` | Карточка Гарри | 1 | интерактивный | Отдельная золотая карточка WCPotter; выбор показывает её крупно. Входит в правый край цикла стрелок влево/вправо. | Золотая серия и карточка WCPotter найдена. | [WizardCardFolio.cs:172](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L172) |
| `label` | Карточка Гарри | 1 | информационный | Подпись под отдельной карточкой Гарри. | Золотая серия и карточка WCPotter найдена. | [WizardCardFolio.cs:177](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L177) |
| `portrait` | Крупный выбранный экземпляр | 1 | информационный | Слоистая карточка с параллаксом по курсору; пустой слот показывает заглушку или «№id». | Всегда при доступном каталоге. | [WizardCardFolio.cs:311](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L311) |
| `label` | Описание выбранной карточки | 1 | информационный | Локализованное описание из HPMenu.rus. | Есть выбранная карточка. | [WizardCardFolio.cs:327](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L327) |
| `scroll` | Прокрутка описания | 1 | интерактивный | Вертикальная прокрутка длинного описания. | Описание выше 62 логических пикселей. | [WizardCardFolio.cs:332](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L332) |
| `slot_card` | Десять плиток карточек | 10 | интерактивный | Иконка/портрет либо пустая заглушка «?»; выбор карточки показывает её крупно. На странице не больше десяти; стрелки влево/вправо перебирают собранные карточки на странице. | Всегда при доступном каталоге. | [WizardCardFolio.cs:193](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L193) |
| `icon_button` | Предыдущая страница «N–M» | 1 | интерактивный | Стрелка влево (перерисована геометрически 256×256); PageUp делает то же. | Есть предыдущая страница. | [WizardCardFolio.cs:199](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L199) |
| `label` | Диапазон N–M | 1 | информационный | Номера карточек текущей страницы. | Всегда при доступном каталоге. | [WizardCardFolio.cs:203](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L203) |
| `icon_button` | Следующая страница «N–M» | 1 | интерактивный | Стрелка вправо (перерисована геометрически 256×256); PageDown делает то же. | Есть следующая страница. | [WizardCardFolio.cs:201](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L201) |
| `icon_button` | Назад | 1 | интерактивный | Возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:484](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L484) |

#### PAUSE-QUIT — Выйти из игры?

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `window` | Модальное окно HP2confirmload | 1 | декоративный | Фон 256×256 (визуально окно 246×150); перекрывает паузу. | Всегда. | [CampaignPauseMenu.cs:673](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L673) |
| `label` | Вы действительно хотите выйти из игры? | 1 | информационный | Текст подтверждения пурпурным цветом. | Всегда. | [CampaignPauseMenu.cs:647](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L647) |
| `button` | Да | 1 | интерактивный | Завершает приложение. Плашка HP2confirmYes и подсветка при наведении. По умолчанию фокус стоит на «Нет»; стрелки переключают кнопки. | Всегда. | [CampaignPauseMenu.cs:657](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L657) |
| `button` | Нет | 1 | интерактивный | Закрывает подтверждение и возвращает главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:658](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L658) |

#### PAUSE-CHALLENGES — Испытания

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Испытания | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignPauseMenu.cs:540](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L540) |
| `label` | Пока нет пройденных испытаний | 1 | информационный | Сообщение для пустого списка. | ChallengeRecords.Length == 0. | [CampaignPauseMenu.cs:502](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L502) |
| `row` | Строка «название испытания: лучший счёт» | 8 | информационный | Иконка HP2ChallengeScore и запись результата. Название локации берётся через CampaignFrontEnd.LocationFor; неизвестный идентификатор остаётся как есть. | Показывается до восьми записей. | [CampaignPauseMenu.cs:511](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L511) |
| `icon_button` | Назад | 1 | интерактивный | Возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:514](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L514) |

#### PAUSE-DUEL — Изученные заклинания

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Изученные заклинания | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignPauseMenu.cs:519](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L519) |
| `row` | Название изученного заклинания | 10 | информационный | До десяти имён из SpellVisuals.Name; неизвестный id выводится как #id. | Показывается не больше десяти заклинаний. | [CampaignPauseMenu.cs:524](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L524) |
| `icon_button` | Назад | 1 | интерактивный | Возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:526](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L526) |

#### PAUSE-QUIDDITCH — Кубок школы по квиддичу

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Кубок школы по квиддичу | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignPauseMenu.cs:531](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L531) |
| `label` | Сыграно матчей: N / Побед: W | 1 | информационный | Число и победы считаются по шести записям QuidditchResults, а не по QuidditchMatchIndex. | Всегда; для пустого массива выводится «Матчи ещё не сыграны». | [CampaignPauseMenu.cs:551](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L551) |
| `card` | Шесть карточек матчей | 6 | информационный | Сетка 2×3: «Матч N», счёт, гербы участников и итог. Несыгранная запись показывает «Не сыгран». | Всегда; показывается до шести записей. | [CampaignPauseMenu.cs:559](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L559) |
| `icon` | Гербы Гриффиндора и соперника | 0–12 | информационный | По два малых герба на сыгранный матч; соперники чередуются Хаффлпафф, Когтевран, Слизерин. | Есть сыгранные матчи. | [CampaignPauseMenu.cs:594](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L594) |
| `label` | Счёт и итог: Победа / Поражение / Ничья / Не сыгран | 6 | информационный | Счёт «Гриффиндор : соперник» и цветовой итог матча; ничья нейтральная, победа зелёная, поражение красноватая. | Всегда. | [CampaignPauseMenu.cs:598](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L598) |
| `icon_button` | Назад | 1 | интерактивный | Возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:604](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L604) |

#### PAUSE-MAP — Карта

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Карта | 1 | информационный | Заголовок страницы. | Всегда. | [CampaignPauseMenu.cs:609](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L609) |
| `icon` | Иконка карты | 1 | информационный | Текстура HP2Maps 64×64. | Всегда. | [CampaignPauseMenu.cs:610](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L610) |
| `label` | Текущая локация: <название> | 1 | информационный | Локализованное имя через CampaignFrontEnd.LocationFor с учётом текущего GState; неизвестное имя показывается как есть. | Всегда. | [CampaignPauseMenu.cs:613](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L613) |
| `label` | Прибыли из: <название> | 1 | информационный | Локализованное имя предыдущей карты через CampaignFrontEnd.LocationFor; неизвестное имя показывается как есть. | PreviousLevelAtLoad не пуст. | [CampaignPauseMenu.cs:615](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L615) |
| `icon_button` | Назад | 1 | интерактивный | Возврат на главную страницу паузы. | Всегда. | [CampaignPauseMenu.cs:659](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L659) |

#### PAUSE-CHROME — Общие слои меню паузы

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Тёмно-синее затемнение игры | 1 | декоративный | Закрывает игровую сцену под меню. | Открыта пауза. | [CampaignPauseMenu.cs:217](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L217) |
| `background` | Фон FEBack или тайлы рамки | 1 | декоративный | FEBack; при его отсутствии — шесть тайлов HP2Top/Bottom. | Открыта пауза. | [CampaignPauseMenu.cs:220](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L220) |
| `panel` | Верхняя панель | 1 | декоративный | Панель со слотами ингредиентов и конфет. | Главная страница паузы. | [CampaignPauseMenu.cs:332](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L332) |
| `panel` | Нижняя панель | 1 | декоративный | Панель с заданием/подсказкой и нижними кнопками. | Главная страница паузы. | [CampaignPauseMenu.cs:334](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L334) |
| `focus_outline` | Фиолетовое свечение клавиатурного фокуса | 1 | информационный | Подсвечивает наведённую или выбранную иконку паузы мягким фиолетовым ореолом по её альфа-силуэту; ореол рисуется слоем ниже иконки и сопровождается мерцающими искрами (MagicFocus). Кнопки подтверждения получают ореол по силуэту, «Назад» без текстуры — скруглённый ореол. При навигации с клавиатуры нижняя панель показывает название элемента в фокусе; движение мыши возвращает подсказку наведения. В настройках FrontEnd используется то же свечение MagicFocus. | Фокус на одном из элементов паузы; для страницы фолианта доступна только кнопка «Назад». | [CampaignPauseMenu.cs:841](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L841) |

### F1-отладка

#### DBG-CHROME — Дебаг кампании — общая оболочка

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Затемнение под панелью | 1 | декоративный | Чёрная полупрозрачная заливка всего экрана. | F1-панель открыта. | [CampaignDebugPanel.cs:135](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L135) |
| `window` | Панель «Дебаг кампании» | 1 | декоративный | До 880×700, по центру; тёмно-синяя подложка, тонкая золотая рамка и акцентная линия; временный скин на игровых текстурах FrontEnd. | F1-панель открыта. | [CampaignDebugPanel.cs:139](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L139) |
| `label` | Дебаг кампании | 1 | информационный | Заголовок панели. | F1-панель открыта. | [CampaignDebugPanel.cs:308](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L308) |
| `button` | Закрыть · F1 / Esc | 1 | интерактивный | Закрывает панель и возвращает игру/меню. | F1-панель открыта. | [CampaignDebugPanel.cs:310](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L310) |
| `label` | Карта · GState · Пауза · режим слота / сборка | 1 | информационный | Контекст активной карты либо время сборки в меню. | F1-панель открыта. | [CampaignDebugPanel.cs:318](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L318) |
| `tab` | Уровень / Гарри / Заклинания / Прогресс | 4 | интерактивный | Верхний Toolbar; меняет содержимое и сбрасывает прокрутку. | Есть черновик CampaignDebugDraft. | [CampaignDebugPanel.cs:152](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L152) |
| `scroll` | Общая прокрутка вкладки | 1 | интерактивный | Вертикальный scroll view содержимого вкладки. | F1-панель открыта. | [CampaignDebugPanel.cs:159](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L159) |
| `message` | Статус / ошибка / подсказка валидации | 1 | информационный | Строка над футером: error, status или текст о неверном числе. | Есть текст. | [CampaignDebugPanel.cs:547](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L547) |
| `label` | Изменено полей N | 1 | информационный | Счётчик изменённых полей черновика. | Есть черновик и changed > 0. | [CampaignDebugPanel.cs:551](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L551) |
| `button` | Сбросить правки | 1 | интерактивный | Перечитывает черновик из текущего состояния. | Есть черновик; меняет доступность по changed > 0. | [CampaignDebugPanel.cs:554](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L554) |
| `button` | Применить | 1 | интерактивный | Применяет правки, не закрывая панель. | Есть черновик, changed > 0 и нет неверных чисел. | [CampaignDebugPanel.cs:558](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L558) |
| `button` | Применить и выйти | 1 | интерактивный | Применяет правки и закрывает панель. | Есть черновик, changed > 0 и нет неверных чисел. | [CampaignDebugPanel.cs:559](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L559) |

#### DBG-LEVEL — Дебаг → Уровень

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `button` | Перезапустить карту | 1 | интерактивный | Перезапускает активную карту от отладочной копии и закрывает панель. | Активная карта; доступна при наличии отладочной копии. | [CampaignDebugPanel.cs:331](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L331) |
| `button` | Загрузить чекпоинт | 1 | интерактивный | Восстанавливает отладочный чекпоинт и закрывает панель. | Активная карта; доступна при наличии чекпоинта. | [CampaignDebugPanel.cs:333](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L333) |
| `label` | Папка GameData | 1 | информационный | Подпись пути к данным. | Нет активной карты. | [CampaignDebugPanel.cs:342](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L342) |
| `text_input` | Путь к GameData | 1 | интерактивный | Текстовое поле пути к папке с картами. | Нет активной карты. | [CampaignDebugPanel.cs:343](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L343) |
| `button` | Прочитать карты | 1 | интерактивный | Перечитывает выбранную папку и сбрасывает состояние/выбор. | Нет активной карты. | [CampaignDebugPanel.cs:344](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L344) |
| `label` | Поиск карты | 1 | информационный | Подпись фильтра списка карт. | Всегда. | [CampaignDebugPanel.cs:349](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L349) |
| `text_input` | Фильтр карт | 1 | интерактивный | Регистронезависимый поиск по имени карты. | Всегда. | [CampaignDebugPanel.cs:350](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L350) |
| `scroll` | Список карт с прокруткой | 1 | интерактивный | Прокручиваемый список кнопок карт высотой 182. | Всегда. | [CampaignDebugPanel.cs:355](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L355) |
| `button` | Строка карты | 42 | интерактивный | Клик выбирает карту; выбранная строка выделена цветом. Показаны только совпавшие с поиском. | По числу .unr в GameData (42 карты). | [CampaignDebugPanel.cs:362](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L362) |
| `label` | Сообщение загрузчика карт | 1 | информационный | Текст owner.Message. | Message не пуст. | [CampaignDebugPanel.cs:366](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L366) |
| `stepper` | Сюжетное состояние | 1 | интерактивный | Кнопки ‹ и › переключают GState; между ними показано значение. | Всегда. | [CampaignDebugPanel.cs:368](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L368) |
| `stepper` | Точка старта | 1 | интерактивный | Кнопки ‹ и › переключают PlayerStart; вариант «По карте» соответствует null. | Всегда. | [CampaignDebugPanel.cs:369](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L369) |
| `checkbox` | Запускать сюжет карты | 1 | интерактивный | Включает/выключает прохождение сюжетных команд при запуске карты. | Всегда. | [CampaignDebugPanel.cs:370](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L370) |
| `button` | Загрузить уровень / Загрузить <карта> | 1 | интерактивный | Открывает выбранную карту в отладке с выбранными состоянием, стартом и флагом сюжета. | selectedMap != null. | [CampaignDebugPanel.cs:372](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L372) |

#### DBG-HARRY — Дебаг → Гарри

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Здоровье | 1 | информационный | Заголовок секции. | Есть черновик. | [CampaignDebugPanel.cs:398](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L398) |
| `text_input` | HP (в полёте: HP в полёте) | 1 | интерактивный | Числовое поле 1…100 либо до максимума здоровья дуэли/полёта; целое. | Есть черновик. | [CampaignDebugPanel.cs:399](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L399) |
| `button` | Вылечить | 1 | интерактивный | Устанавливает здоровье в максимум. | Есть черновик. | [CampaignDebugPanel.cs:401](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L401) |
| `button` | Обнулить HP | 1 | интерактивный | Убивает Гарри в текущем режиме (сцена/дуэль/полёт). | Активная карта; доступно в сцене сохранения, дуэли или полёта. | [CampaignDebugPanel.cs:407](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L407) |
| `checkbox` | Неуязвимость | 1 | интерактивный | Устанавливает state.DebugInvulnerable. | Есть черновик. | [CampaignDebugPanel.cs:409](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L409) |
| `label` | Инвентарь | 1 | информационный | Заголовок секции. | Есть черновик. | [CampaignDebugPanel.cs:411](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L411) |
| `text_input` | Бобы Берти Боттс | 1 | интерактивный | Целое число 0…99999 (в черновике максимум может быть больше). | Есть черновик. | [CampaignDebugPanel.cs:412](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L412) |
| `text_input` | Зелье Виггенвельд | 1 | интерактивный | Целое число остатков зелья. | Есть черновик. | [CampaignDebugPanel.cs:413](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L413) |
| `text_input` | Кора Виггентри | 1 | интерактивный | Целое число остатков коры. | Есть черновик. | [CampaignDebugPanel.cs:413](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L413) |
| `text_input` | Слизь флоббера | 1 | интерактивный | Целое число остатков слизи. | Есть черновик. | [CampaignDebugPanel.cs:413](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L413) |
| `text_input` | Рог двурога | 1 | интерактивный | Целое число остатков рога. | Есть черновик. | [CampaignDebugPanel.cs:413](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L413) |
| `text_input` | Шкура бумсланга | 1 | интерактивный | Целое число остатков шкуры. | Есть черновик. | [CampaignDebugPanel.cs:413](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L413) |

#### DBG-SPELLS — Дебаг → Заклинания

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Палочка / Дуэль / Меч | 3 | информационный | Заголовки групп заклинаний. | Есть черновик. | [CampaignDebugPanel.cs:436](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L436) |
| `spell_row` | Флипендо | 1 | интерактивный | Имя, статус «Доступно/Отключено/Не изучено» и Toolbar «По сюжету / Вкл. / Выкл.». | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Алохомора | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Люмос | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Риктусемпра (палочка) | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Скурж | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Диффиндо | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Спонгифай | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Риктусемпра (дуэль) | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Мимблвимбл | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Экспеллиармус | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `spell_row` | Снаряд меча | 1 | интерактивный | Имя, статус доступности и три режима. | Есть черновик. | [CampaignDebugPanel.cs:447](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L447) |
| `button` | Все по сюжету | 1 | интерактивный | Сбрасывает режимы всех заклинаний на «По сюжету». | Есть черновик. | [CampaignDebugPanel.cs:451](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L451) |

#### DBG-PROGRESS — Дебаг → Прогресс

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `tab` | Факультеты и испытания / Карточки | 2 | интерактивный | Toolbar страниц прогресса. | Есть черновик. | [CampaignDebugPanel.cs:457](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L457) |
| `label` | Баллы факультетов | 1 | информационный | Заголовок секции. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:463](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L463) |
| `text_input` | Гриффиндор | 1 | интерактивный | Целое число очков факультета. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:464](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L464) |
| `text_input` | Когтевран | 1 | интерактивный | Целое число очков факультета. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:464](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L464) |
| `text_input` | Пуффендуй | 1 | интерактивный | Целое число очков факультета. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:464](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L464) |
| `text_input` | Слизерин | 1 | интерактивный | Целое число очков факультета. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:464](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L464) |
| `label` | Текущее испытание | 1 | информационный | Заголовок секции. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:466](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L466) |
| `text_input` | Собрано звёзд / всего | 1 | интерактивный | Целое число собранных звёзд; справа показано «/ всего». | Есть текущее испытание. | [CampaignDebugPanel.cs:469](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L469) |
| `text_input` | Очки сейчас | 1 | интерактивный | Целое число очков; справа «идёт» или «таймер остановлен». | Есть текущее испытание. | [CampaignDebugPanel.cs:470](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L470) |
| `label` | На этой карте нет текущего испытания. | 1 | информационный | Сообщение, если текущих звёзд и счёта нет. | Нет активного/идущего испытания. | [CampaignDebugPanel.cs:472](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L472) |
| `stepper` | Звезда на карте | 1 | интерактивный | Выбор доступной звезды кнопками ‹ и ›; первыми идут финальные. | На карте есть доступные звёзды. | [CampaignDebugPanel.cs:487](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L487) |
| `button` | Подобрать звезду и продолжить / Подобрать финальную звезду и продолжить | 1 | интерактивный | Подбирает выбранную звезду и закрывает панель. | Нет неприменённых правок и есть доступные звёзды. | [CampaignDebugPanel.cs:489](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L489) |
| `label` | Лучшие результаты | 1 | информационный | Заголовок секции. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:475](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L475) |
| `text_input` | Лучший результат испытания | 5 | интерактивный | Пять числовых полей: Ch1Rictusempra, Ch2Skurge, Ch3Diffindo, Ch4Spongify, Ch7Gryffindor и сохранённые дополнительные. | Страница «Факультеты и испытания». | [CampaignDebugPanel.cs:476](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L476) |
| `label` | Каталог карточек | 1 | информационный | Подпись во время отложенной загрузки каталога. | Страница «Карточки», каталог ещё не загружен. | [CampaignDebugPanel.cs:506](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L506) |
| `tab` | Все / Бронзовые / Серебряные / Золотые | 4 | интерактивный | Toolbar фильтра серии. | Каталог карточек загружен. | [CampaignDebugPanel.cs:509](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L509) |
| `label` | Поиск по имени или номеру | 1 | информационный | Подпись поиска. | Каталог карточек загружен. | [CampaignDebugPanel.cs:511](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L511) |
| `text_input` | Фильтр карточек | 1 | интерактивный | Поиск по строке «№id Имя». | Каталог карточек загружен. | [CampaignDebugPanel.cs:512](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L512) |
| `checkbox` | Строка карточки «№id Имя» | 101 | интерактивный | Флажок владения; отметка добавляет id в черновик, снятие удаляет. Список фильтруется серией и поиском. | Каталог карточек загружен; всего 101 карточка. | [CampaignDebugPanel.cs:520](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L520) |

### HUD и игровые оверлеи

#### LOADING — Экран загрузки

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Чёрный экран загрузки | 1 | декоративный | Заполняет весь экран. | Идёт загрузка. | [MapLoadingScreen.cs:409](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L409) |
| `image` | Видеоролик, постер или FELoadingScreen | 1 | декоративный | Видео загружено по центру; иначе постер; иначе оригинальная картинка FELoadingScreen. | Идёт загрузка; есть выбранный источник. | [MapLoadingScreen.cs:418](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L418) |
| `label` | Загрузка игры / Загрузка игры. | 1 | информационный | Options_0058; точки 0…3 меняются каждые 0,3 с. | Идёт загрузка. | [MapLoadingScreen.cs:438](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L438) |
| `bar` | Полоса прогресса | 1 | информационный | Заполнение пропорционально shownProgress. | Идёт загрузка. | [MapLoadingScreen.cs:380](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L380) |
| `label` | Данные игры i/N | 1 | информационный | Левая подпись этапа загрузки (в WebGL — скачивание/распаковка частей). | progressStatus не пуст. | [MapLoadingScreen.cs:395](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L395) |
| `label` | N% | 1 | информационный | Процент справа от полосы. | Идёт загрузка. | [MapLoadingScreen.cs:396](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs#L396) |

#### SAVE-NOTICE — Сохранение игры

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Синее затемнение | 1 | декоративный | Цвет (0; 0,1; 0,25) с альфой 0,2. | Показ сохранения. | [CampaignSaveNotice.cs:113](../Unity/Assets/Scripts/Player/CampaignSaveNotice.cs#L113) |
| `label` | Сохранение игры | 1 | информационный | Options_0057 по центру, Times New Roman / серифный fallback. | Показ сохранения, 1 с. | [CampaignSaveNotice.cs:122](../Unity/Assets/Scripts/Player/CampaignSaveNotice.cs#L122) |

#### HUD-HEALTH — Здоровье Гарри

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `icon` | Молнии-контуры здоровья | 1–6 | информационный | От одной до шести молний: 1 + число бронзовых карточек / 10, максимум 6. Числа здоровья на HUD нет. | Обычная игра, кроме активной дуэли. | [PlayerHealthDisplay.cs:78](../Unity/Assets/Scripts/Preview/PlayerHealthDisplay.cs#L78) |
| `bar` | Оранжевая заливка молний | 1–6 | информационный | Заливка распределена по молниям пропорционально Health/100; без текстур — условные оранжевые/тёмные полоски. | Обычная игра, кроме активной дуэли. | [PlayerHealthDisplay.cs:86](../Unity/Assets/Scripts/Preview/PlayerHealthDisplay.cs#L86) |

#### HUD-PICKUP — Плашки подбора

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `status_badge` | Иконка конфет + количество | 1 | информационный | Иконка HP2beancounter и число; временная плашка после подбора. В торговле заменяется постоянным балансом. | Show(Kind.Beans). | [PickupBanner.cs:43](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L43) |
| `status_badge` | Иконка коры + количество | 1 | информационный | Иконка HP2WiggentreeBark и число. | Show(Kind.Bark). | [PickupBanner.cs:44](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L44) |
| `status_badge` | Иконка слизи + количество | 1 | информационный | Иконка HP2FlobberwormMucus и число. | Show(Kind.Mucus). | [PickupBanner.cs:45](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L45) |
| `status_badge` | Иконка рога + количество | 1 | информационный | Иконка HP2Bicorn и число; позиция вверху справа. | Show(Kind.Bicorn). | [PickupBanner.cs:46](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L46) |
| `status_badge` | Иконка шкуры + количество | 1 | информационный | Иконка HP2boomslang и число; позиция вверху справа. | Show(Kind.Boomslang). | [PickupBanner.cs:47](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L47) |
| `status_badge` | Иконка карточки + количество | 1 | информационный | Иконка HP2CardFolio и общее число карточек; появление 0,5 с, удержание 3 с, исчезновение 0,2 с. | Show(Kind.Card). | [PickupBanner.cs:49](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L49) |
| `status_badge` | Баланс конфет в торговле | 1 | информационный | Постоянная иконка конфет с текущим BeanCount вместо временной плашки. | tradeBalance != null и ввод не заблокирован. | [PickupBanner.cs:138](../Unity/Assets/Scripts/Preview/PickupBanner.cs#L138) |

#### HUD-BREW — Счётчики у котла при варке

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `status_badge` | Слизь книжных червей + количество | 1 | информационный | Иконка и число у левого нижнего края, пока идёт варка. | busy && FlobberMucus > 0. | [MixingCauldrons.cs:324](../Unity/Assets/Scripts/Preview/MixingCauldrons.cs#L324) |
| `status_badge` | Кора рябины + количество | 1 | информационный | Иконка и число справа от слизи. | busy && WiggenBark > 0. | [MixingCauldrons.cs:325](../Unity/Assets/Scripts/Preview/MixingCauldrons.cs#L325) |
| `status_badge` | Рябиновый отвар + количество | 1 | информационный | Иконка и число у правого нижнего края. | busy && WiggenwellPotions > 0 && иконка загружена. | [MixingCauldrons.cs:327](../Unity/Assets/Scripts/Preview/MixingCauldrons.cs#L327) |

#### HUD-DUEL — Дуэльный HUD

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `spell_selector` | Три заклинания дуэли с клавишами 1, 2, 3 | 3 | информационный | Иконки Rictusempra, Mimblewimble, Expelliarmus; выбранное подсвечено. Выбор делают только клавиши 1/2/3; у иконок нет обработчика клика. | Активная дуэль. | [DuelHud.cs:75](../Unity/Assets/Scripts/Spells/DuelHud.cs#L75) |
| `image` | Портрет соперника-волшебника | 1 | информационный | HP2EnemyHealthWizard внизу слева. | Активная дуэль, текстуры загружены. | [DuelHud.cs:92](../Unity/Assets/Scripts/Spells/DuelHud.cs#L92) |
| `bar` | Полоса здоровья соперника | 1 | информационный | Заполнение HP2EnemyHealthEmpty по health()/100. | Активная дуэль, текстуры загружены. | [DuelHud.cs:95](../Unity/Assets/Scripts/Spells/DuelHud.cs#L95) |

#### HUD-BOSS — Здоровье боссов

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `image` | Портрет босса | 1 | информационный | HP2EnemyHealthAragog, HP2EnemyHealthBasilisk или HP2EnemyHealthPeeves. | Активная схватка с соответствующим боссом. | [BossHealthDisplay.cs:24](../Unity/Assets/Scripts/Spells/BossHealthDisplay.cs#L24) |
| `bar` | Полоса здоровья босса | 1 | информационный | Общая текстура HP2EnemyHealthEmpty; ширина по доле здоровья. | Активная схватка; текстуры загружены. | [BossHealthDisplay.cs:26](../Unity/Assets/Scripts/Spells/BossHealthDisplay.cs#L26) |

#### HUD-CHALLENGE — Испытание: счёт, звёзды, итоги

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `status_badge` | Собрано звёзд / всего | 1 | информационный | Иконка звезды и дробь; всплывает и исчезает при подборе. | Идёт испытание, нет подведения итогов и захвата игрока, показ ещё не закончен. | [CutsceneChallenge.cs:154](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L154) |
| `status_badge` | Текущий счёт испытания | 1 | информационный | Иконка и число текущего счёта. | Испытание активно, подведение итогов ещё не начато. | [CutsceneChallenge.cs:200](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L200) |
| `status_badge` | Лучший счёт испытания | 1 | информационный | Вторая иконка и число лучшего результата. | Испытание активно, подведение итогов ещё не начато. | [CutsceneChallenge.cs:200](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L200) |
| `status_badge` | Итоговый счёт (накопительный) | 1 | информационный | Иконка и набегающее число во время TallyPhase.HoldScore. | Подведение итогов после окончания испытания. | [CutsceneChallenge.cs:200](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L200) |
| `status_badge` | Герб факультета и награда | 1 | информационный | Герб и число награды. | TallyPhase.HoldAwards. | [CutsceneChallenge.cs:192](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L192) |
| `status_badge` | Иконка конфет и итоговый баланс | 1 | информационный | Иконка и общее число конфет. | TallyPhase.HoldAwards. | [CutsceneChallenge.cs:193](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L193) |
| `status_badge` | Иконка звёзд и итоговая дробь | 1 | информационный | Иконка и collectedStars/challengeStarCount. | TallyPhase.HoldAwards. | [CutsceneChallenge.cs:194](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs#L194) |

#### HUD-QUIDDITCH — Квиддич: счёт, искатель, соперник

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `status_badge` | Герб Гриффиндора + счёт | 1 | информационный | Малый герб и счёт Гриффиндора вверху справа. | Матч лиги, фаза Pursuit. | [SnitchLeague.cs:229](../Unity/Assets/Scripts/Cutscenes/SnitchLeague.cs#L229) |
| `status_badge` | Герб соперника + счёт | 1 | информационный | Малый герб школы соперника и её счёт. | Матч лиги, фаза Pursuit. | [SnitchLeague.cs:229](../Unity/Assets/Scripts/Cutscenes/SnitchLeague.cs#L229) |
| `image` | Портрет ловца-соперника | 1 | информационный | HP2_QuidBarGryf внизу слева. | Учебный матч (mockGame), фаза Pursuit, есть текстуры. | [SnitchLesson.cs:619](../Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs#L619) |
| `bar` | Полоса здоровья соперника | 1 | информационный | HP2EnemyHealthEmpty по rivalHealth/100. | Учебный матч, фаза Pursuit, есть текстуры. | [SnitchLesson.cs:622](../Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs#L622) |
| `bar` | Рамка прогресса ловца | 1 | информационный | HP2_QuidBarEmpty; при прогрессе > 98 периодически вспыхивает HP2_QuidBarFull. | Фаза Pursuit, есть текстуры. | [SnitchLesson.cs:628](../Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs#L628) |
| `bar` | Заполнение прогресса ловца | 1 | информационный | Оранжевая полоса HP2QuidditchBarWhite по Floor(progress)/100. | Фаза Pursuit, нет вспышки полного кадра. | [SnitchLesson.cs:633](../Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs#L633) |

#### HUD-VENDOR — Предложение торговца

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `image` | Левая половина панели торговца | 1 | декоративный | Иконка HP2VendorBarLeft. | Предложение торговца готово и ввод не заблокирован. | [VendorInteractions.cs:677](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L677) |
| `image` | Правая половина панели торговца | 1 | декоративный | Иконка HP2VendorBarRight. | Предложение торговца готово и ввод не заблокирован. | [VendorInteractions.cs:678](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L678) |
| `image` | Иконка товара | 1 | информационный | HP2Nimbus2001, HP2QuidditchArmor, HP2VendorWBark, HP2VendorFMucus, HP2VendorBronzeCard, HP2VendorSilverCard или HP2VendorWizDuel. | Предложение торговца готово. | [VendorInteractions.cs:679](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L679) |
| `label` | Цена товара | 1 | информационный | Число конфет слева от кнопок. | Предложение торговца готово. | [VendorInteractions.cs:680](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L680) |
| `button` | Да | 1 | интерактивный | Плашка HP2ConfirmYes/Highlight; подтверждает покупку, reply = 1. | Предложение торговца готово и ввод не заблокирован. | [VendorInteractions.cs:681](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L681) |
| `button` | Нет | 1 | интерактивный | Плашка HP2ConfirmYes/Highlight; отклоняет покупку, reply = -1. | Предложение торговца готово и ввод не заблокирован. | [VendorInteractions.cs:682](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L682) |

#### HUD-SPELL-LESSON — Анонс раунда урока заклинания

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `message` | Текст анонса раунда урока | 1 | информационный | Жёлтая надпись по центру всего экрана. | Phase.Announce и непустой roundLabel. | [SpellLesson.cs:465](../Unity/Assets/Scripts/Spells/SpellLesson.cs#L465) |

#### HUD-BEAN-TIMER — Таймер комнаты с бобами

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `image` | Подложка таймера | 1 | декоративный | Текстура пустого таймера из hgame.u. | Таймер активен, текстуры загружены, игрок не захвачен. | [BeanRoomTimer.cs:124](../Unity/Assets/Scripts/Cutscenes/BeanRoomTimer.cs#L124) |
| `bar` | Полоса оставшегося времени | 1 | информационный | Ширина пропорциональна remaining/duration. | Таймер активен, текстуры загружены, игрок не захвачен. | [BeanRoomTimer.cs:127](../Unity/Assets/Scripts/Cutscenes/BeanRoomTimer.cs#L127) |

#### HUD-RETICLE — Прицел

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `reticle` | Золотой прицел | 1 | информационный | Горизонтальная и вертикальная перекладины с пульсацией и точка в центре. | Прицеливание без захваченной цели и включённая опция Crosshair. | [SpellInteraction.cs:1075](../Unity/Assets/Scripts/Spells/SpellInteraction.cs#L1075) |

#### HUD-GLYPH — 2D-глиф заклинания (fallback)

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `glyph` | 2D-глиф заклинания | 1 | информационный | Fallback-текстура или крест в экранных координатах над захваченной целью. | Захват цели, ShowingAim, glyphFallback && glyphVisible, 3D-глиф недоступен. | [SpellInteraction.cs:1058](../Unity/Assets/Scripts/Spells/SpellInteraction.cs#L1058) |

#### HUD-CURSOR — Курсор-палочка меню паузы

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `cursor` | Курсор-палочка | 1 | информационный | MouseCursor 38×scale в точке мыши. | Пауза открыта, окно в фокусе, курсор загружен. | [CampaignPauseMenu.cs:293](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L293) |
| `cursor` | Искра на кончике курсора | 1 | информационный | Анимированный FireTexture WandSpark или статичный кадр. | Пауза открыта, окно в фокусе, искра загружена. | [CampaignPauseMenu.cs:295](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L295) |

#### HUD-SUBTITLE — Субтитры и подсказки обычной игры

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Чёрная полоса субтитров | 1 | декоративный | Нижняя полоса высотой 1/8 экрана. | Есть активные игровые субтитры/подсказка, нет роликовых субтитров и паузы. | [DialoguePlayback.cs:172](../Unity/Assets/Scripts/Dialogue/DialoguePlayback.cs#L172) |
| `subtitle` | Текст субтитра / подсказки | 1 | информационный | Текст светло-фиолетовым по центру с переносом. Размер шрифта — max(10, 2,8% высоты экрана). | Есть активная реплика или удержанная/временная подсказка. | [DialoguePlayback.cs:232](../Unity/Assets/Scripts/Dialogue/DialoguePlayback.cs#L232) |

#### OVERLAY-FADE — Затемнение и засветка камеры

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Fade / glow камеры | 1 | декоративный | Полноэкранные заливки цветом с альфой; glow рисуется раньше fade. | glow.a > 0 или fade.a > 0. | [CutsceneCamera.cs:860](../Unity/Assets/Scripts/Cutscenes/CutsceneCamera.cs#L860) |

#### OVERLAY-ECTO — Вспышка урона эктоплазмой

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Зелёная вспышка урона | 1 | декоративный | Полноэкранный tint с глубиной GUI 100 и плавным затуханием. | Текущая непрозрачность > 0,001. | [EctoplasmTargets.cs:502](../Unity/Assets/Scripts/Spells/EctoplasmTargets.cs#L502) |

#### SYSTEM-MESSAGE — Системное сообщение WebGL

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `label` | Системное сообщение | 1 | информационный | Текст ошибки/загрузки без FrontEnd и загрузочного экрана. | Только WebGL: нет frontEnd, нет loading, message не пуст. | [CampaignPlayer.cs:577](../Unity/Assets/Scripts/Player/CampaignPlayer.cs#L577) |

### Ролики и титры

#### CUTSCENE — Ролик: поля и субтитры

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Чёрные верхняя и нижняя полосы | 2 | декоративный | Высота каждой полосы растёт с borderFraction до 1/8 экрана. | Идёт кат-сцена с borderFraction > 0. | [CutsceneDirector.cs:118](../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs#L118) |
| `subtitle` | Субтитры кат-сцены | 1 | информационный | Реплики активных дорожек в нижней полосе, светло-фиолетовым. Размер масштабируется; если суммарная высота не влезает в полосу, шрифт уменьшается по 1 px до минимума 10. | Есть cutsceneLines и открытые полосы. | [CutsceneDirector.cs:123](../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs#L123) |

#### CUTSCENE-SKIP — Пропуск ролика

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `overlay` | Чёрный экран пропуска ролика | 1 | декоративный | Полностью закрывает кадр; остальные элементы ролика не рисуются. | Идёт fast-forward. | [CutsceneFastForward.cs:101](../Unity/Assets/Scripts/Cutscenes/CutsceneFastForward.cs#L101) |
| `label` | Пропуск ролика | 1 | информационный | SkipCS_0001 из HPMenu.rus внизу слева. Размер шрифта масштабируется от высоты экрана (2,8%, минимум 12 px). | Идёт fast-forward. | [CutsceneFastForward.cs:111](../Unity/Assets/Scripts/Cutscenes/CutsceneFastForward.cs#L111) |

#### CREDITS — Титры

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `credits` | Прокручивающиеся титры | 1 | информационный | Строки HPCredits.rus; /B — жирный заголовок; прокрутка вверх 30 px/с, затем повтор. | Активны титры. | [CutsceneCredits.cs:53](../Unity/Assets/Scripts/Cutscenes/CutsceneCredits.cs#L53) |

#### CUTSCENE-MESSAGE — Сообщение кат-сцены

| Тип | Элемент | Кол-во | Роль | Действие | Условие | Исходник |
| --- | --- | ---: | --- | --- | --- | --- |
| `message` | Верхнее сообщение кат-сцены | 1 | информационный | GUI.Box вверху слева шириной до 460. | Time.time < messageUntil и screenMessage не пуст. | [CutsceneDirector.cs:132](../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs#L132) |

## Привязки ввода

| ID | Контекст | Ввод | Действие | Исходник |
| --- | --- | --- | --- | --- |
| bind-fe-mouse | FrontEnd | Левая кнопка мыши | Активация кнопок, карточек, вкладок, чекбоксов; перетаскивание ползунков. | [CampaignFrontEnd.cs:598](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L598) |
| bind-fe-tab | FrontEnd | Tab / Shift+Tab | Переход фокуса вперёд/назад по зарегистрированным элементам. | [CampaignFrontEnd.cs:712](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L712) |
| bind-fe-arrows | FrontEnd | Стрелки | Переход фокуса по геометрии; влево/вправо на ползунке меняют значение на шаг. | [CampaignFrontEnd.cs:743](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L743) |
| bind-fe-enter | FrontEnd | Enter / KeypadEnter / Space | Активировать элемент в фокусе. | [CampaignFrontEnd.cs:707](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L707) |
| bind-fe-escape | FrontEnd | Escape | Нажать «Назад»; в подтверждении экрана отменить изменение. | [CampaignFrontEnd.cs:704](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs#L704) |
| bind-pause-escape | Меню паузы | Escape | Открыть паузу; закрыть паузу; из подстраницы вернуться на главную; из настроек — на предыдущую страницу или в паузу. | [CampaignPauseMenu.cs:131](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L131) |
| bind-pause-mouse | Меню паузы | Левая кнопка мыши | Иконки паузы, фолиант, вкладки, кнопки подтверждения, настройки; нажатие также переносит фокус на нажатый элемент. | [CampaignPauseMenu.cs:828](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L828) |
| bind-pause-tab | Меню паузы | Tab / Shift+Tab | Перейти к следующему/предыдущему элементу фокуса на главной странице, подстранице или в подтверждении выхода; название элемента показывается в нижней панели. | [CampaignPauseMenu.cs:770](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L770) |
| bind-pause-arrows | Меню паузы | Стрелки | Переместить фокус по геометрии элементов паузы; в подтверждении выхода влево/вправо переключают «Да»/«Нет». | [CampaignPauseMenu.cs:782](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L782) |
| bind-pause-enter | Меню паузы | Enter / KeypadEnter / Space | Активировать элемент в фокусе: открыть страницу, вернуться или подтвердить действие. | [CampaignPauseMenu.cs:770](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L770) |
| bind-pause-escape-modal | Подтверждение выхода из паузы | Escape | Действует как «Нет»: возвращает на главную страницу паузы. | [CampaignPauseMenu.cs:138](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs#L138) |
| bind-debug-f1 | F1-отладка | F1 | Открыть/закрыть панель из игры или главного меню. | [CampaignPlayer.cs:564](../Unity/Assets/Scripts/Player/CampaignPlayer.cs#L564) |
| bind-debug-escape | F1-отладка | Escape | Закрыть панель. | [CampaignPlayer.cs:568](../Unity/Assets/Scripts/Player/CampaignPlayer.cs#L568) |
| bind-debug-text | F1-отладка | Клавиатура | Ввод в текстовые поля пути, поиска и чисел; стандартная обработка IMGUI. | [CampaignDebugPanel.cs:343](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs#L343) |
| bind-folio-pageup | Фолиант | PageUp | Предыдущая страница карточек, если она есть. | [WizardCardFolio.cs:222](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L222) |
| bind-folio-pagedown | Фолиант | PageDown | Следующая страница карточек, если она есть. | [WizardCardFolio.cs:225](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L225) |
| bind-folio-left | Фолиант | Стрелка влево | Предыдущая карточка на странице; с отдельной карточки Гарри возвращает к последней обычной. | [WizardCardFolio.cs:218](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L218) |
| bind-folio-right | Фолиант | Стрелка вправо | Следующая карточка на странице; в золотой серии с края открывает отдельную карточку Гарри. | [WizardCardFolio.cs:219](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L219) |
| bind-folio-up | Фолиант | Стрелка вверх | Переключить серию к более ценной (Бронзовые → Серебряные → Золотые) и перейти на первую страницу. | [WizardCardFolio.cs:220](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L220) |
| bind-folio-down | Фолиант | Стрелка вниз | Переключить серию к менее ценной (Золотые → Серебряные → Бронзовые) и перейти на первую страницу. | [WizardCardFolio.cs:221](../Unity/Assets/Scripts/Player/WizardCardFolio.cs#L221) |
| bind-duel-number | Дуэль | 1 / 2 / 3 | Выбор Риктусемпры / Мимблвимбла / Экспеллиармуса. | [DuelEncounter.cs:453](../Unity/Assets/Scripts/Spells/DuelEncounter.cs#L453) |
| bind-skip-enter | Ролик | Enter / KeypadEnter | Запустить пропуск разрешённого ролика. | [CutsceneFastForward.cs:60](../Unity/Assets/Scripts/Cutscenes/CutsceneFastForward.cs#L60) |
| bind-credits-exit | Титры | Escape или Space | Вернуться из титров. | [CutsceneCredits.cs:33](../Unity/Assets/Scripts/Cutscenes/CutsceneCredits.cs#L33) |
| bind-vendor-mouse | Торговец | Левая кнопка мыши | Подтвердить или отклонить предложение (плашки «Да» / «Нет»). | [VendorInteractions.cs:675](../Unity/Assets/Scripts/Preview/VendorInteractions.cs#L675) |

## Карта исходников

| Файл | Роль в интерфейсе | Экраны | Примечание |
| --- | --- | --- | --- |
| [CampaignFrontEnd.cs](../Unity/Assets/Scripts/Player/CampaignFrontEnd.cs) | 9 страниц FrontEnd, фон, фокус, уведомления | FE-MAIN FE-NEW FE-LOAD FE-OVERWRITE FE-OPTIONS FE-VIDEO FE-CONFIRMVIDEO FE-SOUND FE-CONTROLS FE-QUIT FE-CHROME | IMGUI; IMGUI-навигация и отрисовка. |
| [CampaignPauseMenu.cs](../Unity/Assets/Scripts/Player/CampaignPauseMenu.cs) | Пауза, её подстраницы, модальное окно выхода, курсор | PAUSE-MAIN PAUSE-HOUSES PAUSE-FOLIO PAUSE-QUIT PAUSE-CHALLENGES PAUSE-DUEL PAUSE-QUIDDITCH PAUSE-MAP PAUSE-CHROME HUD-CURSOR | IMGUI; также вызывает FrontEnd в режиме настроек. |
| [WizardCardFolio.cs](../Unity/Assets/Scripts/Player/WizardCardFolio.cs) | Фолиант карточек | PAUSE-FOLIO | IMGUI; данные каталога из hgame.u и HPMenu.rus. |
| [CampaignDebugPanel.cs](../Unity/Assets/Scripts/Player/CampaignDebugPanel.cs) | F1-панель разработчика | DBG-CHROME DBG-LEVEL DBG-HARRY DBG-SPELLS DBG-PROGRESS | IMGUI + GUILayout. |
| [CampaignPlayer.cs](../Unity/Assets/Scripts/Player/CampaignPlayer.cs) | Владелец UI, сообщение WebGL, обработка F1 | SYSTEM-MESSAGE DBG-CHROME | OnGUI рисует только debugPanel либо frontEnd.Draw; отдельная надпись — для WebGL. |
| [MagicFocus.cs](../Unity/Assets/Scripts/Player/MagicFocus.cs) | Фиолетовое свечение фокуса и наведения | FE-CHROME PAUSE-CHROME | IMGUI; общий помощник MagicFocus для FrontEnd, паузы и F1-панели: ореол по альфа-силуэту иконки слоем под ней, скруглённое внешнее свечение кнопок, мерцающие искры. Наведение мышью и клавиатурный фокус используют один и тот же путь; в F1-панели свечение даёт наведение на кнопки, вкладки и флажки. |
| [MapLoadingScreen.cs](../Unity/Assets/Scripts/Player/MapLoadingScreen.cs) | Экран загрузки | LOADING | IMGUI; картинка/видео, подпись, прогресс. |
| [CampaignSaveNotice.cs](../Unity/Assets/Scripts/Player/CampaignSaveNotice.cs) | Плашка сохранения | SAVE-NOTICE | IMGUI; 1 с, блокирует ввод. |
| [PlayerHealthDisplay.cs](../Unity/Assets/Scripts/Preview/PlayerHealthDisplay.cs) | Здоровье Гарри | HUD-HEALTH | IMGUI; 1–6 молний. |
| [PickupBanner.cs](../Unity/Assets/Scripts/Preview/PickupBanner.cs) | Плашки подбора и их геометрия | HUD-PICKUP HUD-CHALLENGE | OnGUI для плашек; DrawStatus также использует счётчик звёзд испытания. |
| [MixingCauldrons.cs](../Unity/Assets/Scripts/Preview/MixingCauldrons.cs) | Счётчики ингредиентов при варке | HUD-BREW | IMGUI. |
| [VendorInteractions.cs](../Unity/Assets/Scripts/Preview/VendorInteractions.cs) | Окно предложения торговца | HUD-VENDOR | IMGUI; две кнопки и цена. |
| [DuelHud.cs](../Unity/Assets/Scripts/Spells/DuelHud.cs) | Дуэльный HUD | HUD-DUEL | IMGUI; три иконки заклинаний, портрет и полоса врага. |
| [BossHealthDisplay.cs](../Unity/Assets/Scripts/Spells/BossHealthDisplay.cs) | Общая отрисовка здоровья босса | HUD-BOSS | IMGUI; вызывается тремя encounter-классами. |
| [AragogEncounter.cs](../Unity/Assets/Scripts/Spells/AragogEncounter.cs) | Полоса Арагога | HUD-BOSS | OnGUI вызывает BossHealthDisplay.Draw. |
| [BasiliskEncounter.cs](../Unity/Assets/Scripts/Spells/BasiliskEncounter.cs) | Полоса Василиска | HUD-BOSS | OnGUI вызывает BossHealthDisplay.Draw. |
| [PeevesEncounter.cs](../Unity/Assets/Scripts/Spells/PeevesEncounter.cs) | Полоса Пивза (не в режиме annoyance) | HUD-BOSS | OnGUI вызывает BossHealthDisplay.Draw. |
| [CutsceneChallenge.cs](../Unity/Assets/Scripts/Cutscenes/CutsceneChallenge.cs) | Счёт, звёзды и итоги испытания | HUD-CHALLENGE | DrawChallenge вызывается из CutsceneDirector.OnGUI. |
| [SnitchLesson.cs](../Unity/Assets/Scripts/Cutscenes/SnitchLesson.cs) | Квиддич: счёт, соперник, прогресс ловца | HUD-QUIDDITCH | OnGUI. |
| [SnitchLeague.cs](../Unity/Assets/Scripts/Cutscenes/SnitchLeague.cs) | Счёт лиги квиддича | HUD-QUIDDITCH | DrawLeagueScore вызывается из SnitchLesson.OnGUI. |
| [SpellLesson.cs](../Unity/Assets/Scripts/Spells/SpellLesson.cs) | Анонс раунда урока | HUD-SPELL-LESSON | IMGUI; одна надпись. |
| [BeanRoomTimer.cs](../Unity/Assets/Scripts/Cutscenes/BeanRoomTimer.cs) | Таймер комнаты с бобами | HUD-BEAN-TIMER | IMGUI. |
| [SpellInteraction.cs](../Unity/Assets/Scripts/Spells/SpellInteraction.cs) | Прицел и вызов fallback-глифа | HUD-RETICLE HUD-GLYPH | IMGUI. |
| [SpellVisuals.cs](../Unity/Assets/Scripts/Spells/SpellVisuals.cs) | Отрисовка fallback-глифа | HUD-GLYPH | DrawFallbackGlyph использует GUI.DrawTexture. |
| [CutsceneDirector.cs](../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs) | Поля ролика, сообщение, вызовы субтитров и счёта | CUTSCENE CUTSCENE-MESSAGE HUD-CHALLENGE | OnGUI. |
| [DialoguePlayback.cs](../Unity/Assets/Scripts/Dialogue/DialoguePlayback.cs) | Игровые субтитры и текст в полосах ролика | HUD-SUBTITLE CUTSCENE | OnGUI и DrawCutsceneText. |
| [CutsceneFastForward.cs](../Unity/Assets/Scripts/Cutscenes/CutsceneFastForward.cs) | Экран пропуска ролика | CUTSCENE-SKIP | OnGUI-метод DrawFastForward. |
| [CutsceneCredits.cs](../Unity/Assets/Scripts/Cutscenes/CutsceneCredits.cs) | Титры | CREDITS | DrawCredits вызывается из CutsceneDirector.OnGUI. |
| [CutsceneCamera.cs](../Unity/Assets/Scripts/Cutscenes/CutsceneCamera.cs) | Fade/glow камеры | OVERLAY-FADE | IMGUI-заливки. |
| [EctoplasmTargets.cs](../Unity/Assets/Scripts/Spells/EctoplasmTargets.cs) | Вспышка урона эктоплазмой | OVERLAY-ECTO | IMGUI-заливка. |

## Проверка

```powershell
cd hp2_campaign
python tools/ui_inventory.py --check
```

Аудит проверяет уникальность ID, ссылки на экраны и строки исходников, наличие всех файлов, покрытие всех файлов с `OnGUI`/`GUI.*`/`GUILayout.*` и относительные ссылки этого README. Два журнала аудита и ограничения статической проверки — в [Verification/UiInventory/README.md](../Verification/UiInventory/README.md).
