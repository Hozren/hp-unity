# Доски `Blackboard1`: HD-апскейл и разные меловые сюжеты

Проверено на установленной сборке **`2026-12-28 23:23:58 +01:00`**
([Campaign.exe](../../Builds/Windows/Campaign.exe)). В сборку вошли и
параллельные изменения (`SolidProps`, `HdIndicators`), поэтому хеш DLL общий
для этих работ:

- `Assembly-CSharp.dll` — `8D06F0A76C9D45C326C0F16CA4EF63CD048CFC30D287C898B546C19E3708E3B1`;
- `Campaign.exe` — `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
- `resources.assets` — `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.

## Что сделано

Доска в скриншоте — скелетный меш `skBlackboard1` из `HProps.u` с текстурой
`Skins.skBlackboard1Tex0` (128×128). Она одна на все шесть размещённых
`Blackboard1`:

- `Entryhall_hub/Blackboard0`;
- `Grandstaircase_hub/Blackboard0…3`;
- `Adv3DungeonQuest/Blackboard0`.

Текстура включает не только меловую поверхность, но и деревянную раму/фон,
поэтому для вариантов сохранена рама HP2, а заменена только область грифельной
доски. Базовый слой и лица вариантов апскейлены **`realesrgan-x4plus`** ×4
(128×128 → 512×512). Лица из других игр предварительно апскейлены тем же
процессором и вписаны в целевую область без изменения UV.

**Пакет:** `Unity/Assets/StreamingAssets/BoardHD` — 6 PNG /
≈1,70 МиБ. Он отдельный от `TexturesHD`: мировой HD-набор (2 400 PNG) и
`UIHD` (61 PNG) не менялись.

| Вариант | Файл | Источник и сюжет | Доска |
| ---: | --- | --- | --- |
| 0 | `skBlackboard1Tex0_0.png` | родная HP2 `HProps/Skins.skBlackboard1Tex0` — зелье и руны | `Entryhall_hub/Blackboard0` |
| 1 | `skBlackboard1Tex0_1.png` | HP2 `DRTexSkin1.Blackboard2` — объявление «Пророцицания в среду ОТМЕНЕНЫ!!!» | `Grandstaircase_hub/Blackboard0` |
| 2 | `skBlackboard1Tex0_2.png` | HP2 `DRTexSkin1.Blackboard4` — меловая фигурка/схема | `Grandstaircase_hub/Blackboard1` |
| 3 | `skBlackboard1Tex0_3.png` | HP2 `DRTexSkin1.Blackboard7` — «Дуэльный клуб» и скрещённые палочки | `Grandstaircase_hub/Blackboard2` |
| 4 | `skBlackboard1Tex0_4.png` | HP3 `HP3_Furniture.Chalkboard_Image1_Top_SM` — древо/звёзды | `Grandstaircase_hub/Blackboard3` |
| 5 | `skBlackboard1Tex0_5.png` | HP3 `HP3_Furniture.Chalkboard_Image2_Top_SM` — алхимический круг | `Adv3DungeonQuest/Blackboard0` |

Контрольные суммы и исходные области — в
[board-hd-manifest.csv](board-hd-manifest.csv). Из HP1 (`Chalkboard`,
`Chalkboard_3`) извлечены только пустая рама и повтор уже имеющейся доски;
в пакет они не вошли. HP3 дала два самостоятельных сюжета, HP2 —
три готовых «объявления» для школьных досок.

## Как подключено

- [BoardTextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/BoardTextureOverrides.cs)
  читает `StreamingAssets/BoardHD/skBlackboard1Tex0_{variant}.png` и
  отключается вместе с другими HD-паками через `HP2_HD_TEXTURES=0`.
- [WorldCharacterModels.cs](../../Unity/Assets/Scripts/Models/WorldCharacterModels.cs)
  после `DressModel` находит материал с `skBlackboard1Tex0`, клонирует его для
  конкретной доски и ставит вариант. Материалы и текстуры освобождаются в
  `OnDestroy` при смене карты.
- Выбор варианта: `Entryhall_hub` — 0; `Grandstaircase_hub` — 1 + номер
  `BlackboardN` (0…3); `Adv3DungeonQuest` — 5. Для остальных карт с
  `Blackboard1` остаётся вариант 0 (HD-оригинал).
- При `HP2_HD_TEXTURES=0` доски, как и раньше, используют одну общую исходную
  текстуру 128×128; это пригодилось для HD-off сравнения.

Важно: меш отображает текстуру с перевёрнутой по V координатой, поэтому
исходные PNG (и контактный лист в ориентации текстуры) выглядят «вверх ногами».
В игре надписи читаются правильно — смотрите игровые кадры ниже.

## Проверка

Все прогоны сделаны через `tools/run_route.py` с `--require-build`; камера
ставилась в `bounds.center - transform.forward × 5.5` (FOV 35). Для
`Adv3DungeonQuest` добавлен флаг `--verify-npc-ground`, без него
`HerbWalkQA.Allowed()` не пускает маршрут в эту карту.

