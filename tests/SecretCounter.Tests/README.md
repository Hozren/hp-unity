# Счётчик тайников

NUnit компилирует игровой MapSecretMarkers.cs из Unity/Assets/Scripts/Preview. Нужны .NET SDK 9 и доступ к пакетам NuGet при первом восстановлении. Из корня hp2_campaign запустить весь набор

```powershell
dotnet test tests/SecretCounter.Tests
```

Отдельный сценарий с четырьмя тайниками из двенадцати

```powershell
dotnet test tests/SecretCounter.Tests --filter FullyQualifiedName~FourOfTwelve
```

Каждый тест создаёт свою карту без открытых тайников. Входные данные заданы в SecretCounterTests.cs. SceneDoubles.cs заменяет зависимости от Unity и чтения пакетов. Для касания достаточно совпадения координат, для сохранения полей используется System.Text.Json. Тесты проверяют состояние маркеров, вызовы звука и восстановление имён. Физика, совместимость сериализаторов и отрисовка меню проверяются отдельно в игре.
