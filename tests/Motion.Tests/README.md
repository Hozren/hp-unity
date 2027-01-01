# Высота отображения

InstantMark проверяет шесть сочетаний опоры, телепортации и сохранения авторской высоты в GroundHeight.AtMark. [Проверка на картах](../SceneRoutes/README.md).

Из корня hp2_campaign с .NET 9 запустить `dotnet test tests/Motion.Tests` или `dotnet test tests/Motion.Tests --filter Staircase`. Тесты подключают [код игры](../../Unity/Assets/Scripts/Models/GroundHeight.cs). Проверяются ступени по 40,6 см при 30, 60 и 120 кадрах/с, снятие фильтра при прыжке и телепорте, смена клипа при подъёме на 2,25 м.
