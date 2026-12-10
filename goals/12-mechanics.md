# /goal: Этап 12 — остаток механик по оригиналу

## Цель
Закрыть оставшиеся пункты раздела 12 `PLAN.md`, сверяясь с оригиналом (классы/текстуры/поведение), и подтвердить двумя прогонами.

## Что сделать
1. `User.ini`: проверить `Crosshair=0`, `MyAutoAim=1`, `Difficulty=DifficultyEasy`, `fDamageMultiplier_Easy=1.2`, `bMoveWhileCasting=False`; решить, что переносить в рантайм, и реализовать.
2. Враги:
   - пауки в `Adv8Forest` (спавнер/ИИ/урон, если отсутствуют — реализовать);
   - атаки крабов кроме контактной (огненный плевок уже есть — проверить остальные);
   - проверить урон `Imp`, `Peeves`, `Aragog`, `Basilisk` двумя прогонами каждый.
3. Гномы: подтвердить Flipendo-нокдаун отдельным прогоном.
4. Прицел: проверить в игре захват цели (`SpellCursor`, `SpellTarget_Lock/NonLock`), при необходимости поправить.
5. Статические mover-секретки: визуально проверить, что не отличаются цветом от стен.
6. Все проверки — по два прогона, с кадрами.

## Куда смотреть
- `Unity/Assets/Scripts/Spells/` (`PixieAI`, `GnomeAI`, `HorklumpsPoison`, `Aragog*`, `BasiliskEncounter`, `Duel*`).
- `Unity/Assets/Scripts/Preview/` (движение, movers), `Spells/SpellCursor*`.
- `GameData/System/DefUser.ini`, `Documents\Harry Potter II\User.ini`.
- `Builds/Verification/Notes/mechanics-*.md` — уже проверенные механики, не дублируй.

## Приёмка
- Каждый пункт: два прогона на одной текущей сборке, лог с конкретными событиями урона/атаки.
- Для визуальных дефектов — кадры до/после.
- Отчёт со ссылками.

## Ограничение
Не трогай кадры входа теплицы после шкуры бумсланга и не переписывай уже закрытые пункты механик.

## Координация
- Сборка/запуск только под общим локом (`goals/COORDINATION.md`).
- `PLAN.md`/`STATUS.md`/`README.md` не редактируй; верни отчёт.
- Результат допиши в конец этого файла.

## Контрольные кадры HUD, 8 декабря 2026

Проверена привязка кадров из `Builds/Verification/PickupMenuFix` к журналам сборки `00:31:03`.

- В `Adv1Willow` после подбора карточки № 7 появляются значок и счётчик `1`. [Журнал](../Builds/Verification/PickupMenuFix/willow-play.log) · [Кадр](../Builds/Verification/PickupMenuFix/willow-card-hud.png)
- В `BeanRewardRoom` после подбора двух бобов показаны значок, счётчик `2` и таймер. [Журнал](../Builds/Verification/PickupMenuFix/bean-room.log) · [Кадр](../Builds/Verification/PickupMenuFix/bean-room-pickup.png)
- В `Ch1Rictusempra` подтверждено попадание Флипендо по `bronzecauldron0`. Кадр показывает результат попадания. Подбор бобов из этого котла в данном журнале не зафиксирован. [Журнал](../Builds/Verification/PickupMenuFix/ch1.log) · [Кадр](../Builds/Verification/PickupMenuFix/ch1-cauldron-beans.png)

Эти свидетельства относятся к тестовому плееру `00:31:03`. У приёмки HUD на опубликованной Windows-сборке остаются отдельные прогоны.

## Враги и портреты боссов, 9 декабря 2026

