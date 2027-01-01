# Кат-сцены: анимации и маршруты

## Полный финальный матч квиддича: регресс текущей сборки

Сборка `2026-12-29 18:58:16 +01:00`, слот
`Verification/Routes/ui-quid-play5c-1080/initial-slot-6.json`
(`quidditchMatchIndex 5`, здоровье 40), вход
[quid-final-long.input](quid-final-long.input), 1920×1080,
`--flag=--verify-npc-ground --flag=--verify-final-quidditch`:

- [ui-fix28-quid-final-regress2-1080](../Routes/ui-fix28-quid-final-regress2-1080/player.log)
  — exit 0; `Quidditch league result 160-120, Gryffindor won=True,
  event=LeaveTrenchRun`; `GiveMeKids.int` finish frame 8202/time 139.28;
  `00308Quidditch_LeaveTrenchRun.int` finish frame 8722/time 147.94;
  `campaign-slot-6.json` — `quidditchMatchIndex 5`, шесть результатов,
  последний 160–120. `Cutscene waiting at` отсутствует; остаются только
  прежние предупреждения `GFemSly4 Look` и `GMaleRav3 Look`.

Более короткий [ui-fix28-quid-final-regress-1080](../Routes/ui-fix28-quid-final-regress-1080/player.log)
на той же сборке дал победу 170–130 и `GiveMeKids` finish (time 154.20), но
остановился на 135-й секунде маршрута, пока `LeaveTrenchRun` ещё шёл; поэтому
итоговым регрессом считается первый прогон, а короткий оставлен как частичная
проверка.

## `HousePointCeremony.int`: отсутствующий маркер `JustinHidden`

Текущая проверенная сборка Windows: 2026-12-29 18:58:16 +01:00.
`Assembly-CSharp.dll` SHA-256: `9947617D9E41699A2EC428B485D49E18CC297896B7C74495450890B308263C46`.
Журнал сборки: [build-10.log](build-10.log).

### Дефект

В старом прогоне [codex-stage5-spongify-hall-to-ceremony-1796716583](../Routes/codex-stage5-spongify-hall-to-ceremony-1796716583/player.log)
сцена `HousePointCeremony.int` зависала на строке 48 потока
`GMaleHuf2 Teleport JustinHidden`:
`Cutscene waiting at HousePointCeremony.int line 48: GMaleHuf2 Teleport JustinHidden`.
Маркера `JustinHidden` в `Entryhall_hub.unr` нет (поиск по файлу — 0 вхождений);
[motions.csv](../NpcGround/motions.csv) также показывает пустой `argument_exports`
у `GMaleHuf2` и `GFemRav1`. Команда `Teleport` для объявленного NPC с
отсутствующим маркером не попадала ни в одну из успешных ветвей
`CutsceneDirector` и блокировала поток.

### Исправление

В [CutsceneDirector.cs](../../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs)
добавлен fallback для `Teleport` не-игрового объявленного персонажа в
отсутствующий маркер: пишется предупреждение
`Can't find Teleport location '<маркер>' for '<актёр>'`, cue сохраняется, команда
считается выполненной. Успешные телепорты, игрок, скриптовые блокеры и
необъявленные цели идут прежними ветвями.

### Проверка

Слот [entryhall-hpc-hufflepuff-slot.json](entryhall-hpc-hufflepuff-slot.json)
(`Entryhall_hub`, `GState140`, `housePoints=[0,0,50,0]` — Хаффлпафф впереди),
вход [housepointceremony.input](housepointceremony.input), 1920×1080,
`--flag=--verify-npc-ground`:

- [ui-fix26-hpc-huffle-a-1080](../Routes/ui-fix26-hpc-huffle-a-1080/player.log)
  — exit 0; предупреждение `Can't find Teleport location 'JustinHidden' for GMaleHuf2`,
  далее ветка `HufflepuffThread` и переход в `GState145`;
- [ui-fix26-hpc-huffle-b-1080](../Routes/ui-fix26-hpc-huffle-b-1080/player.log)
  — exit 0; то же предупреждение, `Campaign checkpoint Entryhall_hub.unr GState145`.