| Прогон | Карта / режим | Результат | Журнал |
| --- | --- | --- | --- |
| `board-probe-entryhall` | Entryhall, загрузка | 1 `BOARDHD`, 1 `BLACKBOARD`, 0 исключений | [log](../Routes/board-probe-entryhall/player.log) |
| `board-entryhall-sides` | Entryhall, обе стороны камеры | 1/1, 0; правильная сторона — `center - forward` | [log](../Routes/board-entryhall-sides/player.log) |
| `board-entryhall-test` | Entryhall, 1920×1080 | 1/1, 0 | [log](../Routes/board-entryhall-test/player.log) |
| `board-entryhall-720` | Entryhall, 1280×720 | 1/1, 0 | [log](../Routes/board-entryhall-720/player.log) |
| `board-entryhall-off` | Entryhall, HD off | 0/0, 0 | [log](../Routes/board-entryhall-off/player.log) |
| `board-probe-grand` | Grandstaircase, загрузка | 4 `BOARDHD`, 4 `BLACKBOARD`, 0 | [log](../Routes/board-probe-grand/player.log) |
| `board-grand-1080` | Grandstaircase, 1920×1080, 4 доски | 4/4, 0 | [log](../Routes/board-grand-1080/player.log) |
| `board-grand-720` | Grandstaircase, 1280×720, 4 доски | 4/4, 0 | [log](../Routes/board-grand-720/player.log) |
| `board-grand-off` | Grandstaircase, HD off | 0/0, 0 | [log](../Routes/board-grand-off/player.log) |
| `board-probe-adv3` | Adv3DungeonQuest, загрузка | 1/1; NRE 68 в `HerbWalkQA.Tick` | [log](../Routes/board-probe-adv3/player.log) |
| `board-adv3-1080` | Adv3DungeonQuest, 1920×1080 | 1/1; NRE 62 в `HerbWalkQA.Tick` | [log](../Routes/board-adv3-1080/player.log) |
| `board-adv3-off` | Adv3DungeonQuest, HD off | 0/0; NRE 49 в `HerbWalkQA.Tick` | [log](../Routes/board-adv3-off/player.log) |

В `Adv3DungeonQuest` QA-драйвер пишет `NullReferenceException` в собственном
`HerbWalkQA.Tick` (одинаково при HD on и HD off), но `BOARDHD`/`BLACKBOARD`
загружаются, камера снимает доску, а кадр `board.png` корректен. Исключение
относится к тестовому драйверу, а не к коду доски: в стеке нет
`WorldCharacterModels`/`BoardTextureOverrides`.

### Кадры

Все шесть досок в одном кадре (игровая камера, уже правильная ориентация):

![Шесть досок в игре](in-game-boards-contact.png)

HD-off и HD-on для Entryhall:

- [HD on](../Routes/board-entryhall-test/board.png);
- [HD off](../Routes/board-entryhall-off/board.png).

Grandstaircase: [Blackboard0](../Routes/board-grand-1080/board0.png) ·
[Blackboard1](../Routes/board-grand-1080/board1.png) ·
[Blackboard2](../Routes/board-grand-1080/board2.png) ·
[Blackboard3](../Routes/board-grand-1080/board3.png).

Контактный лист текстур (ориентация текстуры, не игровая) —
[boards-contact.png](boards-contact.png).

## Воспроизведение

```powershell
python tools/upscale_blackboard_textures.py
```

Скрипт заново извлекает лица из `Verification/BlackboardHD/drtex` и
`Verification/BlackboardHD/hp3`, прогоняет `realesrgan-x4plus` и пишет пакет в
`Unity/Assets/StreamingAssets/BoardHD`. Исходники получены
`TextureSourceExport.Run` из `HProps.u`, `DRTexSkin1.utx` (оригинальная
установка HP2) и `HP3_Furniture.utx` (HP3); журналы экспорта лежат рядом
(`export.log`, `drtex-export.log`, `hp3-export.log`).

## Ограничения

- Затронуты только `Blackboard1`. Киоски `BlackboardQuidditch` /
  `BlackboardWizDuel`, а также отдельные world-текстуры `Chalkboard_3`,
  `ChalkBoard_GH1` не входят в этот пакет.
- Варианты доски появляются только при включённом HD (`HP2_HD_TEXTURES` не
  равен `0`); при HD off все доски снова одинаковые.
- Сюжеты взяты из HP2/HP3 и вписаны в раму HP2; новых надписей и
  перерисовки «с нуля» нет. Тексты на досках — часть исходных игровых
  текстур, не локализация Unity.
- Доски с вариантами 1–5 используют 512×512 PNG; для 4K их разрешения может
  не хватить, проверка была на 1080p и 720p.
- Проверка `Adv3DungeonQuest` сопровождается известным исключением
  `HerbWalkQA.Tick` (см. выше); оно не влияет на загрузку доски, но мешает
  считать журнал полностью чистым.
