# Размещение голов тентакулы

NUnit и .NET 9. Из корня hp2_campaign выполните `dotnet test tests/Tentacula.Tests`. Одна проверка с набором параметров запускается через `dotnet test tests/Tentacula.Tests --filter Name~AttachmentAndAttackSectors`.

Тест использует исходный TentaculaRules.cs из Unity. Для NumLimbs от −1 до 5 сверяются номера точек крепления и направления атаки из PostBeginPlay класса Tentacula в hgame.u. Ноль оставляет только основание. Вариант с одной головой в четырёх картах кампании не размещён. [Маршруты Windows](../TentaculaRoutes/README.md) проверяют анимацию и урон.
