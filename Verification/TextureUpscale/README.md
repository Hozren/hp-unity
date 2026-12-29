# AI-апскейл: персонажи ×4 и статические стены ×2 (включая гербы ученических мантий)

> **29.12.2026: PNG-набор заменён DXT-UTX.** `StreamingAssets/TexturesHD`
> удалён, 2417 HD-текстур теперь лежат в `GameData/TexturesHD/*.utx`
> (35 файлов, 524.6 МиБ; DXT1/DXT5) и читаются новым
> `TextureOverrides` через `SurfaceTextures.ReadCompressed`. Описание
> PNG-набора ниже — историческое; актуальный отчёт —
> [TextureUtx](../TextureUtx/README.md).

> **Актуальная сборка — `2026-12-28 17:51:42 +01:00`.** HD-набор мира и
> персонажей проверен на `16:59:05`; в `17:51:42` вошли экран загрузки
> (`17:41:00`) и расширенный UI-HD-пакет (61 PNG: меню паузы, настройки,
> фолиант, полные гербы; [UiUpscale](../UiUpscale/README.md)). Содержимое
> `StreamingAssets/TexturesHD` и `GameData` не менялось.

Проверенная Windows-сборка: **`2026-12-28 16:59:05 +01:00`**, собрана через
`Hp2.Player.Editor.CampaignBuild.Windows` (staged `_out/seam_build2`) и
установлена в `Builds/Windows/Campaign.exe` (Unity `6000.0.73f1`,
Direct3D 11). Метка внутри сборки совпадает:
[build-time.txt](../../Builds/Windows/Campaign_Data/build-time.txt).

