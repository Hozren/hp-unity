# План завершения кампании HP2 PC

Действующий план. Источники: цель и критерии приёмки в [AGENTS.md](AGENTS.md), статическая инвентаризация в [CAMPAIGN.md](CAMPAIGN.md)/[GAMEPLAY.md](GAMEPLAY.md), фактический прогресс в `Builds/Verification/ScriptCompletionInventory.csv`.

Правило этапа: изменение → сборка в `Builds/Windows/Campaign.exe` → два отдельных прогона затронутой сцены на этой сборке → запись результата и отметка здесь.

Обозначения: `[x]` выполнено и подтверждено, `[~]` в работе, `[ ]` не начато.

## 0. Инвентаризация и разрыв

- [x] Собрана инвентаризация 42 карт, классов, переходов и 214 сценариев.
- [x] Проведён аудит покрытия сценариев: 212 сценариев, 82 с двумя прогонами, 1 с одним, 81 без прогонов (`ScriptCompletionInventory.csv` от 08:28). После 08:28 ещё 88 журналов сдвигают 8 сценариев из нуля, прежде всего квиддич.
- [x] Отдельно учтено: 81 встроенный сценарий `Map.unr.CutSceneN` играется, но отсутствует в инвентаризации; его нужно добавить в реестр.
- [x] Создан отдельный реестр встроенных сцен `EmbeddedSceneInventory.csv`: 84 сценария на 16 картах, у 80 есть два прогона, без завершения — `Adv7SlythComRoom.unr.CutScene7` (12 стартов) и `Grounds_Night.unr.CutScene0` (6).
- [x] Найдены 8 доступных, но зависающих сценариев без завершения: `04070FollowVoice`, `1040Password`, `13020GoToSponge`, `14050Riddle`, `18040HouseCup`, `Ch1RictuEnd`, `Ch2SkurgeIntro`, `FirstHousePointCeremony`.

## 1. Публикация актуальной сборки

- [x] Собрать текущий исходник в `Builds/Windows/Campaign.exe` — 07.12.2026 00:51:20 +01:00 (очки домов на исходных панелях, баджи предметов в группах оригинала, NPC/Гарри на полу, звук без ускорения, GState100 дважды).
- [x] Проверить запуск: `PrivetDr` открылся в `GState000`, кат-сцена `00001PrivetIntro.int`, кадр `Builds/Verification/Publish-Smoke-1959.png`, журнал `Builds/Verification/PublishSmoke1959.log`. Метка сборки в журнале — `2026-12-06 19:59:05`.
- [x] Восстановить в проекте инструменты проверки: `HerbWalkQA.cs`, `LocalCastleSecondCeremony.cs`, флаг `--load-slot`, модуль Unity AI и запуск `tools/run_route.py`.
- [x] Зафиксировать дату сборки в `STATUS.md` и `README.md`.
- [x] Текущая локальная сборка на 28.12.2026 — `2026-12-28 02:48:33 +01:00`: в неё входит исправление меню выхода, значков подбора и видимости чисел очков факультетов ([отчёт](Verification/InterfacePolish/README.md)) поверх исправления спуска по лестницам и прыжка на бегу ([отчёт](Verification/StairsTraversal/README.md)), пересвета дверей и статических `Mover`-брашей. Предыдущая локальная сборка `2026-12-28 02:19:29 +01:00` — историческая; опубликованная сборка на GitHub остаётся от 07.12.2026 02:14:32.

## 2. Глава 3, теплица (Adv4Greenhouse), `GState090` → `GState095`