В обоих журналах нет `Cutscene waiting at` и исключений. Дополнительный прогон
[ui-fix26-hpc-a-1080](../Routes/ui-fix26-hpc-a-1080/player.log) (без лидерства
Хаффлпаффа) тоже дошёл до `GState145`, но ветка `HufflepuffThread` там не
активировалась, поэтому основной проверкой считаются два прогона с
Хаффлпаффом впереди. Строка `finish` у сцены не пишется: она сменяет состояние
на `GState145` раньше; потоковое ожидание снято, переход выполнен.

## `12060Adv7BridgeFallCut.int`: старое предупреждение `CastSpell` не воспроизводится

Проверено на сборке 2026-12-29 18:58:16 +01:00, 1920×1080,
`--flag=--verify-npc-ground`, слот
[adv7-bridgefall-slot.json](adv7-bridgefall-slot.json)
(`Adv7SlythComRoom`, `GState130`), вход [bridgefall.input](bridgefall.input):

- [ui-fix27-bridgefall-a-1080](../Routes/ui-fix27-bridgefall-a-1080/player.log)
  — exit 0; `Scene check Adv7SlythComRoom #2 start 12060Adv7BridgeFallCut.int`
  → `finish` frame 574/time 27.99;
- [ui-fix27-bridgefall-b-1080](../Routes/ui-fix27-bridgefall-b-1080/player.log)
  — exit 0; `start` → `finish` frame 571/time 27.99.

В обоих журналах три команды `CastSpell` (включая
`CastSpell SpellName=Skurge SpellTarget=CUTSCENE_Ectoblob3 *`) выполнены:
есть строки `Cutscene CastSpell caster=GOldMaleSly0 target=Ectoblob4/3/5 ...`.
`Cutscene waiting at` и `Could not execute cutscene CastSpell` отсутствуют.
Старое предупреждение из
[spellfix-scripted-cast-25-20261210-184640-explicit-baseline](../Routes/spellfix-scripted-cast-25-20261210-184640-explicit-baseline/player.log)
относится к сборке 2026-12-10; в текущем `CutsceneDirector` команда `CastSpell`
уже реализована и всегда завершается после попытки каста, поэтому блокировки
больше нет. Код в этой сборке не менялся; сцена проверена как регрессия.

## `13060SpongeEnd.int`: прохождение до `GState140` на текущей сборке

Сборка `2026-12-29 18:58:16 +01:00`, слот
[grandstaircase-sponge-slot.json](grandstaircase-sponge-slot.json)
(`Grandstaircase_hub`, `GState130`), вход
[route.input](../Routes/spellfix10-lesson-focus-retry-20261210-144814/route.input),
1920×1080, `--flag=--verify-npc-ground`:

- [ui-fix29-spongeend-a-1080](../Routes/ui-fix29-spongeend-a-1080/player.log)
  — exit 0; `start 13060SpongeEnd.int` frame 7806/time 132.36,
  `GState GState130 -> GState140`, `finish` frame 8356/time 141.56,
  `Campaign checkpoint Ch4Spongify.unr GState140`;
- [ui-fix29-spongeend-b-1080](../Routes/ui-fix29-spongeend-b-1080/player.log)
  — exit 0; `GState130 -> GState140`, `finish` frame 8354/time 141.51,
  `Campaign checkpoint Ch4Spongify.unr GState140`.

`Cutscene waiting at` и исключений нет; урок и переход состояния выполнены.
Историческая пара 10.12.2026 (`spellfix10-lesson-focus-retry-…`,
`spellfix10-lesson-hard-spongify-…`) также завершала сцену в `GState140`.
Пункт плана «Пройти Spongify (`13060SpongeEnd.int`) до `GState140`» закрыт.

## `Grandstaircase_hub.unr.CutScene29`: зависание `LeadActor ... * anim=Wave`

Проверка `CutScene29` выполнена на сборке 2026-12-29 18:50:28 +01:00
([build-5.log](build-5.log)); она входит в текущую сборку `18:58:16`.
Предыдущие сборки этой правки: `18:46:56` ([build-4.log](build-4.log)).

