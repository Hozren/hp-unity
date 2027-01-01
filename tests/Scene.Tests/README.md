# Команды кат-сцен

Из корня hp2_campaign с .NET 9 запусти `dotnet test tests/Scene.Tests` или `dotnet test tests/Scene.Tests --filter ReleaseAfterAnimation`. Тест загружает встроенный поток через [игровой парсер](../../Unity/Assets/Scripts/Cutscenes/CutsceneScript.cs), проверяет удержание SortingHat до конца паузы, освобождение и сигнал Done для обоих написаний. Игровая проверка входит в [маршруты](../SceneRoutes/README.md).
