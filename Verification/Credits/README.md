# Титры (`Credits.unr`, `GState180`)

Повтор проверки титров на сборке Windows 2026-12-29 17:59:29 +01:00 (историческая).
`Assembly-CSharp.dll` SHA-256: `30362BD6143F95C7E33B798FE4F1D3FF0C2C5F4C04D4576138C5A83C72538CBD`.

Запуск: механика-драйвер, `--map Credits --state GState180`, вход
[credits.input](../CutsceneAnimations/credits.input), 960×540, два прогона.

| Прогон | Результат |
| --- | --- |
| [ui-fix22-credits-b-1080](../Routes/ui-fix22-credits-b-1080/player.log) | exit 0; `Scene check Credits #1 start Credits.unr.CutScene1` → `Started credits with 388 lines; music SM_FEM_AltThemeOrch_01 queued=True` → `Music playing SM_FEM_AltThemeOrch_01 (loop=True, volume=0.52, isPlaying=True)` → `Scene check Credits #1 finish`; [кадр с текстом](../Routes/ui-fix22-credits-b-1080/credits-b.png) |
| [ui-fix22-credits-c-1080](../Routes/ui-fix22-credits-c-1080/player.log) | exit 0; те же строки `start`/`finish`, `queued=True` и `isPlaying=True`; [кадр](../Routes/ui-fix22-credits-c-1080/credits-b.png) |

Оба прогона подтверждают и запуск музыки (`isPlaying=True`, громкость из
`User.ini` — 0.52), и появление текста титров (388 строк). Ошибок и
исключений в журналах нет.

## Регресс на текущей сборке `2026-12-29 18:58:16 +01:00`

`Assembly-CSharp.dll` SHA-256: `9947617D9E41699A2EC428B485D49E18CC297896B7C74495450890B308263C46`.
Те же `--map Credits --state GState180`, вход [credits.input](../CutsceneAnimations/credits.input),
960×540:

- [ui-fix31-credits-a-1080](../Routes/ui-fix31-credits-a-1080/player.log): exit 0;
  `Scene check Credits #1 start`, `Started credits with 388 lines; music
  SM_FEM_AltThemeOrch_01 queued=True`, `Music playing SM_FEM_AltThemeOrch_01
  (loop=True, volume=0.52, isPlaying=True)`, `Scene check Credits #1 finish`;
- [ui-fix31-credits-b-1080](../Routes/ui-fix31-credits-b-1080/player.log):
  exit 0; те же строки, `start` frame 13/time 0.20 → `finish` frame 15/time 0.34.

Правки `CutsceneDirector`/`CutsceneLeadActor` текущей сборки не сломали
запуск титров: текст и музыка воспроизводятся, исключений нет.

Попытка `ui-fix22-credits-a-1080` через `run_route.py` (HerbWalkQA) не
подошла: в `Credits.unr` нет игрока, QA-драйвер не подключается, маршрут
сразу завершился без кадров. Для карты титров используется
`run_mechanics_route.py`; этот прогон сохранён как неудачная попытка и в
выводы не входит.

Исторические прогоны 2026-12-08: [npc-animal-credits-1](../Routes/npc-animal-credits-20261208-185310-1/player.log) и [npc-animal-credits-2](../Routes/npc-animal-credits-20261208-185310-2/player.log) — на сборке 18:52:40. Возврат в меню по Esc и пробелу подтверждён историческими кадрами `CreditsMenuReturn-escape082219.png` и `CreditsMenuReturn-space082219.png`.