- Сверены 42 карты. В [реестре врагов](../enemy_inventory.csv) записаны размещения, анимации и параметры оригинала с учётом наследования.
- У `SpikyPlant` восстановлены залпы, контакт и увядание после Диффиндо. Малые пауки ждут сигнала своей группы, спускаются на пол после появления и восстанавливают волну после загрузки. В `Adv8Forest` разрезание `DiffindoWeb9` вызвало `Yikes`, и четыре генератора выпустили по пять пауков. Для больших пауков этой карты отдельно подтверждены `walk2jump`, `webattack` и приземление после прыжка со стены. [Журналы и кадры](../Builds/Verification/Notes/enemy-verification-20261209.csv)
- В обоих прогонах `Adv6Goyle` большой краб выпустил четыре малых заряда и гранату. После двух попаданий Риктусемпрой краб перевернулся и принял Флипендо. После загрузки сохранённый снаряд попал в Гарри до следующего выстрела. [Серия и граната](../Builds/Verification/Routes/enemy-pinned-grenade-Adv6Goyle-20261209-000658-1/player.log) · [Загрузка залпа](../Verification/Routes/enemy-pinned-crab-restore-20261209-001316/player.log)
- В `Adv4Greenhouse` все три больших паука оригинала ждут сигнала. В двух прогонах Гарри оставался с 100 HP рядом со спящим `SpiderLarge0`. Проход через `Trigger3` пробудил паука, и журнал каждого прогона зафиксировал два укуса с базовым уроном 15. [Первый прогон](../Builds/Verification/Routes/enemy-pinned-greenhouse-spider-Adv4Greenhouse-20261209-002223-1/player.log) · [Повтор](../Builds/Verification/Routes/enemy-pinned-greenhouse-spider-Adv4Greenhouse-20261209-002223-2/player.log)
- Исправлена вертикальная ориентация общего HUD боссов по исходному `EnemyHealthManager`. На сборке `00:18:49` правильное положение портрета над зелёной полосой подтверждено двумя прогонами каждого босса. [Пивз до](../Builds/Verification/Routes/enemy-pinned-peeves-Ch2Skurge-20261209-001531-1/peeves-throw-one.png) · [Пивз после](../Builds/Verification/Routes/enemy-boss-hud-Ch2Skurge-20261209-001841-1/peeves-throw-one.png) · [Арагог](../Builds/Verification/Routes/enemy-boss-hud-Adv9Aragog-20261209-001841-1/aragog-phase-two.png) · [Василиск](../Builds/Verification/Routes/enemy-boss-hud-stage2-Adv12Chamber-20261209-002342-2/basilisk-spit.png)
- Во второй фазе Василиска оба прогона подтвердили попадание ядом с базовым уроном 25. [Первый прогон](../Builds/Verification/Routes/enemy-boss-hud-stage2-Adv12Chamber-20261209-002342-1/player.log) · [Повтор](../Builds/Verification/Routes/enemy-boss-hud-stage2-Adv12Chamber-20261209-002342-2/player.log)

### Укусы больших пауков и импов

