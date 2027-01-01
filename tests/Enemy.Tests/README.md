# Правила боя и исходные модели

Из корня hp2_campaign с .NET 9 и установленным GameData запусти `dotnet test tests/Enemy.Tests`. Отдельный пример — `dotnet test tests/Enemy.Tests --filter FullyQualifiedName~BiteAtContact`.

[Правила](EnemyTests.cs) проверяют урон при настройках из DefUser.ini, минимум урона, иммунитет, урон меча, радиусы обнаружения и укуса. Проект подключает [игровой код](../../Unity/Assets/Scripts/Spells/EnemyRules.cs). [Проверка ресурсов](OriginalAssets.cs) читает HPModels.u и сравнивает с [реестром](../../enemy_inventory.csv) сетки, привязки материалов, UV, число кадров и частоты клипов 17 типов врагов. Для проверки отрисовки запусти [тесты плеера](../EnemyRoutes/README.md).
