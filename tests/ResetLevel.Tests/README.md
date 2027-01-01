# Возврат патрулей после встречи со Снейпом

Нужны .NET 9 и исходный GameData/System/hgame.u. Из корня hp2_campaign запусти

```powershell
dotnet test tests/ResetLevel.Tests
dotnet test tests/ResetLevel.Tests --filter OriginalPatrolCommands
python tests/EnemyRoutes/test_reset_level.py -v
python tests/EnemyRoutes/test_reset_level.py ResetLevel.test_watch -v
python tests/ResetLevel.Tests/test_docs.py -v
```

[NUnit](ResetLevelTests.cs) проверяет байткод hgame.u, параметры HChar, [угол обзора, выбор патрулей и цепочки точек](../../Unity/Assets/Scripts/Cutscenes/PatrolRoute.cs). При смене пакета проверь смещения в байткоде. [Windows-тест](../EnemyRoutes/test_reset_level.py) требует собранного плеера, Python и данных карты. Отдельные слоты GState140 сравнивают реакцию на Гарри и Гойла на одной позиции. В GState130 проверяется прямой вызов CallSnape. Обе встречи со Снейпом проходят без ускорения. [Результаты](../../Verification/ResetLevel/README.md).