- [x] Установлено: `Adv4Greenhouse` — шаг между уроком травологии и испытанием Диффиндо; `CutScene1` даёт `GState095`, а не `GState100`. Пять встроенных сцен уже прогонялись, но на тестовой сборке 09:03:24.
- [x] Два прогона на текущей сборке (`00:51:20`) от `GState090`: `green-E`/`green-F`, `Builds/Verification/Routes/green-E|F/player.log`. В обоих — все пять сцен (`CutScene3/0/0/2/4/1`), `Potion ingredient Adv4Greenhouse/BoomSlang0`, `Campaign checkpoint Entryhall_hub.unr GState095`, сохранение `boomslangSkins:1`. Кадры колёс/паука/доски/финала скопированы в те же папки (32 кадра на прогон). Музыка/SFX подтверждены: `SpiderSound`, `BridgeSound`, `SuccessMusic`. Первые два прогона (`green-A`/`green-C`/`green-D`) не засчитаны — координата подбора бумсланга была взята из старой заметки неточно (мимо триггера на ~1.8 ед.); верная позиция получена напрямую из карты через `tools/MapParser` (`Location` актора `BoomSlang0`, формула `Vector3(Y,Z,X)*0.0254` из `ActorProperties.cs:640`, сверена на `SavePoint0`).
- [x] **Расхождение с ожиданием, не фиксировал:** `SpiderLarge` **больше не безобиден** — в обоих прогонах `Forest spider SpiderLarge0 bit Harry for 15` несколько раз подряд, здоровье дошло до 0, игра откатила на `SavePoint0` и перезагрузила уровень (`DRV RESPAWN`, лог `Forest spiders loaded: placed=3 markers=3 spawners=0 vuln=22`). Это тот же генерический «Forest spider»-AI, что и для леса/Арагога (этап 5) — он, похоже, применяется и к декоративным `SpiderLarge` теплицы, хотя по сценарию игрок должен лишь оглушить их Rictusempra (не быть укушенным насмерть). Маршрут всё равно дошёл до `GState095` благодаря респавну, так что приёмка этапа не блокируется, но поведение нужно свести с этапом 5: либо ограничить боевой AI настоящими лесными паукам, либо это и есть оригинальное поведение (нужна сверка с оригиналом).
- [x] Отметить сценарии, обновить `STATUS.md`.

## 3. Испытание Диффиндо (Ch3Diffindo), `GState095` → `GState100`