### Дефект

В пяти старых журналах (`codex-stage4-*` 08.12.2026 и два матричных прогона
09.12.2026) сцена `Grandstaircase_hub.unr.CutScene29` (`GState130`) навсегда
оставалась на строке 22:
`Cutscene waiting at Grandstaircase_hub.unr.CutScene29 line 22: Hermione LeadActor Harry DADALanding DADAClass * anim=Wave`.
Сцена не доходила до `finish`.

`CutsceneDirector` отделяет `*` как маркер cue, поэтому `CutsceneLeadActor.StartPatrol`
получает массив без `*` в конце. Прежний разбор требовал последним словом `*`
и понимал только форму `... anim=Wave *`; сценарий использует
`... * anim=Wave`, поэтому команда возвращала `false` и поток блокировался.
Цепочка `DADALanding → DADAClass` в карте существует, как и патрульные точки
`PatrolPoint0`/`PatrolPoint5`.

### Исправление

В [CutsceneLeadActor.cs](../../Unity/Assets/Scripts/Cutscenes/CutsceneLeadActor.cs)
`StartPatrol` теперь разбирает опции с позиции 5 и принимает `*` и
необязательный `anim=...` в любом порядке; дублирование `*`, неизвестные
опции и отсутствие `*` по-прежнему отклоняются. Для обычных 6-словных команд
`LeadActor ... *` поведение не изменилось; звёздочка может нести суффикс cue
(`*RonDone` в `Grounds_Night.unr.CutScene0`). Аудит всех 31 команды `LeadActor`
в `motions.csv` подтвердил также форму `anim=Talk_ComeHere *`
в `08020GoToHerb2.int`; она принимается.

### Проверка

Слот [grandstaircase-cutsene29-slot.json](grandstaircase-cutsene29-slot.json)
(`Grandstaircase_hub`, `GState130`), вход [cutsene29.input](cutsene29.input),
`--flag=--verify-npc-ground`, 1920×1080:

- [ui-fix24-cutsene29-c-1080](../Routes/ui-fix24-cutsene29-c-1080/player.log)
  — exit 0; `start` → `finish` frame 450/time 20.94;
- [ui-fix24-cutsene29-d-1080](../Routes/ui-fix24-cutsene29-d-1080/player.log)
  — exit 0; `start` → `finish` frame 445/time 20.89.

В обоих журналах нет `Cutscene waiting at`, `Missing cutscene animation` и
исключений; кадры `early`/`middle`/`after` сохранены в папках прогонов.
Сцена получила статус `PAIRED` в [инвентаре](../SceneInventory/README.md).
На промежуточной сборке `18:46:56` сцена также завершалась в
[ui-fix24-cutsene29-a-1080](../Routes/ui-fix24-cutsene29-a-1080/player.log) и
[ui-fix24-cutsene29-b-1080](../Routes/ui-fix24-cutsene29-b-1080/player.log);
после этого в разбор была возвращена поддержка `*` с суффиксом cue.

### `PinkLadyCut0.int`: пропуск отсутствующего `Percy`

На сборке `18:46:56` `PinkLadyCut0.int` (`Entryhall_hub`, `GState030`) всё ещё
зависала на `Cutscene waiting at PinkLadyCut0.int line 20: Percy
SetOnPatrolPointPath PercyPath *`:
[ui-fix24-pinklady0-1080](../Routes/ui-fix24-pinklady0-1080/player.log) и
[ui-fix24-pinklady0b-1080](../Routes/ui-fix24-pinklady0b-1080/player.log),
оба exit 0, сцена не дошла до `finish`.

Причина установлена диагностическими прогонами
[ui-fix25-pinklady-diag-1080](../Routes/ui-fix25-pinklady-diag-1080/player.log),
[ui-fix25-pinklady-probe2-1080](../Routes/ui-fix25-pinklady-probe2-1080/player.log):
`Percy0` исключён из `GState030` полем `ExcludeGameStates`
(`GState010,GState030,GState060,GState080, GState100,GState110,GState115,
GState120,GState150,GState160,GState170`), поэтому
`CutActorRegistry.TryFind("Percy")` возвращает `false`. `SetOnPatrolPointPath`
возвращал `false`, и поток сценария блокировался навсегда.

