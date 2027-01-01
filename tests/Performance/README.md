# Время кадра и переход через дверь

Отдельная проверка [воды на картах](WaterInventory.cs) использует тот же загрузчик BSP. Из корня hp2_campaign с .NET 9, GameData, ObjectInventory и MoverInventory запусти `dotnet test tests/Performance --filter WaterInventory --logger "console;verbosity=detailed"`. Весь набор NUnit запускается через `dotnet test tests/Performance`. [Координаты и ограничения](../../Verification/Water/README.md).

Для P4–P7 используй [проверку 13 настроек](Tuning.md) и [отчёт Windows](../../Verification/Tuning/README.md). Ниже описана серия P0–P3.

[Результаты Windows](../../Verification/Performance/README.md) · [маршрут](test_steps.py) · [проверка деталей](test_detail.py) · [тесты кэша](MapCache.cs)

Из hp2_campaign на Windows запустить дважды на одной сборке без других игр и фоновых сборок.

```powershell
dotnet test tests/Performance
python tests/Performance/test_steps.py
python tests/Performance/test_detail.py
python tests/CampaignLighting/test_soft.py -v
python tests/CampaignLighting/test_timings.py -v
```

Тест создаёт отдельный профиль, загружает Grandstaircase_hub в GState020 и проходит через Entrancehall в Entryhall_hub. Одна камера без вертикальной синхронизации, две секунды прогрева, пять секунд измерения. FPS равен 1000 / среднее время кадра в мс. Для 1% low усредняются самые длинные 1% кадров. P95 — 95-й процентиль времени кадра. Длительность экрана загрузки отслеживается по журналу с опросом каждые 40 мс.

На стенде RTX 4060 требуем более 50 FPS, P95 ниже 30 мс, переход быстрее 10 с и запись о предварительной подготовке. Эталоны [лестницы](stair.png), [вестибюля](hall.png) и [полного кадра](native.png) сняты до изменений. Для миниатюр допустима средняя абсолютная ошибка менее 6 на канал. На полном кадре лестницы порог 0,15 и менее 2 000 пикселей с яркостью абсолютной разности от 12. Движение персонажей и света может давать небольшие расхождения.

Для отдельной серии задать HP2_STEP с новым именем. Тестовые режимы HP2_TEST_SCALE=adaptive и HP2_TEST_SCALE=fsr требуют отдельного каталога конфигурации. HP2_TEST_PORTALS=1 включает экспериментальное отсечение по зонам в проходе освещения. Для обычной сборки убрать эти переменные. Заголовки [AMD FSR 1](https://github.com/GPUOpen-Effects/FidelityFX-FSR/tree/a21ffb8f6c13233ba336352bdff293894c706575/ffx-fsr) сохранены с лицензией MIT.

После внесения двух запусков в таблицу запустить `python tests/Performance/test_report.py`. [Проверка отчёта](test_report.py) сверяет FPS с CSV, проверяет идентичность сборок и ссылки и обновляет локальную диаграмму. Команда `node --test tests/Performance/test_chart.cjs` проверяет переключение всех пяти метрик и ссылки на 23 измерения из этого отчёта.