- [~] Причина остановки найдена: `Gate01`/Mover88 не открывается, потому что улитка 7 не упала на `Trigger25` и `RoundRobin1` не выдал второй `Gate01`. Маршрут исправлен в `Builds/Verification/Routes/ch3-first-and-second.input`.
- [x] Прогон `ch3-A` на сборке 18:55:14 прошёл первый зал: `Trigger25=1`, `Trigger26=1`, `Gate01` открыт, `ChallengeStar13`, `SavePoint0`, без `DRV BLOCK`. [Журнал](Builds/Verification/Routes/ch3-A/player.log)
- [x] Второй независимый прогон `ch3-B` повторил тот же результат с другой позицией сохранения. [Журнал](Builds/Verification/Routes/ch3-B/player.log)
- [x] Продолжить маршрут от `SavePoint0`: лозы/канаты, восемь звёзд, финальная звезда и книга; два прогона до `GState100`. Уточнено: `GState100` выдаёт не финальная звезда, а скриптовый путь `Entryhall_hub GState095` → `ThirdGoToHPCe` → `HousePointCeremony` → `ChangeToGState100YesBeanRoom`. На сборке 22:37:08 это дали `confirm-C/D2`, на финальной сборке 23:02:50 независимо повторили `confirm-G/H`: `state=GState100` и `Campaign checkpoint BeanRewardRoom.unr GState100`. [C](Builds/Verification/Routes/confirm-C/player.log) · [D2](Builds/Verification/Routes/confirm-D2/player.log) · [G](Builds/Verification/Routes/confirm-G/player.log) · [H](Builds/Verification/Routes/confirm-H/player.log) · [протокол](Builds/Verification/ConfirmGH-230250-SceneRuns.csv). На сборке 00:51:20 это повторили [confirm-Q](Builds/Verification/Routes/confirm-Q/player.log) и [confirm-R](Builds/Verification/Routes/confirm-R/player.log)
- [x] **Очки домов.** В оригинале числа рисует `HGame.CeremonySTextures` в `ScriptedTexture` `HP_Scripted.Ceremony.Grifpnt/SlythPnt/HuffPnt/RavePnt` (`ScorePlaque` 128x64, шрифт `IntMedFont`/Times New Roman 144). Найдены точные BSP-панели 3148–3151 и их мировые центры; GUI-оверлей по `PointsCamPos`/`PointsTarget` заменён на мировые подписи на этих панелях. Проверено на сборке 23:02:50: `points-world3` (80/140/100/90) и `height-check2`. [Разбор](Builds/Verification/Notes/house-point-plaques.md) · [Кадр](Builds/Verification/Routes/points-world3/p2.png)
- [x] Прогоны `ch3-C/D` дважды срезали `DiffindoRope14`, открыли `Drawbridge01` и прошли `CutScene18/23`; дальнейший `nav` по мосту даёт `PathPartial`, поэтому мост проходится прямым `walk`, а не навигацией.
- [~] `ch3-E/F` прошли мост, но упёрлись в `Model314` у `(-9.29, 28.81)`; нужен обход по геометрии (план маршрута готовится отдельно).
- [~] `ch3-full-A` и `ch3-v2` дошли до дальнего моста: `hold` до `z=43`, `walk` до `z=45.5`; прыжок `ch3-bridge-v3` с `z=44.7` достиг `z=49.55`, но ударился в торец дальнего моста (`Map geometry@0.8`) и упал в `ZoneInfo1`. Нужен обход через верхнюю кромку/ступени, а не прыжок через пропасть.
- [x] Найдено правильное место для верёвок: с **боковых платформ** `Rope16` и `Rope17` режутся (`Diffindo removed ... event=FloorMover02/01`), оба блока поднимаются (`Mover19` до `-4.47`, `Mover47` до `-5.28`).
- [x] Пользователь вручную прошёл верхний балкон и опустил мост (`DiffindoRope2`). После моста открылось помещение с красными скамьями, окнами, канделябром, синим зельем на столе и большой улиткой; собран Wizard Card `WCMerwyn #12`.
- [~] Книга/GState100 в этом помещении не найдены; нужен дальнейший проход через арку/лестницу.
- [x] Создан явно синтетический fixture `Routes/ch3-afterbridge-fixture.json`: `Mover31 target=1`, Гарри за мостом. Прогон `final-star-A` собрал `FinalStar0`, запустил `Ch3DiffindoEnd.int` и перешёл в `Grounds_hub`; сохранение записано с `GState090`.
- [~] Второй прогон `final-star-B` собрал `FinalStar0`, но `Ch3DiffindoEnd` не завершился до таймаута; для двух успешных прогонов нужен полный маршрут по звёздам, а не только финальная.
- [ ] `GState100` после выхода в `Grounds_hub` не выставлен: `LevelStart_GroundsHub_GState090.int` завершился, состояние осталось `GState090`. Нужно пройти все звёзды/условие `ChangeToGState100`.
- [x] Записать книгу и переход `GState100`; обновить `STATUS.md`. Переход записан через `HousePointCeremony`/`BeanRewardRoom`; отдельной книги в этом маршруте нет — оригинальный скрипт ведёт в комнату наград.
- [ ] Отдельно проверить музыку/SFX испытания: в журналах есть только `Front_End_Music`, хотя на карте 19 `Sound_FX` и 10 музыкальных триггеров.

## 4. Глава 4: Гойл и Тайная комната Слизерина, `GState100` → `GState140`

- [ ] Два прогона маршрута Adv6Goyle: двор, сарай, крыша, котёл (`GState110` → `GState115` → `GState120`).
- [ ] Два прогона Adv7SlythComRoom: двери, мост, палубы, эктоплазма (`GState130`).
- [~] Реализованы заглушки `PotterAsGoyle ResetLevel` и bare-метки (`PlatformCam1`), которые останавливали ветку Снейпа и `CutScene7`.
- [ ] Пройти Spongify (`13060SpongeEnd.int`) до `GState140`.
- [ ] Отметить сценарии, обновить `STATUS.md`.