В [CutsceneLeadActor.cs](../../Unity/Assets/Scripts/Cutscenes/CutsceneLeadActor.cs)
`SetPath` теперь при отсутствующем актёре пишет предупреждение
`SetOnPatrolPointPath actor not found: <имя>` и возвращает `true`, то есть
пропускает команду: сценарий продолжает поток, как при действии на
несуществующего актёра. Остальные ошибки `SetPath` (неизвестная точка,
неудачный старт шага) по-прежнему возвращают `false`.

Проверка на сборке `18:55:57`, 1920×1080, `--flag=--verify-npc-ground`:

- [ui-fix25-pinklady-a-1080](../Routes/ui-fix25-pinklady-a-1080/player.log)
  — exit 0; `SetOnPatrolPointPath actor not found: Percy`, затем `finish`
  frame 746/time 36.79;
- [ui-fix25-pinklady-b-1080](../Routes/ui-fix25-pinklady-b-1080/player.log)
  — exit 0; `finish` frame 750/time 37.00.

В обоих журналах нет `Cutscene waiting at` и исключений; кадры
`early/middle/after` сохранены. Ограничение: `Percy` в `GState030`
отсутствует по состоянию карты, поэтому его патруль в сцене не выполняется
(предупреждение остаётся); сцена завершается без блокировки. Принудительное
создание исключённых актёров — отдельное изменение, здесь не делалось.

## `GiveMeKids.int`: зависание `GFemSly4 RunTo` и опечатки анимаций

Сборка с этим исправлением: 2026-12-29 18:37:20 +01:00 (входит в текущую
сборку `18:58:16`).
`Assembly-CSharp.dll` SHA-256: `06EB9FF4C60565865D4ED6BE2FB4A92733ED83C4AA71764A31A5CDED2581F134`.
Журнал сборки: [build-3.log](build-3.log). Промежуточные сборки этой правки:
`18:34:30` ([build-1.log](build-1.log)) и `18:35:15` ([build-2.log](build-2.log)).

### Дефект

В полных прогонах квиддича `ui-quid-play5b-1080` и `ui-quid-play5c-1080`
сцена [GiveMeKids.int](../../GameData/System/cutscenes/GiveMeKids.int) навсегда
оставалась на строке 2 потока 3:
`Cutscene waiting at GiveMeKids.int line 2: GFemSly4 RunTo GFemSly4_Loc`.
Сцена не доходила до `finish`. Воспроизведено на сборке `17:59:29` отдельным
прогоном [ui-fix23-givemekids-a-1080](../Routes/ui-fix23-givemekids-a-1080/player.log)
со слотом [quidditch-givemekids-slot.json](quidditch-givemekids-slot.json).

Причины, установленные по данным карты и инвентарю NPC:

- строки `GFemSly4_Loc` в `Quidditch.unr` нет: в [motions.csv](../NpcGround/motions.csv)
  строка 1005 (`GiveMeKids.int`, поток 3, строка 2) имеет пустой
  `argument_exports`; в [actors.csv](../NpcGround/actors.csv) `CutMark30`
  записан с `cutname=GFemSly4`;
- нужный маркер — `CutMark30` с `CutName=GFemSly4`
  (`(-327.799; -23.851; 57.414)` м), тогда как `GFemSly4` стартует из
  `(-306.865; -23.978; 16.282)` м. Остальные `CutMark27…32` в этом ряду
  подписаны как `<персонаж>_Loc`, у `CutMark30` суффикс `_Loc` потерян;
- `CutsceneWalking.Start` при неразрешённой точке возвращал `false`, поэтому
  поток сценария оставался заблокированным навсегда.

### Исправление

В [CutsceneMarks.cs](../../Unity/Assets/Scripts/Cutscenes/CutsceneMarks.cs)
добавлен отдельный индекс только `CutMark`-актёров и fallback: если точного
имени `X_Loc` нет, но есть `CutMark` с именем/тегом `X`, используется он.
Точный поиск остаётся первым; к живым трансформам персонажей fallback не
применяется. В журнал один раз пишется
`Cutscene mark alias GFemSly4_Loc -> CutMark30 (CutMark)`.

