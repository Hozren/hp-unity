# Фильтрация мировых текстур: 16x AF и смещение мип-уровней

Проверенная Windows-сборка: **`2026-12-28 03:16:17 +01:00`**, собрана через
`Hp2.Player.Editor.CampaignBuild.Windows` в `Builds/Windows/Campaign.exe`
(Unity `6000.0.73f1`, Direct3D 11). Метка внутри сборки совпадает:
[build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).

- `Assembly-CSharp.dll` — SHA-256 `175F31F612723B6A0AF09EE82C36A797FF7AE833036666997863B75F8FE01851`.
- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- Сборка: [build-final.log](build-final.log).

## Что изменено

В `WorldMaterials.CreateSlot` для каждой текстуры, создаваемой из пакетов игры, теперь
задаются:

```csharp
texture.filterMode = FilterMode.Trilinear;
texture.anisoLevel = 16;
texture.mipMapBias = -0.5f;
```

Файл: [WorldMaterials.cs](../../Unity/Assets/Scripts/Geometry/WorldMaterials.cs#L174-L183).
Через этот загрузчик проходят текстуры BSP-геометрии, брашей, персонажей и предметов.
UI, спрайты, частицы и карты освещения создаются другими путями и этой правкой не
затронуты.

Цель — вернуть чёткость исходным текстурам 2002 года на удалении и под углом. Сначала
планировалось только 16x AF, но замеры показали, что на Windows Ultra это почти не
меняет картинку: профиль `Ultra` уже использует `Forced On`, который поднимает
анизотропию до 9x независимо от `anisoLevel = 8` (или меньшего значения). Проверка
через `QualitySettings` в рантайме подтвердила: `quality=Ultra anisotropic=ForceEnable`.
Поэтому для реального изменения на Ultra дополнительно включено умеренное отрицательное
смещение мип-уровней `-0.5`: текстура на 0.5 мип-уровня дольше остаётся в более
детальном мипе. На High/WebGL, где действует уровень из текстуры, правка даёт переход
с 1x на 16x.

## Что показали контрольные кадры

Сцена: `Entryhall_hub`, `GState020`, слот
`Verification/InterfacePolish/entryhall-points-slot.json`. Окно 1280×720, оконный
режим. QA-камера и одни и те же ракурсы:

- `wall-and-floor`: `(-30, 1.2, -48)` → `(-30, -0.61, -65.8)`, FOV 55;
- `grazing-floor`: `(-30, 0.2, -48)` → `(-30, -1.2, -75)`, FOV 55.

Вход: [texture-filtering.input](texture-filtering.input).

| Этап | Метка сборки | Что задано | Результат |
| --- | --- | --- | --- |
| Исходный контроль | `2026-12-28 02:48:33 +01:00` | ничего | [texture-filtering-before-a](../Routes/texture-filtering-before-a/player.log) |
| 8x AF | `2026-12-28 03:11:48 +01:00`, затем `03:12:55` | Trilinear, `anisoLevel=8` | Ultra поднял до 9x; кадры побайтно совпали с исходными. Диагностика: [texture-filtering-debug-a](../Routes/texture-filtering-debug-a/player.log) |
| 16x AF | `2026-12-28 03:13:46 +01:00` | дополнительно `anisoLevel=16` | 9x → 16x: [texture-filtering-16x-a](../Routes/texture-filtering-16x-a/player.log); отличия ниже |
| 16x AF + mip bias | **`2026-12-28 03:16:17 +01:00`** | дополнительно `mipMapBias=-0.5` | Финальные прогоны [A](../Routes/texture-filtering-final2-a/player.log) и [B](../Routes/texture-filtering-final2-b/player.log) |

Измерения по PNG (RGB, до 255). `wall-and-floor` — прямой вид на стену с гербами,
`grazing-floor` — низкий ракурс вдоль ковра и плитки.

| Сравнение | Изменено пикселей, wall-and-floor | Изменено пикселей, grazing-floor | Макс. отличие | PSNR, wall / grazing |
| --- | ---: | ---: | ---: | ---: |
| 8x → Ultra 9x | 0 (0%) | 0 (0%) | 0 | идентичны |
| 9x → 16x AF | 858 (0,093%) | 5 012 (0,544%) | 5 / 6 | 80,05 / 72,24 дБ |
| 9x → 16x AF + bias −0.5 | 61 321 (6,65%) | 64 862 (7,04%) | 59 / 62 | 45,72 / 45,30 дБ |

Один только переход 9x → 16x технически заметен, но визуально почти неразличим. Основной
видимый эффект даёт отрицательное смещение мип-уровней: уменьшается «мыло» на стенах,
гербах и плитке в средней и дальней зоне.

## Кадры

![До и после, низкий ракурс вдоль пола](af-before-after.png)

Слева — исходная сборка (Windows Ultra, эффективно 9x AF), справа — финальная
(16x AF + mip bias −0.5). Полный кадр 1280×720 уменьшен до 960×540 для компоновки.

![Увеличенный фрагмент пола](af-floor-zoom.png)

![Увеличенный фрагмент стены и гербов](af-wall-zoom.png)

Увеличения сделаны методом ближайшего соседа, чтобы были видны именно отрисованные
пиксели.

## Прогоны и воспроизводимость

Оба финальных прогона выполнены на одной и той же сборке с `--require-build`, вышли с
кодом 0, без отсутствующих ассертов; в каждом получены оба кадра.

- Прогон A: [журнал](../Routes/texture-filtering-final2-a/player.log), [вход](../Routes/texture-filtering-final2-a/route.input), [build.txt](../Routes/texture-filtering-final2-a/build.txt), кадры [wall-and-floor](../Routes/texture-filtering-final2-a/wall-and-floor.png) и [grazing-floor](../Routes/texture-filtering-final2-a/grazing-floor.png).
- Прогон B: [журнал](../Routes/texture-filtering-final2-b/player.log), [вход](../Routes/texture-filtering-final2-b/route.input), [build.txt](../Routes/texture-filtering-final2-b/build.txt), кадры [wall-and-floor](../Routes/texture-filtering-final2-b/wall-and-floor.png) и [grazing-floor](../Routes/texture-filtering-final2-b/grazing-floor.png).
- Внутри каждой пары A/B PNG побайтно совпадают: SHA-256 `wall-and-floor` —
  `5CC53019BE14EFC500F2B5E0EE99F28153A04BAC0586C97BADB635DE3DF085CE`,
  `grazing-floor` — `4B094FAC164AE0B2AF084CBAD7F76CA00F6BF6326AC1EACDFC4E44F394E9232E`.
- Исходный контроль `wall-and-floor` побайтно совпал с независимым более ранним кадром
  `Verification/Routes/ui-r1280x720-plaque/plaque-inside.png` (SHA-256 `1C30ABE5...81844C`),
  снятым на прежней сборке `02:48:33`. Это подтверждает, что камера и сцена в контрольном
  прогоне те же.
- Команда финального прогона (из каталога `hp2_campaign`):

```powershell
python tools/run_route.py texture-filtering-final2-a Verification/InterfacePolish/entryhall-points-slot.json --input Verification/TextureFiltering/texture-filtering.input --timeout 120 --width 1280 --height 720 --require-build '2026-12-28 03:16:17 +01:00' --assert-regex 'DRV SHOT .*wall-and-floor\.png' --assert-regex 'DRV SHOT .*grazing-floor\.png'
```

## Ограничения

- Проверены только статические кадры `Entryhall_hub` (GState020) на Windows/D3D11.
  Движение камеры, другие карты и WebGL-сборка в этой работе не прогонялись.
- Отрицательное смещение мип-уровней может усиливать мерцание мелких высокочастотных
  текстур в движении (алиасинг). На статических кадрах артефакты не обнаружены, но
  отдельного покадрового теста в движении нет. При необходимости `mipMapBias` можно
  уменьшить до `-0.25` или вернуть к `0`.
- FPS и время кадра не измерялись; 16x AF и выборка из более детального мипа не создают
  новых проходов рендера, но нагрузка на заполнение текстур может вырасти, особенно на
  слабых GPU и в WebGL. Встроенного переключателя качества для этих параметров нет.
- Проверка выполнена для визуального эффекта; игровые механики, интерфейс и сохранения
  этой правкой не затрагивались и отдельно не перепроверялись.
