# /goal: Этап 4 — глава 4, Гойл и Тайная комната Слизерина (`GState100` → `GState140`)

## Цель
Закрыть этап 4 `PLAN.md`: Adv6Goyle и Adv7SlythComRoom, затем Spongify до `GState140`, по два прогона.

## Что сделать
1. `Adv6Goyle`: двор, сарай, крыша, котёл; состояния `GState110 → GState115 → GState120`. Два прогона.
2. `Adv7SlythComRoom`: двери, мост, палубы, эктоплазма; `GState130`. Два прогона.
3. `13060SpongeEnd.int`: пройти Spongify до `GState140`. Два прогона.
4. Проверить заглушки `PotterAsGoyle ResetLevel` и bare-метки (`PlatformCam1`), которые раньше останавливали ветку Снейпа и `CutScene7`; если ещё стопорят — исправить.
5. Собрать кадры ключевых моментов и приложить журналы.

## Куда смотреть
- `GameData/Maps/Adv6Goyle.unr`, `Adv7SlythComRoom.unr`, карта Spongify.
- `Builds/Verification/Notes/` (ищи goyle/slyth/spongify).
- Старые слоты в `Builds/Verification/` с `GState100..140`.

## Приёмка
- Два независимых прогона на одной текущей сборке для каждой карты/перехода.
- В логах: нужные `state=GState1xx`, `Campaign checkpoint ...`, отсутствие `File not found`/`Exception`.
- Кадры и ссылки в отчёте.

## Ограничение
Не трогай кадры входа теплицы после шкуры бумсланга — ими занимается другой агент.

## Координация
- Сборка/запуск только под общим локом (`goals/COORDINATION.md`).
- `PLAN.md`/`STATUS.md`/`README.md` не редактируй; верни отчёт.
- Результат допиши в конец этого файла.

---

## Результат (агент claude, 2026-12-07)

**Сборка:** `2026-12-07 23:23:42 +01:00` (`Builds/Windows/Campaign.exe`, метка `Campaign_Data/build-time.txt`). Сборка пересобрана после фикса `HerbWalkQA.cs` (агент codex): очередь QA-драйвера сохраняется при смене карты (`changedMap`/`DRV TRAVEL`), раньше она терялась и прогоны останавливались после travel.

**Двенадцать прогонов, все `exit: 0`, все assertions выполнены (`missing-assertions.txt` пуст).** Всё под общим локом `Builds/Verification/.campaign.lock`, скрипт `Builds/Verification/Ch4/run-batch.ps1`, входы `Builds/Verification/Ch4/*.input`, слоты `Builds/Verification/Ch4/*.json`.

| # | Прогоны | Маршрут | Подтверждено |
|---|---|---|---|
| 1 | `stage4-entry110-A2/B2` | Entryhall GState110 → тп к `TriggerChangeLevel7` | `Entryhall_hub.unr.CutScene48 finish state=GState115`, `Campaign checkpoint Adv6Goyle.unr GState115` |
| 2 | `stage4-adv6-A/B` | Adv6Goyle целиком: beanblocks (`aim spellTrigger8`), `LumosStairsQuickCut/2` (CutScene3/4), `Padlock0/1`, `DiffindoRope0/2` (haybail/drawbridge), `SleepingGoyle0` | `Adv6Goyle.unr.CutScene0 finish state=GState115`, `Harry finished PickBitOfGoyle at SleepingGoyle0, travelling to Grandstaircase_hub.unr`, `Campaign checkpoint Grandstaircase_hub.unr GState115` |
| 3 | `stage4-trans115-A2/B2` | Grandstaircase GState115, `12020Trans2Goyle` | `finish 12020Trans2Goyle.int state=GState120`, `HarryToGoyleTrigger changed player mesh to skGoyleMesh`, objective `PC_AsG_GoToDung_03` |
| 4 | `stage4-entry120-A2/B2` | Entryhall GState120 → тп к CutScene49 | `Entryhall_hub.unr.CutScene49 finish state=GState130`, `Campaign checkpoint Adv7SlythComRoom.unr GState130` |
| 5 | `stage4-adv7-A/B` | Adv7SlythComRoom целиком (12 сцен) → Transition → Entryhall | `CutScene4/15/16/7`, `12060Adv7BridgeFallCut`, `12060Adv7EctoStreamCut`, `12060DracoNotHeir`, `12060GoyleBackToHarry`, **`12060GirlsKickOutGoyle` (×2, было 0 прогонов)**, **`12060SnapeCaughtYou` (было 0 прогонов)**, `CutScene11`, `Campaign checkpoint Transition.unr GState130`, `12080TransitionF finish state=GState130`, `Campaign checkpoint Entryhall_hub.unr GState130` |
| 6 | `stage4-spongify-A/B` | Entryhall GState130 → Grandstaircase урок Spongify → Ch4Spongify | `13020GoToSponge`, `13040SpongeIntro`, `13060SpongeEnd finish state=GState140`, `Campaign checkpoint Ch4Spongify.unr GState140` |

**Цепочка состояний подтверждена по оригиналу:** `GState110 → GState115 (CutScene48) → GState120 (12020Trans2Goyle) → GState130 (CutScene49/12080TransitionF) → GState140 (13060SpongeEnd)`. Расхождение из аудита (PLAN говорил GState140→150) — верна последовательность из `campaign_state_commands.csv`.

**Заглушки из п.4 брифа:** `PotterAsGoyle ResetLevel` и bare-метки ветку больше не стопорят — `12060SnapeCaughtYou` и `CutScene7` прошли до конца в обоих прогонах.

**Кадры:** 12–14 PNG на прогон в `Builds/Verification/Routes/stage4-*/` (в т.ч. `c4-adv6-goyle`, `c4-adv7-draco`, `c4-adv7-backtoharry`, `c4-adv7-girls`, `c4-adv7-snape`, `c4-spong-challenge`). Журналы — там же, `player.log`, `build.txt`, `exit.txt`.

**Инвентарь обновлён:** `ScriptCompletionInventory.csv`, `EmbeddedSceneInventory.csv`, `SceneRunCoverage.csv` перегенерированы (`tools/script_completion_inventory.py`, `tools/embedded_scene_inventory.py`, `tools/scene_run_coverage.py`). Все сценарии этапа 4 имеют `MaxDistinctLogsOnOneBuild ≥ 2` на сборке 23:23:42. Координация с агентом codex через Consul KV (`agents/codex/inbox/`), CSV записывали по очереди.

**Осталось (не блокирует этап 4):** отдельные проходы опциональных встроенных сцен Adv7 без прогонов (`CutScene1/5/6/8/12/13/14/18` — камеры/показ пути, не сюжетные узлы) и `12060PreAdv7WayInToCom2.int` (запасной вход). Визуальная сверка кадров с оригиналом по п.5 брифа — кадры сняты, сравнение с оригинальным рендером не делал.

## Вход в Adv6Goyle и восстановление кадров, 2026-12-08

В двух прогонах на изолированной копии сборки `03:00:02 +01:00`
игрок из нового сохранения `Entryhall_hub GState110` дошёл до входа
пешком. В обоих прогонах завершились `11060GoyleFound.int` и
`CutScene48`. Игра сохранила `Adv6Goyle GState115`. Стартовый слот
получен после сцены `11040BitOfGoyle.int`; тестовый перенос был в
предшествующей проверке подхода к этой сцене.
[Первый проход](../Builds/Verification/Routes/codex-stage4-entry110-walk-1796695851/player.log)
и [повтор](../Builds/Verification/Routes/codex-stage4-entry110-walk-repeat-1796695892/player.log).

Восстановлены 76 PNG из временных профилей 12 старых прогонов.
Файлы по прежним путям `Builds/Verification/Routes/stage4-*/`
совпадают с источниками по SHA-256. Исходные журналы этих прогонов
и прежний общий CSV пока отсутствуют.
[Кадры Гойла](../Builds/Verification/Routes/stage4-adv6-A/)
и [кадры Тайной комнаты](../Builds/Verification/Routes/stage4-adv7-A/).

## Двор Adv6Goyle, 2026-12-08

На сборке `03:00:02 +01:00` игрок поднялся из входного помещения
на верхний проход и сохранился у `(-59.23, -2.10, -13.37)`. Оттуда
маршрут пешком привёл во двор. После попаданий по двум `Bowtruckle`
игрок срезал `DiffindoVines5` и попал заклинанием в `spellTrigger8`.
`CutScene2` завершилась. Слот сохранил 52 HP и выдвинутое положение
трёх блоков `RevealBeanBlocks` (`Mover1`, `Mover4`, `Mover5`).
На этом участке тестовых переносов и прямой отправки событий не было.
[Входное помещение](../Builds/Verification/Routes/codex-stage4-adv6-first-room-1796695997/player.log)
и [успешный проход двора](../Builds/Verification/Routes/codex-stage4-adv6-yard-bean-blocks-safe-1796696214/player.log).

В ранних прогонах луч перехватывал `Bowtruckle1`, а при повторном
подходе с малым запасом здоровья игрок погибал уже после окончания
сцены. [Перехват выстрела](../Builds/Verification/Routes/codex-stage4-adv6-yard-bean-blocks-contiguous-1796696050/player.log)
и [возврат после гибели](../Builds/Verification/Routes/codex-stage4-adv6-yard-bean-blocks-close-1796696086/player.log).

Подход к `SavePoint9` остаётся открытым. Навигация из нового слота
вернула `PathPartial` и остановилась у `(-53.29, -2.10, 35.30)`.
[Прогон к книге](../Builds/Verification/Routes/codex-stage4-adv6-yard-savepoint9-1796696242/player.log).

## SavePoint9 и следующий двор, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Подход через общую комнату | Открыт | Ходьбу остановила геометрия у `(-59.14, -2.10, 34.49)`. Прыжок остановился у `(-58.47, -0.69, 35.31)`. [Ходьба](../Builds/Verification/Routes/codex-stage4-adv6-yard-common-room-1796696323/player.log) и [прыжок](../Builds/Verification/Routes/codex-stage4-adv6-yard-common-room-jump-1796696356/player.log). |
| `SavePoint9` | Подтверждён с контрольной позиции | После тестового старта на верхней площадке игрок подошёл к книге пешком. Игра автоматически сохранилась около `(-35.045, 4.398, 42.153)`. Состояние блоков из предыдущего слота сохранилось. [Проверка книги](../Builds/Verification/Routes/codex-stage4-adv6-savepoint9-upper-control-1796696389/player.log). |
| Вход в `FirecrabCourtyardEntrance` | Пройден из `SavePoint9` | Игрок дошёл до входа без переноса или прямой отправки событий. Ворота `Mover37` достигли ключа 1, сохранение подтвердило открытое положение. [Подход к воротам](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-approach-1796696405/player.log). |
| Первое попадание в краба у выхода | Проверено | Заклинание попало в `firecrabLarge5`. Краб остался у исходной позиции. Игрок дошёл до `(-24.85, 4.40, 22.73)`, а `Mover43` остался на ключе 0. [Первый подход к выходу](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-contact-1796696434/player.log). |

## Выход из двора с крабом, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Открытие `LargeFirecrabExit` | Пройдено через сохранение | Два попадания заклинанием 22 сменили уязвимость краба. Флипендо сдвинул его с x=-22.66 до x=-21.35. После загрузки игрок повторил Флипендо, дошёл до площадки, и `Mover0` и `Mover43` достигли ключа 1. Слот подтвердил, что `Trigger15` сработал. [Сдвиг краба](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-stun-1796696511/player.log) и [открытие выхода](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-exit-1796696531/player.log). |
| Проход за ворота | Пройдено через сохранение | После загрузки игрок пешком дошёл до `(-13.08, 4.40, 22.40)` и сохранился. В двух слитных прогонах ворота открылись, но игрок погиб до записи слота. [Проход](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-through-1796696559/player.log), [слитный прогон](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-contiguous-1796696583/player.log) и [обход со смещением](../Builds/Verification/Routes/codex-stage4-adv6-crab-yard-offset-exit-1796696610/player.log). |
| `DiffindoWeb3` за двором | Пройдено | Первый луч перехватил `GNOME0`. Игрок сделал шаг в сторону и срезал паутину вторым прицельным заклинанием. Слот сохранил снятую паутину и сработавший `Trigger15`. [Проход за двором](../Builds/Verification/Routes/codex-stage4-adv6-post-crab-web-ray-1796696647/player.log). |