## 5. Глава 6: дневник, лес и Арагог, `GState140` → `GState160`

- [ ] Два прогона Sepia_Hallway/дневника до `GState150`.
- [ ] Два прогона Adv8Forest и Adv9Aragog до победы и `GState160`.
- [ ] Отметить сценарии, обновить `STATUS.md`.

## 6. Глава 7: Тайная комната и василиск, `GState160` → `GState180`

- [x] Историческое двухпрогонное подтверждение есть на сборке 07:49:34: `CorridorEarnedWindows-A/B`, `SewerEarnedWindows-A/B`, `BasilEarnedWindows-A/B`, `ChamberEarnedWindows-FullA/B`; обе фазы василиска, меч, Фоукс и `17180VictoryV2` → `GState180` в журналах.
- [ ] Повторить оба прогона на текущей сборке; сохранить различимые кадры (в старых папках PNG нет).
- [ ] Проверить предупреждение `Missing cutscene animation Ginny fidget3`.
- [ ] Отметить сценарии, обновить `STATUS.md`.

## 7. Кубок школы и титры, `GState180`

- [x] Историческое двухпрогонное подтверждение: `17190WrapUp` → `Entryhall_hub 18021LastTask` → `CutScene18` → `GreatHall_G 18040HouseCup` → `Credits.unr` (`CupWalk-081935-F/G`, `CupWalk-082219-EarnedA/B`).
- [x] Возврат в меню по Esc и по пробелу подтверждён кадрами `CreditsMenuReturn-escape082219.png` и `CreditsMenuReturn-space082219.png`.
- [ ] Повторить на текущей сборке.
- [ ] Проверить музыку титров: `CreditsDisplay-1.log` фиксирует только `Started credits with 388 lines`, трек играет без записи в журнал.
- [ ] Учесть, что `18040HouseCup.int` имеет 14 стартов, но `0` в инвентаризации из-за смены карты до строки `finish`.

## 8. Финальный матч квиддича (траншея)

- [x] Разобраны проигрыши 20–300 и 30–320: смерть от урона о стены/соперника; все журналы матча №5 с результатом показывали `won=False`.
- [x] Найдена и исправлена жёсткая блокировка победы: `Director MakeSeekerLetGoOfSnitch` не была реализована; добавлен `ReleaseSnitch()`, после чего `WonQuidditch` и празднование пошли.
- [x] **Два победных прогона на сборке 19:17:23**: `quid-final-C` и `quid-final-D`, оба `Quidditch league result 150-130, Gryffindor won=True`, `Fanfare_Win`, `Snitch released by seeker`, `WonQuidditch`, траншея и возврат в `Grounds_hub`. [C](Builds/Verification/Routes/quid-final-C/player.log) · [D](Builds/Verification/Routes/quid-final-D/player.log)
- [x] Автопилот `--verify-final-quidditch`: центр трассы `(0,32)`, атака соперника при сближении, зелье при здоровье ниже 60. [Журнал `QUID AUTO`](Builds/Verification/Routes/quid-final-C/player.log)
- [ ] Отметить `00308Quidditch*` в инвентаризации; при повторном прогоне учесть новый `RunTo`-стоп в `GiveMeKids.int` (`GFemSly4_Loc`).

## 9. Сквозное прохождение

- [~] Реализованы `Harry AddHPointsG`, `JarBeans AddBeans`, bare `--` и `cmHPC06`, которые раньше оставляли поток или игрока захваченными.
- [~] Код уже чинит обе проблемы: `Update()` держит `borderFraction=1`, пока `dialogue.HasCutsceneSubtitle`, а не только `PlayerCaptured` (верхняя полоса не схлопывается под уходящим субтитром); `DialoguePlayback.OnGUI` рисует обычные (bump/дуэль/урок) субтитры на обычной плашке и пропускает кат-сценные — те идут только через `DrawCutsceneText` под полосой (`CutsceneDirector.cs:364-366`, `DialoguePlayback.cs:93-105`). Осталось не исправить, а **проверить** на текущей сборке во всех главах — два прогона «Новая игра» → титры, кадры субтитров на стыке кат-сцены/геймплея.
- [ ] Два прогона «Новая игра» → титры на одной сборке без ручных обходов.
- [ ] Сверить все этапы, журналы и сохранения; обновить `STATUS.md`.

