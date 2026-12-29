# Текстуры сундуков и котлов: инвентаризация и HD-апскейл ×4

Найдены все текстуры материал-слотов моделей сундуков и котлов в `hp2_campaign/GameData`.
**Итого 14 модельных текстур: 4 у сундуков и 10 у котлов.** Для всех 14 теперь есть
HD-оверрайды в `TexturesHD` (28 PNG: 14 обычных + 14 masked). Из них 8 текстур
(четыре сундучных и четыре котловых) были апскейлены ×4 в этой работе; шесть текстур
`HermioneCauldron` уже существовали ×4 и не перезаписывались.

Источники — `GameData/System/HPModels.u` (сундуки и два типа котлов) и
`GameData/System/HProps.u` (три типа котлов). Карта соответствия
«класс актора → меш → материал-слот → текстура» взята из
[TextureAudit/meshes.csv](../TextureAudit/meshes.csv) и
[TextureAudit/actors.csv](../TextureAudit/actors.csv).

![Контактный лист всех 14 оригинальных текстур](contact-sheet.png)

## Сундуки (4 текстуры)

| Текстура | Пакет | Оригинал | Меш / слот | Классы акторов | HD-оверрайд |
|---|---|---:|---|---|---|
| `Skins.skwoodchestTex0` | `HPModels` | 128×128 | `skwoodchestMesh`, 0 | `ChestWood` | да, 512×512 |
| `Skins.skbronzechestTex0` | `HPModels` | 128×128 | `skbronzechestMesh`, 0 | `chestbronze` | да, 512×512 |
| `Skins.skgoldchestTex0` | `HPModels` | 128×128 | `skbronzechestMesh`, 0 | `ChestGold` | да, 512×512 |
| `Skins.skironchestTex0` | `HPModels` | 128×128 | `skironchestMesh`, 0 | `ChestIron` | да, 512×512 |

Особенность: `ChestGold` использует меш `skbronzechestMesh`, но переопределяет скин класса
на `HPModels.Skins.skgoldchestTex0` (`class_skin` в `actors.csv`). Поэтому все четыре
текстуры реально используются. Отдельный меш `skgoldchestMesh` в акторах не встречается.

## Котлы (10 текстур)

| Текстура | Пакет | Оригинал | Меш / слот | Классы акторов | HD-оверрайд |
|---|---|---:|---|---|---|
| `Skins.skbronzecauldronTex0` | `HPModels` | 64×64 | `skbronzecauldronMesh`, 0 | `bronzecauldron` | да, 256×256 |
| `Skins.skhermioneCauldronTex0` | `HPModels` | 256×256 | `skhermioneCauldronMesh`, 0 | `HermioneCauldron` | да, 1024×1024 |
| `Skins.skhermioneCauldronTex1` | `HPModels` | 256×256 | `skhermioneCauldronMesh`, 1 | `HermioneCauldron` | да, 1024×1024 |
| `Skins.skhermioneCauldronTex2` | `HPModels` | 128×256 | `skhermioneCauldronMesh`, 2 | `HermioneCauldron` | да, 512×1024 |
| `Skins.skhermioneCauldronTex3` | `HPModels` | 64×64 | `skhermioneCauldronMesh`, 3 | `HermioneCauldron` | да, 256×256 |
| `Skins.skhermioneCauldronTex4` | `HPModels` | 64×64 | `skhermioneCauldronMesh`, 4 | `HermioneCauldron` | да, 256×256 |
| `Skins.skhermioneCauldronTex5` | `HPModels` | 128×128 | `skhermioneCauldronMesh`, 5 | `HermioneCauldron` | да, 512×512 |
| `Skins.skCauldronSmallTex0` | `HProps` | 64×64 | `skCauldronSmallMesh`, 0 | `CauldronSmall` | да, 256×256 |
| `Skins.skCauldronStudentTex0` | `HProps` | 128×128 | `skCauldronStudentMesh`, 0 | `CauldronStudent` | да, 512×512 |
| `Skins.skCauldronTeacherTex0` | `HProps` | 128×128 | `skCauldronTeacherMesh`, 0 | `CauldronTeacher`, `CauldronMixing` | да, 512×512 |

`HermioneCauldron` — единственный составной котёл: его меш имеет шесть материалов
(слоты 0–5), и все шесть текстур перечислены выше. Остальные котлы — однослотовые.
`CauldronMixing` использует тот же меш и текстуру, что и `CauldronTeacher`.

## HD-апскейл ×4 (выполнено 29.12.2026)

Добавлены 8 отсутствовавших текстур (4 сундука + 4 котла), каждая в двух вариантах:

