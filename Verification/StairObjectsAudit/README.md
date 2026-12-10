# Аудит размещения пропов (лестницы, фонари, свечи) — Grandstaircase_hub и все карты

Анализ дефектов «парящих» объектов на главной лестнице. Инструмент сверяет правило
размещения порта с авторской расстановкой оригинала. Только диагностика, код игры не менялся.

## Инструмент и метод

`Verification/StairObjectsAudit/` — консольный C# (переиспользует `../CauldronAudit/Reader.cs`
и ридеры Unity `UnrealPackage`/`TaggedDefaults`/`BspWorld`/`SkeletalModel`).

```bash
dotnet run --project Verification/StairObjectsAudit -c Release -- hp2_orig Verification/StairObjects
```

Выход:

- `Verification/StairObjects/prop_placements.csv` — 6479 пропов (`hgame.HProp`, все карты):
  позиция/ротация/DrawScale/PrePivot/CollisionHeight/флаги, параметры меша
  (`Origin.Z`, `BoundsMin.Z`, подошва ниже Location), правило выравнивания оригинала и порта,
  внесённое смещение (`displacement_uu/m`), высота подошвы над полом в обоих вариантах.
- `Verification/StairObjects/prop_mesh_evidence.csv` — 17 мешей семейства lamp/torch/candle:
  `Origin`, `BoundsMin.Z`, `Scale` (все: Origin=(0,0,0), Scale=(1,1,1)).

Правила выравнивания в аудите:

- **оригинал**: `bAlignBottomAlways || (bAlignBottom && bCollideWorld && Physics!=0 && CollideType!=3)`
  (как `PlacedModelDefaults.ResolveAlignment`, но без принуждения);
- **порт**: то же **`|| Engine.Pawn в цепочке класса`** (`WorldCharacterModels.Create`,
  `Unity\Assets\Scripts\Models\WorldCharacterModels.cs:199` — `... || settings.Pawn`);
- смещение подошвы при выравнивании: `(Origin.Z − BoundsMin.Z)·Scale.Z·DrawScale − CollisionHeight − 2.5`
  (уу вдоль локального верха; совпадает с `CharacterModel.BottomOffset`).

## Механизм дефекта парящих объектов (подтверждён)

Все фонари/свечи — потомки `Engine.Pawn` (`HCandlesLamps → HProp → HPawn → Pawn`). Для них
`bAlignBottom=True`, но правило оригинала не срабатывает (обычно `Physics=0`, статичная
расстановка), и **оригинал рисует меш авторски: подошва = Location − (Origin.Z−BoundsMin.Z)·Scale.Z·DrawScale**.
Авторская расстановка кладёт подошву точно на пол:

| Класс | n | подошва на полу (<10 см) в авторской расстановке | то же в порте |
|---|---|---|---|
| LampEntrance | 26 | 26 | 4 |
| CandlesFloorTrippleCandle | 223 | 222 | 1 |
| CandlesFloorSingleCandle | 274 | 259 | 12 |

Пример `LampEntrance` (Grandstaircase_hub): подошва меша 44,19 уу ниже Location, пол — 44,31 уу
ниже (расхождение 3 мм). Порт добавляет принудительное выравнивание и поднимает меш на
`44,19 − 32 − 2.5 = +9,69 уу = +0,25 м`; там, где `CollisionHeight=1` (LampEntrance6), — на
`+40,69 уу = +1,03 м`. Ровно наблюдаемое «парение».

Тот же класс дефекта уже встречался: `BossRailMove0` (`goals/12-mechanics.md`, исправлен
opt-out `UseAuthoredMeshPivot` для 4 классов) и открытый пункт `HANDOFF.md` §1 (остаточное
вертикальное расхождение по `Location/PrePivot/CollisionHeight/bAlignBottom`).

## Инвентарь: Grandstaircase_hub (552 пропа, 477 со смещением ≠ 0)

| Класс | Кол-во | Смещение порта | Видимость |
|---|---|---|---|
| LampEntrance | 10 | **+9,69 уу (+0,25 м)**, LampEntrance6 **+40,69 уу (+1,03 м)** | сильно парят («фонари на лестницах») |
| CandlesFloorSingleCandle | 33 | +7,95 уу (+0,20 м) | парят |
| CandlesFloorTrippleCandle | 20 | +7,04 уу (+0,18 м) | парят |
| hanginglampGS (др. карты) | 120 | +10,50 уу | парят |
| CandlesWallTripleCandle | 23 | −6,24 уу | утоплены в стену |
| CandlesWallSingleCandle | 12 | −0,15…−12,33 уу | утоплены |
| NorrisTorch | 14 | −1,94 уу (−5 см) | почти незаметно |
| CandleF (спрайты пламени) | 96 | −14,2…−19,8 уу | пламя ниже свечей |
| LightRayBig | 12 | +143…+437 уу | световые лучи смещены на метры |
| Прочие (столы, книги, кровати) | ~300 | ±2,5…±30 уу | см. CSV |

Общая охваченная область: 42 карты, 6479 пропов, 4882 со смещением ≠ 0.
Полнота: только классы `hgame.HProp` (мебель, фонари, свечи, световые лучи, растения и т.п.).
NPC-пешеходы, спрайты без меша (`candleflame`, `TorchFire01`) и объекты вне HProp в реестр
не входят; для спрайтов `CandleFlameSprites.Place` ставит спрайт в `Location` без смещений.

## Дефект текстуры (кандидаты на главной лестнице)

