# Проверка картин

Windows, Python 3.11+, Pillow с поддержкой BCn, NumPy. Нужны соседний hp2_orig, GameData с TexturesHD, Unity, PaintingInventory, таблицы PortraitOverhaul и сборка Windows. Запускайте из корня hp2_campaign дважды на одной версии.

```
python -X utf8 -m unittest discover -s tests/PaintingInventory -v
python -X utf8 tests/PaintingInventory/test_inventory.py Catalogue.test_inventory -v
python -X utf8 tests/PaintingInventory/test_quality.py Quality.test_masters -v
python -X utf8 tests/PaintingInventory/test_quality.py Quality.test_maps -v
python -X utf8 tests/PaintingInventory/test_player.py Player.test_maps -v
python -X utf8 tests/TextureRoutes/test_hd.py -v
```

Первая команда запускает весь набор картин, остальные — отдельные проверки и регрессию HD. HP2_TEST_PLAYER позволяет указать путь к копии Campaign.exe со всеми файлами сборки на время параллельной работы. Игра читает корневую GameData. Сохранения и журналы изолированы.

- Catalogue сверяет источники, 267 размещений, 102 текстуры, 196 мастеров и 67 панелей. В Verification/PaintingInventory появляются галерея и сравнение 62 работ. Порог 96 применяется к историческому размеру. Оценка обрезки ручная.
- Quality проверяет уникальность, минимум 512 по короткой стороне, размеры и содержимое каждой рамы по всей композиции кроме 12 пикселей тени. Среднее отклонение RGB меньше 1 из 255. Для 43 материалов сравнивает декодированный DXT с оригиналом при 48×48, средняя ошибка меньше 22 и ниже ошибки перевёрнутой версии. Для маски LSgone96 средняя ошибка меньше 3.
- Player проверяет десять карт с HD, объединение 46 материалов, 19 кадров 1280×720 и три восстановленных лица по корреляции яркости с листом academy1 выше 0,7. В Ch6WizardCard начальное перемещение уводит от выхода. В Verification/PortraitRestoration каждый запуск получает отдельную папку. Камеры проверяют изображение, прохождение тайников не входит в набор.

## Пересборка изображений

Поставьте путь к установленному realesrgan-ncnn-vulkan.exe в переменную REALESRGAN или используйте существующий соседний каталог ../_out/upscale/realesrgan. Рядом с программой нужны модели realesrgan-x4plus. Запустите `python -X utf8 tools/restore_paintings.py`, затем `python -X utf8 tools/grand_staircase_portraits.py` и соберите Windows через Hp2.Player.Editor.CampaignBuild.Windows. Готовые мастер-файлы позволяют пересобрать панели без запуска модели. При смене порядка в baseline.csv пересмотрите номера SLOTS и привязки к листам.

[Последние результаты](../../Verification/PortraitRestoration/README.md)

Для штатной Windows-сборки с локальной GameData и семью пакетами partPortraits в Builds/Windows/GameData/TexturesHD выполните `python -X utf8 tests/PaintingInventory/test_installed.py -v` или `python -X utf8 tests/PaintingInventory/test_installed.py Installed.test_stairs -v`. Проверяются SHA-256 пакетов, автоматический выбор данных без --game-data, загрузка Mona 512×512, 67 панелей, 196 картин и наличие кадра. Эта проверка использует постоянный путь Campaign.exe.