| Категория | Текстуры | Оригинал → HD |
|---|---|---|
| Сундуки | `skwoodchestTex0`, `skbronzechestTex0`, `skgoldchestTex0`, `skironchestTex0` | 128×128 → 512×512 |
| Котлы | `skbronzecauldronTex0` | 64×64 → 256×256 |
| Котлы | `skCauldronSmallTex0` | 64×64 → 256×256 |
| Котлы | `skCauldronStudentTex0`, `skCauldronTeacherTex0` | 128×128 → 512×512 |

Метод — штатный для проекта `realesrgan-x4plus` (GPU ncnn-Vulkan):

1. RGB оригинала апскейлится Real-ESRGAN ×4.
2. Среднее и контраст каждого RGB-канала нормируются к оригиналу, как в
   [assemble_texture_upscale.py](../../tools/assemble_texture_upscale.py).
3. Альфа восстанавливается из оригинального дампа Lanczos-ресайзом отдельно для
   opaque и masked вариантов.
4. RGB переворачивается по вертикали: сырой буфер `SurfaceTextures.Read` имеет
   обратный порядок строк относительно runtime-ориентации `Texture2D.SetPixelData`
   (штатный `TextureSourceExport.cs` сохраняет PNG через `SetPixelData → EncodeToPNG`,
   то есть тоже переворачивает). Без этого HD-атлас визуально «съезжает»: например,
   внутренняя крышка `ChestGold` показывает крупный замок вместо гладкой панели.
5. Пишутся файлы `TexturesHD/<package>/Skins.<texture>.png` и `..._m.png`.

Новые файлы:

- `Unity/Assets/StreamingAssets/TexturesHD/HPModels/Skins.skwoodchestTex0.png` (+ `_m`);
- `.../HPModels/Skins.skbronzechestTex0.png` (+ `_m`);
- `.../HPModels/Skins.skgoldchestTex0.png` (+ `_m`);
- `.../HPModels/Skins.skironchestTex0.png` (+ `_m`);
- `.../HPModels/Skins.skbronzecauldronTex0.png` (+ `_m`);
- `.../HProps/Skins.skCauldronSmallTex0.png` (+ `_m`);
- `.../HProps/Skins.skCauldronStudentTex0.png` (+ `_m`);
- `.../HProps/Skins.skCauldronTeacherTex0.png` (+ `_m`).

Шесть существовавших HD-текстур `HermioneCauldron` (`Tex0`–`Tex5`, обе версии) не
перезаписывались. В `TexturesHD` теперь **2417 PNG / ~1001,4 МиБ** (было 2401 PNG).
Манифест 16 новых файлов с SHA-256: [hd-manifest.csv](hd-manifest.csv).
Сравнение оригиналов и новых HD: [hd-contact-sheet.png](hd-contact-sheet.png).

![Сравнение оригиналов и HD ×4 (runtime-ориентация)](hd-contact-sheet.png)

### Исправление ориентации (29.12.2026)

Первый проход (сборки `01:53:30` и `02:00:35`) записал 8 новых HD-текстур в «сырой»
ориентации дампа. В игре это проявилось как крупные/съехавшие детали на сундуках:
внутренняя крышка `ChestGold` показывала замок и петли вместо гладкой панели. Сравнение
с оригиналом по MSE подтвердило: шесть старых HD-текстур `HermioneCauldron` уже совпадали
с перевёрнутым original (runtime-ориентация), а все 8 новых совпадали с неперевёрнутым
дампом. Скрипт [upscale_chest_cauldron_textures.py](../../tools/upscale_chest_cauldron_textures.py)
исправлен: RGB перед сохранением переворачивается по вертикали; оба варианта всех 8
текстур перегенерированы с `--force`. В [hd-manifest.csv](hd-manifest.csv) добавлена
колонка `orientation`; после исправления все 14 текстур совпадают с runtime-ориентацией.

## Проверка Windows-сборки