## 12. Механики по оригиналу

- [x] **Люмос на светильниках (28.12.2026).** На 22 не-дуэльных картах работает переключение огня и связанного света для 1 278 уникальных светильников открытого огня (1 283 имени-цели): свечи/подсвечники, факелы, бра, люстры, камины. Пять пар дублирующихся акторов свернуты в общие цели; 129 привязанных частиц и 2 014 объектов огня учтены; 1 059 штатных `Torch_light` управляются, для 219 светильников добавлен синтетический свет. В `Ch2Skurge` синие факелы переключаются `DeathTorch`. Фонари всех типов, `Arena` и `Duel01`–`Duel10` исключены. Проверенная сборка — `2026-12-28 00:54:16 +01:00`: все 22 карты прошли probe и полное программное переключение, реальным вводом проверены все семейства и синий огонь, сохранение проверено на бра. [Отчёт](Verification/LumosFixtureRollout/README.md) · [таблица охвата](Verification/LumosFixtureRollout/coverage.csv) · [исторический POC](Verification/LumosFixturePOC/README.md) · [инвентаризация](LIGHT_SOURCES.md).

Правило: сначала смотреть оригинальные классы, текстуры и поведение, потом реализовывать.

- [x] **Баннер предметов.** Иконки/счётчики размещены как в оригинальных `StatusGroup`: бобы — слева сверху, ингредиенты зелья — слева снизу, полиjuice-ингредиенты — справа сверху, зелья — справа снизу, карточки — `(416,4)` от базы 640×480. Число рисуется внутри иконки, чёрная подложка и `x N` убраны. Иконки коры/слизи/рога/шкуры/зелья/карточек подключены; визуальная проверка каждой по отдельности ещё не сделана. [Кадр бобов](Builds/Verification/Routes/pickup-banner4/pickup-banner.png) · [Кадр Boomslang](Builds/Verification/Routes/green-boom-quick3/boom.png) · [Разбор](Builds/Verification/Notes/pickup-badge-layout.md). **Уточнено в сборке `2026-12-28 02:48:33 +01:00`:** карточка рисуется плиткой 128×128, число — в якоре `(50,58)`; проверены все восемь значков и реальный подбор `WCOllerton0` в `Adv8Forest` на 960×540, 1024×768, 1280×720, 1920×1080: [InterfacePolish](Verification/InterfacePolish/README.md).
- [x] **Грибы `Horklumps`:** облако яда `Smoke4` при приближении ближе 5.08 м раз в 2.5 с, урон по карте (Ch3 = 10) в радиусе 1.1 м. Проверено: `Horklumps poison hit for 10`. [Кадр](Builds/Verification/Routes/mushroom/mushroom-cloud.png) · [Отчёт](Builds/Verification/Notes/mechanics-mushrooms.md)
- [x] **Гномы:** базовый AI (бегают, собирают бобы, крадут 1–5 у Гарри без урона, домой после 15), украденные бобы выпадают и собираются заново, carry-визуал. Проверено: `Gnome stole 4 beans, left=36`. [Отчёт](Builds/Verification/Notes/mechanics-gnomes.md)
- [~] Flipendo-нокдаун гнома реализован в коде, но не проверен отдельным прогоном.
- [x] **Пикси:** полёт/погоня/ближняя атака (`PixieAI`), проверено двумя прогонами: `Pixie attacked for 20`, HP 64→40→16 в обоих. [Кадр](Builds/Verification/Routes/pixieA4/pixie.png)
- [x] **Огнекрабы:** огненный плевок из задней части, урон 5/10, без контактного урона (как в оригинале). Проверено: `Harry damaged 6 (raw 5)` дважды. [Кадр](Builds/Verification/Routes/firecrab/firecrab.png) · [Отчёт](Builds/Verification/Notes/mechanics-pixie-firecrab.md)
- [~] **Коллизии и движение.** Параметры сверены: гравитация `13.0048`, `AirSpeed=400`, `JumpZ=245`, терминальная скорость 63.5, `MaxMountHeight=96.5`; маунт срабатывает и при падении, и при ходьбе в стену выше `stepOffset` (подтверждено на лестнице `Grounds_hub`). Завершение маунта теперь плавно садится на опору, выравнивает модель по полу, не запускает `Land` и не переносит удерживаемое движение через подъём; см. [отчёт по маунту](Verification/MountSettle/README.md) и [старую заметку о механике](Builds/Verification/Notes/mechanics-movement.md). Не закрыто: нет отдельного прогона, подтверждающего, что «карабканье по стенам» полностью убрано во всех сценах (не только в тестовом стенде). Спуск по лестницам и прыжок на бегу исправлены в сборке `2026-12-28 02:19:29 +01:00`: шаг вниз до `MaxStepHeight` сохраняет ходьбу, прыжок с лестницы срабатывает; проверено двумя прогонами на `Grandstaircase_hub` и `Grounds_hub`, [отчёт](Verification/StairsTraversal/README.md).
- [~] **Прицел:** частицы `SpellCursorFx` (`HP_FX.Sparkle_1`) вместо креста — готово; пульсация и подсветка знака заклинания на цели добавлены. Кадр [reticle.png](Builds/Verification/Routes/cursor-test3/reticle.png). Не закрыто: захват цели (`SpellTarget_Lock`) не проверен отдельным прогоном; запасной цветной знак на случай отсутствия текстуры в `SpellShapes.utx` не проверен в игре.
- [x] **Пауза/меню — исправлено по жалобе пользователя («много чего перевёрнутое и просто не работает»).** Было: три иконки (испытания/дуэль/квиддич) ничего не делали по клику (`null`-действие), «секреты» показывали зафиксированную фальшивую «0» без реальных данных, очки дома наезжали текстом на герб, страница очков факультетов была голым текстом без герба, пункты «Карта» и настоящий подбор цели для `MyAutoAim` отсутствовали вовсе. Исправлено: испытания/дуэль/квиддич/карта теперь открывают страницы с настоящими данными (`ChallengeRecords`, `LearnedSpells` через `SpellVisuals.Name`, очки домов, `MapPath`/`PreviousLevelAtLoad`); фальшивый счётчик секретов убран (реального учёта секретов в игре ещё нет — это отдельная фича, не входила в этот фикс); герб + число не перекрываются; у страницы очков факультетов теперь гербы всех четырёх домов. Добавлена рамка окна из оригинальных `HP2TopLeft/Middle/Right`/`HP2BottomLeft/Middle/Right` (раньше меню было плоским прямоугольником без неё). Также заодно нашёл и исправил дубликат `OnDestroy` в `CutsceneDirector.cs`/`CutsceneChallenge.cs` (две части partial-класса определяли один и тот же метод — сборка не компилировалась, пока не слил логику в одну). Проверено двумя независимыми прогонами на сборках `02:14:32`: `Builds/Verification/Routes/pausemenu-C` и `pausemenu-D` — все 8 страниц (`menu-main/house/challenges/duel/quidditch/map/folio/sound/quit`) открываются и рендерятся корректно. Пробовал также одеть диалог выхода в оригинальные `HP2confirmYes/No`, но это оказались безликие заготовки-плашки (просто полоса и красный круг, без текста) — по виду хуже обычных кнопок «Да/Нет», откатил. В сборке `2026-12-28 02:48:33 +01:00` диалог восстановлен по исходникам `FEInGamePage`/`HPMessageBox`: [InterfacePolish](Verification/InterfacePolish/README.md). Карточки/секреты (полный каталог, реальный учёт секретов) и квиддич-турнирная сетка по матчам остаются отдельными нереализованными фичами, не входившими в этот фикс.
- [x] **`User.ini`-параметры — пересмотрено, большинство уже было перенесено.** `Crosshair` и `Difficulty`/`fDamageMultiplier_*` уже читаются (`PlayerSettings.cs`, `SpellLesson.ReadDifficulty`) и реально используются (крест прицела, урон боссов/испытаний). `bMoveWhileCasting` — не баг: в оригинале он гасит только альт-огонь, которого в этом порте как отдельного действия нет (см. комментарий в `PreviewMovement.Simulate`), поэтому зажатый ЛКМ-прицел не должен тормозить бег — так и реализовано, переносить нечего. Единственный реальный пробел — `MyAutoAim` читался (`PlayerSettings.AutoAim`), но нигде не применялся: точный raycast-подбор цели (`SpellInteraction.Pick`) не имел допуска. Добавлен мягкий автоприцел: если точный луч промахнулся и `AutoAim` включён (это и есть дефолт `DefUser.ini`), подбирается ближайшая по углу валидная цель в конусе 6°. Нужен прогон с проверкой (ещё не сделан).