- В оригинальном `SpiderLarge.stateBiteHarry` клип `Attack` идёт с двойной скоростью, звук укуса наступает через 0,30 с, проверка попадания через 0,34 с. В Unity восстановлены эта последовательность, движение назад с `lungeAttackend` и пауза 0,15 с после клипа. Сборка `00:32:35` подтвердила укус и отход в двух прогонах теплицы, гостиной Слизерина и леса. [Теплица](../Verification/Routes/enemy-audit-large-bite-Adv4Greenhouse-20261209-003229-2/player.log) · [Гостиная](../Verification/Routes/enemy-audit-large-bite-Adv7SlythComRoom-20261209-003229-2/player.log) · [Лес](../Verification/Routes/enemy-audit-large-bite-Adv8Forest-20261209-003229-2/player.log)
- Общий обработчик импов включён на всех четырёх картах с классом `Imp`. В каждой из них размещённые экземпляры задают базовый урон 40, а на лёгкой сложности попадание снимает 48 HP. В двух прогонах на каждой карте зарегистрированы исходные условия активации и попадания. [Лес](../Verification/Routes/enemy-audit-imp-Adv8Forest-20261209-003229-2/player.log) · [Коридор](../Verification/Routes/enemy-audit-imp-Adv11aCorridor-20261209-003229-1/player.log) · [Секреты](../Verification/Routes/enemy-audit-imp-Adv11bSecrets-20261209-003229-2/player.log) · [Спонгифай](../Verification/Routes/enemy-audit-imp-Ch4Spongify-20261209-003229-2/player.log)
- В двух прогонах `Ch2Skurge` Гарри вошёл в объём оригинальной `CutScene11`. Сцена сначала вывела Пивза на площадку через `FlyTo PeevesTarget01`, а затем запустила бой. В каждом прогоне зарегистрировано попадание с базовым уроном 15. Укус Арагога во второй фазе снял 60 HP с базовым уроном 50 в обоих прогонах. [Пивз](../Verification/Routes/enemy-audit-peeves-intro-Ch2Skurge-20261209-003229-2/player.log) · [Арагог](../Verification/Routes/enemy-audit-bite-Adv9Aragog-20261209-003229-2/player.log)
- В `Adv11aCorridor` подтверждены укус и отход после прохода через исходный `Trigger7` в двух прогонах. В `Ch4Spongify` тот же цикл подтверждён дважды после активации `Trigger14` и подхода к пауку по нижней площадке. [Коридор, укус](../Verification/Routes/enemy-audit-large-bite-Adv11aCorridor-20261209-003229-2/spider-bite-4.png) · [Коридор, отход](../Verification/Routes/enemy-audit-large-bite-Adv11aCorridor-20261209-003229-2/spider-bite-6.png) · [Спонгифай](../Verification/Routes/enemy-audit-large-bite-Ch4Spongify-20261209-004002-2/player.log)
- Сборка `00:42:42` восстанавливает сигналы импов, уже отправленные в старых сохранениях без состояния `ImpEncounters`. После загрузки двух исходных слотов леса с использованным `Trigger1` проснулись `Imp1` и `Imp2`; контролируемая загрузка слота до сигнала дважды оставила их в ожидании. [Первый слот](../Verification/Routes/enemy-audit-imp-legacy-Adv8Forest-20261209-004239-1/player.log) · [Второй слот](../Verification/Routes/enemy-audit-imp-legacy-Adv8Forest-20261209-004239-2/player.log) · [Контроль](../Verification/Routes/enemy-audit-imp-legacy-control-Adv8Forest-20261209-004239-2/player.log)
- Старый плеер записал слот сразу после оригинальной `Ch4Spongify.unr.CutScene10`. На новой сборке две загрузки этого слота пробудили `Imp1` без повторного запуска сцены. Два отдельных прогона с полным здоровьем подтвердили укус, оглушение Флипендо и подбор импа. [Создание слота](../Verification/Routes/enemy-audit-imp-tutorial-seed-Ch4Spongify-20261209-004421-1/player.log) · [Загрузка](../Verification/Routes/enemy-audit-imp-tutorial-reload-Ch4Spongify-20261209-004421-2/player.log) · [Укус и подбор](../Verification/Routes/enemy-audit-imp-carry-Ch4Spongify-20261209-004311-2/player.log)
- В двух прогонах карточного испытания `Ch6WizardCard` на сборке `00:42:42` попадание заряда `firecrabSmall5` нанесло базовый урон 10. [Первый прогон](../Verification/Routes/enemy-audit-card-crab-Ch6WizardCard-20261209-004311-1/player.log) · [Повтор](../Verification/Routes/enemy-audit-card-window-Ch6WizardCard-20261209-004515-2/player.log)
- В `Adv3DungeonQuest` восстановлен боковой шаг `firecrabSmall1` и `firecrabSmall3` внутри подвижной корзины. Оригинальный `Mover3` привязывает обоих через `CrabBucketBuddies`. Крабы наследуют `bCanStrafe=True` и скорость 150 единиц Unreal в секунду. Два прогона сборки `00:56:35` подтвердили залпы, попадания с базовым уроном 10 и перемещение обоих крабов на остановившейся платформе. У первого краба координата X изменилась с −77,262 до −79,033, у второго с −78,233 до −78,294. Журнал первого краба показывает упор в вертикальный край `Mover3/Model603` при шаге в одну сторону и проходимый пол с нормалью вверх при обратном шаге. [Первый прогон](../Verification/Routes/enemy-audit-bucket-strafe-final-Adv3DungeonQuest-20261209-005628-1/player.log) · [Повтор](../Verification/Routes/enemy-audit-bucket-strafe-final-Adv3DungeonQuest-20261209-005628-2/player.log) · [Кадр из боя](../Verification/Routes/enemy-audit-bucket-strafe-final-Adv3DungeonQuest-20261209-005628-1/bucket-late-3.png)
- На сборке `00:58:33` повторены два прогона Пивза после оригинальной `Ch2Skurge.unr.CutScene11`. Оба подтвердили правильную ориентацию портрета над полосой здоровья и попадания `spellEcto` с эффектом `Skurge_hitHarry`. [Кадр первого прогона](../Verification/Routes/enemy-audit-peeves-hud-confirmed-Ch2Skurge-20261209-005833-1/peeves-ectoplasm.png) · [Кадр второго прогона](../Verification/Routes/enemy-audit-peeves-hud-confirmed-Ch2Skurge-20261209-005833-2/peeves-ectoplasm.png)

