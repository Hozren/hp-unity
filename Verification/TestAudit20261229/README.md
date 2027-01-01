# Воспроизводимость тестов hp2_campaign, 29 декабря 2026

Изменения ограничены этим отчётом и двумя журналами. Игровые маршруты и Unity Editor не запускались. Для NUnit кадры не формируются.

## Проверено запуском

Из hp2_campaign дважды выполнено на локально восстановленных пакетах

```powershell
dotnet test tests/CandyRules.Tests --no-restore --logger "console;verbosity=normal"
```

[Прогон A](nunit-a.log) и [прогон B](nunit-b.log) прошли по 28 из 28. Сборка Debug net9.0 CandyRules.Tests.dll, SHA-256 C046C7C0F4527746212ACAA48846512C5838B69A97CBC15D374E5F198BB0B20B. В чистом окружении первый запуск выполняется без --no-restore. [15 тестовых методов](../../tests/CandyRules.Tests/KnightCandyRulesTests.cs) проверяют выдачу сладостей, уникальность идентификаторов после подбора и расчёт прогресса по GState. Это проверки двух исходных файлов без запуска Unity.

## Проверено по коду и индексу Git

- git ls-files 'Unity/*Check.cs' даёт 11 файлов проверок редактора. [SpellCheck](../../Unity/Assets/Scripts/Spells/Editor/SpellCheck.cs) проверяет препятствие на пути снаряда и однократность RonFree. Есть и [прохождение ивы в плеере](../../Unity/Assets/Scripts/Player/Verification/WillowRouteVerification.cs).
- [Запуск маршрута](../../tools/run_route.py) и [меню](../../tools/run_menu_route.py) допускают --assert-regex. [Механики](../../tools/run_mechanics_route.py) на уровне Python проверяют код выхода и наличие журнала. Есть отдельные проверки содержания, например [Диффиндо](../../tools/check_ch3_route.py), [сравнение сцен](../../verify_scene_runs.py), [движение при подъёме](../MountSettle/check_traces.py).
- По git ls-files Verification/Routes в момент сверки 4290 player.log, 4122 соседних route.input, 1596 вариантов после удаления крайних пробельных байтов через Python bytes.strip(). Из них 20 каталогов с route.input содержат в Git также initial-slot-6.json. [Правила Git](../../.gitignore) исключают такие снимки по умолчанию. Часть маршрутов обходится без слота или использует данные из других каталогов. По этим числам долю воспроизводимых тестов определить нельзя.
- В локальном ui-fix32-victory-finish-b-1080 код выхода 0 при DRV RESPAWN без finish победной сцены. У архивного маршрута может не быть автоматической проверки цели. Ещё пример зависимости от окружения — [run-loot-checks.py](../run-loot-checks.py) берёт verify.parents[1], что при текущем расположении указывает на родительский каталог hp2_campaign.
- В [GitHub Actions](../../.github/workflows/build.yml) отдельного шага запуска тестов не найдено. Для регрессии стоит выделить маршруты с фиксированным стартом, входными командами, параметрами и обязательными условиями успеха.
