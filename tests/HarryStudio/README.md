# Проверка HarryStudio

Команда `python tests/HarryStudio/verify.py Studio.test_model_sources` из корня проекта проверяет, что Git отслеживает только три актуальные сцены и в Verification нет резервных копий моделей. Требуются Git, Git LFS и Python 3.11 или новее.

Для V16 задай `$env:HP2_TEST_PLAYER="$PWD/Builds/SchoolV16/Campaign.exe"`. Команда `python tests/HarryStudio/verify.py` проверяет V16, включая непрерывность складок на четырёх вставных рядах. Экспорт содержит 43 024 вершины, 143 кости и 14 групп. Для сравнения глаз со старым кадром укажи HP2_HARRY_COMPARE=V15.

В V15 запусти команды ниже с `$env:HP2_TEST_PLAYER="$PWD/Builds/HarryStudioV15/Campaign.exe"`. Полный прогон verify.py открывает V15 и включает [проверку век, волос и вязки](test_portrait.py). Буфер содержит 43 072 вершины, 143 кости и 14 групп. Для сравнения с классической моделью запусти test_finish.py отдельно с HP2_HARRY_CLASSIC=1. В обычном прогоне оставь эту переменную пустой. Передай папку с optics.png и player.log в HP2_HARRY_SHOT и выполни `python tests/HarryStudio/test_eyes.py`. [Тест радужек](test_eyes.py) проверяет ширину и отношение высоты к ширине на кадре 1280 × 720.

## История предыдущих проверок

Для V14 проверяй 42 963 вершины и 14 групп материалов. Крупный план optics.png в test_finish.py нужен для осмотра мостика, дужек и прозрачности линз.

StudioTest.cs проверяет два слоя с текстурой skharrytex0 и отсутствие старого материала locks. В test_finish.py кадр crown.png показывает затылок вблизи. Проверка тёплого цвета дополняет визуальный осмотр прядей в вестибюле.

В V12 [тест рельефа](test_drape.py) измеряет изменение наклона через вторые разности X на пяти поперечных сечениях. На трёх уровнях середина спины должна провисать более чем на 48 мм, а над тазом ткань должна отступать внутрь минимум на 20 мм. Отдельный запуск

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v12.blend --python-exit-code 1 -P tests/HarryStudio/test_drape.py
```

В тесте зала десять строк на спине проверяются по контрасту между 10-м и 90-м процентилями яркости. Минимум семь строк должны давать перепад от четырёх уровней. Кадр drape.png сохраняется рядом с журналом плеера.

## Windows

Нужны Windows, Python с Pillow, .NET 9, [собранный плеер](../../Art/HarryStudio/README.md) и GameData. Из корня hp2_campaign прогони последовательно дважды. Каждая строка запускает отдельную проверку. Драйверы используют временные профили.

```powershell
dotnet test tests/HarryStudio
python tests/HarryStudio/test_game.py
python tests/HarryStudio/test_finish.py
python tests/LightingTrial/test_local_shadows.py -v
```

[NUnit](StudioTest.cs) проверяет привязки к костям, веса, треугольники и высоту макушки. [Двор](test_game.py) проверяет экипировку, движение, цвета и активный профиль освещения. [Зал](test_finish.py) сравнивает кадры с персонажем и без него, отдельно проверяет отражения. [Тени](../LightingTrial/test_local_shadows.py) измеряются на полу. Журналы находятся в Verification/HarryGame, Verification/Routes и Verification/LightingTrial.

## Blender

Текущий полный прогон работает на V12. [Тест окантовки](test_trim.py) проверяет совпадение четырёх вариантов и ширину на сглаженной сетке с допуском 2 мм от медианы манжет. Для отдельной проверки укажи после -P tests/HarryStudio/test_trim.py. [Тест плеч](test_shoulders.py) проверяет связность свитера и пяти мантий, границы и ориентацию полигонов, размер капюшона и пересечения. Отдельный запуск из корня

```powershell
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v12.blend --python-exit-code 1 -P tests/HarryStudio/test_shoulders.py
```

Нужны Python 3.11+, Blender 4.5, .NET 9, GameData/System/HPModels.u и файлы Git LFS. Команды PowerShell из корня hp2_campaign для подготовки, полного прогона и отдельного теста формы

```powershell
dotnet build tools/BlenderHP2 -c Release
python tests/HarryStudio/verify.py
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' --factory-startup -b Art/HarryStudio/Harry_HD_v12.blend --python-exit-code 1 -P tests/HarryStudio/test_hood.py
```

Для отдельной проверки гардероба замени путь после -P на Art/HarryStudio/test_uniform.py. Задай BLENDER_EXE для другого пути в полном прогоне. Каждый тест открывает чистую копию V12. [Тест формы](test_hood.py) проверяет объём затылка, сужение у шеи и отсутствие пересечений. [Гардероб](../../Art/HarryStudio/test_uniform.py) проверяет смену факультета, видимость, веса и посадку на шесть скелетов. [Запуск](verify.py) сверяет документацию, записывает SHA-256 и журналы в новую папку Verification/HarryStudio.