Сборка: **`2026-12-29 02:13:46 +01:00`**, лог
[Builds/npc-build-chestuvfix-20261229-021342.log](../../Builds/npc-build-chestuvfix-20261229-021342.log).
Пересборки `01:53:30`/`02:00:35` содержали новые HD-текстуры в неверной вертикальной
ориентации и заменены. `Campaign.exe` SHA-256:
`0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
`Assembly-CSharp.dll` SHA-256:
`0F85CA8613CE10FACA085DFFECB96D37E4A024E3E5F42A84D3717B179EC24F6F`
(совпадает с предыдущей сборкой `02:00:35`).
В `Builds/Windows/Campaign_Data/StreamingAssets/TexturesHD` — 2417 PNG, все 16 новых файлов
на месте и совпадают с исправленными исходниками.

После этой пересборки параллельно появилась сборка `02:15:31` (`Assembly-CSharp.dll` SHA-256
`04EE6126E594E73353E63C982F0ED254F5DD896738484458B42B6B0B9DF5391A`): все 16 исправленных
HD-файлов в ней совпадают с исходниками. Проверочные прогоны этого отчёта относятся к
сборке `02:13:46`; отдельная приёмка сборки `02:15:31` — вне этого отчёта.

Проведено по два прогона на сцену на сборках `01:48:28`/`01:53:30`; на исправленной
сборке `02:13:46` выполнены контрольные прогоны `ChestGold0` (HD on/off, закрыт/открыт),
`Entryhall_hub` (все 7 новых HDTEX) и `Grandstaircase_hub` (`skbronzecauldronTex0`):

| Прогон | Сцена | Результат | Загруженные новые HDTEX |
|---|---|---|---|
| [entryhall-a](../Routes/chestcauldron-entryhall-a/player.log) | `Entryhall_hub` | exit 0 | 4 сундука + `skCauldronSmallTex0`, `skCauldronStudentTex0`, `skCauldronTeacherTex0` |
| [entryhall-b](../Routes/chestcauldron-entryhall-b/player.log) | `Entryhall_hub` | exit 0, проверки regex | те же 7 |
| [grand-a](../Routes/chestcauldron-grand-a/player.log) | `Grandstaircase_hub` | exit 0 | `skbronzecauldronTex0` (+ другие) |
| [grand-b](../Routes/chestcauldron-grand-b/player.log) | `Grandstaircase_hub` | exit 0, проверки regex | `skbronzecauldronTex0` (+ другие) |
| [final-entryhall](../Routes/chestcauldron-final-entryhall/player.log) | `Entryhall_hub`, сборка `01:53:30` | exit 0, проверки regex | те же 7 |
| [final-grand](../Routes/chestcauldron-final-grand/player.log) | `Grandstaircase_hub`, сборка `01:53:30` | exit 0, проверка regex | `skbronzecauldronTex0` |
| [fixed-on](../Routes/chestuv-fixed-on/player.log) | `Entryhall_hub`, `ChestGold0`, HD on | exit 0 | открытый сундук совпадает по раскладке с HD off |
| [fixed-off](../Routes/chestuv-fixed-off/player.log) | `Entryhall_hub`, `ChestGold0`, `HP2_HD_TEXTURES=0` | exit 0 | 0 HDTEX, контроль ориентации |
| [fix-entryhall](../Routes/chestuv-fix-entryhall/player.log) | `Entryhall_hub`, сборка `02:13:46` | exit 0, проверки regex | 4 сундука + малый/студенческий/teacher-котлы |
| [fix-grand](../Routes/chestuv-fix-grand/player.log) | `Grandstaircase_hub`, сборка `02:13:46` | exit 0, проверка regex | `skbronzecauldronTex0` |
| [entryhall-off](../Routes/chestcauldron-entryhall-off/player.log) | `Entryhall_hub`, `HP2_HD_TEXTURES=0` | exit 0 | 0 HDTEX — fallback на оригиналы |

Кадры с игровой камеры:

- [fixed-on/open.png](../Routes/chestuv-fixed-on/open.png) — исправленный `ChestGold0` с HD;
- [fixed-on/closed.png](../Routes/chestuv-fixed-on/closed.png) — закрытый `ChestGold0` с HD;
- [fixed-off/open.png](../Routes/chestuv-fixed-off/open.png) — тот же ракурс с HD off (контроль);
- [chest-wood.png](../Routes/chestcauldron-entryhall-visual/chest-wood.png) — деревянный сундук;
- [cauldron-mixing.png](../Routes/chestcauldron-entryhall-visual/cauldron-mixing.png) — teacher-котёл
  (`skCauldronTeacherTex0` используется и у `CauldronMixing`);
- [bronzecauldron.png](../Routes/chestcauldron-grand-visual/bronzecauldron.png) — бронзовый котёл.

В этих сценах материал запросил opaque-варианты, поэтому в логах видны строки `HDTEX ... opaque`.
Masked-файлы проверены по наличию, размеру и RGBA-каналам; при запросе masked-материалом
загрузчик берёт `_m.png` по штатному правилу `TextureOverrides.TryLoad`.

## Огневые FX-текстуры, связанные с котлами

Это не текстуры материалов моделей, поэтому они не входят в 14 основных. Если нужны и
эффекты огня/партиклов котлов, это:

- `CauldronFire` — `FireTexture`, 128×128: `HP_FX.utx` (`General.CauldronFire`) и
  `HPParticle.u` (`hp_fx.General.CauldronFire`);
- `PotFire00`…`PotFire09` — `Texture`: 128×128 (`00`), 32×64 (`01`, `02`), 64×128
  (`03`–`05`), 64×64 (`06`–`09`); встречаются в `Particles.utx` и `HPParticle.u`.

HD-оверрайдов для них в `TexturesHD` нет. Явной привязки этих FX-имён к акторам в
инвентарях не найдено; они перечислены отдельно как огневые текстуры с именами
`CauldronFire`/`PotFire`, а не как скин-текстуры котлов.

## Техническая заметка об извлечении

Текстуры лежат в пакетах версии 115 и используют гибридные палитровые/DXT5-области.
UModel 1590 падает на них с `Texture::Serialize ... unread bytes`/`bad allocation size`
(для `HPModels.u` и `HProps.u`), поэтому PNG сделаны штатным `SurfaceTextures` порта:
небольшой консольный [DumpTextures](DumpTextures/Program.cs) подключает
`UnrealPackage.cs` и `SurfaceTextures.cs` и сохраняет RGBA (палитровый путь) и DXT5-блоки,
после чего [make_pngs.py](make_pngs.py) переводит RGBA в PNG. Все 14 модельных текстур
успешно декодированы палитровым путём; у `skhermioneCauldronTex4`/`Tex5` дополнительно
извлечён DXT5-вариант. DumpTextures теперь сохраняет и masked-дампы (`<name>_m.rgba`).
PNG в `png/` и `raw/` — сырой буфер `SurfaceTextures.Read`; файлы в `TexturesHD` вертикально
перевёрнуты относительно него, чтобы совпадать с runtime-ориентацией `Texture2D.SetPixelData`
(так же сохраняет `TextureSourceExport.cs`).

## Артефакты

- [contact-sheet.png](contact-sheet.png) — контактный лист 14 оригиналов;
- [hd-contact-sheet.png](hd-contact-sheet.png) — оригинал против HD ×4 для 8 новых текстур;
- [hd-manifest.csv](hd-manifest.csv) — 16 новых HD-файлов, размеры, цели, SHA-256;
- [textures.csv](textures.csv) — все 14 текстур, размеры, меши, слоты, классы, наличие HD;
- [png/](png) — отдельные PNG 14 оригиналов;
- [raw/](raw) — исходные RGBA/DXT5-дампы (включая `_m.rgba`);
- [DumpTextures/](DumpTextures) — консольный извлекатель на `SurfaceTextures` порта;
- [make_pngs.py](make_pngs.py) — конвертация дампов в PNG и контактный лист оригиналов;
- [tools/upscale_chest_cauldron_textures.py](../../tools/upscale_chest_cauldron_textures.py) —
  апскейл ×4, установка в `TexturesHD`, манифест и превью.

## Воспроизведение

Из корня `hp2_campaign`:

```powershell
dotnet build Verification\ChestAndCauldronTextures\DumpTextures\DumpTextures.csproj
dotnet Verification\ChestAndCauldronTextures\DumpTextures\bin\Debug\net9.0\DumpTextures.dll `
  GameData\System\HPModels.u Verification\ChestAndCauldronTextures\raw `
  skwoodchestTex0 skbronzechestTex0 skgoldchestTex0 skironchestTex0 `
  skbronzecauldronTex0 skhermioneCauldronTex0 skhermioneCauldronTex1 `
  skhermioneCauldronTex2 skhermioneCauldronTex3 skhermioneCauldronTex4 skhermioneCauldronTex5
dotnet Verification\ChestAndCauldronTextures\DumpTextures\bin\Debug\net9.0\DumpTextures.dll `
  GameData\System\HProps.u Verification\ChestAndCauldronTextures\raw `
  skCauldronSmallTex0 skCauldronStudentTex0 skCauldronTeacherTex0
python Verification\ChestAndCauldronTextures\make_pngs.py
python tools\upscale_chest_cauldron_textures.py
```

Пересборка Windows-плеера:

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe' -batchmode -quit `
  -projectPath (Resolve-Path 'Unity').Path `
  -executeMethod Hp2.Player.Editor.CampaignBuild.Windows `
  -logFile (Join-Path (Get-Location) 'Builds\npc-build-chestcauldronhd.log')
```

Проверочные прогоны выполнялись через `tools/run_route.py` на слотах
`Verification/CandyRespawn/final-slot.json` (`Entryhall_hub`, GState090) и
`Verification/CauldronSmoke/slot-Grandstaircase_hub.json` (GState000) с входом
[capture.input](capture.input); для кадров — [visual.input](visual.input) и
[visual-grand.input](visual-grand.input).

Игровые данные `GameData` не изменялись: менялись только HD-файлы в `TexturesHD`,
инструмент, отчёт и Windows-сборка.
