# Поведение привидений

Windows-плеер пересобран `2026-12-28 00:54:16 +01:00` через
`Hp2.Player.Editor.CampaignBuild.Windows` по постоянному пути
`Builds/Windows/Campaign.exe`. SHA-256 `Assembly-CSharp.dll`:
`BA2549531B737A4B31A7C9027E8F5CD0A4E6FACCA14CDC52BD76553B23452A1E`.
Предыдущая сборка `2026-12-28 00:44:24 +01:00` и её прогоны ниже оставлены
как историческая проверка; хеши DLL и EXE после пересборки не изменились.

## Что изменено

- `Unity/Assets/Scripts/Preview/GhostBehavior.cs` — общий компонент для
  размещённых `BloodyBaron`, `fatfriar`, `NHNick`, `NHNickPetrified`,
  `MoaningMyrtle`: `patrolFollowSpline` по `SplinePathName` / `FirstSplinePoint`
  с `SplineSpeed`, зацикливанием и анимацией `Fly`; `patrol` по
  `FirstPatrolPoint` для Myrtle; пауза на время `Capture` кат-сцены.
- `Unity/Assets/Scripts/Actors/ActorProperties.cs` — чтение
  `SplinePathName`, `FirstSplinePoint`, `bLoopPath`, `bUseFraySplines`,
  `Opacity` и признака наличия `Next` у `InterpolationPoint`.
- `Unity/Assets/Scripts/Cutscenes/CutsceneSpline.cs` — построение замкнутого
  или открытого Bezier-маршрута из упорядоченных точек.
- `Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs` — `GotoState stateIdle`
  теперь также переводит `GhostBehavior` в Idle.
- `Unity/Assets/Scripts/Preview/MapPreview.cs` — установка `GhostBehavior`
  рядом с остальными NPC-компонентами.

`Peeves` не входит в этот компонент: его рельсовый бой и `Annoyance` уже
реализованы в `PeevesEncounter`.

## Покрытие классов

В исходных картах 15 привидений: `BloodyBaron` — 5, `fatfriar` — 6,
`NHNick` — 2, `NHNickPetrified` — 1, `MoaningMyrtle` — 1. У 7 из них задан
`InitialState=patrolFollowSpline`:

| Карта / актор | Маршрут | Скорость | Точек |
|---|---|---|---:|
| `Adv7SlythComRoom/bloodybaron0` | `BaronRails` | 70 uu/s | 9 |
| `Ch2Skurge/bloodybaron1` | `MMPath` | 150 | 3 |
| `Ch2Skurge/fatfriar0` | `FFPath` | 100 | 3 |
| `Ch2Skurge/bloodybaron0` | `BBPath2` | 150 | 4 |
| `Ch2Skurge/fatfriar1` | `FFPath2` | 100 | 3 |
| `Ch2Skurge/fatfriar2` | `BBPath` | 150 | 3 |
| `Grandstaircase_hub/fatfriar1` | `FatFriarIP` | 40 | 8 |

`MoaningMyrtle0` использует `PatrolPoint50` и цепочку из 4 точек патруля.
`Entryhall_hub`: `NHNick1`, `fatfriar0`, `bloodybaron0` — статичные NPC.
`Grandstaircase_hub`: `NHNick0`, `fatfriar0`, `bloodybaron1`,
`NHNickPetrified0` — статичные/сценарные NPC и неподвижная поза.

## Прогоны на Windows-сборке

Запуск: `Campaign.exe --map <карта> --game-state GState000 --play-map
--capture-frame ... --capture-after ... -batchmode -force-d3d11`, переменная
`HP2_GHOST_TRACE=1` включала строки `GHOSTTRACE`. Строки
`Ghost ... follows ...` подтверждают выбранный маршрут, скорость, число
точек, зацикливание и клип.

| Прогон | Карта | Результат |
|---|---|---|
| `run-ch2-b`, `run-ch2-c` | `Ch2Skurge` | Все 5 призраков идут по своим маршрутам; за 10 с смещения 17.9–31.5 м |
| `run-grand-a`, `run-grand-b` | `Grandstaircase_hub` | `fatfriar1` идёт по `FatFriarIP` (~11.2 м за 12 с), `MoaningMyrtle0` — по 4 точкам (~10.4 м); статичные призраки не смещаются |
| `run-adv7-a`, `run-adv7-b` | `Adv7SlythComRoom` | `bloodybaron0` идёт по `BaronRails` (~15.9 м за 10 с) |
| `run-entry-a`, `run-entry-b` | `Entryhall_hub` | Все три призрака остаются в исходных точках |

Быстрые прогоны `Ch2Skurge` до последней правки `Next` (`run-ch2-a`) в зачёт
не входят. После исправления проверка выполнена дважды (`run-ch2-b` и
`run-ch2-c`).

## Визуальные и сценарные проверки

- `Verification/Routes/ghost-behavior-grand-visual-b`: кадр
  `grand-fatfriar-b1.png` показывает Fat Friar в полёте у лестницы.
- `Verification/Routes/ghost-behavior-grand-visual-d`: пара кадров
  `grand-fatfriar-d1.png` / `grand-fatfriar-d2.png` с разным положением
  Fat Friar по высоте в одном прогоне.
- `Verification/Routes/ghost-behavior-diary-a` (`14040Diary.int`) и
  `ghost-behavior-goyle-a` (`11040BitOfGoyle.int`): сцены запущены на той же
  сборке, исключений `Exception`/`NullReference` нет; Myrtle корректно
  захватывается и удерживается сценой.

## Пересборка 2026-12-28 00:54:16 +01:00

После пересборки выполнены два контрольных прогона `Ch2Skurge`
(`run-ch2-d`, `run-ch2-e`) и два `Grandstaircase_hub`
(`run-grand-rebuild-a`, `run-grand-rebuild-b`), все с `GState000` и
`HP2_GHOST_TRACE=1`. Все четыре запуска завершились с кодом 0, без
`Exception`/`NullReference`.

- `Ch2Skurge`: все 5 призраков снова идут по своим маршрутам; за 9 с
  смещения 17.4–28.0 м.
- `Grandstaircase_hub`: `fatfriar1` и `MoaningMyrtle0` движутся
  (~8.1 и ~7.8 м за 9 с), `NHNick0`, `fatfriar0`, `bloodybaron1` и
  `NHNickPetrified0` остаются неподвижными.

## Замечание по исходным данным

У `fatfriar2` в `Ch2Skurge` последняя точка `BBPath` не содержит
сериализованного `Next`; как и в `Engine.InterpolationPoint`, порт
автосвязывает такие точки по позиции, поэтому путь остаётся замкнутым.
Явный `Next=None` при наличии свойства в карте, наоборот, считается концом
маршрута.
