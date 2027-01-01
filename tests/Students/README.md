# Проверка учеников

## Экспорт из V16 без перезаписи

Из корня hp2_campaign с Blender 4.5, Git LFS, GameData и собранным tools/BlenderHP2 запусти `blender --factory-startup -b Art/HarryStudio/Harry_HD_v16.blend --python-exit-code 1 -P Art/Students/build.py -- --verify-catalog`. Проверяются 37 экспортов во временном каталоге, соответствие имён, факультетов, треугольников и материалов каталогу. Для числа вершин фиксируется разница с готовыми ресурсами, предел 1%. Пряди проверяет `blender --factory-startup -b --python-exit-code 1 -P tests/Students/test_groom.py` на актуальной сцене. [Результаты](../../Verification/ModelSources/README.md).

## Просветы у шеи

Для школьной Гермионы запусти [проверку галереи](test_cast.py) с HP2_TEST_PLAYER, указывающим на Campaign.exe, и HP2_CAST_VIEW=hairSides1 и затем hairSides2. В портрете 20 проверяются две области у шеи. Фон должен перекрываться обратной стороной волос. Дополнительно [проверка крупных планов](test_portrait_frames.py) смотрит на нижние локоны в кадрах 30 и 32. Задай HP2_FIT_FRAMES и HP2_ROBE_CAST для повторной проверки сохранённой пары.

## Детализация школьной Гермионы

После полного прогона test_player.py и test_fit.py на одной сборке выполни `node tests/Students/test_portrait_review.cjs` с playwright-core в NODE_PATH. [Галерея Гермионы](test_portrait_review.cjs) сравнивает 12 пар игровых кадров, проверяет их размеры и совпадение хешей между двумя видами съёмки. Для повторного анализа задай HP2_ROBE_CAST и HP2_FIT_FRAMES для пары каталогов одной сборки перед запуском test_portrait_frames.py.

После сборки сцены запускай в Blender 4.5 с параметрами `-b --factory-startup --python-exit-code 1 -P tests/Students/test_uniform_detail.py` [проверку геометрии](test_uniform_detail.py). Проверяются диапазоны треугольников после модификаторов, веса прядей и подола, манжеты и воротник.

После каждого test_fit.py запускай `python tests/Students/test_portrait_frames.py`. Для повторной проверки папки укажи HP2_FIT_FRAMES. [Проверка кадров](test_portrait_frames.py) измеряет контраст деталей глаз и ширину силуэта в 64 позах. Пороги рассчитаны на камеру 384 × 480. Для визуального сравнения осмотри кадры 30–32, 109, 204, 207 и 215, а также Hermione-phases.png из test_player.py. Обязательно проверь стыки воротника и юбки, локальные заломы и пересечения по бокам. По ширине силуэта эти дефекты определить нельзя.

## Проверка шеи и движения подола

На сборке Builds/Windows выполни дважды основной блок команд ниже и дополнительные проверки. Оставь HP2_TEST_PLAYER пустой или укажи абсолютный путь к Campaign.exe этой сборки.

- В фоновом Blender с параметром --python-exit-code 1 запусти [test_neck.py](test_neck.py). Он проверяет кольца шеи, перекрытие воротника и плавность привязки на 18 скелетах.
- Запусти `python tests/Students/test_fit.py` с Pillow и NumPy. [Тест Windows](test_fit.py) снимает 19 моделей через --fit-audit. Для каждой модели нужны 3 крупных плана и по 16 фаз доступных Walk и Run со спины и под углом. Запись в Verification/Fit17. Для повторного анализа готового прогона укажи путь к его папке poses в HP2_FIT_FRAMES. Удали эту переменную перед новым запуском плеера.
- [Галерея](test_fit_review.cjs) использует playwright-core в NODE_PATH и Edge. Задай в HP2_FIT_RUN имя финального каталога poses и выполни `node tests/Students/test_fit_review.cjs`. Базовый каталог poses-20261231-185026 хранит съёмку до изменений.

Для V16 выполни набор ниже с `$env:HP2_TEST_PLAYER="$PWD/Builds/SchoolV16/Campaign.exe"`. После каждого test_player.py запусти `python tests/Students/test_robe.py`. [Проверка подола](test_robe.py) берёт последнюю галерею или папку HP2_ROBE_CAST. На первом шаге в зоне ткани допускается менее 20 пикселей брюк, перепад середины зелёного канта Гойла должен быть меньше 9 пикселей. Для воспроизведения дефектов V15 выбери Verification/Students/cast-20261231-180212.

