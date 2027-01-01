# Проверки правил репозитория

Для врагов проверяются также ссылки в [описании NUnit](../Enemy.Tests/README.md), [игровых тестах](../EnemyRoutes/README.md) и [результатах](../../Verification/EnemyRoutes/README.md).

Для воды проверяются ссылки в [порядке тестирования](../TextureRoutes/README.md) и [отчёте](../../Verification/Water/README.md).

Также проверяются ссылки в [боевых тестах](../CombatRoutes/README.md) и [отчёте по врагам](../../Verification/EnemyCoverage/README.md). Для локальных снимков тест сверяет команду съёмки с маршрутом и проверяет наличие файла, когда в папке есть кадры.

Набор проверяет локальные ссылки в [правилах](../../AGENTS.md), этом README и [отчёте](../../Verification/RepositoryTests/README.md), пути к проектам .NET, сценарии из примеров запуска и адрес отдельного теста документации. Требуется Python 3 со стандартной библиотекой. Игровая сборка и локальные журналы не нужны.

Запуск всего набора из корня hp2_campaign

```powershell
python -m unittest discover -s tests/RepositoryDocs -v
```

Для отдельной проверки из корня hp2_campaign

```powershell
python -m unittest discover -s tests/RepositoryDocs -k test_local_links_resolve -v
```

Из каталога tests/RepositoryDocs можно также запустить тест по полному имени

```powershell
python -m unittest test_instructions.RepositoryInstructions.test_local_links_resolve
```