В [CharacterModel.cs](../../Unity/Assets/Scripts/Models/CharacterModel.cs)
`ResolveSequence` после обычного поиска повторяет его для опечатки
`Figet_*` → `fidget_*`. В банке `skGoyleMesh` и у `skhp2_genmale*` есть
`fidget_2`, поэтому `Goyle Figet_2` и `GMaleRav2 Figet_2` теперь находят клип;
дамп банков сохранён в [animation-banks.txt](animation-banks.txt).

### Проверка

Финальная сборка `18:37:20`, два прогона с `--flag=--verify-npc-ground`,
1920×1080, вход [givemekids-long.input](givemekids-long.input):

- [ui-fix23-givemekids-e-1080](../Routes/ui-fix23-givemekids-e-1080/player.log)
  — exit 0, `Cutscene mark alias …`, `start GiveMeKids.int` (frame 229,
  time 10.34) → `finish GiveMeKids.int` (frame 554, time 26.75); нет
  `Cutscene waiting at`, остались только `GFemSly4 Look` и `GMaleRav3 Look`;
- [ui-fix23-givemekids-f-1080](../Routes/ui-fix23-givemekids-f-1080/player.log)
  — exit 0, те же строки, `start` frame 227/time 10.36 → `finish`
  frame 553/time 26.76.

Полный финальный матч квиддича (слот с `quidditchMatchIndex 5`, здоровье 40,
`--flag=--verify-npc-ground --flag=--verify-final-quidditch`):
[ui-fix23-quid-final-givemekids2-1080](../Routes/ui-fix23-quid-final-givemekids2-1080/player.log)
— exit 0, `Quidditch league result 150-130, Gryffindor won=True,
event=LeaveTrenchRun`, `GiveMeKids.int` start→finish (finish frame 8217,
time 139.65), `00308Quidditch_LeaveTrenchRun.int` finish (frame 8735,
time 148.29), итоговый слот — индекс 5, шесть заполненных результатов
(последний 150–130). `Cutscene waiting at` в журнале отсутствует.

Кадры движения в разные моменты (вход
[givemekids-frames.input](givemekids-frames.input)): два прогона
[ui-fix23-givemekids-g-1080](../Routes/ui-fix23-givemekids-g-1080/player.log)
и [ui-fix23-givemekids-h-1080](../Routes/ui-fix23-givemekids-h-1080/player.log),
оба `start→finish`, exit 0. Кадры:
[early](../Routes/ui-fix23-givemekids-h-1080/early.png),
[middle](../Routes/ui-fix23-givemekids-h-1080/middle.png),
[late](../Routes/ui-fix23-givemekids-h-1080/late.png),
[after](../Routes/ui-fix23-givemekids-h-1080/after.png).

История промежуточных проверок: на сборке `18:34:30`
[ui-fix23-givemekids-b-1080](../Routes/ui-fix23-givemekids-b-1080/player.log)
показал, что первая версия fallback не сработала (в словаре `poses` первым
оказался не `CutMark`); на `18:35:15`
[ui-fix23-givemekids-c-1080](../Routes/ui-fix23-givemekids-c-1080/player.log)
подтвердил движение `GFemSly4` до `CutMark30` по `NPCGROUND ... waypoint`,
но 10 секунд ожидания не хватило для `finish`; прогон
[ui-fix23-givemekids-d-1080](../Routes/ui-fix23-givemekids-d-1080/player.log)
с ожиданием 30+ секунд получил `finish`.