Укажи в HP2_ROBE_RUN имя папки cast с финальными кадрами и в HP2_ROBE_HALL имя папки light из test_finish.py. Выполни `node tests/Students/test_robe_review.cjs` с playwright-core в NODE_PATH. Тест собирает сравнение V15 и V16 и проверяет загрузку каждого ракурса в Edge.

Для V15 задай `$env:HP2_TEST_PLAYER="$PWD/Builds/SchoolV15/Campaign.exe"`. В фоновом Blender запусти [проверку прядей](test_groom.py) с --factory-startup -b --python-exit-code 1 -P tests/Students/test_groom.py. Проверяются все 37 моделей, UV, площади, привязки и диапазон оттенков.

Для сравнительной галереи запусти [test_cast.py](test_cast.py) с HP2_CAST_VIEW=original и before на предыдущей сборке с поддержкой --cast-review, затем с HP2_CAST_VIEW=after на текущей. Кадры создаются в Verification/CastV15. Если задан NODE_PATH с playwright-core, команда `node tests/Students/test_review.cjs` формирует review.html, открывает его в Edge и проверяет 1230 кадров. При отсутствии старой сборки используй уже сохранённые original и before.

Восемь моделей с очками должны загружать School/graphite и School/lens. [Проверка исходников очков](../Faculty/test_eyewear.py) охватывает также взрослых и Гарри V14.

В кадре 16 для каждой базовой ученицы тест отдельно проверяет, что в середине юбки (142, 300)–(242, 331) видно меньше 100 пикселей цвета колготок. Это регрессия на пробивание коленями юбки в первой фазе бега.

Проверяй форму с юбкой на 4 скелетах и 17 игровых вариантах. Blender меняет длину и число складок, повторяет подгонку и проверяет высоту подола. NUnit проверяет раздельные наборы материалов. В Windows тест требует отсутствие брюк, контраст складок выше 14 уровней в прямоугольнике (175, 274)–(209, 298), движение юбки в Walk и Run и различимые фазы. Осмотри skirts.png и листы *-phases.png. Ряды сверху вниз показывают ходьбу и бег со спины, затем ходьбу и бег спереди.

Для контроля направления UV на лицах Рона, Гермионы, Фреда, Джинни, Крэбба и Перси в прямоугольнике (178, 77)–(206, 104) должно быть больше 225 пикселей с R > 125, R > 1,08 G и G > 1,04 B. Область рассчитана на фронтальный кадр галереи.

После [подготовки и сборки](../../Art/Students/README.md) из hp2_campaign запусти блок дважды последовательно. Нужны Python 3.11+ с Pillow и зависимости [проверок HarryStudio](../HarryStudio/README.md). Для каждой команды сохрани отдельный журнал в Verification/Students.

```powershell
dotnet test tests/Students --logger "console;verbosity=detailed"
& 'C:/Program Files/Blender Foundation/Blender 4.5/blender.exe' -b --factory-startup --python-exit-code 1 -P tests/Students/test_sources.py
python tests/Students/test_player.py
dotnet test tests/HarryStudio
python tests/HarryStudio/test_game.py
python tests/HarryStudio/test_finish.py
python tests/LightingTrial/test_local_shadows.py -v
```

[Каталог](Catalog.cs) проверяет 28 классов, 37 буферов SC12, кости, веса, индексы, группы материалов и факультеты. [Blender](test_sources.py) проверяет пакеты и обе сцены. [Windows](test_player.py) запускает Campaign.exe с --school-preview, пишет в cast-ДАТА-ВРЕМЯ таблицу, хеши и кадры 384 × 480. Проверяются покрытие кадра, число вершин, материалы, факультет и движение. Осмотри четыре листа cast-0.png … cast-3.png и кадры со спины. Численные проверки сами по себе не выявляют перевёрнутую текстуру.

После двух прогонов обнови [отчёт](../../Verification/Students/README.md) и дважды запусти `python tests/Students/test_evidence.py`. [Проверка](test_evidence.py) сверяет две последние галереи с текущей сборкой, движение 70 вариантов, два последних маршрута studio-*-walk и ссылки. У HermioneInfimary проверяются два статичных ракурса.
