# Освещение накладных картин зала

**28 декабря 2026 года.** Исправлено несоответствие освещения новых картин:
раньше все 67 накладных панелей рисовались материалом `Hp2UnlitSurface`,
который вообще не учитывал свет зала. Поэтому в тёмных проходах картины
выглядели либо пересвеченными, либо проваливались в темноту, а рядом со
стенами — как вклеенные.

## Что изменено

В [GrandStaircasePortraitOverrides.cs](../../Unity/Assets/Scripts/Preview/GrandStaircasePortraitOverrides.cs):

- накладки переведены на шейдер `BspLighting` (`HP2/Baked BSP`) — тот же,
  которым освещаются стены и исходные BSP-портреты;
- для каждой из 67 панелей световые координаты считаются по той же
  BSP-проекции, что и у лежащей под панелью стены (`BspWorld.TextureProjection`
  + `BspLighting.Uv`), а ambient берётся из зоны узла BSP;
- вершины квада получают lightmap UV, `frontAmbient`/`backAmbient` и
  нулевые `grid`/`stepU`/`stepV`; шейдер использует запечённый
  `_BspDirectLight` + ambient зоны;
- к materials применяется общий `BspLighting.Apply`, то есть тот же атлас
  света, что у стен;
- прозрачный фон, alpha-blend, `Cull Off`, отсутствие коллизии, теней и
  изменения геометрии сохранены.

В [MapSceneContents.cs](../../Unity/Assets/Scripts/Preview/MapSceneContents.cs)
в `Install` теперь передаются `bsp` и `lighting` (вызов остаётся только для
`Grandstaircase_hub`).

В журнале загрузки карты теперь пишется
`PORTRAIT_OVERRIDE map=Grandstaircase_hub panels=67 portraits=196 lit=1`.

Ограничение: используется статический direct+ambient путь освещения BSP и
обновляемый атлас света; отдельная per-pixel добавка динамического света
палочки к накладкам не применялась. Освещение от свечей, факелов и
обновляемых источников, попадающее в BSP-атлас, на картины действует.

## Проверка

Первая проверенная сборка: `2026-12-28 00:32:49 +01:00`, `-cleanCampaignBuild`.

- `Builds/Windows/Campaign.exe` — SHA-256
  `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `Campaign_Data/Managed/Assembly-CSharp.dll` — SHA-256
  `8696005F1C888EB20E11161C44003118472985DA57243D365E81556AF6BA8653`.

Два независимых прогона на одном маршруте
[grand_staircase_lighting.input](../Routes/grand_staircase_lighting.input):

| Прогон | Результат | Кадры | Журнал |
| --- | --- | --- | --- |
| `general-1` | код 0; `lit=1`; 67/196; 0 исключений | [стена A](runs/general-1/wall-a.png), [стена B](runs/general-1/wall-b.png) | [player.log](runs/general-1/player.log) |
| `general-2` | код 0; та же сборка; `lit=1`; 67/196; 0 исключений | [стена A](runs/general-2/wall-a.png), [стена B](runs/general-2/wall-b.png) | [player.log](runs/general-2/player.log) |

Дополнительно на той же сборке проверены Lit-кадры двух исправленных картин:
[cropfix-883](runs/cropfix-1/cropfix-883.png) и
[cropfix-911](runs/cropfix-1/cropfix-911.png) — `lit=1`, ошибок нет.

По запросу заказчика 28.12.2026 в 00:40 выполнена повторная чистая пересборка:
**`2026-12-28 00:40:49 +01:00`**, `-cleanCampaignBuild` («Rebuilding Data files
because BuildOptions.CleanBuildCache is set»), журнал —
[rebuild-1/windows-build.log](rebuild-1/windows-build.log). Обе SHA-256-суммы
(`Campaign.exe` и `Assembly-CSharp.dll`) совпали с первой сборкой. На новой
метке тем же маршрутом выполнены ещё два независимых прогона:
`rebuild-1/run-1` и `rebuild-1/run-2` — код 0, метка `00:40:49`, по 2 кадра,
`lit=1`, 67/196, `portraits=196`, 0 исключений. Кадры — [стена A](rebuild-1/run-1/wall-a.png),
[стена B](rebuild-1/run-1/wall-b.png); журналы —
[run-1](rebuild-1/run-1/player.log), [run-2](rebuild-1/run-2/player.log).

![Освещение в зале](ingame_contact.png)

На широких ракурсах картины у свечей тёплые и яркие, а в тенях — тёмные, как
и стены; на тёмном проходе сочетание «тёмная исходная картина / светлая
накладка» устранено. В кадре `cropfix-911` видно, что освещение теперь
одинаково применяется и к раме, и к живописи.
