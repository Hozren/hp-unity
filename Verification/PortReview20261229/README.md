# Что осталось перенести из HP2 PC, 29 декабря 2026

Срез рабочей копии. Игровой код и сборка не менялись. По пути Builds/Windows на момент сверки лежала версия 2026-12-29 19:35:39 +01:00. Get-FileHash дал SHA-256 Campaign.exe 0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C и Assembly-CSharp.dll 09EF9E362B48ECAEB7C4FD9B9B497109C7F1953F43C90E9ECC542304EFB28894. Эту версию не запускали. Ниже разобраны существующие прогоны.

## Реализация

Побайтовое сравнение файлов верхнего уровня одноимённых каталогов ../hp2_orig и GameData через Python pathlib.Path.read_bytes подтвердило совпадение Maps (43 файла, включая 42 .unr), Textures (74), Music (148) и System/cutscenes (214). В Sounds и System отличаются AllDialog.uax, BumpDialog.rus и HPDialog.rus, отсутствуют четыре резервные копии .bak. Это не доказывает потери реплик.

Поиск rg -in ResetLevel в GameData/System/cutscenes и Unity/Assets/Scripts показал, что [12060SnapeCaughtYou](../../GameData/System/cutscenes/12060SnapeCaughtYou.int) вызывает PotterAsGoyle ResetLevel, а [CutsceneDirector](../../Unity/Assets/Scripts/Cutscenes/CutsceneDirector.cs) на строках 982–986 лишь пишет сообщение и возвращает успех. Сброс персонажа этой командой отсутствует. Там же разбор Animate не поддерживает MOVE. Поиск Animate с отдельным аргументом MOVE во внешних сценариях совпадений не дал.

## Что требуют проверки журналы

На 19:31:40 при принудительном запуске 17180VictoryV2.int оба раза после старта записан DRV RESPAWN, затем повторное вступление 17170VoldRevealedV2.int. Завершения победной сцены в них нет. [Журнал B](../Routes/ui-fix32-victory-finish-b-1080/player.log), [кадр B](../Routes/ui-fix32-victory-finish-b-1080/after.png), [медленный прогон](../Routes/ui-fix32-victory-finish-slow-1080/player.log), [кадр](../Routes/ui-fix32-victory-finish-slow-1080/after.png). Нужна проверка после обычной победы. Историческая пара от 10 декабря относится к другой версии. Для 18040HouseCup переход в Credits предшествует finish. Сами титры проверяли отдельно на 18:58:16, оба выхода 0. [A](../Routes/ui-fix31-credits-a-1080/player.log), [кадр A](../Routes/ui-fix31-credits-a-1080/credits-a.png), [B](../Routes/ui-fix31-credits-b-1080/player.log), [кадр B](../Routes/ui-fix31-credits-b-1080/credits-a.png).

Повторены [команды инвентаризации](../SceneInventory/README.md) с каталогом вывода Verification/PortReview20261229 вместо Verification/_inventory-new. По 7129 журналам [внешние](ScriptCompletionInventory.csv) и [встроенные](EmbeddedSceneInventory.csv) сценарии дали [прежние итоги](SceneRunCoverage.csv). Из 440 сценариев 220 завершились в двух журналах одной версии или чаще, 6 имеют один зачтённый прогон, 28 стартовали без finish, 186 без запусков (152 встроенных и 34 внешних, из них 12 без ссылок из карт). Версии между сценариями различаются. Ни эти статусы, ни совпадение файлов не подтверждают визуальную и игровую точность. В [плане](../../PLAN.md) открыты два сквозных прохождения от новой игры до титров.