Ограничение: предупреждения `Missing cutscene animation GFemSly4 Look` и
`GMaleRav3 Look` остаются, потому что в банках `skhp2_genfemale*`/`skhp2_genmale*`
клипа `Look` нет (см. [animation-banks.txt](animation-banks.txt)); замену не
придумывали, чтобы не менять оригинальный сценарий. В других сценах также
встречаются прежние предупреждения `Percy/Kid10/Kid11 Clap` в
`07070DuelSnake.int` — у соответствующих моделей нет клипа `Clap`; это не
следствие данной правки. Проверка `GFemSly4_Loc` по инвентарю NPC показала,
что новый fallback влияет на единственную команду во всех картах
(`GiveMeKids.int`, поток 3), остальные разрешения идут по точному имени.
В исходном `GameData/System/Engine.u` (`Pawn.StringToAnimName` и
`CutCommand_Animate`) имя принимается только при истинном `HasAnim(name)`, а
при отсутствии клипа ставится `CutErrorString` и возвращается `false`.
Отсутствие `Look`/`Clap` в банках этих моделей — свойство оригинальных
данных, а не потеря при переносе; движок оставляет предупреждение, но
продолжает поток, чтобы не повторять оригинальный отказ.

## `Ginny fidget3` в `17180VictoryV2.int` (историческая проверка)

Сборка Windows: 2026-12-29 17:59:29 +01:00.
`Assembly-CSharp.dll` SHA-256: `30362BD6143F95C7E33B798FE4F1D3FF0C2C5F4C04D4576138C5A83C72538CBD`.

Исходный сценарий [17180VictoryV2.int](../../GameData/System/cutscenes/17180VictoryV2.int)
в строке 116 задаёт `line_114=Ginny animate fidget3`. Обработчик
`CutsceneDirector.TryAnimate` пишет `Missing cutscene animation Ginny fidget3`,
если модель не находит клип. `CharacterModel.ResolveSequence` принимает
алиасы `Pawn.StringToAnimName`: `fidget3` сопоставляется с `fidget_3`;
предупреждение остаётся только при отсутствии однозначного клипа или
если он не сэмплируется.

Проверка на текущей сборке: [ui-fix21-victory-ginny-1080](../Routes/ui-fix21-victory-ginny-1080/player.log).
Слот `Verification/UiTextureEdges/20261209-223857/scenarios/Basilisk/1/initial-slot-6.json`
(`Adv12Chamber`, `GState170`), вход
[route.input](../Routes/npc-ground-matrix-pinned-234206-Adv12Chamber-17180VictoryV2.int-GState170-a/route.input),
запуск с `--flag=--verify-npc-ground`, 1920×1080.

Ход сцены по журналу: `start 17180VictoryV2.int`, затем последовательно
`waiting at line 113` → `waiting at line 114` → `waiting at line 120` → `waiting at line 123`.
Между строками 114 и 120 находится команда `Ginny animate fidget3` (строка 116),
то есть она выполнена. В карте присутствует `/Ginny0#0/skGinnyMesh#0`
(`CharacterModel`), загружены текстуры `HPModels/Skins.skGinnyTex0/1`;
сохранённый слот содержит того же актёра, поэтому `TryFind("Ginny")` не
пропускает команду молча. В журнале нет ни `Missing cutscene animation`,
ни `Cannot play cutscene animation`, ни `NullReferenceException`.
Прогон завершён с кодом 0.

Дополнительно поиск по всем `*.log` рабочего дерева и каталогу `Verification`
не нашёл ни одного вхождения `Missing cutscene animation Ginny fidget3`
или `Cannot play cutscene animation Ginny`. Предупреждение в доступных
журналах отсутствует, а на текущей сборке клип разрешается и воспроизводится.

Ограничение: полный `finish` сцены в прогоне `ui-fix21-victory-ginny-1080`
не получен: `waitdone 100` истёк, когда сцена была на `line 123`. Это не
отсутствие сигнала: исторические прогоны
[npc-ground-matrix-pinned-234206-Adv12Chamber-17180VictoryV2.int-GState170-a](../Routes/npc-ground-matrix-pinned-234206-Adv12Chamber-17180VictoryV2.int-GState170-a/player.log)
после `line 123` прошли `line 124`, `line 127` и `line 129` с cue
`GinnyDoneWhining`, то есть сцена просто длиннее 100 секунд. Для проверки
анимации этого достаточно: команда `fidget3` выполнена до ожидания. Повтор
двух полных прогонов главы 7 остаётся отдельным пунктом плана.
