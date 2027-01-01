# Импорт HPModels.u в Blender 4.5 LTS

В режиме Object Mode выбери File → Import → HP2 Skeletal Mesh (HPModels.u) и найди модель по имени, например skharryMesh. Для просмотра текстур включи Material Preview. Через MCP доступен вызов `bpy.ops.import_scene.hp2(model="skronMesh")`. Объект добавляется в текущую коллекцию. Импорт отменяется через Ctrl+Z.

[Импортёр](../../tools/BlenderHP2/hp2_import.py) сохраняет исходные точки, UV на углах полигонов, слоты материалов, скелет в исходной позе и нормированные веса. Размеры заданы в метрах до применения игровых трансформаций. [Чтение пакета](../../tools/BlenderHP2/Program.cs) использует классы проекта UnrealPackage, SkeletalModel и SurfaceTextures. Внешние подмены скинов, HD-версии, анимации и запись в пакет не входят. У skhp2_genfemale2Mesh и skhp2_genmale2Mesh по два пустых слота. Остальные 149 моделей загрузились с текстурами во всех слотах.

## Установка и проверка

В PowerShell из hp2_campaign с SDK .NET 9 выполни следующие команды. Перед установкой закрой Blender. [Установщик](../../tools/BlenderHP2/install.py) сохраняет в профиле путь к исходному коду. Повтори установку при переносе репозитория.

```powershell
$b = 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe'
dotnet build tools/BlenderHP2 -c Release
& $b --background --python-exit-code 1 --python tools/BlenderHP2/install.py
& $b --background --factory-startup --python-exit-code 1 --python tests/BlenderHP2/test_import.py
```

[Тест](../../tests/BlenderHP2/test_import.py) запускается только в отдельном процессе. Он удаляет тестовые объекты и повторно открывает сохранённый файл. Повтори последнюю команду дважды с сохранением отдельных журналов.

## Результат 30 декабря 2026

Blender 4.5.10 LTS, .NET SDK 9.0.201, импортёр 1.0.0 на базе f86a5146. Unity и Windows-плеер не изменялись. [Первичный тест](initial.log) прошёл. [Расширенный тест](catalog.log) обнаружил отрицательный ориентированный объём на трёх моделях. После исправления порядка обхода треугольников [первый](pass1.log) и [второй](pass2.log) прогоны прошли, по 151 из 151 моделей. Подробные проверки геометрии, ориентации, UV, иерархии и весов выполнены для Гарри, Рона и Гермионы. При повторном открытии проверена упакованная текстура Гарри. Локальный кадр сохранён в preview.png. Копия сцены с Гарри находится в Builds/Blender/skharryMesh.blend.

### SHA-256 проверенной версии

```
HPModels.u       4CD95A322ED326255DEEAC08B2F68ADC514B3DF1CF60EEA8BDC5C79CEAA3C5C0
Reader.dll       4DA81323DE4C0599035C36869DA5FFED7AA62E9A1A876836A1A54608931B35EB
Reader.csproj    297BDF5695F294489B519D38D2D4600FB89FC3D4F91474B59F15A81B4B390835
Program.cs       754CE39B623B127BF630023F6E50C6380BD0D05D35B896D57D4871E53A4CF8EE
install.py       6C850B79C98F31BEA7D7CDF5560CD41DD1189BE5F2C9E755D299374A280A0BFC
hp2_import.py    C3634F401F6522DB11942F545F78DC1369CBC4C832CD59742110E21707292460
test_import.py   A5C9C34145DBEC0147CA209CC2FF6E1270BFACD259842A1C97B4D03DD14975B0
skharryMesh.blend 433BB82D0D5BE9F3DE52DF9732509D48E47C76FDE16BE90409B4A337F2122F76
```