### Положение Пивза в Ch2Skurge

| Актор оригинала | Экспорт | Unreal (X, Y, Z) | Unity (X, Y, Z), м | Назначение |
|---|---:|---|---|---|
| `BossRailMove0` | 5459 | (−1415,159, −1217,917, −129,594) | (−30,935, −3,292, −35,945) | Подпольная точка ожидания. Исходный yaw −11880, в Unity 294,74°. |
| `CutMark3` / `PeevesTarget01` | 928 | (−1631,221, −1215,534, 137,000) | (−30,875, 3,480, −41,433) | Конец вылета из `CutScene11`. |
| `NavigationPoint1` / `Malfeeves1` | 954 | (−1422,446, −952,888, 59,671) | (−24,203, 1,516, −36,130) | Первый конец горизонтального маршрута. |
| `NavigationPoint2` / `Malfeeves1` | 877 | (−1418,650, −1469,417, 59,671) | (−37,323, 1,516, −36,034) | Второй конец горизонтального маршрута. |
| `BossEncounterTrigger0` / `BossPeevesTrigger` | 5473 | (−1834,417, −1705,522, 107,626) | (−43,320, 2,734, −46,594) | Боевой сигнал после освобождения акторов из кат-сцены. |

- Карты оригинала и порта побайтово совпадают. В `CutScene11` (#2445) Пивз летит к `PeevesTarget01`, а затем скрипт посылает `BossPeevesTrigger`. В исходном `BossRailMove.PatrolForHarry.Tick` вертикальная компонента движения обнуляется. Навигационные точки задают горизонталь, высота боя наследуется от вылета. До исправления ранний боевой сигнал оставлял активного Пивза на −3,292 м в течение всего патруля. [Журнал воспроизведения](../Verification/PeevesMotion/yaw-1/player.log)
- Проверены размещённые классы Пивза на всех исходных картах. Найден один `BossRailMove` в `Ch2Skurge` и один `Peeves` в `Grandstaircase_hub` (#4618), который использует собственное поведение без боевой линии.
- Экземпляр `BossRailMove0` задаёт `bAlignBottom=False` и `CollisionHeight=120`. Для `skpeevesMesh` (экспорт #1118 `HPModels.u`) исходные `Origin.Z=20`, `BoundsMin.Z=2,470215`, `Scale.Z=1`. Принудительное выравнивание в Unity давало смещение модели `(20 − 2,470215 − 120 − 2,5) × 0,0254 = −2,666 м` даже при высоте актора +3,480 м. Порт теперь использует исходную точку привязки меша. При раннем боевом сигнале и при загрузке уже начавшегося боя из подпольной позиции он берёт координаты `PeevesTarget01`. Кадры ниже проверяют положение видимой модели, журналы проверяют положение актора и запуск `spellEcto`.
- Сборка `01:06:58` прошла восемь прогонов. Пивз летел и атаковал на +3,480 м в двух штатных запусках `CutScene11` и в двух запусках с ранним сигналом. Две обычные загрузки сохранили позицию и фазу броска. Два тестовых сохранения с воспроизведённой подпольной позицией вернули его на маршрут до обработки атак. [Полёт после вступления](../Verification/Routes/peeves-rail-story-Ch2Skurge-20261209-010651-1/patrol-a.png) · [Атака после вступления](../Verification/Routes/peeves-rail-story-Ch2Skurge-20261209-010651-1/attack-a.png) · [Ранний сигнал](../Verification/Routes/peeves-rail-trigger-Ch2Skurge-20261209-010651-2/player.log) · [Загрузка подпольного состояния](../Verification/Routes/peeves-rail-legacy-Ch2Skurge-20261209-010651-2/player.log)
- Текущая сборка по постоянному пути от `01:09:06` также дважды восстановила бой из тестовой подпольной позиции. Пивз виден в полёте, первая проверка после обновления актора показывает +3,480 м. [Первый кадр](../Verification/Routes/peeves-rail-canonical-Ch2Skurge-20261209-010959-1/reload-b.png) · [Повтор](../Verification/Routes/peeves-rail-canonical-Ch2Skurge-20261209-010959-2/player.log)
- Windows-сборка `01:15:10` собрана из коммита `cffbbe9`. В двух контрольных запусках `Ch2Skurge` из тестового сохранения Пивз возвращался на высоту +3,480 м, патрулировал и переходил к броску. [Первый прогон](../Verification/Routes/peeves-rail-commitbuild-Ch2Skurge-20261209-011507-1/player.log) · [Повтор](../Verification/Routes/peeves-rail-commitbuild-Ch2Skurge-20261209-011507-2/player.log)

### Гномы и норы

- Сверены 33 размещённых гнома, 32 модели нор, 36 объёмов `Despawner` и 34 метки `TargetPoint` на 12 картах. В `Grandstaircase_hub` гном `GNOME1` (#3587) стоит на верхнем этаже в (−150,246, 29,807, −52,101) м. Модель норы `GnomeHome0` (#4756), объём `Despawner1` (#3588) и прицельная метка `TargetPoint0` (#4528) находятся в той же тайной комнате. [Инвентарь координат](../ObjectInventory/gnome_routes.csv)
- В исходном `hgame.u` класс `GNOME` задаёт радиус 12 и полувысоту 20 ед. Unreal. `HChar.HandleSpellFlipendo` сообщает импульс 200 по горизонтали и 250 вверх. Гном становится доступен для подбора после приземления. Гарри бросает его к подходящей `TargetPoint` за 0,5 с или вперёд со скоростью 400 ед. Unreal/с. Пересечение `Despawner` запускает его событие и выдаёт от одного до трёх бобов.
- В Unity перемещение теперь проверяет стены, пол и видимость между этажами. Размеры цели Флипендо взяты из исходного актора. Гном переходит в оглушение после физического отбрасывания и приземления. При переносе его держит Гарри, а повторное нажатие кнопки заклинания бросает его. Для созданных из контейнеров гномов контроллер также сохраняет фазу и скорость.
- В двух прогонах сборки `01:39:15` Гарри навёл Флипендо обычной кнопкой, подошёл и подобрал оглушённого гнома. После контрольного позиционирования Гарри бросил его в оригинальный `Despawner1` и собрал два боба в первом прогоне и три во втором. [Первый прогон](../Verification/Routes/gnome-hub-full-1-20261209-014253/player.log) · [Второй прогон](../Verification/Routes/gnome-hub-full-2-20261209-014253/player.log) · [Подбор](../Verification/Routes/gnome-hub-full-1-20261209-014253/carry.png) · [Бобы у норы](../Verification/Routes/gnome-hub-full-2-20261209-014253/reward.png)
- С нижней площадки проведены два прогона с 12 бобами у Гарри. Через пять секунд Гарри оставался на высоте 23,905 или 24,600 м с теми же 12 бобами, гном продолжал ходить на высоте 29,769 м. Два отдельных сохранения, записанных с гномом в руках, восстановили перенос и позволили завершить бросок. [Нижняя площадка](../Verification/Routes/gnome-hall-2-20261209-014512/player.log) · [Загрузка с гномом в руках](../Verification/Routes/gnome-hub-carry-reload-2-20261209-014552/player.log)
- По два коротких прогона на каждой из остальных 11 карт подтвердили, что все 32 размещённых гнома загружаются и используют движение по опоре. В исходных пакетах есть ещё два источника гномов, `Adv8Forest.GenericSpawner0` и `Grandstaircase_hub.InvisibleSpawn10`. В двух отдельных проверках каждого источника Unity создала гнома с общим контроллером. [Гном из сундука](../Verification/Routes/gnome-spawn-forest-2-20261209-014621/player.log) · [Гном из InvisibleSpawn](../Verification/Routes/gnome-spawn-hub-2-20261209-014621/player.log)
- Постоянная Windows-сборка от `01:45:33` повторила полный цикл. Гарри подобрал соответственно один и три боба после броска гнома в нору. [Первый прогон](../Verification/Routes/gnome-canonical-1-20261209-014654/player.log) · [Второй прогон](../Verification/Routes/gnome-canonical-2-20261209-014654/player.log) · [Кадр с наградой](../Verification/Routes/gnome-canonical-2-20261209-014654/reward.png)
- В четырёх контрольных загрузках созданные гномы восстановились по одному на слот. Гном из лесного сундука восстановил падение и приземлился, гном из `InvisibleSpawn10` остался на исходном этаже. [Лес](../Verification/Routes/gnome-spawnreload-forest-2-20261209-014716/player.log) · [Большая лестница](../Verification/Routes/gnome-spawnreload-hub-2-20261209-014716/player.log)
