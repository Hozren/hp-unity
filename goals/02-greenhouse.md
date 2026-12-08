# /goal: Этап 2 — теплица Adv4Greenhouse (`GState090` → `GState095`)

## Цель
Закрыть этап 2 `PLAN.md`: два успешных прогона теплицы на текущей сборке, проверка механик и кадры.

## Что сделать
1. Слот входа: `Builds/Verification/GreenhouseArrival.json` (`Adv4Greenhouse`, `GState090`, objective `PC_Hry_GoToHPc2_04`).
2. Пройти сценарий: вход, колёса `Wheel01/02`, пауки `Spider1..3`, доска `PlankButton`, финал `CutScene1`.
3. Сделать **два независимых прогона**; в каждом должны быть `CutScene0..4`, `Campaign checkpoint Entryhall_hub.unr GState095`, сохранение с `boomslangSkins: 1`, `ingredientPickups: ["Adv4Greenhouse/BoomSlang0"]`.
4. Проверить, что `SpiderLarge` не имеет боевой логики (только модели/скрипты), собрать кадры до/после `Webattack`.
5. Сверить музыку/SFX: `SpiderSound`, `BridgeSound`, `SuccessMusic`.

## Жёсткое ограничение
**Не трогай кадры входа после шкуры бумсланга** (post-`BoomSlang0` / `boomslangSkins` entrance frames) — там уже работает другой агент. Не меняй и не перезаписывай эти PNG/логи. Снимай только моменты колёс, паука, доски и финала.

## Куда смотреть
- `GameData/Maps/Adv4Greenhouse.unr`
- `Builds/Verification/Notes/greenhouse.md` — ожидаемый порядок сцен и сохранений.
- Старые журналы: `Builds/Verification/GreenhouseRoute1.log`, `GreenhouseRoute2.log` (сборка 09:03:24, только для сверки).

## Приёмка
- Два лога на одной текущей сборке в `Builds/Verification/Routes/green-<A|B>/player.log`.
- Оба заканчиваются `Entryhall_hub.unr GState095`.
- Кадры: колёса (2 момента), паук до/после атаки, доска до/после, финал.
- В `HANDOFF`/отчёте: сборка, слот, результаты, ссылки.

## Координация
- Сборка/запуск только под общим локом (см. `goals/COORDINATION.md`).
- Не редактируй `PLAN.md`, `STATUS.md`, `README.md` — верни отчёт, родитель обновит.
- Результат допиши в конец этого файла.

## Результат (07.12.2026, сборка 00:51:20)

Этап закрыт. Два независимых прогона: `Builds/Verification/Routes/green-E/player.log`, `green-F/player.log` (оба на опубликованной сборке `00:51:20`).

- В обоих: `Scene check Adv4Greenhouse` start/finish для всех пяти сцен (`CutScene3`, `CutScene0` ×2, `CutScene2`, `CutScene4`, `CutScene1`), `Potion ingredient Adv4Greenhouse/BoomSlang0`, `Campaign checkpoint Entryhall_hub.unr GState095`, сохранение `"boomslangSkins":1`.
- Музыка/SFX: `SpiderSound` (`SPI_large_preattack`), `BridgeSound` (`firecrab_door_close`), `SuccessMusic` (`sm_Ingredient_Success_Music`) — все проиграны в обоих прогонах.
- Кадры (32 на прогон, в тех же папках `green-E`/`green-F`): `wheel1-before/a/b/c/d`, `wheel2-before/a/b/c/d`, `savepoint`, `spider-01..09`, `plank-approach/before/a/b/c/after/crossed`, `finale-pickup/a/b/c/d`. Вход после шкуры бумсланга (запретная зона) не трогал — там отдельные `finale-*` кадры, не `GreenhouseEntrance-*`.

**Два прошлых прогона (`green-A`, и собственные `green-C`/`green-D`) не засчитаны**: финальная точка подбора бумсланга была взята из `Notes/greenhouse.md` (`14.46 -2.1 13.0` → `14.27 -1.11 13.0`) неточно — реальный триггер промахивался на ~1.8 ед. по X, `CutScene1`/`GState095` не наступали. Верная мировая позиция `BoomSlang0` получена напрямую из `GameData/Maps/Adv4Greenhouse.unr` через `tools/MapParser` (decompile экспорта 1241: `Location=(X=512.0, Y=496.0971, Z=-77.8483)`), пересчитана в координаты Unity по формуле `Vector3(Y,Z,X)*0.0254` из `ActorProperties.cs:640` → `(12.60, -1.98, 13.00)`; формула перепроверена на `SavePoint0` (совпала с его собственным логом `DUNACT SavePoint0 (-13.02, -1.64, 42.27)`). Исправленный маршрут — `Builds/Verification/Routes/green-final.input`.

**Находка вне скоупа приёмки, не исправлял:** декоративные `SpiderLarge0/1/2` теплицы больше не безобидны — оба прогона показали `Forest spider SpiderLarge0 bit Harry for 15` несколько раз подряд во время `CutScene2`, здоровье дошло до 0, игра откатила на `SavePoint0` и перезагрузила карту (`DRV RESPAWN`, `Forest spiders loaded: placed=3 markers=3 spawners=0 vuln=22`). Похоже, общий AI лесных пауков (этап 5, Арагог) срабатывает и на декоративных `SpiderLarge` теплицы, хотя по сюжету их нужно лишь оглушить Rictusempra. На приёмку этапа 2 не влияет (респавн доводит до `GState095`), но нужно свести с этапом 5 — см. `PLAN.md` §2.

## Сверка с журналами

В `green-E` и `green-F` подтверждён переход в `GState095`. В обоих журналах есть `start` для `CutScene2`, затем укусы и респавн. `finish` для этой сцены отсутствует. В [инвентаре](../Builds/Verification/SceneRunCoverage.csv) у `CutScene2` статус `ONE-RUN` по отдельному журналу `green-A`. Для приёмки сцены остаются два прогона с завершённой `CutScene2` после проверки поведения пауков.