## Ворота следующего двора Adv6Goyle, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Открытие `CourtyardDoor1` | Пройдено | Из слота за `DiffindoWeb3` игрок дошёл пешком до `(22.42, 4.80, 22.65)`. Диффиндо срезало `DiffindoWeb1`, после чего `Mover12` дошёл до ключа 1. [Открытие ворот](../Builds/Verification/Routes/codex-stage4-adv6-next-courtyard-door-1796696706/player.log#L723). |
| Проход через `CourtyardDoor1` | Пройдено после загрузки | Игрок прошёл пешком через ворота и сохранился в `(30.02, 4.80, 22.65)`, `Adv6Goyle GState115`. [Журнал прохода](../Builds/Verification/Routes/codex-stage4-adv6-next-courtyard-crossing-1796696805/player.log#L583). |
| Подход, открытие и проход через `CourtyardDoor1` | Пройдено за один запуск | Повтор из слота за `DiffindoWeb3` подтвердил подход, попадание по паутине, полное открытие ворот и сохранение за ними. [Журнал повтора](../Builds/Verification/Routes/codex-stage4-adv6-next-courtyard-full-1796696876/player.log#L719). |

Повторный сквозной маршрут до выхода из `Adv6Goyle` открыт. Ранее для проверки `SavePoint9` потребовалась тестовая стартовая позиция.

## Инвентарь сценариев, 2026-12-08

Восстановлен [реестр встроенных сцен](../Builds/Verification/EmbeddedSceneManifest.csv)
из 42 карт. Все 228 имён совпадают с архивной сводкой. По 85 доступным
журналам пересчитаны [внешние сценарии](../Builds/Verification/ScriptCompletionInventory.csv),
[встроенные сцены](../Builds/Verification/EmbeddedSceneInventory.csv) и
[сводное покрытие](../Builds/Verification/SceneRunCoverage.csv).
Из 440 записей у 18 есть два завершения на одной сборке, у 4 есть одно
завершение, у 418 нет прогонов в доступных журналах. Все 21 журнал, на
которые ссылается новая сводка, доступны. Из 130 журналов, указанных в старой
сводке, ни один по прежнему пути не найден.

`11040BitOfGoyle.int` и `11060GoyleFound.int` подтверждены парами завершений
на сборке `03:00:02 +01:00`. В повторе `11040BitOfGoyle.int` использованы
контрольная стартовая позиция на площадке и скорость 2. Сцена завершилась,
и игра сохранила `Entryhall_hub GState110`. В инвентаре также остался
предыдущий незавершённый старт. [Журнал повтора](../Builds/Verification/Routes/codex-stage4-grandstaircase-goyle-repeat-1796696937/player.log).

## Проверка обходов в Adv6Goyle, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Комната за `CourtyardDoor1` | Пройдено в обе стороны | Из слота за воротами игрок дошёл до `CabinetSupplyCase1` в `(34.99, 4.80, 27.40)` и сохранился. В следующем запуске пешком вернулся во двор до `(22.98, 4.80, 22.70)`, где снова сохранился. [Проход в комнату](../Builds/Verification/Routes/codex-stage4-adv6-courtyard-supply-room-1796697093/player.log#L575), [возврат во двор](../Builds/Verification/Routes/codex-stage4-adv6-courtyard-upper-approach-1796697124/player.log#L592). |
| Подъём к площадке у `DiffindoVines4` со двора | Открыт | Навигация к `(9.50, 10.85, 34.30)` вернула `PathPartial`. Игрок остановился у `(9.82, 4.40, 28.82)`, прогон завершился по таймауту. [Попытка подъёма](../Builds/Verification/Routes/codex-stage4-adv6-courtyard-upper-approach-1796697124/player.log#L650). |
| Люмос на `gargoyle2` по пути к `SavePoint9` | Открыт | Из слота после выдвижения блоков игрок пешком дошёл до границы у `(-59.18, -2.10, 34.49)`. Прямое и смещённое наведение не дали попадания, `CommonRoomLedge` не сработал. [Попытка у прохода](../Builds/Verification/Routes/codex-stage4-adv6-commonroom-lumos-wall-1796697199/player.log#L650). |

## Подъём по блокам первого двора Adv6Goyle, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| `FlipBlock1` | Пройдено | Из слота после `RevealBeanBlocks` игрок пешком вернулся к `spellTrigger0`. Флипендо попал в цель, и `Mover6` дошёл до ключа 1. Состояние сохранилось после загрузки. [Активация блока](../Builds/Verification/Routes/codex-stage4-adv6-flipblock1-1796697257/player.log#L646), [первый прыжок](../Builds/Verification/Routes/codex-stage4-adv6-flipblock1-foothold-1796697284/player.log#L596). |
| Подъём по трём блокам `RevealBeanBlocks` | Пройдено за один запуск | После активации `FlipBlock1` игрок поднялся прыжками на `Mover4`, `Mover1` и `Mover5`. Сохранение сделано на верхнем блоке в `(-53.64, 9.68, -0.02)`, `Adv6Goyle GState115`. [Сквозной прогон подъёма](../Builds/Verification/Routes/codex-stage4-adv6-bean-blocks-contiguous-climb-1796697355/player.log#L961). |
| Площадка над блоками | Пройдено после загрузки | Игрок перепрыгнул на площадку `(-54.47, 10.80, -3.08)`, собрал три синих боба и сохранился. Попытка прыгнуть дальше на запад закончилась приземлением на нижнем этаже. Связь с `SavePoint9` остаётся открытой. [Площадка](../Builds/Verification/Routes/codex-stage4-adv6-bean-blocks-upper-landing-1796697396/player.log#L586), [попытка на западе](../Builds/Verification/Routes/codex-stage4-adv6-bean-landing-west-probe-1796697415/player.log#L591). |

## Переход после выхода из Adv6Goyle, 2026-12-08

`12020Trans2Goyle.int` завершился дважды на сборке `03:00:02 +01:00`.
В качестве исходных взяты два архивных слота после выхода
из `Adv6Goyle`, оба в `Grandstaircase_hub GState115`. После завершения
стартовых сцен игрок занял тестовую позицию на площадке и пешком вошёл в
`CutScene41`. Прогоны использовали скорость 2. В обоих сменился облик на
`skGoyleMesh`, появилась цель `PC_AsG_GoToDung_03`, и игра записала контрольную
точку `Grandstaircase_hub GState120`. Оба файла слота содержат
`currentState=GState120` и `state=GState115`. При повторной загрузке слота A
игра подтвердила `GState120`. [Прогон A](../Builds/Verification/Routes/codex-stage4-adv6-exit-trans115-ready-1796697495-A/player.log#L986),
[прогон B](../Builds/Verification/Routes/codex-stage4-adv6-exit-trans115-ready-1796697495-B/player.log#L986),
[перезагрузка](../Builds/Verification/Routes/codex-stage4-adv6-exit-trans120-reload-1796697614/player.log).

В первых двух попытках стартовая сцена переместила игрока до подхода к
`CutScene41`. В повторе ожидание старта и завершения этой сцены позволило
дойти до триггера из контрольной позиции. Самостоятельный подход от
исходной точки появления и сквозной прогон `Adv6Goyle` остаются открытыми.
[Первый заход](../Builds/Verification/Routes/codex-stage4-adv6-exit-trans115-1796697468-A/player.log#L927).

Общий инвентарь пересчитан по 100 журналам. Из 440 сценариев у 21 есть
два завершения на одной сборке, включая `12020Trans2Goyle.int`, у 4 есть
одно завершение. Все 25 журналов, на которые ссылается сводка, доступны.
[Сводка](../Builds/Verification/SceneRunCoverage.csv).

## Вход в Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| `Grandstaircase_hub GState120` → `Entryhall_hub GState120` | Пройдено из контрольной позиции, два раза | С верхней площадки прямая навигация вернула `PathPartial`. Прямой подход к выходу мимо `Trigger1` также остановился у двери. С позиции `(-120.2, 17.50, -12.25)` игрок пешком дошёл до `Trigger1`. `Mover5` открыл дверь, и игра сохранила `Entryhall_hub GState120`. [Журнал перехода](../Builds/Verification/Routes/codex-stage4-gstate120-grand-entrance-door-1796697744/player.log#L924), [прямой маршрут](../Builds/Verification/Routes/codex-stage4-gstate120-grand-exit-walk-1796697659/player.log#L926). |
| `CutScene45` и `CutScene49` → `Adv7SlythComRoom GState130` | Два завершения из контрольной позиции | Прямой путь от места появления в `Entryhall_hub` остановился на верхнем этаже. Из контрольной позиции `(-74.2, -13.75, -64.2)` игрок подошёл к `CutScene45` и дождался открытия `SlythDoor`. Затем пешком дошёл до `CutScene49`. Игра сохранила `Adv7SlythComRoom GState130`. Во втором прогоне обе двери и оба перехода проверены за один запуск от слота B в `Grandstaircase_hub`. [Пароль и вход](../Builds/Verification/Routes/codex-stage4-gstate120-entry-slyth-password-1796697816/player.log#L646), [сквозной повтор с двумя контрольными позициями](../Builds/Verification/Routes/codex-stage4-gstate120-to-adv7-repeat-1796697869/player.log#L924), [попытка спуска](../Builds/Verification/Routes/codex-stage4-gstate120-entry-adv7-walk-1796697765/player.log#L646). |

Сводка обновлена по 107 журналам. У 25 сценариев из 440 есть два
завершения на одной сборке, у 4 есть одно. `CutScene45` и `CutScene49`
отмечены как `PAIRED`. Все 28 журналов, на которые ссылается сводка,
доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## От входа Adv7SlythComRoom до SavePoint0, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Первая решётка и нажимная плита | Пройдено пешком | Игрок пересёк `Trigger9`, за ним закрылась `BlockBack1`. При наступании на `MainPressurePlate` плита дошла до ключа 1, и завершилась `CutScene15`. Ходьба и прыжок к мосту остановились у x=-60.09. [Ходьба](../Builds/Verification/Routes/codex-stage4-adv7-foyer-bridge-walk-1796697943/player.log#L480), [прыжок](../Builds/Verification/Routes/codex-stage4-adv7-bridge-threshold-jump-1796697980/player.log#L467). |
| `12060Adv7BridgeFallCut.int` | Два завершения из контрольной позиции | После завершения `CutScene15` игрок занял позицию `(-62.25, 1.50, 0.81)` за препятствием и пешком вошёл в `CutScene2`. Два прогона завершили сценарий в `GState130`. Попытка переноса во время `CutScene15` вернула игрока к плите и до моста не довела. [Первый успешный вход](../Builds/Verification/Routes/codex-stage4-adv7-bridge-cut-control-1796698008/player.log#L782), [повтор](../Builds/Verification/Routes/codex-stage4-adv7-bridge-to-savepoint0-1796698089/player.log#L780), [ранний перенос](../Builds/Verification/Routes/codex-stage4-adv7-bridge-cut-repeat-1796698046/player.log#L525). |
| От моста до `SavePoint0` | Пройдено пешком | В повторе после сцены игрок пешком дошёл до книги. `SavePoint0` автоматически сохранил героя в `(-74.302, -1.292, 0.786)`. Конечный слот у книги содержит `GState130` и 88 HP. [Автосохранение](../Builds/Verification/Routes/codex-stage4-adv7-bridge-to-savepoint0-1796698089/player.log#L889). |

Прямой маршрут от плиты до триггера сцены моста остаётся открытым. По
113 журналам в сводке 27 сценариев с двумя завершениями на одной сборке,
включая `CutScene15` и `12060Adv7BridgeFallCut.int`. Все 32 журнала,
на которые ссылается сводка, доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Нажимная плита и подвижные платформы Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Плита под мостом | Пройдено пешком | Из `SavePoint0` игрок дошёл до `Mover3`. Плита достигла ключа 1 и вернулась к ключу 0. [Журнал плиты](../Builds/Verification/Routes/codex-stage4-adv7-underbridge-pressure-1796698167/player.log#L437). |
| Запуск платформ и `CutScene7` | Два завершения | Игрок прошёл к `(-78.99, -1.29, -4.23)` и попал Флипендо в `spellTrigger25`. `Mover2` дошёл до ключа 2. Обе платформы начали движение, а `CutScene7` дошла до `finish` в обоих прогонах. Заключительная bare-метка `PlatformCam1` сцену не остановила. [Первый прогон](../Builds/Verification/Routes/codex-stage4-adv7-bridge-platform-switch-1796698187/player.log#L477), [повтор без перезагрузки от книги](../Builds/Verification/Routes/codex-stage4-adv7-platform-switch-repeat-1796698220/player.log#L622). |
| Посадка на `LoopMover0` | Пройдено прыжком | Игрок выровнялся у края `(-81.28, -1.29, -5.90)`, дождался подхода платформы и запрыгнул на неё. Без ввода платформа перенесла игрока от z=-12.93 до z=-16.06. Последний слот содержит `GState130` и 88 HP. [Запрыгивание и поездка](../Builds/Verification/Routes/codex-stage4-adv7-platform0-aligned-board-1796698327/player.log#L506). |
| Пересадка на `LoopMover1` | Открыта | После загрузки сохранения на первой платформе попытка пересадки закончилась падением и восстановлением контрольной точки. [Журнал попытки](../Builds/Verification/Routes/codex-stage4-adv7-platform1-transfer-1796698354/player.log#L429). |

Обновлённый инвентарь по 122 журналам содержит 28 сценариев с двумя
завершениями на одной сборке, включая `CutScene7`. Все 34 журнала,
на которые ссылается сводка, доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Поток эктоплазмы и спуск Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Пересадка на `LoopMover1` | Открыта | Игрок запрыгнул на `LoopMover0`, доехал до дальней части и попытался пересесть в том же запуске. Прыжок также завершился падением. [Прогон без перезагрузки](../Builds/Verification/Routes/codex-stage4-adv7-platform-transfer-contiguous-1796698423/player.log#L576). |
| Переключатель потока и `12060Adv7EctoStreamCut.int` | Два завершения из контрольной позиции | Из двух слотов после запуска платформ игрок занял контрольную позицию на верхнем этаже. Первые лучи в `spellTrigger19` перехватывала `EctoplasmaBIG0`. После шага ближе к переключателю Флипендо попал в цель, `Mover55` дошёл до ключа 1 и сцена завершилась. В обоих случаях игра сохранила `Adv7SlythComRoom GState130`. [Первый прогон](../Builds/Verification/Routes/codex-stage4-adv7-ecto-switch-offset-1796698476/player.log#L475), [повтор](../Builds/Verification/Routes/codex-stage4-adv7-ecto-stream-repeat-close-1796698527/player.log#L476). |
| Люмос у спуска, `CutScene6` | Запущена, завершение не подтверждено | Игрок дошёл до `(-95.84, 8.87, 8.04)` и попал Люмосом в `gargoyle4`. Сцена началась, но во время неё герой получил смертельный урон и загрузилась предыдущая контрольная точка. [Журнал попытки спуска](../Builds/Verification/Routes/codex-stage4-adv7-ecto-descent-scout-1796698551/player.log#L682). |

Сводка по 128 журналам содержит 29 сценариев с двумя завершениями на одной
сборке. У `CutScene6` отмечен один старт без завершения. Все 36 журналов,
на которые ссылается сводка, доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Люмос и проход через люк Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Люмос на `gargoyle4` и `CutScene6` | Два завершения из контрольной позиции | Из двух сохранений игрок занял контрольную позицию `(-92.95, 8.87, 9.25)` и попал Люмосом в гаргулью. Оба прогона завершили сцену и сохранились с 88 HP. Позиция `(-95.84, 8.87, 8.04)` повторно привела к смертельному урону во время сцены. [Прогон A](../Builds/Verification/Routes/codex-stage4-adv7-gargoyle-side-control-1796698697/player.log#L446), [прогон B](../Builds/Verification/Routes/codex-stage4-adv7-gargoyle-side-repeat-1796698713/player.log#L624), [попытка у эктоплазмы](../Builds/Verification/Routes/codex-stage4-adv7-gargoyle-descent-control-1796698675/player.log#L443). |
| Подход к люку `TrapDoorFromSlim` | Пройдено пешком | Из слота после `CutScene6` игрок обошёл зал через `(-91.49, 8.87, 5.77)` и `(-90.29, 8.67, 1.17)`. Сохранился перед люком в `(-86.07, 8.87, 0.82)` с 88 HP. Слот сохранил активный Люмос и `Mover22` на ключе 1. [Подход](../Builds/Verification/Routes/codex-stage4-adv7-lumos-trapdoor-approach-1796698746/player.log#L478). |
| Спуск через люк | Два прохода | При движении с остановкой игрок приземлился на нижнем этаже с 4 HP. Прямой проход без остановки оставил 40 HP. Конечный слот `GState130` находится в `(-75.99, -1.29, 0.82)`, рядом с `SavePoint0`. [С остановкой](../Builds/Verification/Routes/codex-stage4-adv7-lumos-trapdoor-crossing-1796698772/player.log#L478), [прямой проход](../Builds/Verification/Routes/codex-stage4-adv7-lumos-trapdoor-runthrough-1796698793/player.log#L429). |

Сводка по 135 журналам содержит 30 сценариев с двумя завершениями на одной
сборке. У `CutScene6` есть два завершения и два незавершённых старта.
Все 38 журналов, на которые ссылается сводка, доступны.
[Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Сгустки эктоплазмы и мост Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Скурдж с ближнего берега | Попадания не подтверждены | Из слота после люка игрок дошёл до нажимной плиты. При наведении на `Ectoblob0`, `Ectoblob1` и `Ectoblob2` лучи не попали в цели. В сохранении все три сгустка остались активны. [Журнал попытки](../Builds/Verification/Routes/codex-stage4-adv7-underbridge-ecto-range-1796698861/player.log#L477). |
| Три сгустка под мостом | Два прохода из контрольных позиций | В двух прогонах Скурдж снял `Ectoblob0`, `Ectoblob1` и `Ectoblob2`. После третьего попадания `ElevatorMover0` начал движение с ключа 2 к ключу 0. В первом прогоне герой потерял опору, при загрузке этого слота последовала гибель. Во втором игрок остался на боковом уступе `(-100.48, 0.23, 5.80)` с 41 HP. [Первая серия](../Builds/Verification/Routes/codex-stage4-adv7-underbridge-ecto-far-bank-1796698884/player.log#L448), [серия с уступа](../Builds/Verification/Routes/codex-stage4-adv7-ecto-far-side-ledge-1796698930/player.log#L451). |
| Состояние моста после Скурджа | Подтверждено после загрузки | Слот с уступа загрузился в `GState130`. Через три секунды мост стоял на ключе 0, у всех трёх сгустков сохранены `showing=false` и `size=0`. По дальнему берегу игрок дошёл до `(-100.45, -1.29, 0.79)`. Шаг в сторону пролёта привёл к падению. [Устойчивый слот](../Builds/Verification/Routes/codex-stage4-adv7-ecto-bridge-return-stable-1796698952/campaign-slot-6.json), [проверка подхода к пролёту](../Builds/Verification/Routes/codex-stage4-adv7-ecto-far-bank-footpath-1796698974/player.log#L524). |
| Повторный подъём моста | Подтверждён запуск | После контрольной установки на ближнем берегу игрок пешком дошёл до плиты. `Mover3` достиг ключа 1, а `ElevatorMover0` начал движение с ключа 0 к ключу 2. Переход между берегами остаётся открытым. [Журнал плиты](../Builds/Verification/Routes/codex-stage4-adv7-bridge-pressure-after-clear-1796698996/player.log#L462), [сохранение движения](../Builds/Verification/Routes/codex-stage4-adv7-bridge-pressure-after-clear-1796698996/campaign-slot-6.json). |

## Подъёмный мост и сцена у пандуса Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Выход на пролёт | Пройдено пешком | Из слота у плиты игрок дошёл по опустившемуся мосту до `(-94.13, -9.73, 0.81)`. Следующий шаг к берегу закончился падением. [Журнал прохода по пролёту](../Builds/Verification/Routes/codex-stage4-adv7-bridge-centerline-walk-1796699071/player.log#L465). |
| Проход при подъёме моста | Открыт | При повторной активации плиты удалось сохраниться посередине пролёта в `(-90.80, -1.29, 0.81)` с 41 HP. Слот подтвердил, что `ElevatorMover0` достиг ключа 2 и стоял горизонтально. Прямой проход, два прыжка с разных точек и продолжение после загрузки слота закончились потерей опоры у дальнего берега. [Слот посередине](../Builds/Verification/Routes/codex-stage4-adv7-bridge-swing-midway-1796699173/campaign-slot-6.json), [прямой проход](../Builds/Verification/Routes/codex-stage4-adv7-bridge-swing-straight-cross-1796699147/player.log#L512), [ранний прыжок](../Builds/Verification/Routes/codex-stage4-adv7-bridge-swing-timed-jump-1796699097/player.log#L570), [поздний прыжок](../Builds/Verification/Routes/codex-stage4-adv7-bridge-swing-late-jump-1796699120/player.log#L572), [проверка после загрузки](../Builds/Verification/Routes/codex-stage4-adv7-bridge-key2-reload-cross-1796699196/player.log#L416). |
| Люмос на `gargoyle6` и `CutScene8` | Два завершения из контрольной позиции | Из двух слотов со снятыми сгустками игрок занял позицию у пандуса `(-154.35, -1.29, 1.70)`. Люмос попал в гаргулью, `CutScene8` завершилась и игра сохранила `GState130` в обоих прогонах. Пеший путь от моста к пандусу остаётся открытым. [Прогон A](../Builds/Verification/Routes/codex-stage4-adv7-ramp-lumos-control-1796699219/player.log#L450), [прогон B](../Builds/Verification/Routes/codex-stage4-adv7-ramp-lumos-repeat-1796699242/player.log#L450). |

Сводка по 151 журналу содержит 31 сценарий с двумя завершениями на одной
сборке, включая `CutScene8`. Все 40 журналов, на которые ссылается сводка,
доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Пандус и коридор к спальням Adv7SlythComRoom, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Заслонки `2ndSecret` и `1stLumos` | Пройдено пешком | Из сохранения после `CutScene8` игрок спустился по пандусу с активным Люмосом. `Mover69` и `Mover31` дошли до ключа 1. Игрок прошёл за `1stLumos` и через `BlockBack5`, сохранился в `(-165.58, -7.39, -33.68)` с 41 HP. [Пандус](../Builds/Verification/Routes/codex-stage4-adv7-ramp-centerline-1796699315/player.log#L476), [первая заслонка](../Builds/Verification/Routes/codex-stage4-adv7-ramp-first-lumos-1796699337/player.log#L482), [проход за заслонкой](../Builds/Verification/Routes/codex-stage4-adv7-ramp-lumos-door-branch-1796699366/player.log#L564). |
| Коридор после `BlockBack5` | Пройден до поворота у спален | Прямой подход остановился у x=-221.51. Обход со стороны фонтана через `(-221.18, -7.39, -23.77)` вывел к `(-226.69, -7.39, -20.09)`. Затем игрок пешком дошёл до `(-245.02, -7.39, -12.34)` и сохранил 41 HP. [Прямой подход](../Builds/Verification/Routes/codex-stage4-adv7-dorm-corridor-1796699392/player.log#L588), [обход](../Builds/Verification/Routes/codex-stage4-adv7-dorm-fountain-side-1796699448/player.log#L472), [коридор после поворота](../Builds/Verification/Routes/codex-stage4-adv7-dorm-post-corner-1796699471/player.log#L472). |
| Вход в спальни из коридора | Открыт | Подход через z=-11.43 и проба прохода через z=-21.24 остановились у x=-245. [Первый подход](../Builds/Verification/Routes/codex-stage4-adv7-draco-approach-1796699495/player.log#L476), [второй подход](../Builds/Verification/Routes/codex-stage4-adv7-dorm-doorway-center-1796699519/player.log#L474). |
| `12060DracoNotHeir.int` | Одно завершение из контрольной позиции | Игрок стартовал с `(-255.80, -10.64, -4.90)` в спальнях и пешком вошёл в триггер. При скорости 2 сцена завершилась в `GState130`. Слот в `(-268.68, -10.64, -23.62)` содержал 41 HP и облик Гойла. [Журнал сцены](../Builds/Verification/Routes/codex-stage4-adv7-draco-cue-control-1796699545/player.log#L1938). |
| `12060GoyleBackToHarry.int` | Одно завершение после пешего подхода | После загрузки сцены Драко игрок прошёл через `(-265.28, -10.64, -28.73)` к выходу из спальни. Сцена началась при контакте, сменила модель на `skharryMesh` и завершилась в `GState130`. Прогон со скоростью 2 сохранился в `(-248.69, -7.39, -33.75)`. [Возвращение облика Гарри](../Builds/Verification/Routes/codex-stage4-adv7-backtoharry-approach-1796699652/player.log#L541). |

В сводке по 162 журналам у 31 сценария есть два завершения на одной
сборке, у 6 есть одно. Все 42 журнала, на которые ссылается сводка,
доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Выход из Adv7SlythComRoom в Transition, 2026-12-08

Из слота после `12060GoyleBackToHarry.int` игрок дошёл до стены у
x=-235.28. Навигация нашла обход через коридор около z=-18.62 и вернула
героя в основной проход у `(-221.28, -7.39, -33.45)`. Дальше игрок пешком
дошёл до `CutScene11`, и игра сохранилась в `Transition GState130`.
Повтор от стены проверил весь обход и выход за один запуск. На этом участке
тестовых переносов не было. [Обход стены](../Builds/Verification/Routes/codex-stage4-adv7-harry-return-nav-1796699754/player.log#L434),
[первый выход](../Builds/Verification/Routes/codex-stage4-adv7-harry-exit-transition-1796699773/player.log#L624),
[повторный выход](../Builds/Verification/Routes/codex-stage4-adv7-return-transition-repeat-1796699833/player.log#L618).

На первом выходе проверка остановила ожидание `12080TransitionF.int` после
35 секунд игрового времени и сохранила активную сцену в `Transition`.
После загрузки этого слота сцена дошла до `finish` и записала
`Entryhall_hub GState130`. Второй пеший выход с ожиданием до 105 секунд
и скоростью 2 подтвердил полный переход за один запуск. Сцена заняла
около 74 игровых секунд. Оба конечных слота содержат облик Гарри и 41 HP.
[Первый лимит ожидания](../Builds/Verification/Routes/codex-stage4-adv7-harry-exit-transition-1796699773/player.log#L638),
[завершение после загрузки](../Builds/Verification/Routes/codex-stage4-transitionf-load-repeat-1796699856/player.log#L76),
[завершение за один запуск](../Builds/Verification/Routes/codex-stage4-adv7-return-transition-repeat-1796699833/player.log#L638).

`CutScene11` и `12080TransitionF.int` отмечены как `PAIRED` на сборке
`03:00:02 +01:00`. Сводка по 167 журналам содержит 35 сценариев с двумя
завершениями на одной сборке. Все 45 журналов, на которые ссылается сводка,
доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Подход к уроку Spongify, 2026-12-08

| Участок | Статус | Проверка на сборке `03:00:02 +01:00` |
|---|---|---|
| Приглашение на урок и Большая лестница | Пройдено пешком | `13020GoToSponge.int` дважды автоматически завершился после входа в `Entryhall_hub`. Из слота после сцены игрок пешком дошёл до двери Большой лестницы. Игра сохранила `Grandstaircase_hub GState130`. [Приглашение](../Builds/Verification/Routes/codex-stage4-adv7-return-transition-repeat-1796699833/player.log#L653), [переход к лестнице](../Builds/Verification/Routes/codex-stage4-spongify-entry-grand-walk-1796699972/player.log#L654). |
| Пеший подъём к классу | Открыт | Прямая навигация от места появления на лестнице к классу вернула `PathPartial`; прогон остановился по лимиту времени. [Попытка подъёма](../Builds/Verification/Routes/codex-stage4-spongify-classroom-walk-1796699996/player.log#L936). |
| `13040SpongeIntro.int` и урок | Запущены из контрольной позиции | Из тестовой позиции у класса игрок пешком вошёл в триггер. В первом прогоне вступление завершилось, начался урок, и после попыток без нажатия стрелок игра зафиксировала `0/9`, выученное заклинание 21 и запуск `13060SpongeEnd.int`. Лимит первого прогона истёк до конца этой сцены. [Вступление и урок](../Builds/Verification/Routes/codex-stage4-spongify-intro-control-1796700023/player.log#L940). |
| `13060SpongeEnd.int` и вход в `Ch4Spongify` | Одно завершение без ввода на уроке | В повторе с контрольной позиции и скоростью 3 вступление завершилось. Игра снова зафиксировала `0/9`, выдала Spongify и запустила `13060SpongeEnd.int`. Сцена завершилась в `GState140`, игра перешла в `Ch4Spongify` и сохранила 41 HP и заклинание 21. Вступление самого испытания `Ch4SpongifyIntro.int` оставалось активным при сохранении. [Журнал прохождения](../Builds/Verification/Routes/codex-stage4-spongify-lesson-fallback-1796700135/player.log#L949), [конечный слот](../Builds/Verification/Routes/codex-stage4-spongify-lesson-fallback-1796700135/campaign-slot-6.json). |

Сводка по 171 журналу содержит 36 сценариев с двумя завершениями на одной
сборке. `13040SpongeIntro.int` отмечен как `PAIRED`, у `13060SpongeEnd.int`
одно завершение и один незавершённый старт. Все 49 журналов, на которые
ссылается сводка, доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Повтор Spongify до GState140, 2026-12-08

Из независимого слота после загрузки `Transition` игрок снова прошёл пешком
из `Entryhall_hub` в `Grandstaircase_hub`. После установки на той же
контрольной позиции у класса игрок пешком вошёл в триггер. Прогон шёл со
скоростью 3. Урок при результате `0/9` штатно выдал заклинание 21.
`13060SpongeEnd.int` завершился в `GState140`, затем завершилось
`Ch4SpongifyIntro.int`. Итоговый слот содержит `Ch4Spongify GState140`,
Spongify, 41 HP и позицию `(0.02, -5.44, -52.04)`. [Повтор всего перехода](../Builds/Verification/Routes/codex-stage4-spongify-lesson-fallback-repeat-1796700291/player.log#L699),
[конец вступления в испытание](../Builds/Verification/Routes/codex-stage4-spongify-lesson-fallback-repeat-1796700291/player.log#L2011).

В двух проверенных слотах сохранены `GState140` и заклинание 21.
`13060SpongeEnd.int` отмечен как `PAIRED` на фиксированной сборке
`03:00:02 +01:00`. Отдельно остаются открыты пеший подъём к классу и
прохождение урока с вводом стрелок. Сквозные маршруты `Adv6Goyle` и
`Adv7SlythComRoom` также остаются открытыми. Из 440 сценариев в сводке
по 172 журналам у 40 есть два завершения на одной сборке. Все 50
журналов, на которые ссылается сводка, доступны.
[Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Сцена в спальне и ветка Снейпа Adv7SlythComRoom, 2026-12-08

| Сцена | Статус | Проверка |
|---|---|---|
| `12060GirlsKickOutGoyle.int` | Два завершения на текущей сборке `03:01:49 +01:00` | Из слотов после разговора с Драко, пока активен облик Гойла, герой занял тестовую позицию в области `CutScene9`. Сцена один раз запускалась и завершалась в каждом прогоне, сохраняя `GState130`. На сборке `03:00:02 +01:00` подход с удержанием движения повторно заводил героя в область и дал 11 завершений в одном журнале. После возвращения облика Гарри та же тестовая позиция сцену не запускала. [Первый текущий прогон](../Builds/Verification/Routes/codex-stage4-adv7-current-girls-1796700611/player.log#L434), [повтор](../Builds/Verification/Routes/codex-stage4-adv7-current-girls-repeat-1796700644/player.log#L434), [повторные входы](../Builds/Verification/Routes/codex-stage4-adv7-girls-dorm-control-1796700482/player.log#L445). |
| `12060SnapeCaughtYou.int` и `PotterAsGoyle ResetLevel` | Два завершения на текущей сборке `03:01:49 +01:00` | В каждом прогоне тестовый драйвер вызывал `CallSnape`. Журнал подтвердил `ResetLevel acknowledged for PotterAsGoyle`, затем сцена дошла до `finish`. Игра сохранила Гарри в `GState130` у `(-243.91, -7.47, -33.77)`. Это проверка обработки команды и завершения сцены. Запуск при обнаружении героя Снейпом остаётся открытым. [Первый текущий прогон](../Builds/Verification/Routes/codex-stage4-adv7-current-snape-1796700611/player.log#L586), [повтор](../Builds/Verification/Routes/codex-stage4-adv7-current-snape-repeat-1796700644/player.log#L598). |

Сводка по 181 журналу содержит 42 сценария с двумя завершениями на одной
сборке. Ссылки на обе сцены ведут к журналам сборки `03:01:49 +01:00`.
Все 54 журнала, на которые ссылается сводка, доступны.
[Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Пеший вход в спальни Adv7SlythComRoom, 2026-12-08

На сборке `03:00:02 +01:00` навигация нашла проход вокруг стены у
x=-245. От `(-245.00, -7.39, -21.24)` игрок сначала отошёл к x=-242.48,
затем обошёл стену через z=-25.62 и дошёл до `(-256.87, -7.39, -33.57)`.
Оттуда прямой поворот к сцене Драко вернул `PathPartial`. После подхода
вдоль коридора через `(-257.05, -7.39, -33.66)` и
`(-265.31, -10.64, -28.72)` игрок пешком спустился в спальни и сохранился
у `(-268.69, -10.64, -23.62)`. [Обход стены](../Builds/Verification/Routes/codex-stage4-adv7-dorm-entrance-nav-1796700716/player.log#L434),
[спуск в спальни](../Builds/Verification/Routes/codex-stage4-adv7-draco-backtoharry-walk-1796700737/player.log#L921).

Из этого слота игрок пешком прошёл по внутреннему коридору через
`(-273.36, -10.64, -27.40)`, `(-274.56, -10.64, -7.20)` и
`(-264.03, -10.64, -4.46)`. При подходе сработала
`12060DracoNotHeir.int`. После её завершения игрок пешком подошёл к
выходу из спальни, запустил `12060GoyleBackToHarry.int` и сохранился в
`(-248.71, -7.39, -33.75)` с обликом Гарри, `GState130` и 41 HP.
Вход в спальни и подходы к обеим сценам пройдены без тестового переноса.
Обе сцены проверены за один запуск после загрузки слота в спальне,
со скоростью 3. [Подход и разговор с Драко](../Builds/Verification/Routes/codex-stage4-adv7-draco-dorm-route-1796700795/player.log#L480),
[возвращение облика Гарри](../Builds/Verification/Routes/codex-stage4-adv7-draco-dorm-route-1796700795/player.log#L2021).

`12060DracoNotHeir.int` и `12060GoyleBackToHarry.int` теперь имеют статус
`PAIRED` на сборке `03:00:02 +01:00`. У 44 сценариев в сводке по 184
журналам есть два завершения на одной сборке. Все 55 журналов, на которые
ссылается сводка, доступны. [Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

## Главные ворота сарая и подход к Гойлу, 2026-12-08

Оба прогона выполнены на изолированной копии сборки `03:01:49 +01:00`.

| Участок | Статус | Проверка |
|---|---|---|
| Главные ворота сарая | `ONE-RUN` | Из слота следующего двора `GState115` игрок был перенесён на контрольную позицию перед воротами. Заклинание попало в `Padlock1`, створки `Mover15` и `Mover16` достигли ключа 1, `Adv6Goyle.unr.CutScene0` завершилась. [Попадание](../Builds/Verification/Routes/codex-stage4-adv6-main-barn-doors-1796700958/player.log#L603), [завершение](../Builds/Verification/Routes/codex-stage4-adv6-main-barn-doors-1796700958/player.log#L744). |
| Проход от сарая к Гойлу | Частично пройден | Из слота перед открытыми воротами игрок прошёл пешком по центру сарая до `(-123.23, -2.10, -13.56)`. `PickBitOfGoyle` не завершился и переход в `Grandstaircase_hub` не состоялся. Проверки этих двух событий не выполнены. [Журнал](../Builds/Verification/Routes/codex-stage4-adv6-barn-to-goyle-walk-1796700983/player.log#L1137), [проверки](../Builds/Verification/Routes/codex-stage4-adv6-barn-to-goyle-walk-1796700983/missing-assertions.txt). |

Открыты связка от двора до сарая, маршрут через крышу, подбор ингредиента
и повторное завершение `CutScene0`. Сводка по 186 журналам содержит 44
статуса `PAIRED` и 7 `ONE-RUN`. Все 56 журналов из сводки доступны.
[Инвентарь](../Builds/Verification/SceneRunCoverage.csv).

Восстановлены слоты `stage4-adv6-A` и `stage4-adv6-B` из временных
профилей старых прогонов. У обоих `mapPath` указывает на
`Grandstaircase_hub.unr`, `previousLevel` — `Adv6Goyle`, состояние —
`GState115`, здоровье — 88. Слоты побайтно совпадают. Они подтверждают
достигнутую точку сохранения. Подбор ингредиента, состав маршрута и два
завершения на одной сборке по этим файлам проверить нельзя.
[Слот A](../Builds/Verification/RecoveredRouteEvidence/stage4-adv6-A/campaign-slot-6.json),
[слот B](../Builds/Verification/RecoveredRouteEvidence/stage4-adv6-B/campaign-slot-6.json).

## Сводка по сборке 03:01:49, 2026-12-08

Из 186 доступных журналов 20 относятся к опубликованной сборке
`2026-12-08 03:01:49 +01:00`. На ней `12060GirlsKickOutGoyle.int` и
`12060SnapeCaughtYou.int` имеют `PAIRED`, а `Adv6Goyle.unr.CutScene0` —
`ONE-RUN`. Для `13060SpongeEnd.int` в этих журналах нет запуска.
Пара завершений `Ch4SpongifyIntro.int` относится ко вступлению в испытание.
В общей сводке остаются пары с предыдущих сборок. Фильтр `--build`
в обоих генераторах инвентаря ограничивает подсчёт точной меткой из журнала.
[Сводка по сборке](../Builds/Verification/SceneRunCoverage-20261208-030149.csv),
[сводка по всем сборкам](../Builds/Verification/SceneRunCoverage.csv).

Проверка материалов этапа: все 76 восстановленных PNG читаются и имеют
размер 960 × 540. В каталогах A и B попарно совпадает содержимое трёх
кадров: `c4-adv6-goyle.png`, `c4-adv7-start.png`, `c4-spong-intro.png`.
Всего 73 различных изображения. Для `GirlsKickOutGoyle` и `SnapeCaughtYou`
на текущей сборке в каждой паре журналов различается номер кадра завершения.
В обоих журналах ветки Снейпа зарегистрировано
`ResetLevel acknowledged for PotterAsGoyle`.

## Сверка переходов по журналам и слотам, 2026-12-08

Для каждого перехода проверены метка сборки, завершение сцены, контрольная
точка и конечный слот из того же запуска. Состояние сохранения читается из
`currentState`. Поле `state` хранит состояние на входе на карту. Для
превращения в Гойла различие `GState115` / `GState120` подтверждено
[повторной загрузкой](../Builds/Verification/Routes/codex-stage4-adv6-exit-trans120-reload-1796697614/player.log#L925).

| Переход | Подтверждения на `03:00:02 +01:00` | Условия и пробелы |
|---|---|---|
| `Entryhall_hub` → `Adv6Goyle`, `GState115` | 2 | Оба прохода пешком из сохранения в холле. |
| `Adv6Goyle` → `Grandstaircase_hub`, `GState115` | 0 | Конечная точка есть в старых слотах без журналов. В доступных журналах отсутствует подтверждение подбора ингредиента и выхода за один запуск. |
| `Grandstaircase_hub`, превращение в Гойла, `GState120` | 2 | Оба запуска с контрольной позицией. В обоих слотах `currentState=GState120` и `skGoyleMesh`. |
| `Entryhall_hub` → `Adv7SlythComRoom`, `GState130` | 2 | Оба запуска с контрольной позицией. |
| Возврат облика Гарри в `Adv7SlythComRoom`, `GState130` | 2 | Пеший подход в обоих запусках. Полный маршрут по карте этими запусками не подтверждён. |
| `Transition` → `Entryhall_hub`, `GState130` | 2 | Один запуск дошёл из `Adv7SlythComRoom`, второй начался из сохранения в `Transition`. |
| `13060SpongeEnd` → `Ch4Spongify`, `GState140` | 2 | Оба запуска с контрольной позицией у класса и результатом урока `0/9`. |

Проверки на сборке `03:01:49 +01:00` приведены ниже, начиная с входа в
`Adv6Goyle`. [Сводка по всем сборкам](../Builds/Verification/SceneRunCoverage.csv),
[сводка по сборке](../Builds/Verification/SceneRunCoverage-20261208-030149.csv).

Для 119 прогонов этапа восстановлен `route.input` рядом с `player.log`.
У 93 файлов все команды записаны в журнале. У остальных 26 журнал
подтверждает выполненную начальную часть команд. Четыре файла без журнала
и один файл с расхождением последовательности оставлены во временном
каталоге. Для следующих запусков раннер сохраняет отдельно исходный слот
и исходный список команд. [Команды прогона ворот](../Builds/Verification/Routes/codex-stage4-adv6-main-barn-doors-1796700958/route.input),
[раннер](../tools/run_route.py).

Опубликованная сборка `03:01:49 +01:00` и изолированная копия,
использованная для текущих проверок этапа, сверены по полному списку файлов
и SHA-256. Совпали все 138 файлов, включая `Campaign.exe`, `UnityPlayer.dll`,
`Assembly-CSharp.dll` и `build-time.txt`.

Для повторной проверки входа в `Adv6Goyle` доступны два разных исходных
слота `Entryhall_hub GState110` с 76 HP. В обоих прежних прогонах журнал
точно соответствует всем десяти командам сохранившегося файла.
[Исходный слот A](../Builds/Verification/Routes/codex-stage4-grandstaircase-goyle-trace-1796695708/campaign-slot-6.json),
[исходный слот B](../Builds/Verification/Routes/codex-stage4-grandstaircase-goyle-repeat-1796696937/campaign-slot-6.json),
[команды](../Builds/Verification/Routes/codex-stage4-entry110-walk-1796695851/route.input).

## Вход в Adv6Goyle на сборке 03:01:49, 2026-12-08

Оба прогона из этих двух слотов завершили `11060GoyleFound.int` и
`Entryhall_hub.unr.CutScene48`. Игрок дошёл до входа пешком. В обоих
журналах есть `Campaign checkpoint Adv6Goyle.unr GState115`, а конечные
слоты подтверждают `Adv6Goyle.unr` и `currentState=GState115`. Все проверки
раннера прошли. Сцены получили `PAIRED` на этой сборке.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-adv6-entry-1-1796702912/player.log#L676),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-adv6-entry-2-1796702942/player.log#L676).

## Сарай и выход из Adv6Goyle на сборке 03:01:49, 2026-12-08

В двух прогонах из разных слотов следующего двора игрок начинал с
контрольной позиции перед сараем. Попадание в `Padlock1` открыло ворота,
и `Adv6Goyle.unr.CutScene0` завершилась. Затем игрок прошёл через сарай,
прыгнул вперёд от `(-123.23, -2.10, -11.7)` и запустил подбор ингредиента.
В обоих журналах есть `Harry finished PickBitOfGoyle`. В обоих конечных
слотах `Grandstaircase_hub.unr`, `previousLevel=Adv6Goyle`, `GState115` и
11 HP. Все проверки раннера прошли. `CutScene0` получила `PAIRED` на
`03:01:49 +01:00`. Дорога от двора до сарая и маршрут через крышу открыты.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-adv6-barn-jump-1796703014/player.log#L830),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-adv6-barn-jump-1796703046/player.log#L830).

## Люк, тюк и подъёмный мост Adv6Goyle, 2026-12-08

На сборке `03:01:49 +01:00` для каждого объекта получено по два успешных
контрольных прогона. В отдельной серии проверены объекты по одному, затем
все три проверены за один запуск из другого слота двора. Успешные
попадания выполнены прицельным заклинанием после переноса игрока.

| Объект | Что подтверждено | Журналы |
|---|---|---|
| Люк | Попадание по `Padlock0` из `(-128.40, 17.05, 7.55)` перевело `Mover11` (`BarnHatch`) на ключ 1. | [Первый](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-probe-1796703139/player.log#L603), [повтор](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-hay-bridge-repeat-1796703257/player.log#L607). |
| Тюк сена | `DiffindoRope0` срезан из `(-135.90, 12.71, 5.80)`. `Mover13` (`Haybail`) опустился до y=0.81 на ключе 1. | [Первый](../Builds/Verification/Routes/codex-stage4-current-adv6-hay-control-1796703223/player.log#L596), [повтор](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-hay-bridge-repeat-1796703257/player.log#L629). |
| Подъёмный мост | `DiffindoRope2` срезан из `(-149.15, 2.37, 52.35)`. `Mover32` (`Drawbridge`) достиг ключа 1. | [Первый](../Builds/Verification/Routes/codex-stage4-current-adv6-drawbridge-control-1796703236/player.log#L619), [повтор](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-hay-bridge-repeat-1796703257/player.log#L647). |

Связка через люк остаётся открытой. Прямой подход остановился у
`(-128.57, 17.30, 7.55)`. С другой стороны игрок дошёл до
`(-133.45, 17.39, 9.60)`, но прыжок оказался заблокирован, а обход
остановился у `(-133.54, 17.32, 9.74)`. Ходьба с позиции броска к центру
открытого моста также не сдвинула игрока. [Прямой подход](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-hay-1796703169/player.log#L706),
[прыжок](../Builds/Verification/Routes/codex-stage4-current-adv6-hatch-lip-jump-1796703207/player.log#L673),
[обход](../Builds/Verification/Routes/codex-stage4-current-adv6-hatch-around-1796703273/player.log#L702),
[подход к мосту](../Builds/Verification/Routes/codex-stage4-current-adv6-roof-hay-bridge-repeat-1796703257/player.log#L689).

## Проход по двору у моста и стена Lumos, 2026-12-08

На сборке `03:01:49 +01:00` навигация от сохранений у люка и у моста
вернула `PathPartial`. Оба прогона дошли до лимита времени.
[Люк](../Builds/Verification/Routes/codex-stage4-current-adv6-hatch-nav-1796703338/player.log#L594),
[мост](../Builds/Verification/Routes/codex-stage4-current-adv6-open-bridge-nav-1796703389/player.log#L587).
Сделаны кадры текущей сборки в оконном запуске после загрузки слота с
открытыми механизмами. [Люк](../Builds/Verification/Routes/codex-stage4-current-adv6-window-captures-1796703461/hatch-roof-lip.png),
[площадка у моста](../Builds/Verification/Routes/codex-stage4-current-adv6-window-captures-1796703461/bridge-from-ramp.png).

С нижней контрольной позиции игрок прошёл по полу от x=-147.1 до
x=-136.9 вдоль z=47.1. Повтор с закрытым мостом достиг той же точки.
Слоты подтверждают разные положения `Mover32` (ключи 1 и 0).
[Открытый мост](../Builds/Verification/Routes/codex-stage4-current-adv6-open-bridge-east-1796703512/player.log#L682),
[закрытый мост](../Builds/Verification/Routes/codex-stage4-current-adv6-closed-bridge-floor-control-1796703535/player.log#L721).
Оттуда игрок пешком дошёл до `(-116.82, -2.10, 47.16)`, затем до
`(-116.99, -2.10, 28.15)` в сторону сарая. Поворот к главным воротам
ограничила стена около x=-117. [Проход по двору](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-floor-1796703562/player.log#L648),
[подход со стороны двора](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-to-doors-1796703579/player.log#L686).

Из двух сохранений у стены игрок прицелился в `gargoyle6`. Механизм
`Mover33` (`BarnyardLumosWall`) оба раза достиг ключа 1. Во втором прогоне
игрок пешком прошёл вдоль коридора за плоскость стены по z=47.55 и
дошёл до z=50.34. Поворот к воротам и проход по настилу моста остаются
открытыми. [Первый запуск](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-lumos-wall-1796703622/player.log#L610),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-lumos-wall-repeat-1796703648/player.log#L610).

## Лестницы Lumos и обход у сарая, 2026-12-08

На сборке `03:01:49 +01:00` попадания по `gargoyle8` и `gargoyle9`
завершили `Adv6Goyle.unr.CutScene3` и `Adv6Goyle.unr.CutScene4` в двух
прогонах из разных слотов двора. Позиции у каждой горгульи заданы
тестовым переносом. Обе сцены получили `PAIRED`.
[Первый журнал](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-1796703765/player.log#L652),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-repeat-1796703791/player.log#L597),
[кадр `CutScene3`](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-repeat-1796703791/lumos-stairs-1.png),
[кадр `CutScene4`](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-repeat-1796703791/lumos-stairs-2.png).

Из первой позиции у `gargoyle8` попытка продолжить пешком привела к
падению и возврату на контрольную точку. Со второй позиции удалось
закончить `CutScene3` на устойчивой верхней площадке у
`(-67.20, 30.38, -65.03)`. Игрок прошёл пешком до
`(-61.79, 30.41, -72.36)`, затем по площадке через
`(-52.92, 30.41, -69.40)` до `(-50.61, 29.59, -60.32)`. Нижняя горгулья
с верхней площадки пока недоступна прицелом.
[Падение](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-contiguous-1796703821/player.log#L682),
[верхняя площадка](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-landing-1796703843/player.log#L659),
[поворот](../Builds/Verification/Routes/codex-stage4-current-adv6-lumos-stairs-upper-corner-1796703883/player.log#L686).

У сарая южный обход по низу упёрся в угол `(-117.01, -2.10, 23.61)`.
Прыжок у z=28.97 остановила геометрия карты. Поворот к главным воротам
остаётся открытым. [Кадр стены](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-south-1796703710/fence-at-z29.png),
[журнал прыжка](../Builds/Verification/Routes/codex-stage4-current-adv6-barnyard-wall-jump-1796703736/player.log#L679).

## Спуск от первой горгульи и библиотека, 2026-12-08

На сборке `03:01:49 +01:00` найден пеший проход от верхней площадки
после `CutScene3` до двери `LeverRoomAlohomoraSecret`. В одном оконном
прогоне игрок после контрольного старта у `gargoyle8` завершил сцену,
спустился с y=30.38 до y=25.12, попал по `Padlock5` со ступени
`(-45.37, 25.12, -54.93)` и прошёл за `Mover42` до
`(-39.20, 23.91, -55.28)`. После старта переносов и прямых событий не было.
Открытие двери также подтверждено в отдельном прогоне из слота на лестнице.
[Непрерывный прогон](../Builds/Verification/Routes/codex-stage4-current-adv6-spiral-contiguous-door-1796704116/player.log#L669),
[кадр открытой двери](../Builds/Verification/Routes/codex-stage4-current-adv6-spiral-contiguous-door-1796704116/lever-door-open.png),
[отдельный проход](../Builds/Verification/Routes/codex-stage4-current-adv6-spiral-lever-door-upper-1796704081/player.log#L618).

От двери игрок прошёл пешком в библиотеку и приблизился к `(-39.82,
23.91, -42.27)`. `LibraryTrapDoor` и `LibraryBacktrackBlocker` достигли
ключа 1. Люк опустил игрока до y=17.40. На нижнем уровне `firecrabLarge0`
атакует через решётку. Остановка для съёмки привела к гибели в первом
прогоне нижнего коридора. [Спуск](../Builds/Verification/Routes/codex-stage4-current-adv6-library-trapdoor-1796704195/player.log#L673),
[кадр решётки](../Builds/Verification/Routes/codex-stage4-current-adv6-library-lower-1796704222/library-lower-north.png),
[журнал урона](../Builds/Verification/Routes/codex-stage4-current-adv6-library-lower-1796704222/player.log#L576).

В следующих прогонах игрок попаданиями сначала оглушил краба, затем
сдвинул его к `Trigger13` и `Trigger10`. На повторе из слота со сдвинутым
крабом `Mover29` (`SmallFireCrabDoor4`) дошёл до ключа 1, `Mover31`
вернулся на ключ 0, а игрок сохранился наверху у `(-39.82, 23.86, -40.24)`.
Связка от библиотеки до `gargoyle9` остаётся открытой.
[Сдвиг краба](../Builds/Verification/Routes/codex-stage4-current-adv6-library-firecrab-1796704261/player.log#L623),
[дверь и подъём](../Builds/Verification/Routes/codex-stage4-current-adv6-library-crab-full-1796704299/player.log#L592).

После подъёма с верхней стороны библиотеки игрок дошёл до книжного шкафа
у z=-39.48. Поворот через восточную стену остановился у x=-37.00. Обратный
проход по коридору доступен до `(-39.80, 23.91, -46.10)`. Выход к лестнице
нижней горгульи по этому пути пока не найден. [Журнал](../Builds/Verification/Routes/codex-stage4-current-adv6-library-after-lift-views-1796704415/player.log#L585),
[кадр шкафа](../Builds/Verification/Routes/codex-stage4-current-adv6-library-after-lift-views-1796704415/library-upper-blocker-center.png).

## Пеший подход к превращению в Гойла, 2026-12-08

На сборке `03:01:49 +01:00` два прогона из разных сохранений после выхода
из сарая прошли до `GState120`. После стартовой сцены Большой лестницы
игрок пешком дошёл от `(-151.88, 30.33, -12.80)` до
`(-194.38, 30.41, 40.20)` и вошёл в триггер `12020Trans2Goyle.int`.
Тестовых переносов и прямых событий в прогонах не было. Оба конечных
слота содержат `currentState=GState120`, `playerMesh=skGoyleMesh` и флаг
цели `PC_AsG_GoToDung_03`. `12020Trans2Goyle.int` получила `PAIRED`.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-g120-walk-1796704462/player.log#L929),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-g120-walk-repeat-1796704515/player.log#L932),
[кадр после превращения](../Builds/Verification/Routes/codex-stage4-current-g120-walk-repeat-1796704515/goyle-transformed.png).

## Спуск с Большой лестницы в холл на GState120, 2026-12-08

На сборке `03:01:49 +01:00` найден проход от верхней площадки после
превращения до двери холла. Игрок вернулся пешком к площадке
`(-152.00, 30.41, -12.79)`, спустился через правый край до y=10.90 без
урона, затем поднялся от нижнего коридора к двери на y=17.40. От двери
пешком прошёл на `Trigger1`. `Mover5` открылся, игра сохранилась в
`Entryhall_hub` на `GState120` с `skGoyleMesh` и 41 HP.

Первый проход собран из сохранений на маршруте. Во втором запуске из
другого слота после превращения весь маршрут пройден подряд. Тестовых
переносов и прямых событий не было в обоих проходах.
[Нижний подъём](../Builds/Verification/Routes/codex-stage4-current-g120-lower-nav-1796704735/player.log#L938),
[первый выход](../Builds/Verification/Routes/codex-stage4-current-g120-entryhall-exit-1796704762/player.log),
[сквозной прогон](../Builds/Verification/Routes/codex-stage4-current-g120-entryhall-contiguous-1796704780/player.log),
[кадр верхней площадки](../Builds/Verification/Routes/codex-stage4-current-g120-return-upper-1796704645/upper-landing.png).

## Пеший вход из холла в Adv7SlythComRoom, 2026-12-08

На сборке `03:01:49 +01:00` два прогона из разных сохранений после выхода
с Большой лестницы прошли из `Entryhall_hub` до `Adv7SlythComRoom`.
От `(-82.70, 9.27, -17.68)` игрок спустился пешком к
`(-74.20, -15.11, -64.20)`, затем продолжил к дверному триггеру.
Остановка у x=-76.70 в разведочном прогоне не запускала сцену. Полный
пеший подход завершил `Entryhall_hub.unr.CutScene49` в обоих прогонах.
Слоты подтвердили `Adv7SlythComRoom`, `GState130`, `skGoyleMesh` и 41 HP.
Тестовых переносов и прямых событий в этих прогонах не было.
`CutScene49` получила `PAIRED` на текущей сборке.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-complete-1796704886/player.log#L728),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-repeat-1796704933/player.log#L737),
[кадр подхода](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-repeat-1796704933/slytherin-entrance.png),
[кадр после входа](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-repeat-1796704933/slytherin-arrival.png).

## Поворотная комната Adv7 и SavePoint0, 2026-12-08

На сборке `03:01:49 +01:00` два прогона из новых сохранений у входа
прошли пешком через первую решётку к нажимной плите. Оба завершили
`Adv7SlythComRoom.unr.CutScene15`. После поворота комната стояла на ключе 1.
Попытки пройти вдоль стены на z=-1.68, z=0.81 и z=2.87 упёрлись в
геометрию около x=-60.09. [Первый прогон](../Builds/Verification/Routes/codex-stage4-current-adv7-turning-room-probe-1796705061/player.log#L450),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-book-1796705245/player.log#L447),
[кадр стены](../Builds/Verification/Routes/codex-stage4-current-adv7-turning-room-probe-1796705061/turning-room-center.png).

Через боковую арку у x=-50.40 игрок пешком вошёл в зал со статуями и
прошёл до `(-50.40, -1.29, 25.47)`. Прицел определил `spellTrigger31`,
но журналы не подтвердили попадание снаряда, а `Mover38` остался на ключе 0.
Боковой зал пока не связан с проходом к мосту. [Арка](../Builds/Verification/Routes/codex-stage4-current-adv7-turning-room-opening-1796705119/turning-room-positive-z.png),
[проверка переключателя](../Builds/Verification/Routes/codex-stage4-current-adv7-smarmy-riser-close-1796705200/player.log#L452).

В двух отдельных прогонах после контрольной позиции за стеной
`(-62.25, 1.50, 0.81)` игрок пешком запустил `12060Adv7BridgeFallCut.int`.
Сцена завершилась, затем игрок дошёл до `SavePoint0`. В обоих случаях
книга сработала автоматически, а конечный слот сохранил `Adv7SlythComRoom`,
`GState130`, `skGoyleMesh` и 41 HP. `CutScene15` и `12060Adv7BridgeFallCut.int`
получили `PAIRED` на этой сборке. [Первый подход к книге](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-book-1796705245/player.log#L508),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-book-repeat-1796705283/player.log#L635),
[кадр книги](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-book-1796705245/bridge-savepoint.png).

## Пересадка между платформами и верхний проход Adv7, 2026-12-08

На сборке `03:01:49 +01:00` два прогона из разных сохранений после
`SavePoint0` дошли пешком до `spellTrigger25`. После попадания заклинанием
`Mover2` достиг ключа 2, обе платформы начали движение, `CutScene7`
завершилась. [Первый журнал](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-switch-1796705367/player.log#L479),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-switch-repeat-1796705649/player.log#L503).

Из слота у края игрок запрыгнул на `LoopMover0`. Затем из сохранения
на первой платформе прыгнул на `LoopMover1` и сразу шагнул к центру
второй площадки. После повторной загрузки она несла игрока без ввода:
y изменялась от 7.36 до -1.08 и при подъёме снова достигла 8.19.
В верхней точке игрок прыгнул вперёд вдоль z, приземлился у
`(-89.50, 8.87, -11.53)` и дошёл до `(-90.59, 8.87, -10.21)` с 41 HP.
Маршрут подтверждён по последовательным сохранениям, без переносов.
[Посадка на первую платформу](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-board-1796705397/player.log#L482),
[пересадка](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-transfer-centered-1796705471/player.log#L501),
[поездка](../Builds/Verification/Routes/codex-stage4-current-adv7-platform1-ride-1796705494/player.log#L422),
[верхний проход](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-upper-forward-1796705582/player.log#L439),
[кадр верхней точки](../Builds/Verification/Routes/codex-stage4-current-adv7-platform1-upper-view-1796705520/platform1-high.png).

Пеший подход по верхнему проходу довёл игрока до `(-97.87, 8.87, -0.04)`
и сохранения у переключателя эктоплазмы. Из этого слота оба запуска
дошли до z≈1.2 и попали в `spellTrigger19`. `Mover55` достиг ключа 1,
сцена `12060Adv7EctoStreamCut.int` завершилась. При попытке подойти к
переключателю из верхнего коридора за один запуск игрок погиб от урона
эктоплазмы. `CutScene7` и `12060Adv7EctoStreamCut.int` получили `PAIRED`.
[Подход](../Builds/Verification/Routes/codex-stage4-current-adv7-upper-ecto-walk-1796705604/player.log#L523),
[переключатель](../Builds/Verification/Routes/codex-stage4-current-adv7-upper-ecto-offset-1796705636/player.log#L423),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-upper-ecto-offset-repeat-1796705685/player.log#L423).

## Люмос, спуск через люк и дальний берег Adv7, 2026-12-08

В двух прогонах на сборке `03:01:49 +01:00` игрок вышел пешком от
переключателя эктоплазмы к `gargoyle4` и завершил `CutScene6`. После
Люмоса подход к `LumosTrigger4` перевёл `Mover22` (`TrapDoorFromSlim`)
на ключ 1. При прямой ходьбе через люк игрок получил четыре попадания
по 12 HP и погиб. Прыжок из `(-86.09, 8.87, 0.82)` по диагонали к
`(-76.00, -1.29, -0.55)` позволил приземлиться у `SavePoint0` с 41 HP.
В повторе весь путь от переключателя через Люмос и люк пройден за один
запуск, без переноса и промежуточной загрузки. `CutScene6` получила `PAIRED`.
[Прямой спуск](../Builds/Verification/Routes/codex-stage4-current-adv7-trapdoor-walk-1796705813/player.log#L502),
[прыжок из слота перед люком](../Builds/Verification/Routes/codex-stage4-current-adv7-trapdoor-offset-jump-1796705838/player.log#L456),
[сквозной повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-lumos-through-hatch-1796705862/player.log#L443),
[кадр люка](../Builds/Verification/Routes/codex-stage4-current-adv7-lumos-through-hatch-1796705862/open-lumos-hatch.png).

Из двух сохранений после спуска игрок пешком дошёл до нажимной плиты
у `(-80.47, -1.29, 0.81)`. После отключения потока эктоплазмы плита
подняла `ElevatorMover0` до ключа 2. Игрок прошёл по горизонтальному
пролёту и прыгнул от `(-94.51, -1.29, 0.81)` к дальнему берегу со
смещением до z=1.27. Оба конечных слота содержат `(-101.60, -1.29, 1.27)`
с округлением, `GState130`, 41 HP и мост на ключе 2. Первый проход
использовал сохранение посередине пролёта, второй пройден подряд от
нижней площадки до дальнего берега. У игрока не было тестовых переносов.
[Первый прыжок](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-far-jump-1796705942/player.log#L430),
[сквозной переход](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-far-jump-repeat-1796705964/player.log#L425),
[кадр дальнего берега](../Builds/Verification/Routes/codex-stage4-current-adv7-bridge-far-jump-repeat-1796705964/far-bank.png).

## От дальнего берега до коридора спален, 2026-12-08

На сборке `03:01:49 +01:00` два прогона из разных слотов дальнего берега
дошли пешком от `(-101.60, -1.29, 1.27)` к `gargoyle6` у пандуса. После
Люмоса в обоих прогонах завершилась `CutScene8`, а по мере спуска
`Mover69` (`2ndSecret`), `Mover31` (`1stLumos`) и `Mover28` (`BlockBack5`)
достигли ключа 1. Оба прогона сохранились у `(-165.56, -7.39, -33.70)`
на `GState130` с 41 HP. `CutScene8` получила `PAIRED` на текущей сборке.
Тестовых переносов и прямых событий в этих прогонах не было.
[Первый проход](../Builds/Verification/Routes/codex-stage4-current-adv7-ramp-contiguous-1796706082/player.log#L463),
[повтор](../Builds/Verification/Routes/codex-stage4-current-adv7-ramp-repeat-1796706121/player.log),
[кадр за заслонками](../Builds/Verification/Routes/codex-stage4-current-adv7-ramp-contiguous-1796706082/after-lumos-gates.png).

## Спальни и возвращение облика Гарри, 2026-12-08

Два прогона на `03:01:49 +01:00` из отдельных слотов за `BlockBack5`
прошли пешком коридор, обход фонтана и поворот около x=-245. Игрок
спустился в спальни через `(-265.31, -10.64, -28.72)` и завершил
`12060DracoNotHeir.int`. На выходе завершилась
`12060GoyleBackToHarry.int`. Конечные слоты содержат `skharryMesh`,
`GState130` и 41 HP. Тестовых переносов, прямых событий и промежуточных
загрузок не было. Обе сцены получили `PAIRED` на текущей сборке.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-adv7-dorm-draco-1796706160/player.log#L615),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-adv7-dorm-draco-repeat-1796706273/player.log#L718),
[кадр спальни](../Builds/Verification/Routes/codex-stage4-current-adv7-dorm-draco-repeat-1796706273/draco-dormitory.png),
[кадр после превращения](../Builds/Verification/Routes/codex-stage4-current-adv7-dorm-draco-repeat-1796706273/harry-restored.png).

## Выход из Adv7 и приглашение на Spongify, 2026-12-08

Из обоих слотов после возвращения облика Гарри на `03:01:49 +01:00`
игрок пешком вернулся через коридор и вышел из `Adv7SlythComRoom`.
В обоих журналах есть `Transition GState130`, завершение
`12080TransitionF.int` и переход в `Entryhall_hub`. В холле автоматически
завершилась `13020GoToSponge.int`. Конечные слоты содержат `Entryhall_hub`,
`skharryMesh`, `GState130` и 41 HP. Сцены получили `PAIRED` на текущей
сборке. Переносов и прямых событий в прогонах не было.
[Журнал A](../Builds/Verification/Routes/codex-stage4-current-adv7-exit-transition-1796706392/player.log#L622),
[журнал B](../Builds/Verification/Routes/codex-stage4-current-adv7-exit-transition-repeat-1796706457/player.log#L617).

## Большая лестница и Spongify на сборке `03:01:49 +01:00`, 2026-12-08

| Проверка | Статус | Результат |
|---|---|---|
| `Entryhall_hub` → `Grandstaircase_hub` | Два пеших прохода | Из двух сохранений после выхода из Adv7 игрок дошёл до двери лестницы. В обоих прогонах игра сохранила `Grandstaircase_hub GState130` у `(-122.33, 17.40, -12.19)`. [Прогон A](../Builds/Verification/Routes/codex-stage4-current-sponge-entry-stairs-1796706583/player.log#L674), [прогон B](../Builds/Verification/Routes/codex-stage4-current-sponge-entry-stairs-repeat-1796706908/player.log#L674), [кадр](../Builds/Verification/Routes/codex-stage4-current-sponge-entry-stairs-repeat-1796706908/sponge-stair-arrival.png). |
| Пеший подъём к классу | Заблокирован на проверенном маршруте | На подходе к нижней площадке оба прогона запустили `Grandstaircase_hub.unr.CutScene29` и остановились на строке 22. Команда содержит `* anim=Wave`, а `StartPatrol` ожидает `anim=Wave *`. [Прогон A](../Builds/Verification/Routes/codex-stage4-current-sponge-entry-stairs-1796706583/player.log#L693), [прогон B](../Builds/Verification/Routes/codex-stage4-current-sponge-entry-stairs-repeat-1796706908/player.log#L696), [обработчик](../Unity/Assets/Scripts/Cutscenes/CutsceneLeadActor.cs#L69). |
| `13040SpongeIntro` → `13060SpongeEnd` → `Ch4SpongifyIntro` | Два завершения из контрольной позиции | В обоих прогонах игрок дошёл из холла до Большой лестницы, был перенесён к классу и пешком вошёл в триггер. Оба раза результат урока `0/9` выдал заклинание 21. Ввод стрелок остался непроверенным: во втором прогоне окно игры не получило фокус, проверка отправила 0 нажатий. Оба прогона завершили вступление в испытание и сохранили `Ch4Spongify GState140` с 41 HP и Spongify. [Прогон A](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-control-1796706675/player.log#L703), [прогон B](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-keyboard-1796706791/player.log#L703), [отчёт о вводе](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-keyboard-1796706791/keyboard-probe.txt), [кадр](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-keyboard-1796706791/spongify-challenge-start.png). |

В сводке по 119 журналам текущей сборки 37 сценариев имеют статус `PAIRED`.
У `13040SpongeIntro`, `13060SpongeEnd` и `Ch4SpongifyIntro` по два
завершения, у `CutScene29` — `NEVER-FINISHED`.
[Инвентарь текущей сборки](../Builds/Verification/SceneRunCoverage-20261208-030149.csv).

## Adv6Goyle, нижний проход библиотеки на `03:01:49 +01:00`, 2026-12-08

Из слота под библиотекой игрок пешком дошёл до z=-39.48, где упёрся
в преграду. Во втором прогоне попадания по крабу активировали `Trigger13`
и `Trigger10`. Подъёмник поднял игрока до y=23.91, и ходьба остановилась
на том же z=-39.48. [Подход снизу](../Builds/Verification/Routes/codex-stage4-current-adv6-library-lower-key0-walkthrough-1796707112/player.log#L578),
[срабатывание механизма](../Builds/Verification/Routes/codex-stage4-current-adv6-library-lower-door-walk-1796707024/player.log#L585).

В двух контрольных прогонах игрока ставили в одну нижнюю позицию
`(-39.82, 17.50, -36.80)` за первой преградой. При `Mover29` на ключе 0
игрок пересёк плоскость створки z=-33.32 и сохранился у z=-29.58. При
ключе 1 игрок остановился у z=-34.19, перед опущенной створкой. В третьем
контрольном прогоне на верхнем уровне игрок остановился перед книжным
шкафом у z=-34.60. Пешая связка до `gargoyle9` остаётся открытой.
[Ключ 0](../Builds/Verification/Routes/codex-stage4-current-adv6-library-crab-gate-key0-control-1796707095/player.log#L576),
[ключ 1](../Builds/Verification/Routes/codex-stage4-current-adv6-library-beyond-lift-control-1796707044/player.log#L576),
[кадр нижней створки](../Builds/Verification/Routes/codex-stage4-current-adv6-library-beyond-lift-control-1796707044/library-lower-corridor.png),
[кадр верхнего шкафа](../Builds/Verification/Routes/codex-stage4-current-adv6-library-above-crab-gate-control-1796707072/library-upper-gate-end.png).

## Приёмка этапа 4 по сборке `03:01:49 +01:00`, 2026-12-08

Сверены отметка сборки в журнале, итоговые события и конечные слоты. В таблице отдельно отмечены участки, подтверждённые от сохранения внутри маршрута.

| Пункт плана | Что подтверждено | Что остаётся открытым |
|---|---|---|
| Большая лестница `GState100` → холл `GState110` → вход в Adv6 | Два запуска из отдельных сохранений на Большой лестнице завершили `11040BitOfGoyle`, `11060GoyleFound` и `CutScene48`. После контрольного переноса к сцене игрок вошёл в её триггер пешком. После сцены оба прогона пешком дошли до `Adv6Goyle GState115`. Второй исходный слот получен отдельным пешим прогоном из комнаты наград через холл. [Исходный проход](../Builds/Verification/Routes/codex-stage4-current-g100-return-1796707320/player.log), [A](../Builds/Verification/Routes/codex-stage4-current-g100-to-adv6-1796707208/player.log), [B](../Builds/Verification/Routes/codex-stage4-current-g100-to-adv6-repeat-1796707387/player.log). | Пеший подъём от входа на лестницу до триггера `11040BitOfGoyle`. |
| Холл → `Adv6Goyle GState115` | Два пеших прохода от `Entryhall_hub GState110`. `11060GoyleFound` и `CutScene48` завершились в обоих. [A](../Builds/Verification/Routes/codex-stage4-current-adv6-entry-1-1796702912/player.log), [B](../Builds/Verification/Routes/codex-stage4-current-adv6-entry-2-1796702942/player.log). | Связка от входа через двор, крышу и библиотеку до выхода из `Adv6Goyle` за один запуск. |
| Сарай → `Grandstaircase_hub GState115` → превращение `GState120` | Два подбора ингредиента и выхода из карты после контрольного старта у сарая. Из обоих конечных слотов выполнен пеший подход к сцене превращения. [Выход A](../Builds/Verification/Routes/codex-stage4-current-adv6-barn-jump-1796703014/player.log), [выход B](../Builds/Verification/Routes/codex-stage4-current-adv6-barn-jump-1796703046/player.log), [превращение A](../Builds/Verification/Routes/codex-stage4-current-g120-walk-1796704462/player.log), [превращение B](../Builds/Verification/Routes/codex-stage4-current-g120-walk-repeat-1796704515/player.log). | Два сквозных прогона Adv6 с переходом к превращению по маршруту из двора. |
| Большая лестница → холл → `Adv7SlythComRoom GState130` | Два перехода в холл, один из них подтверждён последовательными сохранениями. Из двух слотов в холле выполнен пеший вход в Adv7. [Выход в холл](../Builds/Verification/Routes/codex-stage4-current-g120-entryhall-contiguous-1796704780/player.log), [Adv7 A](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-complete-1796704886/player.log), [Adv7 B](../Builds/Verification/Routes/codex-stage4-current-g130-entry-walk-repeat-1796704933/player.log). | Два непрерывных прогона внутри Adv7 от входа через платформы, эктоплазму и мост до спален и выхода. |
| `CutScene7` и `PotterAsGoyle ResetLevel` | Два завершения `CutScene7` после попадания по переключателю платформ. Два завершения ветки Снейпа после контрольного вызова `CallSnape` с подтверждением `ResetLevel`. [Платформы A](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-switch-1796705367/player.log), [платформы B](../Builds/Verification/Routes/codex-stage4-current-adv7-platform-switch-repeat-1796705649/player.log), [Снейп A](../Builds/Verification/Routes/codex-stage4-adv7-current-snape-1796700611/player.log), [Снейп B](../Builds/Verification/Routes/codex-stage4-adv7-current-snape-repeat-1796700644/player.log). | Срабатывание ветки Снейпа при обнаружении игрока. |
| Adv7 → `Transition` → `Entryhall_hub GState130` | Два пеших выхода из Adv7 из сохранений после восстановления облика Гарри, с завершением `12080TransitionF` и `13020GoToSponge`. [A](../Builds/Verification/Routes/codex-stage4-current-adv7-exit-transition-1796706392/player.log), [B](../Builds/Verification/Routes/codex-stage4-current-adv7-exit-transition-repeat-1796706457/player.log). | Включить этот участок в сквозную проверку Adv7. |
| Урок Spongify → `Ch4Spongify GState140` | Два завершения с контрольным стартом у класса и результатом `0/9`. Обе игры сохранили заклинание 21 и завершили вступление в испытание. [A](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-control-1796706675/player.log), [B](../Builds/Verification/Routes/codex-stage4-current-sponge-lesson-keyboard-1796706791/player.log). | Пеший подъём останавливается в `CutScene29`. Учебный ввод стрелок не подтверждён. |

## Первый пролёт Большой лестницы на `GState100`, 2026-12-08

На сборке `03:01:49 +01:00` два запуска из отдельных слотов у входа пешком дошли до первой поворотной лестницы. В обоих завершилась `Grandstaircase_hub.unr.CutScene48`. Игрок поднялся с y=17.40 до `(-131.85, 22.28, -28.50)`. Тестовых переносов и прямых событий не было. [Прогон A](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-lower-1796707518/player.log#L934), [прогон B](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-inner-repeat-1796707667/player.log#L934), [кадр пролёта](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-lower-1796707518/g100-stair-edge.png).

Дальнейший подход довёл игрока до y=22.68. При повороте к площадке на y≈23.91 два прохода закончились падением до y=10.90. Попытка прыжка вызвала повторные запуски `CutScene49` и дошла до лимита времени. Обход вдоль стены остановился у `(-130.25, 21.47, -31.68)`. Сход с первой лестницы и пеший подъём до `11040BitOfGoyle` остаются открытыми. [Подход](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-middle-1796707546/player.log#L926), [повтор падения](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-inner-repeat-1796707667/player.log#L947), [прыжок](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-nick-jump-1796707605/player.log#L926), [обход](../Builds/Verification/Routes/codex-stage4-current-g100-stairs-wall-side-1796707698/player.log#L926).

В инвентаре завершение `CutScene49` учитывается как завершение сцены диспетчера. Отдельно отмечено, что эти журналы не подтверждают выход на верхнюю площадку. Примечания по Spongify теперь зависят от фактически выбранной пары журналов.

## Большая лестница и `10030NickFrozen` с обновлённым QA-драйвером, 2026-12-08

На опубликованной сборке `03:01:49 +01:00` QA-драйвер приостанавливал команды движения при любом активном сценарии. В `HerbWalkQA` проверка теперь опирается на состояние компонента движения игрока. Это позволяет подавать ввод во время фоновых сценариев. При захвате игрока сценой движение по-прежнему ждёт возврата управления. [Условие в драйвере](../Unity/Assets/Scripts/Player/Verification/HerbWalkQA.cs#L61).

На отдельной проверочной Windows-сборке `06:30:03 +01:00` два запуска из разных сохранений использовали тот же файл маршрута, что и предыдущий прогон с неудачным сходом. Во время `CutScene48` при `scripts=1` позиции изменились с `(-132.02, 21.78, -25.02)` до `(-132.09, 22.55, -27.94)` и `(-132.09, 22.53, -27.97)`. Дальше пеший подход в обоих случаях запустил `10030NickFrozen.int`. В обоих журналах есть захват управления, завершение сцены и сохранение `Grandstaircase_hub GState100` у `(-164.62, 36.91, -61.01)`. Тестовых переносов и прямых событий в маршруте не было. [A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-stair-1796707811/player.log#L939), [B](../Builds/Verification/Routes/codex-stage4-qa-background-g100-stair-repeat-1796707852/player.log#L939).

После Ника прямой путь к лестнице вернул `PathPartial` и оставил игрока у двери. При проходе по промежуточным точкам игрок сместился вдоль двери до x=-165.48, но не ушёл дальше z=-61.00. Связка от сохранения после `10030NickFrozen` до `11040BitOfGoyle` остаётся открытой. Метка опубликованной Windows-сборки осталась `03:01:49 +01:00`. [Кадр после сцены](../Builds/Verification/Routes/codex-stage4-qa-background-g100-stair-1796707811/g100-inner-stair-turn.png), [прямой путь](../Builds/Verification/Routes/codex-stage4-qa-background-g100-nick-return-1796707892/player.log#L926), [проверка по точкам](../Builds/Verification/Routes/codex-stage4-qa-background-g100-nick-waypoints-1796707948/player.log#L924).

## Дверь после Ника и подход к Рону на `06:30:03 +01:00`, 2026-12-08

Движение от двери внутрь коридора за ней доступно. Игрок дошёл до `(-168.40, 36.91, -65.80)`, обошёл стену и вернулся к закрытой двери у `(-167.84, 36.91, -62.56)`. [Проход назад](../Builds/Verification/Routes/codex-stage4-qa-background-g100-nick-backward-1796708011/player.log#L924), [кадр двери с другой позиции](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-ring-1796708041/g100-ring-north.png).

В двух контрольных запусках ходьба в сторону лестницы останавливалась у z=-61.00. После прямого вызова `dragondis` игрок оба раза прошёл пешком до `(-165.44, 36.91, -54.08)`. В первом прогоне команда прицеливания в `spellTrigger2` не зарегистрировала попадание. Поэтому открытие двери действием игрока остаётся непроверенным. После двери оба маршрута продолжились пешком до коридора у `(-153, 36.91, -22.70)`, где по пути завершилась `RonLeadHarry.int`. [Контроль A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-door-control-1796708069/player.log#L925), [продолжение A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-to-stairs-1796708095/player.log#L936), [контроль и проход B](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-to-stairs-repeat-1796708142/player.log#L925), [открытая дверь](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-door-control-1796708069/g100-dragon-door-control-open.png).

Из двух новых слотов игрок пешком дошёл до начала лестницы и дважды завершил `RonLeadHarry2.int`. Попытка спуститься с края у z≈-30 закончилась падением ниже нужной площадки. С другой стороны игрок остановился у `(-151.72, 36.91, -19.97)`. Спуск на y=30.41 и дальнейший путь до `11040BitOfGoyle` остаются открытыми. [Спуск A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-stair-landing-1796708130/player.log#L927), [подход B](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-lower-edge-1796708163/player.log#L927), [кадр у лестницы](../Builds/Verification/Routes/codex-stage4-qa-background-g100-dragon-to-stairs-1796708095/g100-dragon-to-stairs.png).

## Прыжок за Роном и пеший проход до Adv6 на `06:30:03 +01:00`, 2026-12-08

Из двух сохранений в коридоре после `RonLeadHarry` игрок подошёл к краю `(-148.56, 36.91, -20.33)` и прыгнул вдоль оси z в сторону отметки Рона `(-148.64, 31.06, -16.12)`. В обоих прогонах игрок спустился до y=30.41 и дошёл до `RonAfterJump` у `(-152.51, 30.41, -13.04)`. Ожидание у поворотной лестницы на z≈-30 этой площадки не достигло, игрок упал до y=10.90. [Прыжок A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-jump-1796708261/player.log#L930), [повтор прыжка](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-to-adv6-repeat-1796708355/player.log#L927), [кадр площадки](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-jump-1796708261/g100-ron-after-jump.png), [проверка поворотной лестницы](../Builds/Verification/Routes/codex-stage4-qa-background-g100-stair3-wait-1796708241/player.log#L934).

От площадки оба раза получен `PathComplete` до коридора туалета, игрок вошёл в триггер `11040BitOfGoyle` пешком. После завершения сцены в `GState110` оба прогона дошли до `Adv6Goyle GState115`. В обоих итоговых слотах 76 HP. Первый подход до Adv6 начался с сохранения сразу после прыжка. Во втором прыжок и выход в Adv6 подтверждены за один запуск. На этом участке не было тестовых переносов и прямых событий. Для предшествующей двери оба исходных маршрута использовали контрольный вызов `dragondis`, поэтому штатное открытие двери остаётся открытым. [Проход A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-to-adv6-1796708286/player.log#L924), [проход B](../Builds/Verification/Routes/codex-stage4-qa-background-g100-ron-to-adv6-repeat-1796708355/player.log#L942).

## От входа на Большую лестницу до Adv6 за один запуск, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` два запуска из отдельных сохранений `Grandstaircase_hub GState100` дошли до `Adv6Goyle GState115` с 76 HP. В обоих журналах в порядке прохождения подтверждены `10030NickFrozen`, дверь, `RonLeadHarry`, `RonLeadHarry2`, прыжок на y=30.41, `11040BitOfGoyle`, `Entryhall_hub GState110`, `11060GoyleFound` и `CutScene48`. Использован один и тот же `route.input`. После загрузки исходного слота промежуточных загрузок и тестовых переносов не было.

Единственное прямое тестовое событие в каждом прогоне — `dragondis`, открывающее дверь после Ника. Перед ним игрок в обоих запусках останавливался у z=-61.00. Штатное открытие этой двери остаётся непроверенным. [Журнал A](../Builds/Verification/Routes/codex-stage4-qa-background-g100-linked-a-1796708508/player.log#L1002), [журнал B](../Builds/Verification/Routes/codex-stage4-qa-background-g100-linked-b-1796708632/player.log#L1002), [маршрут](../Builds/Verification/Routes/codex-stage4-qa-background-g100-linked-a-1796708508/route.input), [кадр после прыжка](../Builds/Verification/Routes/codex-stage4-qa-background-g100-linked-a-1796708508/g100-linked-after-jump.png), [кадр входа в Adv6](../Builds/Verification/Routes/codex-stage4-qa-background-g100-linked-a-1796708508/g100-linked-adv6-arrival.png).

## Первый двор Adv6 и верхний карниз на `06:30:03 +01:00`, 2026-12-08

Два прогона из отдельных слотов на входе в `Adv6Goyle GState115` за один запуск поднялись из входного помещения, прошли до двора, срезали `DiffindoVines5` и попали в `spellTrigger8`. В обоих завершилась `CutScene2`. `Mover1`, `Mover4` и `Mover5` (`RevealBeanBlocks`) достигли ключа 1, игрок сохранился у переключателя с 76 HP. Тестовых переносов и прямых событий не было. [Первый прогон](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-first-yard-a-1796708821/player.log#L578), [повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-first-yard-b-1796708852/player.log#L578).

Из двух полученных слотов игрок вернулся к `spellTrigger0`, попал по нему, дождался ключа 1 у `FlipBlock1` и прыгнул по открытым блокам до `(-53.64, 9.68, 0.00)`. Затем в обоих прогонах без промежуточных загрузок перепрыгнул на карниз `(-54.48, 10.80, -3.07)` и сохранился с 76 HP. [Подъём A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-first-climb-a-1796708884/player.log#L595), [подъём B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-first-climb-b-1796708923/player.log#L595), [кадр карниза](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-first-climb-a-1796708884/adv6-first-yard-upper-ledge.png).

Проверка восточного края карниза довела игрока до `(-53.90, 10.74, -2.68)`. Дальнейшая ходьба закончилась падением на y=2.37. Связка с `SavePoint9` остаётся открытой. [Проверка края](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-upper-east-1796708961/player.log#L579).

## Общая комната и `SavePoint9` в Adv6 на `06:30:03 +01:00`, 2026-12-08

На нижнем уровне первого двора игрок обошёл фасад с двух сторон. Ходьба остановилась у z≈35.3. Кадры подтверждают, что арочные проёмы на проверенном участке — окна с переплётами. С земли прицеливание по `gargoyle2` не дало попадания. [Восточный подход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-yard-east-1796709033/player.log#L580), [западный подход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-yard-west-1796709054/player.log#L580), [кадр окна](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-arch-1796709066/save9-east-arch-inside.png).

В двух проверках из контрольной позиции внутри комнаты Люмос попал по `gargoyle2`, а `Mover10` (`CommonRoomLedge`) достиг ключа 1. Через восточный проход игрок пешком вышел на лестницу, поднялся до y=4.40 и активировал `SavePoint9`. В первом проходе использованы последовательные сохранения. Во втором вся цепочка после контрольной установки выполнена за один запуск, включая открытие входных ворот `FirecrabCourtyardEntrance` и подход до `(-28.74, 4.40, 22.73)` с 40 HP. Проход с первого двора внутрь общей комнаты остаётся открытым. [Первый подъём](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-common-room-stairs-1796709182/player.log#L579), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-common-room-to-crab-repeat-1796709211/player.log#L580), [кадр лестницы](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-common-room-east-aisle-1796709156/save9-common-room-east-arch.png).

Из одного и того же сохранения у `SavePoint9` с 76 HP выполнены два отдельных прогона через двор с крабом. Игрок начинал прицеливаться в `firecrabLarge5` сразу после подхода к воротам. В каждом прогоне `Mover0` и `Mover43` (`LargeFirecrabExit`) достигли ключа 1, затем игрок за один запуск прошёл за ворота и сохранился в `(-13.10, 4.40, 22.40)` с 4 HP. На этом участке не было переносов, прямых событий и респавнов. При прогоне с ожиданием у входных ворот игрок погиб после открытия выхода. [Проход A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-yard-fast-1796709273/player.log#L595), [повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-yard-fast-repeat-1796709312/player.log#L595), [кадр за воротами](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-yard-fast-1796709273/save9-crab-yard-fast-through.png), [попытка с ожиданием](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-yard-contiguous-1796709248/player.log#L651).

## Паутины за двором с крабом и `CourtyardDoor1`, 2026-12-08

На проверочной сборке `06:30:03 +01:00` загрузка обоих слотов за выходом из двора восстановила 41 HP. В самих слотах поле `health` равно 4, а снимок `MapSavePoints` содержит 41. Это значение применяется при восстановлении снимка, что согласуется с первым зарегистрированным уроном 12 и остатком 29 HP. [Код сохранения и восстановления](../Unity/Assets/Scripts/Preview/MapSavePoints.cs#L211).

Два прогона из этих слотов прошли к следующему двору. Первый луч в `DiffindoWeb3` оба раза перехватил `GNOME0`. После шага в сторону второй луч срезал паутину. Затем игрок дошёл до `DiffindoWeb1`, срезал её, дождался ключа 1 у `Mover12` (`CourtyardDoor1`) и сохранился за воротами у `(30.00, 4.80, 22.65)` на `GState115` с 17 HP. После загрузки слота тестовых переносов, прямых событий и респавнов в этих прогонах не было. [Проход A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-post-crab-both-webs-1796709422/player.log#L579), [проход B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-post-crab-both-webs-repeat-1796709448/player.log#L579).

Два дополнительных запуска из одного слота у `SavePoint9` с 76 HP прошли двор с крабом и `CourtyardDoor1` подряд, без промежуточных загрузок. После открытия `LargeFirecrabExit` игрок прошёл дальше без остановки у `(-13.10, 4.40, 22.40)`, срезал `DiffindoWeb1` и сохранился за следующими воротами в `(30.00, 4.80, 22.65)` на `GState115` с 4 HP. `DiffindoWeb3` оставалась на месте в обоих сквозных запусках. [Сквозной проход A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-to-courtyard-contiguous-1796709461/player.log#L638), [сквозной проход B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-to-courtyard-contiguous-repeat-1796709503/player.log#L638), [кадр за воротами](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-crab-to-courtyard-contiguous-1796709461/adv6-next-courtyard-without-reload.png).

## Комната с припасами и лестница у `DiffindoVines4`, 2026-12-08

На проверочной сборке `06:30:03 +01:00` игрок дошёл пешком до `CabinetSupplyCase1` у `(35.04, 4.80, 27.45)` и вернулся через ворота на нижний двор. Команда прицеливания в шкаф не зарегистрировала попадания. При поиске прохода к верхней площадке ходьба упёрлась в стену на y=4.40 по центру и с обеих сторон. [Комната и центральный подход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-new-junction-supply-1796709587/player.log#L580), [обход с запада](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-new-junction-west-wall-1796709623/player.log#L579), [обход с востока](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-new-junction-east-wall-1796709651/player.log#L587), [кадр шкафа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-new-junction-supply-1796709587/adv6-next-yard-supply.png).

Два контрольных прохода начинались на верхней площадке у `(9.50, 10.90, 34.30)`. В обоих Диффиндо срезало `DiffindoVines4`. От площадки игрок прошёл по боковым ступеням вдоль x=4.15 и сохранился у `(4.15, 17.40, 38.45)`. Первый подъём подтверждён через последовательные сохранения, повтор — за один запуск после контрольного переноса. Прыжок ещё выше остановился у `(6.65, 11.88, 40.21)`. Естественный переход с нижнего двора на y=10.90 остаётся открытым. [Первое попадание](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-vines-control-1796709664/player.log#L578), [первый подъём](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-step-ascent-1796709731/player.log#L584), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-vines-ascent-repeat-1796709770/player.log#L578), [кадр наверху](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-step-ascent-1796709731/adv6-upper-stair-crest.png), [проверка прыжка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-bean-platform-1796709758/player.log#L580).

## Верхний карниз и вход через арку в Adv6, 2026-12-08

На сборке `06:30:03 +01:00` из двух сохранений на y=17.40 игрок прыгнул прямо вдоль стены от `(4.15, 17.40, 39.16)` и приземлился у `(4.15, 20.65, 41.07)`. Затем прошёл вдоль карниза к `(9.75, 20.65, 41.08)`, прыгнул через верхнюю арку и сохранился в комнате у `(9.75, 24.31, 46.90)` на `GState115`. В первом проходе использовано сохранение между прыжками, во втором оба подтверждены за один запуск. На проверенном участке не было переносов, прямых событий и респавнов. [Первый прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-straight-jump-1796709852/player.log#L580), [прыжок в арку](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-window-jump-1796709896/player.log#L580), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-window-pair-repeat-1796709919/player.log#L580), [кадр комнаты](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-window-jump-1796709896/adv6-upper-window-room.png).

В комнате взята `ChocolateFrog0`. Итоговый слот содержит запись `Adv6Goyle/ChocolateFrog0` и 81 HP при 41 HP на входе. Обход восточного угла остановился у `(18.24, 24.31, 53.63)`. [Проверка припасов](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-room-supplies-1796709933/campaign-slot-6.json), [восточный угол](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-room-east-exit-1796709964/player.log#L589).

При отдельной проверке прицеливание попало в `MucusSpawn0`. После подхода вплотную итоговый слот сохранил 81 HP и `flobberMucus=0`. Выдача ингредиента пока не подтверждена. [Проверка контейнера](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-room-mucus-aim-1796709993/player.log#L583).

## Западная горгулья и восточный наружный карниз Adv6, 2026-12-08

На проверочной сборке `06:30:03 +01:00` прямой подход к `gargoyle1` из верхней комнаты остановился у `(2.12, 24.31, 49.23)`, луч не достиг цели. Снаружи игрок прыгнул с карниза `(4.15, 20.65, 41.07)` на западный выступ и подошёл к горгулье у `(2.10, 23.91, 39.68)`. Люмос попал в `gargoyle1`. В двух прогонах после попадания `Mover44` (`LedgeLumosBlock`) достиг ключа 1 у `(17.48, 20.73, 40.64)`. Первый путь подтверждён через последовательные слоты. Повтор от лестницы до попадания и возврата в верхнюю комнату пройден за один запуск. [Из комнаты](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-room-west-gargoyle-1796710078/player.log#L589), [прыжок к горгулье](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-balcony-gargoyle-1796710106/player.log#L580), [механизм A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-gargoyle-return-east-1796710138/player.log#L580), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-gargoyle-to-east-repeat-1796710167/player.log#L614).

После попадания игрок прошёл по наружному карнизу до `(15.40, 20.65, 41.10)` и прыгнул на восточный выступ, сохранившись у `(18.78, 23.91, 40.43)`. Оттуда пешком прошёл вдоль стены через z=22.71 и z=6.20 до `(18.26, 23.91, 3.71)`. Поворот на запад у z≈4.80 упёрся в стену. На этих участках не использованы тестовые переносы и прямые события. Дальнейший проход к библиотеке по этому карнизу остаётся открытым. [Восточный прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-upper-outer-lumos-ledge-1796710186/player.log#L594), [карниз](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-path-1796710219/player.log#L580), [конец прохода](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-next-span-1796710249/player.log#L603), [проверка поворота](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-turn-west-1796710277/player.log#L579), [кадр наружного карниза](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-path-1796710219/adv6-east-exterior-frog.png).


## Окно библиотеки и восточная лестница Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` две попытки продолжить путь с наружного карниза остановились у z=3.71. Выход наружу до x=19.22 и прыжок прямо вдоль карниза упёрлись в стену. Проход с карниза к окну библиотеки остаётся открытой проверкой. [Наружный обход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-turn-outer-1796710365/player.log#L580), [прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-east-exterior-end-jump-1796710394/player.log#L582).

В трёх запусках игрок начал у окна после контрольного переноса в `(9.75, 24.65, -6.20)`. Диффиндо срезало `DiffindoWeb0`, а `Mover9` и `Mover41` события `WindowToLibrary` дошли до ключа 1. Прямой прыжок закончился на y=12.05, после смещения вправо и влево игрок сохранился на нижнем дворе на y=10.90, у `(14.18, 10.90, -15.60)` и `(5.29, 10.90, -19.49)` соответственно. [Прямой прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-control-1796710376/player.log#L585), [смещение вправо](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-steer-east-1796710445/player.log#L583), [смещение влево](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-steer-west-1796710478/player.log#L584), [кадр нижнего двора](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-steer-east-1796710445/adv6-library-east-landing.png).

Восточная лестница доступна с торца. С нижнего двора игрок прошёл вдоль стены до z=−8.65, сместился к x=15.40 и прыгнул на ступень у `(15.42, 12.53, -11.81)`. Затем дошёл до площадки y=17.40 и прыжком вышел к `(15.42, 18.66, -23.85)`. Первый проход выполнен через последовательные слоты, повтор от нижнего двора прошёл за один запуск. Дальнейший подъём к библиотеке и `SavePoint11` остаются открытыми. [Вход на лестницу](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-east-stair-entry-1796710572/player.log#L581), [подъём](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-east-stair-crest-1796710608/player.log#L581), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-east-upper-contiguous-1796710625/player.log#L581), [кадр верхней площадки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-east-stair-crest-1796710608/adv6-library-east-stair-crest.png).


Повтор достиг y=18.66 в воздухе. После загрузки игрок оказался у тех же x и z на y=17.40, а при движении к западу спустился на нижний двор до y=10.90. Подтверждённая верхняя площадка лестницы находится на y=17.40. [Проверка после загрузки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-east-lip-west-1796710685/player.log#L578).


## Западная лестница и SavePoint11 в Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` игрок с нижнего двора подошёл к торцу западной лестницы у `(4.10, 10.90, -8.65)`, прыгнул на первую ступень и поднялся до `(4.10, 17.40, -18.23)`. Два коротких прыжка вывели на западный уступ. Шаг с уступа в сторону книги остановила стена, следующий прыжок вывел на пол библиотеки на y=23.91. Игрок подошёл к книге и журнал подтвердил сохранение `SavePoint11`. [Лестница](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-west-stair-1796710731/player.log#L581), [первые два прыжка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-west-platform-1796710753/player.log#L580), [книга](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-west-upper-jump-1796710787/player.log#L581).

В одном повторе весь путь с нижнего двора прошёл за один запуск. Другой запуск начался контрольным переносом к окну и без дальнейших переносов, прямых событий, загрузок и респавнов прошёл от `DiffindoWeb0` через нижний двор и западную лестницу до книги. В обоих прогонах `SavePoint11` сработал, итоговый слот записан у `(-5.95, 23.91, -19.16)` на `GState115`. Подход с наружного карниза к окну остаётся открытым. [Повтор с нижнего двора](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-savepoint11-contiguous-1796710807/player.log#L581), [проход от контрольной позиции у окна](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-to-savepoint11-1796710832/player.log#L579), [кадр у книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-window-to-savepoint11-1796710832/adv6-library-window-to-book11.png).

За книгой первый прямой подход прервал респавн после двух атак пикси. В следующем запуске попадание в `CornishPixie6` позволило пройти без потери здоровья до стеллажей. Северный обход через `(-10.75, 23.91, -16.45)` и проход вдоль x=−16.10 вывели во внутренний зал. Попытка подойти к `DiffindoWeb6` с запада остановилась у `(-11.03, 23.91, -34.87)`, луч не достиг паутины. Открытие `GargoyleBookshelf` остаётся открытой проверкой. [Респавн](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle-bookshelf-1796710855/player.log#L578), [попадание в пикси](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle-bookshelf-fast-1796710884/player.log#L578), [северный обход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-shelf-north-1796710924/player.log#L578), [внутренний проход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-shelf-inner-aisle-1796710941/player.log#L580), [попытка срезать паутину](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web6-from-inner-aisle-1796710959/player.log#L578).



## Шкаф горгульи и проход Люмоса в библиотеке Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` южный обход стеллажей дважды остановился у x=−11.03 и z≈−36.96. Из этой позиции луч до `DiffindoWeb6` не дошёл. Проход нашёлся между рядами на z=−27.20. Игрок пересёк зал с x=−16.10 до x=−7.50, затем вышел к `(-6.10, 23.91, -30.60)` и срезал паутину. После ожидания `Mover25` (`GargoyleBookshelf`) достиг ключа 1 у `(-5.69, 21.95, -37.39)`. [Южный обход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web6-south-aisle-1796711009/player.log#L578), [первое попадание](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web6-middle-aisle-1796711047/player.log#L578), [открытие шкафа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web6-gargoyle0-repeat-1796711067/player.log#L593).

Игрок прошёл через открытый шкаф к `(-5.80, 23.91, -38.55)` и попал Люмосом в `gargoyle0`. На обратном пути `Mover30` (`LumosBookshelf1`) достиг ключа 1, и игрок пешком дошёл до освободившегося прохода у `(-17.85, 23.91, -26.05)`. [Прогон из внутреннего зала](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle-to-lumos-bookshelf-1796711096/player.log#L595), [кадр прохода](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle-to-lumos-bookshelf-1796711096/adv6-library-lumos-bookshelf.png).

Из отдельного слота у `SavePoint11` весь путь через северный обход, `DiffindoWeb6`, горгулью и оба шкафа повторён за один запуск. Оба механизма дошли до ключа 1, игрок сохранился в той же точке на `GState115`. Во время обоих проходов не было контрольных переносов, прямых событий и респавнов. [Сквозной повтор от книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-savepoint11-to-lumos-bookshelf-1796711121/player.log#L576).

За проходом оба запуска попали по `Padlock2` и подтвердили ключ 1 у `Mover14` и `Mover21` (`LibrarySecret`). В первом запуске ожидание перед дверью закончилось респавном после двух атак пикси. Во втором игрок попал в `CornishPixie2` сразу после замка, прошёл за створки и сохранился у `(-29.20, 23.91, -26.05)`. Подход к `DiffindoWeb5` от центрального ряда остановился у z=−28.82, попадания не было. Проход через `SlidingBookshelf` остаётся открытой проверкой. [Дверь и респавн](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-secret-padlock2-1796711146/player.log#L578), [проход за створки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-secret-padlock2-fast-1796711165/player.log#L578), [попытка подойти к паутине](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-sliding-bookshelf-1796711183/player.log#L578).



## SlidingBookshelf, люк и подъёмник библиотеки Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` подход к `DiffindoWeb5` из `LibrarySecret` упёрся в стену у z=−28.40. Из восточного прохода игрок дважды дошёл до `(-23.50, 23.91, -31.70)` и срезал паутину. В обоих запусках `Mover28` (`SlidingBookshelf`) достиг ключа 1 у `(-26.01, 26.01, -40.23)`. Через освободившийся проход игрок пошёл на запад до `(-30.10, 23.91, -36.58)`. [Западный подход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web5-west-1796711234/player.log#L578), [первое открытие](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web5-east-1796711252/player.log#L578), [повтор и проход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web5-passage-repeat-1796711270/player.log#L578).

От шкафа игрок прошёл западным коридором через `(-34.12, 23.91, -35.86)`, подошёл к люку на x=−39.82 и активировал `Mover38` и `Mover31`. Оба достигли ключа 1, персонаж спустился до `(-39.82, 17.40, -42.65)`. Сначала участок проверили из слота за шкафом, затем повторили от `DiffindoWeb5` за один запуск. [Спуск от шкафа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-sliding-shelf-to-trapdoor-1796711288/player.log#L578), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web5-to-trapdoor-contiguous-1796711307/player.log#L578), [кадр после спуска](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-web5-to-trapdoor-contiguous-1796711307/adv6-library-trapdoor-contiguous.png).

Под библиотекой игрок сдвинул `firecrabLarge0` попаданиями к `Trigger13` и `Trigger10`. В обоих проходах `Mover29` достиг ключа 1, `Mover31` вернулся к ключу 0, а игрок поднялся до `(-39.82, 23.91, -40.25)`. Первый проход выполнен через последовательные слоты, повтор от нижней площадки — за один запуск с 5 HP на выходе. Дальнейший пеший проход к `gargoyle9` остаётся открытым. [Сдвиг краба](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lower-crab-from-trapdoor-1796711325/player.log#L578), [первый подъём](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lower-crab-lift-1796711342/player.log#L578), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lower-crab-contiguous-1796711359/player.log#L578).



## От подъёмника библиотеки до верхней горгульи Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` игрок от подъёмника прошёл на юг до `(-40.50, 23.91, -55.20)`, попал в `Padlock5` с библиотечной стороны и прошёл за `Mover42` (`LeverRoomAlohomoraSecret`) до `(-44.60, 24.72, -55.22)`. За дверью лестница вывела к `(-48.38, 30.00, -65.97)`. Луч с верхней площадки до нижней `gargoyle9` не дошёл. [Замок и проход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-upper-south-lever-door-1796711417/player.log#L578), [подъём и проверка видимости](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-south-to-lumos-floor-1796711441/player.log#L578).

По верхней галерее игрок дошёл до `(-61.86, 30.41, -72.30)`. Попытка пройти дальше по диагонали до активации горгульи закончилась падением и респавном. В следующем запуске игрок остался на краю галереи и отсюда попал Люмосом в `gargoyle8`. `Adv6Goyle.unr.CutScene3` началась и завершилась в `GState115`. [Падение](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-upper-reverse-gargoyle8-1796711470/player.log#L603), [попадание с края и завершение сцены](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-upper-gargoyle8-safe-edge-1796711501/player.log#L601).

В сквозном повторе из другого слота после подъёмника игрок открыл южную дверь, прошёл галерею, попал в `gargoyle8` с той же точки и снова закончил `CutScene3`. В этом запуске не было загрузок, контрольных переносов, прямых событий и респавнов. После первой сцены в отдельном запуске та же диагональ стала проходимой. Игрок пересёк её пешком и сохранился у `(-67.20, 30.38, -65.03)` рядом с `gargoyle8`. Подход к `gargoyle9` остаётся открытым. [Сквозной повтор от подъёмника](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lift-to-gargoyle8-contiguous-1796711522/player.log#L578), [проход после сцены](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle8-platform-after-scene-1796711553/player.log#L578), [кадр сцены](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lift-to-gargoyle8-contiguous-1796711522/adv6-library-cutscene3-contiguous.png).



## Пол Люмоса и пеший подход к gargoyle9, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` прямой спуск от верхней горгульи через `(-65.04, 30.00, -62.72)` закончился падением и респавном. Внешний обход остался на y=30.00 у `(-68.22, 30.00, -62.23)`. С южного края верхней галереи прямой луч к `gargoyle9` цели не достиг. [Падение](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle8-inner-descent-1796711616/player.log#L578), [внешний обход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle8-outer-descent-1796711641/player.log#L578), [проверка луча сверху](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-upper-south-edge-1796711680/player.log#L578).

После `CutScene3` Люмос сохранялся. При обратном проходе по верхней галерее мимо `(-56.20, 30.41, -72.36)` в двух запусках `Mover3` (`LumosFloorCollision`) достиг ключа 1, переместившись с z=−62.54 на z=−73.10. Игрок спустился обратно по лестнице к южной двери, прошёл вдоль её восточной стороны и дошёл до открытого спуска. По ступеням через `(-42.31, 20.77, -62.30)` и `(-44.70, 18.58, -64.50)` он спустился до y=17.40. На углу `(-48.37, 17.40, -67.50)` луч был перекрыт. Игрок прошёл в центр, прицелился из `(-49.62, 17.40, -67.81)` и запустил `Adv6Goyle.unr.CutScene4`, которая завершилась на `GState115`. [Повтор срабатывания пола](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle8-lumos-floor-repeat-1796711725/player.log#L578), [обратный путь к двери](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lumos-floor-south-after-open-1796711704/player.log#L615), [ступени вниз](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-lumos-floor-down-1796711735/player.log#L578), [завершение CutScene4](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle9-cutscene4-1796711755/player.log#L578).

Сквозной повтор из слота на верхней галерее после `CutScene3` подтвердил цепочку `LumosFloorCollision → спуск → gargoyle9 → CutScene4`. Игрок дошёл до той же точки, завершил сцену и сохранился у `(-49.62, 17.32, -67.81)` на `GState115`. После старта запуск прошёл без переносов, прямых событий, загрузок и респавнов. Дальнейший маршрут от нижней горгульи к выходу из Adv6 остаётся открытым. [Сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gallery-to-gargoyle9-contiguous-1796711778/player.log#L578), [кадр CutScene4](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-library-gargoyle9-cutscene4-1796711755/adv6-library-gargoyle9-cutscene4.png).



## Нижняя площадка и рычаги после CutScene4, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` после `CutScene4` найден пеший подход от `gargoyle9` к устойчивому краю у `(-54.10, 17.40, -69.78)`. Прямой шаг дальше на запад, обход севернее и прыжки в проверенных направлениях закончились падением. По центру удалось дойти до `(-49.70, 17.40, -65.25)`, затем шаг к x=−52 также привёл к респавну. Пересечение шахты остаётся открытой проверкой. [Выход на край](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-ledge-view-1796711904/player.log#L578), [прямой шаг](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-west-passage-1796711851/player.log#L582), [прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-key3-settled-leap-1796712038/player.log#L578), [подход по центру](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-beam-centerline-1796712074/player.log#L578).

С устойчивого края луч достиг всех трёх рычагов. Начальные и итоговые слоты подтверждают полный цикл нижней балки `ElevatorMover3` после попаданий в `spellTrigger5`: 0 → 1 → 2 → 3 → 0. Попадания в `spellTrigger4` и `spellTrigger3` в последнем запуске отдельно перевели `ElevatorMover4` и `ElevatorMover5` с ключа 0 на ключ 1. Состояние механизма подтверждено полями `current`, `goal` и `moving` в `MapElevators`. Прогон с положением 2 завершил запись во время падения, поэтому этот слот подтверждает состояние балки, а позицию игрока следует брать из сохранения на краю. [Ключ 1](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-ledge-view-1796711904/campaign-slot-6.json), [ключ 2](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-first-timber-1796711941/campaign-slot-6.json), [ключ 3](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-bottom-lever-key3-1796712018/campaign-slot-6.json), [возврат к 0 и два других рычага](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-lever-reset-and-visibility-1796712052/campaign-slot-6.json), [кадр ключа 1](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-ledge-view-1796711904/adv6-gargoyle9-ledge-end.png), [кадр ключа 0](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-lever-reset-and-visibility-1796712052/adv6-bottom-lever-key0.png).



## Три двери и средний ярус шахты Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` проверены три комбинации рычагов с нижней площадки. Ключи верхнего, среднего и нижнего рычагов `1 / 2 / 0` открыли `Mover19` (`RightDoor`), а `3 / 0 / 2` открыли `Mover17` (`LeftDoor`). Для `0 / 1 / 3` сохранение подтвердило состояние открытия у `PicturePuzzleTriggers`, но движения створки для `MiddleDoor` не зафиксировано. [Правая дверь](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-three-gate-right-open-1796712245/player.log#L578), [левая дверь](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-three-gate-left-open-1796712268/player.log#L578), [состояние среднего механизма](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-three-gate-middle-open-1796712260/campaign-slot-6.json).

Оценка опоры по геометрии помогла найти южный край нижней площадки у `(-56.13, 17.40, -72.05)`. Прыжок оттуда к балке у z≈−71.35 и отдельный прыжок по её оси z=−65.05 закончились падением. Подъём с нижней площадки на вращающиеся балки не подтверждён. [Подход к южному краю](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-south-takeoff-ledge-1796712200/player.log#L578), [прыжок с юга](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-south-tip-jump-1796712219/player.log#L578), [прыжок по оси](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-center-arm-jump-1796712171/player.log#L587).

Отдельно найден спуск на средний ярус с верхней галереи после `CutScene3`. Игрок сошёл с `(-60.10, 30.41, -72.30)` на площадку у `(-60.10, 23.91, -70.70)`, пешком дошёл до середины шахты и пересёк её на запад. Из `(-70.58, 23.91, -62.21)` Люмос достиг `gargoyle3`. Этот путь проверен из слота верхней галереи и продолжен после промежуточного сохранения на среднем ярусе. [Спуск с галереи](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-mid-level-drop-1796712289/player.log#L578), [переход на запад и попадание](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-mid-level-west-cross-1796712325/player.log#L578), [кадр на среднем ярусе](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-mid-level-drop-1796712289/adv6-middle-cross-center.png).

Далее по западным ступеням игрок спустился до `(-78.35, 17.81, -59.29)`. Повтор от верхней галереи до этого коридора прошёл за один запуск, включая падение на площадку среднего яруса, попадание в `gargoyle3` и спуск по ступеням. В повторе не было переносов, прямых событий, промежуточных загрузок и респавнов. Маршрут из коридора до следующего двора остаётся открытой проверкой. [Первый спуск по ступеням](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-gargoyle9-mid-level-gargoyle3-1796712343/player.log#L578), [сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-three-gate-upper-to-west-contiguous-1796712368/player.log#L578), [кадр западного коридора](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-three-gate-upper-to-west-contiguous-1796712368/adv6-west-of-three-gate-room.png).



## Зал с эктоплазмой и западная площадка Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` из западного коридора найден поворот через `(-77.60, 17.40, -55.65)` к залу с эктоплазмой. В исходном слоте после попадания в `gargoyle3` положение `Mover68` (`LumosHallSecret`) уже соответствовало ключу 1. Прямой ход на запад остановился у x=−83.26, ожидание у стены привело к респавну после двух атак пикси. Повтор с попаданием в `CornishPixie0` дошёл до северного угла с 41 HP. [Вход в зал](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-west-corridor-to-ecto-entry-1796712432/player.log#L578), [респавн у стены](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-entry-to-lumos-trigger-1796712452/player.log#L578), [попадание в пикси](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-north-gap-1796712479/player.log#L578).

Скурдж снял `Ectoblob1` из `(-82.92, 17.40, -51.78)`. Игрок прошёл до `(-85.38, 17.40, -51.78)`, повернул к z=−53.10 и дошёл до `(-88.20, 17.40, -53.10)`. Прыжок сразу к x=−86.10 на первой линии закончился падением за краем опоры. Западнее игрок прошёл по южному настилу вдоль z≈−56.40 до `(-95.20, 17.40, -56.42)` и попал Люмосом в `gargoyle5`. [Падение после прыжка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-first-cast-and-leap-1796712516/player.log#L578), [пеший проход по первой площадке](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-first-west-platform-1796712600/player.log#L578), [южный настил](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-south-crossing-1796712620/player.log#L578).

В западной части зала Скурдж снял `Ectoblob3` и `Ectoblob4`, после чего открыт подход к центральному краю `(-98.08, 17.40, -50.60)`. Прыжок прямо на запад закончился падением. Прыжок с `(-98.05, 17.40, -51.76)` в сторону более близкой южной площадки закончился устойчивой посадкой у `(-98.80, 17.40, -54.68)`. Оттуда игрок пешком дошёл до `gargoyle4`, попал Люмосом и сохранился у `(-110.80, 17.40, -54.12)` с 41 HP. Две попытки пересечь последний разрыв к `SavePoint13` закончились респавном. [Расчистка центрального края](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-central-ledge-clear-1796712717/player.log#L578), [посадка на южную площадку](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-central-ledge-south-jump-1796712759/player.log#L578), [подход к горгулье](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-outer-west-sector-1796712778/player.log#L578), [проверка последнего разрыва](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-west-edge-corner-jump-1796712831/player.log#L578).

В повторе от первой западной площадки игрок за один запуск прошёл южный настил, снял оба сгустка, перепрыгнул на южный уступ и дошёл до той же точки у `gargoyle4` с 41 HP. После старта не было переносов, прямых событий, загрузок и респавнов. [Сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-platforms-west-contiguous-1796712849/player.log#L578), [кадр у западного края](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-platforms-west-contiguous-1796712849/adv6-ecto-outer-west-repeat.png).



## Последний разрыв и SavePoint13 в Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` проход к `SavePoint13` найден через середину зала. Скурдж снял `Ectoblob9` из `(-107.00, 17.40, -54.25)`, затем с края `(-107.00, 17.40, -50.65)` игрок снял `Ectoblob7` на противоположной площадке. Игрок отошёл к x=−106.25, разбежался вдоль z=−50.65 и прыгнул у x≈−107.49. После приземления у `(-111.78, 17.40, -50.65)` он дошёл до книги. Журнал подтвердил запись `SavePoint13`, итоговый слот сохранился у `(-114.64, 17.40, -50.40)` на `GState115` с 41 HP. [Расчистка площадок и прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-final-central-jump-1796712916/player.log#L578), [книга](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-savepoint13-book-1796712936/player.log#L578), [кадр у книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-savepoint13-book-1796712936/adv6-savepoint13-book.png).

Во втором прогоне весь путь от `(-88.20, 17.40, -53.10)` до `SavePoint13` пройден за один запуск. Оба прыжка завершились на твёрдой опоре, нужные сгустки сняты, книга сработала и итоговый слот снова содержит 41 HP. Переносов, прямых событий, промежуточных загрузок и респавнов не было. [Сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-ecto-to-savepoint13-contiguous-1796712959/player.log#L578).

После книги игрок прошёл западный спуск до `(-123.10, 10.90, -42.60)` и снял `DiffindoWeb11`. Затем прыгнул через уступ, снял `DiffindoWeb12` и по двум ступеням поднялся на верхнюю галерею сарая до y=17.40. Оттуда пешком дошёл до `(-128.40, 17.05, 7.55)`, попал в `Padlock0`, и `Mover11` (`BarnHatch`) достиг ключа 1. Первый проход проверен через последовательные сохранения. [Западный спуск](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-savepoint13-west-stair-1796712987/player.log#L578), [первая паутина](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-savepoint13-to-web11-1796713009/player.log#L578), [вторая паутина](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-goyle-passage-second-web-1796713029/player.log#L578), [подъём на галерею](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-goyle-passage-barn-gallery-1796713082/player.log#L578), [первое открытие люка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-gallery-to-padlock0-1796713110/player.log#L578).

Повтор от `SavePoint13` за один запуск подтвердил обе паутины, подъём на галерею и открытие `BarnHatch` с 41 HP на выходе. Переносов, прямых событий, загрузок и респавнов после старта не было. Из отдельного слота после открытия попытка обойти люк с северной стороны упёрлась в стену у x=−128.57. Проход через открытый люк к тюку сена остаётся открытой проверкой. [Сквозной повтор от книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-savepoint13-to-barn-hatch-contiguous-1796713133/player.log#L578), [проверка северного подхода](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-hatch-north-approach-1796713164/player.log#L578), [кадр открытого люка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-savepoint13-to-barn-hatch-contiguous-1796713133/adv6-savepoint13-to-barn-hatch.png).



## Проход через BarnHatch и спуск к тюку, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` подход к открытому люку вдоль галереи остановился у x=−128.57, в том числе при обходе балки до z=−0.95. Проход нашёлся у z=−3.45. Игрок прыгнул из `(-128.36, 17.05, -3.45)` через диагональную балку на западную сторону, срезал `DiffindoWeb9` и через люк спустился на настил у `(-132.10, 11.31, 7.45)`. Оттуда Диффиндо срезало `DiffindoRope0`. `Mover13` (`Haybail`) достиг ключа 1 на y=0.81, и игрок спустился до `(-139.86, -0.48, 6.10)` с 41 HP. Первый проход проверен через последовательные сохранения. [Остановка у балки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-hatch-south-beam-end-1796713227/player.log#L578), [прыжок через балку](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-diagonal-beam-jump-1796713262/player.log#L578), [люк и верёвка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-beam-to-hatch-drop-1796713283/player.log#L578), [спуск к тюку](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-haybail-lower-landing-1796713310/player.log#L578).

Повтор от открытого люка до той же точки у тюка прошёл за один запуск. Подтверждены прыжок, обе цели Диффиндо, ключ 1 у `Haybail` и устойчивое приземление без потери HP. Прямой выход из западного двора к мосту остановился у ограды на z≈29.21. Попытка перепрыгнуть ограду закончилась блокировкой. [Сквозной повтор](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-hatch-to-haybail-contiguous-1796713357/player.log#L578), [выход к ограде](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-haybail-to-west-yard-1796713347/player.log#L576), [прыжок у ограды](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-west-fence-jump-1796713394/player.log#L578), [кадр у тюка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-hatch-to-haybail-contiguous-1796713357/adv6-barn-haybail-contiguous-repeat.png).

Попытка пройти к главным воротам от тюка вдоль южной стороны сарая остановилась у x≈−129.29. Повторный подход к углу ограды дошёл до `(-129.27, -2.10, 23.60)`, откуда луч до `Padlock1` не дошёл. Связки от западного двора до подъёмного моста и главных ворот остаются открытыми. [Проход к южной стороне](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-haybail-to-main-doors-1796713413/player.log#L576), [проверка угла](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-fence-door-corner-1796713450/player.log#L576).



## Восточный чердак и поиск спуска к воротам сарая Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` проход по верхней галерее к фасаду остановился у `(-123.10, 17.40, 21.89)`. Поворот вывел к восточной распорке. Прыжок у z=−3.45 упёрся в балку, а прыжок у z=5.22 дважды вывел на восточный чердак. В повторе Диффиндо сняло `DiffindoWeb7` и `DiffindoWeb8`, после чего игрок сохранился у `(-114.45, 17.40, 13.90)`. Дальнейший путь на восток остановился у ската крыши в районе `(-112.78, 17.34, 15.74)`. [Стена фасада](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-gallery-to-front-wall-1796713508/player.log#L578), [первый прыжок через распорку](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-east-low-diagonal-beam-1796713614/player.log#L578), [повтор и две паутины](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-east-loft-webs-contiguous-1796713727/player.log#L578), [проверка ската](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-east-loft-to-eave-1796713635/player.log#L578), [кадр чердака](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-east-loft-webs-contiguous-1796713727/adv6-barn-east-loft-both-webs.png).

На настиле под люком северный проход остановился на z=17.01, включая попытку прыжка. Южный конец ограничен z=−4.82. Этот предел повторился после смещения с x=−132.10 до x=−134.44, поэтому боковой обход лестницы не открыл проход. С земли у `(-136.55, -2.10, 8.18)` и с настила луч до `Padlock3` не дошёл. Дальний западный конец ограды тоже остановил игрока у `(-155.25, -2.10, 29.21)`. Путь от тюка к главным воротам и мосту остаётся открытой проверкой. [Северный прыжок](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-lower-deck-north-jump-1796713688/player.log#L578), [южный конец настила](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-lower-deck-south-end-1796713716/player.log#L578), [боковой обход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-lower-deck-around-ladder-1796713788/player.log#L576), [попытка прицелиться с земли](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-haybail-to-inside-right-lock-1796713562/player.log#L576), [край ограды](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-fence-far-west-end-1796713808/player.log#L576).



## От двора у моста до выхода из Adv6, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` проверка подтвердила, что восточную стену можно обойти у z=42.50, но прямой южный подход закрывает поперечная ограда на z≈41.51. Проход нашёлся с западного конца ограды вдоль x=−145.45. Игрок обошёл ограду до z=38.50, затем пошёл на восток внутри двора. Подход к воротам по центру привёл к респавну во время `CutScene0`. С западной позиции `(-127.46, -2.10, 27.85)` игрок попал в `Padlock1`, обе створки дошли до ключа 1, а сцена завершилась при 41 HP. [Поперечная ограда](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barnyard-east-wall-north-end-1796713888/player.log#L575), [респавн в сцене](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-bridge-yard-around-west-fence-tip-1796713938/player.log#L622), [успешный подход с запада](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-bridge-yard-barn-west-flank-1796713981/player.log#L575).

С уже открытым мостом игрок прошёл из двора вокруг ограды, открыл главные ворота, завершил `CutScene0`, прошёл по сараю и прыгнул к `SleepingGoyle0`. Журнал подтвердил завершение `PickBitOfGoyle` и переход на Большую лестницу. Первый прогон сохранился на `Grandstaircase_hub GState115` после завершения вступительных сцен Большой лестницы, с 41 HP и `previousLevel=Adv6Goyle`. [Сквозной прогон от двора](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-open-bridge-yard-to-goyle-exit-1796714017/player.log#L575), [кадр после выхода](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-open-bridge-yard-to-goyle-exit-1796714017/adv6-barn-return-staircase.png).

На закрытом мосту проверка показала, что из нижнего двора у z≈46.35 луч до `DiffindoRope2` перекрыт с обеих испытанных точек. Закрытый мост и проход к нему из западного двора после спуска с тюка остаются отдельными открытыми проверками. [Подход к верёвке с нижнего двора](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-closed-drawbridge-approach-from-yard-1796714053/player.log#L576).

Во втором независимом запуске игрок стартовал на настиле уже открытого моста, прошёл тот же обход, завершил `CutScene0` и вышел из Adv6 с 32 HP. В обоих маршрутах от исходного слота до Большой лестницы не было переносов, прямых событий, промежуточных загрузок и респавнов. Старые исходные слоты у открытого моста были подготовлены контрольными прогонами. [Повтор с настила](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-bridge-deck-to-goyle-exit-repeat-1796714064/player.log#L575).

Из каждого из двух полученных слотов на Большой лестнице выполнен пеший подход к сцене превращения. Оба запуска завершили `12020Trans2Goyle.int`. Итоговые слоты сохранили `Grandstaircase_hub GState120`, `previousLevel=Adv6Goyle`, `skGoyleMesh` и цель `PC_AsG_GoToDung_03`. Между выходом из Adv6 и подходом к сцене в каждом из двух маршрутов загружен промежуточный слот на Большой лестнице. [Превращение A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-barn-return-to-transformation-1796714099/player.log#L925), [превращение B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-return-to-g120-repeat-1796714154/player.log#L925), [кадр после превращения](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-return-to-g120-repeat-1796714154/adv6-return-transformation-finish.png).



## Сквозной вход в Adv7 после превращения, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` из двух слотов на Большой лестнице после превращения игрок пешком обошёл площадку, спустился до y=10.90 и по лестнице поднялся к выходу на y=17.40. В обоих прогонах `CutScene53` завершилась, выход сохранил `Entryhall_hub GState120`, а затем игрок пешком прошёл от места появления в холле до входа в Adv7. В обоих журналах подтверждены `12060PreAdv7WayInToCom2.int`, `12060PreAdv7WayInToCom.int`, `CutScene45`, `CutScene49` и вступительная `Adv7SlythComRoom.unr.CutScene4`. Оба итоговых слота находятся в `Adv7SlythComRoom GState130` у `(-33.88, -1.37, 0.81)` с моделью `skGoyleMesh`. Каждый маршрут пройден за один запуск без контрольных переносов, прямых событий, промежуточных загрузок и респавнов. [Прогон от первого слота](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-g120-staircase-to-adv7-uninterrupted-1796714286/player.log#L927), [повтор от второго слота](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-g120-staircase-to-adv7-uninterrupted-repeat-1796714360/player.log#L927), [кадр у входа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-g120-staircase-to-adv7-uninterrupted-1796714286/slytherin-arrival.png).

Дополнительная проверка закрытого моста Adv6 началась из слота нижнего двора с `Mover32` на ключе 0. Из `(-153.70, -2.10, 47.05)` луч до `DiffindoRope2` не дошёл. Попытка подпрыгнуть у центра моста остановилась у `(-146.71, -2.10, 46.93)` до второго броска. Открытие моста с нижней стороны остаётся открытой проверкой. [Журнал подхода к мосту](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv6-closed-drawbridge-west-and-jump-1796714270/player.log#L576).

### Поворот зала и спуск в шахту Adv7

При подходе от входа к плите у `(-50.40, -1.37, 0.81)` завершилась `CutScene15`, а `ElevatorMover13` дошёл до ключа 1. Игрок сошёл с плиты и наступил снова. Сцена не повторилась, положение механизма сохранилось. [Плита и поворот](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-arrival-to-rotation-plate-1796714434/player.log#L423).

В боковом зале первое попадание в `spellTrigger30` у z=27.03 подняло `Mover36` и открыло `spellTrigger31`. После шага назад до z=25.75 попадание в `spellTrigger31` опустило `Mover38` на ключ 1. Дополнительное попадание вернуло его на ключ 0. После повторного открытия игрок прошёл по полу у z=23.50 к проёму и сохранился на нижней площадке шахты у `(-50.39, -9.42, 20.34)`. Проход дальше из шахты и выход из Adv7 остаются открытыми проверками. [Подъём платформы](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-side-riser-near-recess-1796714484/player.log#L422), [переключение второго механизма](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-side-riser-second-stage-1796714514/player.log#L422), [кадр второго переключателя](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-side-riser-second-stage-1796714514/adv7-smarmy-riser-second-switch.png), [спуск в шахту](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-riser-open-and-reach-shaft-1796714537/player.log#L419).

Из второго входного слота игрок повторил поворот, оба переключения и спуск за один запуск. `CutScene15` завершилась, `Mover36` и `Mover38` дошли до ключа 1, итоговый слот сохранился у `(-50.39, -9.42, 20.51)`. [Независимый повтор от входа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-riser-from-arrival-repeat-1796714619/player.log#L419), [кадр в шахте](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-riser-from-arrival-repeat-1796714619/adv7-smarmy-shaft-repeat.png).



## Проход из боковой шахты Adv7 к мосту, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` из нижней шахты игрок прошёл через арку к z=13.75. Первый бросок в `DiffindoRope4` перехватил гном. С `(-46.80, -9.42, 10.55)` Диффиндо перерезало эту верёвку, а с `(-48.15, -9.42, 8.35)` перерезало `DiffindoRope5`. Обе передали событие `RopeCount1`, колесо `Mover34` и решётки `Mover47/48` дошли до ключа 1. Прямой ход из центра упёрся в колонну у z=2.09. Смещение на x=−48.70 позволило пройти через решётки к z=−2.80 и вернуться на середину коридора. [Открытие решёток](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-shaft-rope-short-angle-1796714768/player.log#L424), [обход колонны](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-shaft-around-middle-pillar-1796714807/player.log#L420).

За решётками игрок активировал `spellTrigger6` и `spellTrigger8` с z=−16.40, затем `spellTrigger33` с z=−19.25. Три статуи повернулись, а подъёмник поднял игрока с y=−9.42 до y=−1.29. В независимом прогоне из второго слота в шахте обе верёвки, обход колонны и три статуи пройдены за один запуск. Верхняя площадка у `(-50.40, -1.29, -11.75)` сохранена. [Первый подъём](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-shaft-three-statues-1796714828/player.log#L420), [сквозной повтор из шахты](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-shaft-ropes-to-trio-lift-1796714853/player.log#L419), [кадр после подъёма](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-shaft-ropes-to-trio-lift-1796714853/adv7-trio-upper-approach.png).

После подъёма игрок вернулся к главной плите с юга и завершил `Adv7SlythComRoom.unr.CutScene16`. Поворот открыл западный проход: игрок пешком пересёк прежнюю границу у x=−60.09 и дошёл до `(-62.25, -1.29, 0.81)`. Из этого слота пеший подход запустил и завершил `12060Adv7BridgeFallCut.int`. Книга `SavePoint0` автоматически сохранила игру у `(-74.355, -1.292, 0.784)`, итоговый слот на `GState130` содержит `skGoyleMesh` и 41 HP. [Третий поворот и проход](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-trio-return-to-main-plate-1796714888/player.log#L435), [сцена моста и книга](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-approach-bridge-book-1796714911/player.log#L420), [кадр у книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-approach-bridge-book-1796714911/adv7-native-bridge-book.png).

В отдельном непрерывном прогоне из входного слота с `GState130` игрок прошёл от первой решётки через поворот `CutScene15`, боковую шахту и подъёмник, вернулся к третьему повороту и дошёл до `SavePoint0`. Журнал подтвердил завершение `CutScene16` и `12060Adv7BridgeFallCut.int`, автоматическое сохранение и 41 HP в итоговом слоте. Переносов, прямых событий, промежуточных загрузок и респавнов в этом прогоне не было. Статусы обеих сцен на сборке `06:30:03 +01:00` подтверждены двумя журналами. Следующий участок на этой сборке начинается от книги у моста. [Сквозной прогон от входа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-arrival-to-bridge-book-contiguous-1796714943/player.log#L419), [кадр сквозного прогона](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-arrival-to-bridge-book-contiguous-1796714943/adv7-contiguous-bridge-book.png).



## От книги у моста до дальнего берега Adv7, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` игрок вышел от `SavePoint0` к `(-79.00, -1.29, -4.20)`, попал в `spellTrigger25` и завершил `CutScene7`. `Mover2` достиг ключа 2. От края у `(-81.28, -1.29, -5.90)` игрок запрыгнул на `LoopMover0`. При пересадке на `LoopMover1` пауза 1.45 с после подхода к краю дала падение и респавн. В повторе из того же слота пауза 1.32 с позволила приземлиться на второй платформе и сместиться к центру. После её спуска до y=−1.23 и нового подъёма до y≈7.88 игрок прыгнул на верхний уступ и сохранился у `(-90.59, 8.87, -10.16)`. Этот проход проверен по последовательным сохранениям. [Переключатель](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-book-to-platform-switch-1796715062/player.log#L417), [первая платформа](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-platform-first-board-1796715083/player.log#L420), [промах](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-platform-transfer-1796715102/player.log#L417), [пересадка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-platform-transfer-earlier-1796715130/player.log#L417), [кадр на уступе](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-platform-ride-to-ledge-1796715160/adv7-platform-upper-landing.png).

От уступа игрок дошёл до `(-93.33, 8.87, -6.23)` и снял `EctoplasmaBIG4` Скурджем до входа в опасный участок. Затем прыжок и шаг к z≈1.33 дали попадание в `spellTrigger19`. `Mover55` достиг ключа 1, и `12060Adv7EctoStreamCut.int` завершилась. От уступа до переключателя игрок дошёл за один запуск и сохранил 41 HP. [Расчистка прохода и выключение потока](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-upper-ecto-before-crossing-1796715188/player.log#L417).

Из полученного слота игрок дошёл до `gargoyle4`, применил Люмос и завершил `CutScene6`. `Mover22` открыл люк. Прыжок по диагонали позволил вернуться на нижний этаж, затем игрок прошёл по поднятому мосту и перепрыгнул на дальний берег. В итоговом слоте `(-101.60, -1.29, 1.27)`, `GState130`, `skGoyleMesh` и 41 HP. От верхнего переключателя до дальнего берега промежуточных загрузок и респавнов не было. [Люмос, люк и мост](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-lumos-hatch-to-far-bank-1796715211/player.log#L417), [кадр на дальнем берегу](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-lumos-hatch-to-far-bank-1796715211/adv7-far-bank-from-new-book.png).

Из второго слота у книги удалось пройти обе платформы и верхний переключатель за один запуск. Первый прыжок с паузой 2.18 с закончился падением в отдельной попытке. При паузе 1.84 с игрок сел на первую платформу, пересел на вторую, вышел на уступ и повторил расчистку эктоплазмы. `CutScene7` и `12060Adv7EctoStreamCut.int` завершились. Из полученного второго слота отдельный повтор через Люмос, люк и мост также дошёл до дальнего берега. Оба конечных слота сохранили `GState130`, `skGoyleMesh` и 41 HP. В успешных прогонах не было переносов, прямых событий и респавнов. [Первая попытка с длинной паузой](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-book-to-upper-stream-contiguous-1796715247/player.log#L445), [сквозной прогон от книги](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-book-to-upper-stream-early-board-1796715294/player.log#L417), [повтор спуска и перехода моста](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-lumos-hatch-to-far-bank-repeat-1796715346/player.log#L417).



## От дальнего берега Adv7 до холла за один запуск, 2026-12-08

На проверочной Windows-сборке `06:30:03 +01:00` два прогона из отдельных сохранений дальнего берега прошли до `Entryhall_hub GState130`. В обоих Люмос у `gargoyle6` завершил `Adv7SlythComRoom.unr.CutScene8`, заслонки `Mover69`, `Mover31` и `Mover28` достигли ключа 1. Игрок прошёл пандус и коридор, обошёл фонтан и спустился в спальни. После `12060DracoNotHeir.int` игрок вышел из спален, `12060GoyleBackToHarry.int` завершилась и восстановила `skharryMesh`. Возвращение по коридору завершило `CutScene11`, далее игра прошла через `Transition` и `12080TransitionF.int` в холл. В первом прогоне также завершилось приглашение на Spongify `13020GoToSponge.int`. Во втором при скорости 3 окно ожидания в 20 игровых секунд закончилось, пока приглашение оставалось активным.

Оба итоговых слота содержат `Entryhall_hub`, `previousLevel=Transition`, `GState130`, `skharryMesh`, 41 HP. Цель `PC_Hry_GoToDADA2_02` записана в первом слоте после завершения приглашения. Между стартовым слотом на дальнем берегу и сохранением в холле не было тестовых переносов, прямых событий, промежуточных загрузок или респавнов. Запуски проходили без аудио. [Прогон A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-far-bank-to-entryhall-1796715413/player.log#L417), [прогон B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-far-bank-to-entryhall-repeat-1796715627/player.log#L417), [кадр после возвращения облика](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-far-bank-to-entryhall-1796715413/harry-restored.png), [кадр в холле](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-adv7-native-far-bank-to-entryhall-repeat-1796715627/adv7-return-entryhall-repeat.png).

При загрузке второго слота приглашение `13020GoToSponge.int` запустилось автоматически и завершилось. Этот слот также получил `PC_Hry_GoToDADA2_02`. [Завершение после загрузки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-invite-from-pending-entryhall-1796715931/player.log#L649).

### Пеший подход к Spongify на той же сборке

Из первого слота в холле игрок пешком прошёл через `Entryhall_hub.unr.CutScene79` на Большую лестницу и дошёл до триггера `Grandstaircase_hub.unr.CutScene29`. Сцена остановилась на строке 22 с командой `Hermione LeadActor Harry DADALanding DADAClass * anim=Wave`. Журнал зафиксировал старт без завершения и тайм-аут прогона. Тот же сбой уже воспроизводился на сборке `03:01:49 +01:00`. Пеший путь от нижней площадки до урока остаётся открытой проверкой. [Переход и остановка](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-native-entryhall-to-stairs-1796715826/player.log#L649), [кадр у входа на лестницу](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-native-entryhall-to-stairs-1796715826/sponge-stair-arrival.png).



## Контрольные прогоны урока Spongify на сборке `06:30:03 +01:00`, 2026-12-08

Из двух слотов в холле после выхода из Adv7 игрок пешком дошёл до Большой лестницы. Для проверки участка после остановки `CutScene29` в обоих прогонах использована контрольная позиция у класса. Затем игрок вошёл в триггер урока пешком. Журналы подтвердили завершение `13040SpongeIntro.int`, выдачу Spongify (заклинание 21), завершение `13060SpongeEnd.int` на `GState140` и завершение вступления `Ch4SpongifyIntro.int`. Оба конечных слота содержат `Ch4Spongify GState140`, `previousLevel=Grandstaircase_hub`, заклинание 21 и 41 HP.

Разбор штатного ускорения показал, что Enter оставляет неподдерживаемую команду в очереди сценария. Если ни одна дорожка не продвигается, ускорение заканчивается и восстанавливается обычное воспроизведение. На пешем маршруте открытой остаётся строка 22 `CutScene29` с `LeadActor`. [Обработчик ускорения](../Unity/Assets/Scripts/Cutscenes/CutsceneFastForward.cs#L43), [остановка пешего прогона](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-native-entryhall-to-stairs-1796715826/player.log#L693).

Оба прогона дали `0/9` на первом круге. Во втором тест отправил 265 пар сообщений нажатия и отпускания стрелок только окну тестового плеера. Лог урока не зафиксировал засчитанные стрелки, поэтому проверка ручного ввода остаётся открытой. Загрузка первого конечного слота и проход до `(0.02, -5.36, -48.40)` сохранили `GState140`, заклинание 21 и 41 HP. В обоих итоговых слотах и после загрузки оставалась цель `PC_Hry_GoToDADA2_02`, направляющая игрока в уже посещённый класс. [Прогон A](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-lesson-control-on-pinned-build-1796716013/player.log#L691), [прогон B](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-lesson-control-repeat-on-pinned-build-1796716133/player.log#L691), [отчёт об отправке клавиш](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-lesson-control-repeat-on-pinned-build-1796716133/keyboard-probe.txt), [кадр после вступления](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-lesson-control-on-pinned-build-1796716013/spongify-challenge-on-pinned-build.png), [проверка загрузки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-reload-and-first-room-1796716253/player.log#L649), [кадр после загрузки](../Builds/Verification/Routes/codex-stage4-qa-background-adv6-save9-spongify-reload-and-first-room-1796716253/spongify-first-room-reload.png).

