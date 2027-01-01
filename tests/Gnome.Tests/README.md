# Гномы и грибы

Для .NET 9 из корня hp2_campaign выполните `dotnet test tests/Gnome.Tests`. Чтобы сверить только значения из оригинала, используйте `dotnet test tests/Gnome.Tests --filter Name~OriginalSettings`.

Тест читает GameData/System/hgame.u через UnrealPackage и TaggedDefaults из Unity. Проверяются SightRadius, hunger и MaxGoodies, условия поиска, пересечение цилиндров и уменьшение гриба за секунду на 30, 60 и 144 кадрах. Для игрового поведения используйте [маршруты Windows](../GnomeRoutes/README.md).
