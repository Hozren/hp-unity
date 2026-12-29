# HD-текстуры как DXT-пакеты `.utx`

Дата: 2026-12-29. Исходная ревизия: `af861b2b` (`main`).

## Что сделано

Вместо 4866 файлов `Unity/Assets/StreamingAssets/TexturesHD/`
(2417 PNG + 2449 `.meta`, ~1001.8 МиБ) HD-набор упакован в Unreal Engine 2
пакеты `.utx` с DXT-сжатием:

- `GameData/TexturesHD/` — **35 файлов `.utx`, 524.6 МиБ**, 2417 текстур;
- opaque-текстуры — **DXT1 (CompFormat 5)**, masked (`_m`) — **DXT5
  (CompFormat 7)**;
- имена экспортов — исходные групповые пути (`walls.HWStone`,
  `Skins.sk…`, masked-вариант — `…_m`), формат пакета — версия 115;
- крупный `HPModels` (302.3 МиБ DXT-данных) разбит на 4 части
  `HPModels.part01.utx` … `HPModels.part04.utx` (максимум 85.4 МиБ), чтобы
  каждый файл был меньше лимита GitHub в 100 МБ. Загрузчик открывает все
  части пакета и ищет экспорт по имени.

Генератор: [tools/pack_texture_utx.py](../../tools/pack_texture_utx.py).
DXT-энкодер — DirectXTex `texconv.exe` (MIT, версия 2026.12.15.2 из
[releases](https://github.com/microsoft/DirectXTex/releases)), задаётся
параметром `--texconv` или кладётся в `PATH`. Команда полной генерации:

```powershell
python tools/pack_texture_utx.py `
  --png-root Unity/Assets/StreamingAssets/TexturesHD `
  --out GameData/TexturesHD `
  --texconv C:\path\to\texconv.exe
```

Хранится только верхний DXT-мип; mip-цепочка создаётся в Unity после
декодирования в RGBA32. В UTX записана только compressed-часть (без
палитровых мипов) — это отдельный HD-пакет оверрайдов, оригинальные
`GameData/Textures/*.utx` и `GameData/System/HPModels.u` не менялись.

## Изменения в коде

- [Unity/Assets/Scripts/Geometry/TextureOverrides.cs](../../Unity/Assets/Scripts/Geometry/TextureOverrides.cs) —
  читает `.utx` из `GameData/TexturesHD`, а не PNG из `StreamingAssets`;
  пакеты и экспорты кешируются, при отсутствии пакета/экспорта возвращается
  исходная текстура; `HP2_HD_TEXTURES=0` по-прежнему отключает HD.
- [Unity/Assets/Scripts/Geometry/SurfaceTextures.cs](../../Unity/Assets/Scripts/Geometry/SurfaceTextures.cs) —
  `ReadCompressed` поддерживает DXT1/DXT5 (CompFormat 5/7);
  `ReadDxt5` оставлен обёрткой для UI-иконок.
- [Unity/Assets/Scripts/Geometry/DxtTextureDecoder.cs](../../Unity/Assets/Scripts/Geometry/DxtTextureDecoder.cs) —
  программный BC1/BC3-декодер в RGBA32 (одинаково работает на Windows и
  WebGL, без зависимости от поддержки DXT GPU).
- [Unity/Assets/Scripts/Player/CampaignPlayer.cs](../../Unity/Assets/Scripts/Player/CampaignPlayer.cs) —
  `TextureOverrides.SetRoot(folder)` после определения `GameData`/WebGL VFS.
- [tools/package_campaign.py](../../tools/package_campaign.py) —
  `TexturesHD/*.utx` добавлены в `RUNTIME_EXTENSIONS`, поэтому оба плеера
  получают HD-пакеты в `GameData`; в WebGL они сжимаются в `CampaignData`
  архивы и распаковываются на старте (как остальные данные игры).
- `Unity/Assets/StreamingAssets/TexturesHD` (PNG + `.meta`) удалён из
  индекса git. Исходные PNG остаются в рабочем каталоге апскейла (`_out`)
  и в локальном чекауте раннера.

## Проверка

- `pack_texture_utx.py` прогнал все 31 пакет: **2417 текстур**, 35 UTX-файлов,
  **524.6 МиБ** DXT-данных; `HPModels` — 4 части по 85.4/85.4/85.1/46.5 МиБ.
- C#-харнесс с реальными `UnrealPackage.cs`, `SurfaceTextures.cs` и
  `DxtTextureDecoder.cs` (net9.0) открыл все 35 UTX и декодировал все 2417
  текстур: `validated 35 UTX files, 2417 textures`, 0 исключений.
  Полный проход занял 2.7 с.
- Пиксельная сверка DXT-декода с PNG (после вертикального разворота, как в
  `Texture2D.SetPixelData`): `cosLogo1` — mean RGB 2.44/255 (DXT1),
  `cosLogo1_m` — mean RGB 2.65/255, mean alpha 0.17/255 (DXT5),
  `Shapes.NeutralSpell` — mean RGB 2.07/255. Отличие — ожидаемая потеря
  DXT-компрессии; сверка с DDS-декодером Pillow совпала.
- Zip-тест (DEFLATE level 9) всех 35 UTX: **244.2 МиБ** из 524.6 МиБ
  (ratio 0.466).
- **CI-проверка WebGL прошла:** run
  [52505179803](https://github.com/Hozren/hp-unity/actions/runs/52505179803)
  (`251e124e`): Windows и WebGL успешны, `Package WebGL campaign data`
  сообщил **`GitHub Pages site: 757,520,737 bytes`** (~722.5 МиБ) и
  `Packaged 543 campaign data files`; деплой на Pages прошёл.
- **Windows-сборка проверена:** собрана через
  `Hp2.Player.Editor.CampaignBuild.Windows` (Unity 6000.0.73f1) в
  `D:\repos\hp-unity-build-test\Campaign.exe`, метка **`2026-12-29 11:47:47 +01:00`**.
  `Campaign.exe` — SHA-256 `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
  `Assembly-CSharp.dll` — `4263B9D718058C50C21BC39D9135B1FA775C925E5F74BEE6196F6492439AA8E4`;
  `resources.assets` — `B7E48F06BB50A7C77B9AC797C13108886A81A1EC93CE966B6CC2721C04695591`.
- Два прогона на этой сборке (полные журналы в `runs/`):
  - `utx-entryhall-01` — `Entryhall_hub`: exit 0, **235 `HDTEX`**, 0 `HDTEX failed`;
    [player.log](runs/utx-entryhall-01/player.log).
  - `utx-spongify-01` — `Ch4Spongify`: exit 0, **86 `HDTEX`** (78 DXT1 + 8 DXT5),
    0 `HDTEX failed`; [player.log](runs/utx-spongify-01/player.log).
- **Ограничение:** WebGL после замены PNG на UTX не пересобирался; его размер
  оценён по zip-тесту. Перед релизом нужна пересборка WebGL и проверка
  загрузки в браузере.

## Ограничения и компромиссы

- DXT1/DXT5 — lossy-сжатие: возможны небольшие артефакты цвета и альфы,
  особенно на masked-краях.
- `TexturesHD` больше не PNG-исходник в git; для перегенерации нужны
  исходные PNG из `_out`/апскейл-каталога и `texconv`.
- `HPModels` разбит на части; загрузчик ищет `{package}.utx` и
  `{package}.part*.utx`.
- История git всё ещё содержит удалённые PNG-блобы (как и исторические
  снимки `Verification`), поэтому размер `.git` сам по себе не уменьшился.