UV-математика мира (`WorldGeometry.Build`: `u = dot(P−Base, TextureU) + PanU`, деление на
размер текстуры) воспроизводит UE2 точно; поворот текстуры на ~90° возникает только из-за
выбора кадра текстуры для браш-моделей: `BspWorld.ReadBrushMaterials`/`TextureProjection`
(`Unity\Assets\Scripts\Geometry\BspWorld.cs:60–63, 191–226`) берёт `Base/TextureU/TextureV/Pan`
из **FPoly** (редакторные данные CSG), тогда как оригинальный рендерер UE2 использует
**BSP-запись поверхности** (`FBspSurf`); плюс на браше может быть смесь кадров, если
`BrushPoly` вне диапазона (fallback на BSP per-surface).

Данные `Verification/TextureAudit/surfaces.csv` (сравнение FPoly vs BSP кадра):

- **Grandstaircase_hub: 147 поверхностей FPoly ≠ BSP**:
  - `Model879 / Mover37 / 'Step'`, поверхность 5 (ступень): **U/V транспонированы — 90°**;
  - `Model921 / Mover14`: 5 поверхностей с разворотом/зеркалом 180°;
  - `Model448 / ElevatorMover12` (`dumbledoor01`): 1 поверхность с зеркалом 180°;
  - `Model244 / Mover8` (93), `Mover26` (11), `Mover27` (6), `ElevatorMover8` (9), мелкие муверы (15):
    только сдвиг фазы (origin/pan), направление и масштаб U/V совпадают.
- По всем картам: 1595 поверхностей FPoly ≠ BSP, из них **344 с U строго перпендикулярно BSP-U
  (90°)**, включая ступени `Adv3DungeonQuest Model809 / Mover53 / LumosStairs4` (12 поверхностей)
  и `Grandstaircase_hub Model879 / Mover37 / 'Step'`.

Замечание аудита MoverAudit (`tools/MoverAudit/SeamAudit.cs:155`): инструмент швов считает
U/V из BSP, а Pan/Texture — из FPoly (смешанный кадр), т.е. его классификация фазы швов
может расходиться с рендером.

## Границы охвата и открытые вопросы

- Направление смещения пропов проверено для `HProp`; для прочих статичных пешеходов
  (например, `Peeves`) механизм тот же — уже известен по `BossRailMove`.
- Спрайты пламени (`candleflame`, `TorchFire01`) и смещение пламени факелов относительно меша
  (`MapParticleEffects.InstallPawnEffects`) не проверялись — возможен отдельный дефект привязки.
- Какой именно участок лестницы с «повёрнутой» текстурой видел пользователь — требует кадра
  с локацией; кандидаты по данным: `Mover37` (90°), `Mover14`/`ElevatorMover12` (180°),
  а также сдвиги фазы на `Mover8/26/27` (визуально «съехавшая» текстура ступеней).

## Исправление (сборка 2026-12-09 23:42:06 +01:00)

Применены корневые правки (независимое ревью — PASS, одна корректирующая правка ревьюера):

1. `WorldCharacterModels.Create` (~:204): выравнивание подошвы только по правилу оригинала
   (`PlacedModelDefaults.ResolveAlignment`), принуждение `|| settings.Pawn` удалено;
   settle-гейт (~:232) ограничен `align`, чтобы «парящие» объекты не притягивались к полу;
   `SpawnCreature` (~:298) выравнивает ходячих создаваемых существ (нужен ground motion).
2. `CharacterModel.SnapSoleToFloor` — ранний выход при `!bottomAligned` (правка ревьюера:
   кат-сцена Teleport больше не стаскивает авторски висящие объекты на пол).
3. `BspWorld.TextureProjection` — всегда BSP-кадр (`FBspSurf`); FPoly-override
   (`ReadBrushMaterials`, `brushTextureFrames`) удалён.

Проверка на Windows-сборке:

- **Фонари на лестнице**: 2 прогона (`Verification/Routes/stair-lamp-fix-A|B`, тот же слот и
  маршрут, что и кадры «до») — пьедестал `LampEntrance` стоит на площадке (до: +0,25 м воздуха,
  у `LampEntrance6` +1,03 м).
- **Парящие объекты**: 2 прогона (`Verification/Routes/ghost-hover-fix-B|C`) — `BloodyBaron`
  и `fatfriar` висят на авторской высоте над полом, NPC-студенты стоят на полу.
- **Текстуры**: `Verification/StairObjectsAudit/MoverUv-after` — 2 прогона × 3 карты
  (Grandstaircase_hub, Adv3DungeonQuest, Ch6WizardCard), все exit 0. Классификация швов
  в игровых журналах: `project_uv_light` (расхождение UV-проекций) — было 29 швов на
  Grandstaircase_hub и 58 на Adv3DungeonQuest, стало 0; все перешли в
  `preserve_texture_project_light`. Кадры ступеней `Mover26` до/после:
  `Verification/TextureAudit/MoverRuns/.../Mover26-closed.png` vs
  `Verification/StairObjectsAudit/MoverUv-after/.../Mover26-closed.png`.
- Остаточные случаи: `NHNickPetrified` (единственный коллизионный ходячий актор с
  неправилом bAlignBottom; ground motion для него отключается — актор неподвижен).
  Швовый аудит `tools/MoverAudit/SeamAudit.cs:155` по-прежнему смешивает BSP U/V с FPoly Pan —
  известное расхождение инструмента, на рендер не влияет.
