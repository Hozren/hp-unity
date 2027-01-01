# HarryStudio

## Школьная мантия V16

Единственный исходник Гарри в Git LFS — [Harry_HD_v16.blend](Harry_HD_v16.blend). Для экспорта из корня проекта используй Blender 4.5 и [export_game.py](export_game.py). Выкройка V16 уже применена.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v16.blend --python-exit-code 1 -P Art/HarryStudio/export_game.py
```

## История разработки

Ниже сохранены записи и команды для прежних версий. Промежуточные сцены удалены, команды требуют архивных исходников.

## Гарри V15 на проверку

Сцена (архив) сохраняет исходную анимацию век. Коррекция Game lid rest включается только при экспорте. Вязка использует второй атлас Гарри. Светотень прядей, лица и ткани передаётся через StudioTone. Сборка хранится отдельно в Builds/HarryStudioV15. V14 и исходники учеников сохранены.

Из hp2_campaign запусти [подгонку](portrait_v15.py), затем [экспорт](export_game.py). Аргумент --replace заменяет только производную сцену V15.

```powershell
$blender='C:/Program Files/Blender Foundation/Blender 4.5/blender.exe'
& $blender --factory-startup -b Art/HarryStudio/Harry_HD_v14.blend --python-exit-code 1 -P Art/HarryStudio/portrait_v15.py -- --replace
& $blender --factory-startup -b Art/HarryStudio/Harry_HD_v15.blend --python-exit-code 1 -P Art/HarryStudio/export_game.py
```

Для отдельной сборки передай Unity параметр `-campaignBuildPath` с полным путём к Builds/HarryStudioV15/Campaign.exe. Для проверок задай `$env:HP2_TEST_PLAYER="$PWD/Builds/HarryStudioV15/Campaign.exe"`.

## История V14

Текущая модель V14 (архив) включает круглые очки. [Скрипт](glasses.py) создаёт V14 из V13. Для экспорта текущей версии открой V14 и запусти [export_game.py](export_game.py) в фоновом Blender. Старые версии ниже нужны для воспроизведения предыдущих этапов и генерации школьной формы.

Редактируемая V13 (архив) хранит три группы прядей с UV, нормалями, текстурой и привязкой к голове. Создана из V12 (архив) через export_game.py с параметром `-- --save-hair-source`. Для проверки V13 передай `-- --verify-hair-source`. Обычный запуск экспортирует открытую модель в HarryStudio.bytes.

[Экспорт игры](export_game.py) проецирует пряди Chestnut на поверхность волос V12, переносит координаты текстуры и смешивает нормали. У обоих слоёв одинаковый блеск. Изменение применяется при экспорте, исходная сцена V12 сохраняет свои материалы.

## История V12

Модель (архив) собирается из V10, чтобы заменить продольные волны V11. В [выкройке](drape_v12.py) pull и drop управляют провисанием между боковыми швами. Дополнительные ряды вершин формируют перегибы над тазом. Формат буфера остаётся HP11. [Проверки V12](../../Verification/Drape12/README.md).

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v10.blend --python-exit-code 1 -P Art/HarryStudio/drape_v12.py -- --replace
```

## История V11

Модель (архив) и [выкройка складок](drape_v11.py). Сопоставление с V10 и кадры описаны в [отчёте](../../Verification/Drape/README.md). Положение рёбер, глубина складок и прибавка объёма задаются в rows. Канал ClothShade хранит затенение внутри складок. Сборка V11 из V10 заменяет файл V11. Из корня проекта

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v10.blend --python-exit-code 1 -P Art/HarryStudio/drape_v11.py -- --replace
```

## Экспорт V12 для Windows

[Экспорт](export_game.py) читает сцену V12 в отдельном процессе и создаёт HarryStudio.bytes в Unity/Assets/Scripts/Player/Resources. Игровая версия использует Гриффиндор, опущенный капюшон, один уровень сглаживания и скрывает вязку под рукавами. [Запуск](HarryStudio.cmd) из Builds/Windows включает улучшенное освещение и максимальное качество эффектов на текущий сеанс. Для сравнения с исходной моделью запусти `Builds/Windows/Campaign.exe -classicHarry`. Для воспроизведения сборки из корня hp2_campaign

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v12.blend --python-exit-code 1 -P Art/HarryStudio/export_game.py
$root = (Get-Location).Path
Start-Process -WindowStyle Hidden -Wait -FilePath 'C:/Program Files/Unity/Hub/Editor/6000.0.73f1/Editor/Unity.exe' -ArgumentList "-batchmode -quit -projectPath `"$root/Unity`" -executeMethod Hp2.Player.Editor.CampaignBuild.Windows -logFile `"$root/Builds/HarryStudio.log`""
Copy-Item Art/HarryStudio/HarryStudio.cmd Builds/Windows/
```

Оставь GameData рядом с Campaign.exe. [Игровая проверка](../../Verification/HarryGame/README.md).

## История исходной сцены V10

Открой Harry_HD_v10.blend (архив). В сцене 05 выбери N → HP2 для управления мантией. В сцене 04 показан свитер, в 06 — четыре факультета. [Окантовка](trim_v10.py) строится от ширины манжет в исходной позе. Сборка из корня перезаписывает V10 из V9.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v9.blend --python-exit-code 1 -P Art/HarryStudio/trim_v10.py -- --replace
```

## История V9

Предыдущая версия — V9 (архив). Сцена 04 показывает свитер, 05 — мантию, 06 — четыре факультета. [Скрипт](tailor_v9.py) сшивает проймы и рукава, обновляет развёртку и уменьшает надетый капюшон. Команда из корня проекта перезаписывает V9 из сохранённой V8.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v8.blend --python-exit-code 1 -P Art/HarryStudio/tailor_v9.py -- --replace
```

## Исходная версия V8 и установка панели

Открой Harry_HD_v8.blend (архив) в Blender 4.5. Текстуры упакованы. Для панели «Школьная мантия» установи [hp2_school_robes.py](hp2_school_robes.py) через Preferences → Add-ons → Install from Disk. В 3D-виде нажми N → HP2. Сцена 05 показывает Гарри, сцена 06 — сразу четыре факультета. Имена объектов V7 сохранены для совместимости.

В Git хранится только последняя сцена, карты ткани, гербы и скрипты. Файлы Blender хранятся через Git LFS. Исходный импорт — skharryMesh (архив), далее Harry_HD и версии 2–7. Скрипты ранних этапов архивные. Для V8 исходной сценой служит V7 (архив). В [выкройке](hood_v8.py) PROFILE задаёт положение и ширину сечений в метрах. [Референс](hood_reference.png) показывает посадку на затылке. Карты Poly Haven — knitted_fleece и poly_wool_herringbone. Для извлечения исходных RGBA из GameData/TexturesHD запусти `dotnet run -c Release` в Art/HarryStudio.

Сборка из корня hp2_campaign в PowerShell заменит V8. Сохрани ручные изменения отдельной версией перед запуском.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v7.blend --python-exit-code 1 -P Art/HarryStudio/hood_v8.py -- --replace
```

[Проверки](../../tests/HarryStudio/README.md) · [Отчёт](../../Verification/HarryStudio/README.md)