- `Assembly-CSharp.dll` — SHA-256 `096B8B2C816E5A9E902F5865C12C5FC48F6361E0BAB13289C881B0120D021857`.
- `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`.
- `Campaign_Data/resources.assets` — SHA-256 `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
- Сборка `16:59:05`: [build.log](../SeamFix/build.log); предыдущая staged-сборка `16:55:33`: [TextureUpscale/build.log](build.log).

## Что сделано

В `StreamingAssets/TexturesHD` собрано **2 400 PNG общим объёмом 996,4 МБ**
(после сборки — в `Campaign_Data/StreamingAssets/TexturesHD`):

| Категория | Исходных текстур | Вариантов | Увеличение |
| --- | ---: | ---: | ---: |
| Персонажи и существа (`HPModels`) | 253 | 506 (opaque + masked) | ×4 |
| Статические вертикальные BSP-поверхности (стены) | 947 | 1 894 (opaque + masked) | ×2 |

Стены — статические вертикальные поверхности с `|vertical_normal| < 0.5`.
Исключены небо (`flags & 0x80`), пакеты `skybox/hpparticle/liquids/3dwizardcards`,
панорамы и декоративные листы с именами `Sky, Cloud, StarField, HalfMoon,
Landscape, Arial Views, Goldcards, Curtain, Night, Moon`. Номинально 951
текстура; 4 `HP_Scripted.Ceremony.{Grifpnt,HuffPnt,RavePnt,SlythPnt}` не
декодируются исходным загрузчиком, их 8 задач удалены. Полы, потолки, ковры и
`Mover`-браши в набор не входят; `*Rug*`-файлов в `TexturesHD` — 0.

Персонажи — 225 обычных листов `HPModels` (лица, одежда, существа) плюс все
**32** ученических листа `skhp2_gen{male,female}1_<0..7>Tex{0,1}` вместо
прежних 4 листов Гриффиндора: `0/1` Gryffindor, `2/3` Slytherin, `4/5`
Hufflepuff, `6/7` Ravenclaw. Итого 253 текстуры / 506 файлов.

### Что было сломано и исправлено

1. **Перевёрнутый отбор стен.** В `Verification/TextureAudit/surfaces.csv`
   `vertical_normal` — вертикальная составляющая нормали: у стен ≈ 0, у
   полов/потолков/ковров ≈ ±1. Первый набор «стен» отбирался по
   `|vertical_normal| ≥ 0.5`, то есть фактически содержал полы, потолки и
   ковры, включая `spongify.Floors.SpongifyRug_SP`. Исправлено на
   `|vertical_normal| < 0.5`.
2. **Общие текстуры.** После исправления отбора подмена ещё была привязана к
   `textureRef`: листы, общие для стены и пола/потолка (539 текстур), меняли
   пол; `Mover`-браши и native-lightmap ветка `MoverBrush` тоже менялись.
   Теперь `WorldGeometry` передаёт `allowOverride` только вертикальным
   статическим BSP-стенам, а `WorldMaterials` не читает HD для полов, потолков,
   ковров и `Mover` (включая `MoverBrush` → `WorldGeometry.Load`). Полы и ковры
   в чистовых областях совпадают с HD-off.
3. **Повреждённые GPU-стены.** `realesrgan-ncnn-vulkan` при `-s 2` выдаёт
   перемешанные/сдвинутые изображения: у 614 из 617 проверенных GPU-стен
   корреляция с исходником была ниже 0.8 (медиана 0.053), у GPU-персонажей при
   `-s 4` — 0.995, у CPU-стен — 0.966. Стены пересняты GPU в `-s 4` с
   уменьшением до ×2 (`downscale_gpu_walls.py`, Lanczos); старые каталоги
   `gpu_out_walls_x2*` и `gpu_out_walls2_x2a` сборщиком не читаются.
4. **HD-персонажи не загружались в сборках 10:59–12:53.** После перехода на
   групповой путь `SurfaceImage.Path` runtime искал
   `TexturesHD/HPModels/Skins.skharryTex0.png`, а сборщик писал
   `skharryTex0.png`. В журналах прогонов тех сборок не было ни одной строки
   `HDTEX HPModels/…`. Исправлено в `assemble_texture_upscale.py`: префикс
   `<package>.` снимается только если он есть в `texture_ref`; для персонажей
   имя стало `Skins.sk…`. В финале в кадрах `Entryhall_hub` загружается 101
   `HPModels`-текстура, в `Grandstaircase_hub` — 120.
5. **Гербы ученических мантий.** Старый герб (≈15×18 px) удалён из исходников
   `Tex1` и заменён чистым гербом с прозрачным фоном после апскейла ×4.
   Итоговые гербы взяты с Wikimedia Commons (векторные SVG, CC BY-SA 3.0:
   `Blason Gryffondor`, `Blason Serpentard`, `Coat of arms Hufflepuff`,
   `Blason Serdaigle`), обрезаны по прозрачным полям и вписаны по ширине
   старой нашивки. Это классические гербовые щиты без полотна флагов;
   подробности, ссылки на источники и история вариантов — в
   [CrestFix](../CrestFix/README.md).
6. **Швы на передней части персонажей.** Видимые свитера/кардиганы студентов
   — это панели в `Tex1`; у юношей они замкнуты по `u=0/1` на краях PNG,
   у девушек кардиган лежит в центре `Tex1` (`u=0.5176`), у Гермионы —
   замыкание `u=0/1` в `skhermioneTex1`. Кроме того, в исходном меше центр
   переда собран из двух половин с совпадающими вершинами, и
   `RecalculateNormals()` давал резкую границу освещения. Текстурные швы
   вылечены для 25 листов (50 PNG), а нормали совпадающих вершин сшиваются
   (`SetSeamAwareNormals`, порог 60°); подробности и доказательства —
   [SeamFix](../SeamFix/README.md).

### Ключевые файлы

- [SurfaceTextures.cs](../../Unity/Assets/Scripts/Geometry/SurfaceTextures.cs) —
  `SurfaceImage.Path` (групповой путь объекта).
- [WorldMaterials.cs](../../Unity/Assets/Scripts/Geometry/WorldMaterials.cs) —
  `allowOverride` в ключе слота и `CreateSlot`; `Size(slot)` по исходному
  размеру для BSP-UV (HD-текстуры ×2 не тайлятся вдвое плотнее).
- [WorldGeometry.cs](../../Unity/Assets/Scripts/Geometry/WorldGeometry.cs) —
  `verticalWall = |normal.y| < 0.5`, `allowHdOverrides`.
- [MoverBrush.cs](../../Unity/Assets/Scripts/Preview/MoverBrush.cs) —
  `allowHdOverrides: false` для native-lightmap `Mover`.
- [TextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/TextureOverrides.cs) —
  чтение PNG из `StreamingAssets/TexturesHD`; лог `HDTEX …`.
- [assemble_texture_upscale.py](../../tools/assemble_texture_upscale.py) —
  альфа из исходника, нормализация RGB-статистики, групповые имена, наложение
  гербов, вызов локального исправления швов.
- [character_seam_heal.py](../../tools/character_seam_heal.py) — узкие полосы
  у UV-швов переда для 17 листов персонажей (см. [SeamFix](../SeamFix/README.md)).
- [downscale_gpu_walls.py](../../tools/downscale_gpu_walls.py),
  [upscale_cpu.py](../../tools/upscale_cpu.py),
  [Student crest helpers](../../tools/student_crests.py),
  [prepare_student_crest_batch.py](../../tools/prepare_student_crest_batch.py),
  [crest assets](../../tools/crest_assets).

### Как получены файлы

1. [TextureSourceExport.cs](../../Unity/Assets/Editor/TextureSourceExport.cs)
   декодирует исходники тем же `SurfaceTextures`, что и игра, и пишет RGBA PNG
   для `masked=0` и `masked=1`. Для ученических листов экспортированы все 32
   листа (`Verification/CrestFix/student-*.tsv`, `student_source*`).
2. RGB апскейлится **Real-ESRGAN x4plus**: персонажи ×4, стены ×4 с
   уменьшением до ×2. GPU — ncnn-Vulkan; CPU — PyTorch с официальными весами
   `RealESRGAN_x4plus.pth`
   (SHA-256 `4FA0D38905F75AC06EB49A7951B426670021BE3018265FD191D2125DF9D682F1`).
   Итоговый расклад: персонажи — GPU 379 файлов (315 старых + 64 ученических),
   CPU 127; стены — GPU 820, CPU 1 074.
3. [assemble_texture_upscale.py](../../tools/assemble_texture_upscale.py)
   восстанавливает альфу (Lanczos), нормализует среднее/контраст RGB каждого
   канала к исходнику (Real-ESRGAN систематически сдвигал тон в среднем на ~18
   уровней из 255) и накладывает гербы для `Tex1`.
4. Итоговые имена: `TexturesHD/<package>/<group>.<object>.png` и `..._m.png`
   (для `HPModels` — `Skins.sk….png` / `Skins.sk…_m.png`). `_m` обязателен для
   masked-поверхностей; обычные берут `.png` с откатом на `_m`.

Отключение подмены: `HP2_HD_TEXTURES=0` (используется
`SurfaceTextures` → `Texture2D.SetPixelData`).

## Проверка финальной сборки

Проведено **23 прогона** сборки `2026-12-28 16:59:05 +01:00`: 18 на
staged-копии `_out/seam_build2` и 5 на основном пути после установки
(`seam3-main-*`). Из них 4 сцены ×2 HD + HD-off, крупные планы
`cam-houses`/`cam-torso2` (2 + 2), HD-off к ним (2); в основной путь
дополнительно проверены `seam3-main-houses-a/b`, `seam3-main-torso-a/b`,
`seam3-main-entryhall`. Относительно `16:35:15` изменены 16 PNG мужских
`Tex1` и `Assembly-CSharp.dll` (сшивка нормалей); относительно `15:47:18` —
50 PNG швов. Входы:
[capture-main.input](capture-main.input) (1 с), для кат-сцены
[capture-late.input](capture-late.input) (4 с), 1280×720; камеры —
`Verification/CrestFix/cam-probe3.input` и `cam-houses.input`.

| Сцена | Прогон A | Прогон B | HD-off | `HDTEX` на / `HPModels` |
| --- | --- | --- | --- | ---: |
| `Entryhall_hub`, GState020, игровая камера | [seam3-entryhall-a](../Routes/seam3-entryhall-a/player.log) | [seam3-entryhall-b](../Routes/seam3-entryhall-b/player.log) | [seam3-entryhall-off](../Routes/seam3-entryhall-off/player.log) | 228 / 101 |
| `Grandstaircase_hub`, GState000, игровая камера | [seam3-grand-a](../Routes/seam3-grand-a/player.log) | [seam3-grand-b](../Routes/seam3-grand-b/player.log) | [seam3-grand-off](../Routes/seam3-grand-off/player.log) | 245 / 120 |
| `Entryhall_hub`, GState030, кат-сцена `FirstHousePointCeremony` | [seam3-cutscene-a](../Routes/seam3-cutscene-a/player.log) | [seam3-cutscene-b](../Routes/seam3-cutscene-b/player.log) | [seam3-cutscene-off](../Routes/seam3-cutscene-off/player.log) | 226 / 99 |
| `Ch4Spongify`, GState140, урок Spongify | [seam3-spongify-a](../Routes/seam3-spongify-a/player.log) | [seam3-spongify-b](../Routes/seam3-spongify-b/player.log) | [seam3-spongify-off](../Routes/seam3-spongify-off/player.log) | 81 / 15 |

Все 23 прогона завершились с кодом 0, без `HDTEX failed` и исключений;
HD-off дали `HDTEX=0`. Крупные прогоны швов/гербов:
[seam3-houses-a](../Routes/seam3-houses-a/player.log) /
[seam3-houses-b](../Routes/seam3-houses-b/player.log),
[seam3-torso-a](../Routes/seam3-torso-a/player.log) /
[seam3-torso-b](../Routes/seam3-torso-b/player.log) — в каждом
228 `HDTEX` / 101 `HPModels`, ошибок нет. Подробный разбор швов и кадры —
[SeamFix](../SeamFix/README.md). Гербы Wikimedia на 32 ученических листах
не менялись; их отдельная проверка 16:35:15 сохранена в
[CrestFix](../CrestFix/README.md).

Чистовые области без персонажей (on/off одной сборки, среднее абсолютное
отличие по каналу / max / доля изменившихся пикселей):

| Сцена и область | on/off | A/B |
| --- | --- | --- |
| `Entryhall_hub`: пол слева / справа | 0.003 (max 4, 0,69%) / 0.005 (max 2) | 0.000 |
| `Grandstaircase_hub`: пол слева | 0.002; max 2 | 0.000 |
| `Grandstaircase_hub`: пол справа | 0.090; max 7 (8,15%) | 0.000 |
| `Ch4Spongify`: ковёр слева / справа | 0.000 / 0.000; max 0 / 0 | 0.000 |
| `Ch4Spongify`: пол слева | 0.000; max 0 | 0.000 |
| Кат-сцена: пол | 0.000; max 0 | 0.000 |

Стены отличаются ожидаемо: `Entryhall_hub` mean 1.590 (82,83% пикселей),
`Grandstaircase_hub` 1.362 (77,41%), кат-сцена 3.521 слева, `Ch4Spongify` 4.050
(94,19%). В кадрах с персонажами теперь меняется и одежда героя/учеников —
HD-персонажи в этой сборке действительно загружаются; поэтому полные области,
включающие героя (очередь, центр ковра, центр пола), больше не годятся для
измерения «пол/ковёр unchanged», для этого взяты чистые участки без персонажей.
Повторяемость кадров: `Entryhall` — полные кадры A/B mean 0.124 (max 224;
анимация огней/NPC), но чистые области пола A/B — 0.000; `Grandstaircase` —
0.002 (max 60), `Spongify` — 0.003 (max 73), кат-сцена — 0.181 (max 61).
Дверь-движок анимируется, и её пиксели зависят от тайминга кадра: на 16:59
`door_planks` on/off mean 1.611, max 28 (81,45% пикселей), A/B mean 2.657;
это расхождение анимации (A/B тоже различаются), а не HD-подмена — `Mover`
не апскейлится. Небольшой участок пола `Entryhall` слева (0,69%, max 4) —
край HD-стены/персонажа в кропе; правая чистая зона 0.005. Относительно
15:47 изменены только 34 файла швов (17 листов, см.
[SeamFix](../SeamFix/README.md)); стены, полы и `Mover` не затрагивались.

## Кадры

### Гербы на мантиях: промежуточные варианты и полные Wikimedia-гербы (16:35; гербы не менялись)

![Чистые гербы на мантиях: до и после](<../CrestFix/final8-web-crests-before-after.png>)

### Чистые гербы Wikimedia (без полотна флагов)

![Чистые гербы факультетов](<../CrestFix/web-crest-candidates-dark.png>)

### `Entryhall_hub`: HD off и HD on (16:59:05, HD-персонажи загружаются)

![Entryhall: до и после](texhd-entryhall-before-after.png)

### `Grandstaircase_hub`: HD off и HD on

![Grandstaircase: исходные текстуры и HD](texhd-grand-before-after.png)

### Кат-сцена: HD off и HD on

![Кат-сцена: без HD и с HD](texhd-cutscene-before-after.png)

### `Ch4Spongify`: ковёр и пол оригинальные, стены ×2

![Spongify: без HD и с HD](texhd-spongify-before-after.png)

![Ковёр Spongify: кроп, попиксельная разница ×50](texhd-spongify-rug-crop.png)

### Исторический дефект GPU `-s 2` и исправление

![Сборка 10:59 с повреждёнными стенами и сборка после исправления](texhd-gpu-s2-corruption.png)

### Пример текстуры персонажа: Гермиона, ×4

![Текстура Гермионы: 256×256 и 1024×1024](texhd-character-hermione.png)

Исходные SVG и лицензии гербов — в [CrestFix](../CrestFix/README.md) (Wikimedia
Commons, CC BY-SA 3.0).

AI-апскейл не является точной реконструкцией: он может добавлять мелкие детали,
которых не было в оригинале, и по-разному менять локальный контраст.

## Воспроизведение

Каталог подмен: [override-manifest.csv](override-manifest.csv) (2 400 строк).
Манифест задач: `_out/upscale/catalog/manifest.json` (вне Git-дерева модуля).

```powershell
python tools/run_route.py seam3-entryhall-a Verification/InterfacePolish/entryhall-points-slot.json --input Verification/TextureUpscale/capture-main.input --timeout 120 --width 1280 --height 720 --require-build '2026-12-28 16:59:05 +01:00' --assert-regex 'DRV SHOT .*main\.png'
python tools/run_route.py seam3-spongify-a 'Verification/Routes/codex-stage4-current-sponge-lesson-control-1796706675/campaign-slot-6.json' --input Verification/TextureUpscale/capture-main.input --timeout 120 --width 1280 --height 720 --require-build '2026-12-28 16:59:05 +01:00' --assert-regex 'DRV SHOT .*main\.png'
$env:HP2_HD_TEXTURES='0'
python tools/run_route.py seam3-spongify-off 'Verification/Routes/codex-stage4-current-sponge-lesson-control-1796706675/campaign-slot-6.json' --input Verification/TextureUpscale/capture-main.input --timeout 120 --width 1280 --height 720 --require-build '2026-12-28 16:59:05 +01:00' --assert-regex 'DRV SHOT .*main\.png'
Remove-Item Env:\HP2_HD_TEXTURES
```

Пересборка набора: `prepare_student_crest_batch.py` → GPU ×4 в
`gpu_out_students_x4` → `downscale_gpu_walls.py` (при необходимости) →
`assemble_texture_upscale.py` → скопировать `TexturesHD` в
`Unity/Assets/StreamingAssets` → `Hp2.Player.Editor.CampaignBuild.Windows`.

## Ограничения

- **Windows-плеер.** Загрузчик читает файлы через `File.ReadAllBytes`; WebGL
  требует отдельной реализации через `UnityWebRequest`, не проверялся.
- **Только стены и персонажи.** Полы, потолки, ковры, крыши, лестничные
  пандусы, небесные панорамы, UI, частицы и декор-предметы остаются в исходном
  разрешении; `Mover`-браши не апскейлились ни в одном из путей.
- **Две недекодируемые группы.** `SlytherinCR.Floors.Fountain_SL` и 4
  `HP_Scripted.Ceremony.*` не поддерживаются исходным загрузчиком и остались
  оригинальными.
- **Память и скорость.** Сборка выросла на ~996 МБ; загрузка карт читает и
  декодирует PNG. FPS и время загрузки не измерялись.
- **Артефакты AI.** У части текстур заметны более резкие стыки тайлинга и
  изменённый локальный контраст; ручная попиксельная приёмка всех 2 400 файлов
  не проводилась.
- **Кат-сцена.** Дверь-движок анимируется; на 16:59 её пиксели заметно
  зависят от тайминга (on/off и A/B различаются), но `Mover` не апскейлится;
  см. «Проверку».
- **Гербы.** Чистые гербы Wikimedia распространяются по CC BY-SA 3.0 и требуют
  атрибуции; ссылки на исходники и авторов — в
  [CrestFix](../CrestFix/README.md).

## История

- `2026-12-28 04:38:18` — 1 654 PNG / 702 МБ; набор «стен» 603 текстуры
  фактически был полами/потолками/коврами (ошибочный отбор по
  `|vertical_normal| ≥ 0.5`), GPU-стены ×2 были повреждены `-s 2`.
- `2026-12-28 10:59:33` — правильный отбор стен (947), но подмена была
  per-texture и задевала полы/двери; GPU-стены всё ещё `-s 2`.
- `2026-12-28 11:31:29` — 2 344 PNG / 937,4 МБ, попиксельная привязка к
  поверхностям, 225 персонажей; при этом из-за несовпадения `Skins.`-имён
  HD-персонажи фактически не загружались, а среди ученических листов были
  только 4 гриффиндорских.
- `2026-12-28 12:53:20` — 2 344 PNG, тот же дефект загрузки персонажей;
  добавлены CollisionSupport и DroppedWizardCards (см. их отчёты).
- `2026-12-28 13:42:59` — 2 400 PNG / 996,4 МБ, все 32 ученических листа,
  HD-персонажи загружаются; у Когтеврана/Пуффендуя эмблемы ещё смотрят вниз.
- `2026-12-28 13:57:27` — эмблемы Когтеврана/Пуффендуя подняты (иконки меню);
  историческая сборка.
- `2026-12-28 14:31:15` — гербы вырезаны с баннеров; от варианта отказались
  из-за остатков полотна флага («волны»).
- `2026-12-28 15:27:22` — чистые гербы Wikimedia (CC BY-SA 3.0) с прозрачным
  фоном; staged-сборка, синхронизированная с основной, 17 прогонов; см.
  [CrestFix](../CrestFix/README.md).
- `2026-12-28 15:47:18` — полная пересборка напрямую в `Builds/Windows` после
  закрытия игры, контент тот же (бинарники и данные побитово совпадают с
  15:27); 16 прогонов на основной сборке, см. [CrestFix](../CrestFix/README.md).
- `2026-12-28 16:35:15` — исправлены швы на 17 листах `Tex0`/женских `Tex1`
  (34 файла); 21 прогон. Для видимых мужских свитеров это был не тот слой,
  см. историю в [SeamFix](../SeamFix/README.md).
- `2026-12-28 16:55:33` — staged-сборка с лечением краёв мужских `Tex1`;
  проверочные прогоны `seam2-*`, в основной путь не устанавливалась.
- `2026-12-28 16:59:05` — текущая: лечение 25 листов / 50 PNG (мужские `Tex0`
  и `Tex1`, женские `Tex1`, `Hermione Tex1`) и сшивка нормалей
  (`Assembly-CSharp.dll` `096B8B…`); 23 прогона (18 staged + 5 основной),
  установлена в `Builds/Windows`; см. [SeamFix](../SeamFix/README.md).