## 11. Замечания пользователя по игре

- [x] Прицел заклинаний при удержании: добавлен крест в центре экрана; кадр `Builds/Verification/Routes/reticle-test/reticle.png`. Старый глиф по цели сохранён.
- [~] Прицел доработан: пульсирующий крест, подсветка знаком заклинания на цели и запасной цветной знак, если `SpellShapes.utx` не содержит нужную текстуру. Нужна проверка в игре.
- [x] Сундук больше не закрывается во время выдачи: поза `End` выставляется сразу после `Open`, затем идёт выдача. Попадание подтверждено журналом `Spell 1 hit ChestWood0 (Chest)`.
- [x] Выпадающие предметы получили массу, линейное/угловое затухание, ограничение скорости и материал с трением; они должны останавливаться, а не лететь до стены.
- [x] Статические mover-секретки переведены с mesh-освещения на BSP, чтобы не отличаться цветом от стен. Визуальная проверка выполнена в [аудите пересвета](Verification/LightingOverbright-20261227/README.md).
- [x] QA-водитель доворачивает камеру к направлению движения (`Face` по `OrbitYaw`), поэтому Гарри идёт вперёд, а не спиной; при `PathPartial` идёт к цели напрямую.
- [x] **Высота и NPC в кат-сценах:** `CollisionHeight` в Unreal — половина высоты цилиндра, поэтому `SetPlacement` получает её без деления. Формула `bAlignBottom` совпадает с `GetMeshCoords`: `(Origin.Z - BoundsMin.Z) * Scale.Z * DrawScale - (CollisionHeight + 2.5)`. Устранено двойное применение смещения: `settledOffset` сбрасывается при раскладке и учитывает сдвиг меша ровно один раз; дожим идёт коротким конечным окном, а не каждый кадр. Всем Pawn включается нижнее выравнивание + idle-анимация. После кат-сцены контроллер переносится на пол. **Очки домов:** заменён GUI-оверлей по `PointsCamPos`/`PointsTarget`; числа стоят на точных BSP-панелях 3148–3151 (`Grifpnt`/`SlythPnt`/`HuffPnt`/`RavePnt`), мировой шрифт `IntMedFont`/Times New Roman 144. **Звук:** убран `pitch=3` — диалоги не «пищат». **Фон:** включён `Application.runInBackground`, иначе прогоны замирали без фокуса. Сборка 23:02:50.
- [ ] Проверить параметры из `User.ini`: `Crosshair=0`, `MyAutoAim=1`, `Difficulty=DifficultyEasy`, `fDamageMultiplier_Easy=1.2`, `bMoveWhileCasting=False`; решить, какие из них переносить в рантайм.
- [x] **Система урона.** Корень найден: `damageMultiplier` оставался 0, потому что `DefUser.ini` не содержит `Difficulty`; весь урон умножался на 0. Теперь значения по умолчанию 1/1, конфиг читается из `Documents\Harry Potter II\User.ini`, урон логируется: `Harry damaged 12 (raw 10)`.
- [x] **HUD здоровья.** Снизу слева рисуется полоса и `HP N`; кадр [hud-damaged.png](Builds/Verification/Routes/damage-direct/hud-damaged.png).
- [x] **HUD переделан под оригинал:** молнии в левом верхнем углу, без числа; одна молния с начала игры, далее +1 за каждые 10 карточек (`1 + карточки/10`), заполнение по здоровью, одинаковый вертикальный флип всех слоёв. Проверено: 0 карточек → 1 молния (28% при HP 28), 10 карточек → 2 молнии. [0 карточек](Builds/Verification/Routes/hud-zero/bolts-reticle.png) · [10 карточек](Builds/Verification/Routes/hud-ten/bolts-reticle.png)
- [x] **Контактный урон.** Улитки/крабы наносят урон при касании: `Contact damage orangesnail11`, `Harry damaged 3`; кадр [hud-contact.png](Builds/Verification/Routes/damage-contact/hud-contact.png).
- [x] **Аудит источников урона.** Уже учитываются: Aragog (укус/паутина), Basilisk (укус 80, яд 25, лужа 2), Imp (2), Peeves (15), Ectoplasm, Willow, pain/kill-зоны, BoulderChase, дуэль. Добавлены крабы/улитки.
- [x] **Привидения.** Добавлен `GhostBehavior`: 7 призраков с `InitialState=patrolFollowSpline` летают по авторским сплайнам (`BaronRails`, `MMPath`, `FFPath`, `BBPath2`, `FFPath2`, `BBPath`, `FatFriarIP`) с `SplineSpeed` и `Fly`; `MoaningMyrtle0` идёт по 4 точкам `PatrolPoint50…`; `NHNick`, `NHNickPetrified` и остальные статичные призраки не двигаются. Учтены `Capture`/`Release`, `GotoState stateIdle` и `Opacity` Myrtle. Проверено двумя прогонами на `Ch2Skurge`, `Grandstaircase_hub`, `Adv7SlythComRoom` и `Entryhall_hub`; сборка `2026-12-28 00:54:16 +01:00`. [Отчёт](Verification/GhostBehavior-20261228-004500/README.md)
- [~] **Поведение врагов.** Строка ниже устарела: AI лесных пауков (`Forest spider`) уже есть и реально бьёт — этап 2 (теплица, сборка 00:51:20) неожиданно показал `Forest spider SpiderLarge0 bit Harry for 15` и `Forest spiders loaded: placed=3 markers=3 spawners=0 vuln=22` **в `Adv4Greenhouse`**, не в `Adv8Forest`. Открыто: подтвердить двумя прогонами, что этот AI корректно работает именно в `Adv8Forest`/Арагоге (этап 5), и выяснить/ограничить, почему он цепляет декоративных `SpiderLarge` на других картах. Остальное не доделано: атаки крабов кроме контакта, проверка урона Imp/Peeves/Aragog/Basilisk на текущей сборке двумя прогонами.

## 13. Закрытие
- [~] Пересчитаны `ScriptCompletionInventory.csv` и `EmbeddedSceneInventory.csv`: 218 из 440 сценариев имеют два лога на одной сборке; 203 без прогонов, 11 стартов без `finish`. Добавлены `SceneRunCoverage.csv`, `EmbeddedSceneManifest.csv`, методика и готовые тексты — [closing-stage13.md](Builds/Verification/Notes/closing-stage13.md). `18040HouseCup.int`: 14 стартов, 0 финишей; `00308Quidditch*` обновлены. Полное покрытие двумя прогонами ещё не достигнуто.
- [ ] Обновить `STATUS.md`, `README.md`, `CAMPAIGN.md` и приложить протоколы (готовые тексты в `Notes/closing-stage13.md`; применять после завершения параллельных целей).
