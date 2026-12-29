# Дым, пар и звук кипения у котлов для зелий

> **Проверенная сборка — `2026-12-28 23:16:49 +01:00`** (установлена в
> [Builds/Windows/Campaign.exe](../../Builds/Windows/Campaign.exe)).
> `Campaign.exe` — SHA-256
> `0E1B64A3C0EBA3482F4C7B57F36CF8811997C0CE3BBED914C116CB9D4799FC7C`;
> `Assembly-CSharp.dll` — SHA-256
> `028451A77B8CA59C7C8D3D7AD2E45F1B4FB61963F805B8D6C4C6FDA341ECBC55`;
> `resources.assets` — SHA-256
> `D1876C8C28526B136CC5F0A0959CA5C7F02C65CBE894975EE44E6617DE7CAE30`.
> `build-time.txt` — [23:16:49](../../Builds/Windows/Campaign_Data/build-time.txt).

## Что в оригинале

Источник — декомпилированный UnrealScript HP2 PC
(`metallicfan212/HP2UScriptDecompile`, ветка `master`):
`HGame/Classes/Misc/CauldronMixing.uc`,
`HGame/Classes/Props/CauldronSmall.uc` / `CauldronStudent.uc` /
`CauldronTeacher.uc`, `HGame/Classes/HPawn.uc`,
`HPParticle/Classes/CauldronFX.uc`, `Cauldron_Neutral.uc`,
`Cauldron_Mixed.uc`, `Cauldron_Blue.uc` и др.

- `CauldronMixing` в состоянии `Idle` вызывает
  `SetCauldronFX(CauldronFX_Neutral)`: создаёт прикреплённый к котлу
  `ParticleFX` с классом **`Cauldron_Neutral`** и смещением
  `attachedParticleOffset[0] = (0, 0, 25 UU)` над котлом.
- У `Cauldron_Neutral` частицы `Smoke3` (фиолетово-серый дым, 20±10 частиц/с,
  время жизни 4–6 с) и **`AmbientSound = HPSounds.Exec_demo_level_SFX.cauldron_bubbling`**
  (`SoundRadius=16`, `SoundVolume=224`, `SoundPitch=90`).
- Во время `Mixing` после выдачи зелий вызывается
  `SetCauldronFX(CauldronFX_Mixed)`: старый эффект уничтожается, создаётся
  **`Cauldron_Mixed`** (зелёные частицы `SpinG`, без собственного AmbientSound).
- После `Sleep(4.5)` состояние возвращается в `Idle`, и снова включается
  `Cauldron_Neutral` с дымом и звуком кипения.
- `CauldronSmall`/`CauldronStudent`/`CauldronTeacher` — обычные `HCauldron`
  (`HProp`) без собственного дыма; в оригинале эффект создают только
  `CauldronMixing` (плюс отдельный размещённый `HermCauldronEffect` в
  `Grandstaircase_hub`).

## Реализация в порте

[MixingCauldrons.cs](../../Unity/Assets/Scripts/Preview/MixingCauldrons.cs):

- при установке для каждого присутствующего `CauldronMixing` создаётся
  `Cauldron_Neutral` через `MapParticleEffects.CreateEmitter` на высоте
  `25 * 0.0254` м, с оригинальным поворотом `Pitch=16323` и непрерывной
  эмиссией;
- запускается зацикленный пространственный звук
  `Exec_demo_level_SFX.cauldron_bubbling` (`gain=224/255`, `pitch=90/64`);
- после выдачи зелий в `Mix()` эффект переключается на `Cauldron_Mixed`,
  звук кипения останавливается; через 4.5 с возвращается `Cauldron_Neutral`
  и звук снова запускается;
- звук стартует в `OnEnable`, когда корень карты активируется после загрузки
  (во время `Install` карта ещё неактивна); `OnDisable` останавливает звук и
  уничтожает эффект.

[OriginalParticleEmitter.cs](../../Unity/Assets/Scripts/Preview/OriginalParticleEmitter.cs)
получил `SetContinuous()`: у `Cauldron_Mixed` задан `ParticlesMax=100`, но по
оригиналу это ограничение одновременно живущих частиц, а не общее число
частиц за всё время; без `SetContinuous` эмиттер остановился бы после первых
100 частиц.

## Сборка

```powershell
& 'C:\Program Files\Unity\Hub\Editor\6000.0.73f1\Editor\Unity.exe' `
  -batchmode -quit -projectPath 'D:\repos\hp_claude\hp2_campaign\Unity' `
  -executeMethod 'Hp2.Player.Editor.CampaignBuild.Windows' `
  -campaignBuildPath 'D:\repos\hp_claude\hp2_campaign\Builds\Windows\Campaign.exe' `
  -logFile 'D:\repos\hp_claude\hp2_campaign\Verification\CauldronSmoke\build.log'
```

[Журнал сборки](build.log). Проверенная сборка — `23:16:49`; промежуточные
staging-сборки `23:12:30` и `23:13:59` и прогоны `cauldron-smoke-A/B/C/D`
оставлены историческими.

## Прогоны

Команды запускались из `hp2_campaign`:

```powershell
# Полная варка на Entryhall_hub: Neutral -> Mixed -> Neutral
python tools/run_route.py cauldron-smoke-final-A Verification/CauldronSmoke/brew-slot.json `
  --input Verification/CauldronSmoke/cauldron-smoke.input `
  --require-build '2026-12-28 23:16:49 +01:00' --flag=--verify-npc-ground `
  --assert-regex 'Cauldron FX CauldronMixing1: Cauldron_Neutral' `
  --assert-regex 'Cauldron bubbling CauldronMixing1 played=True' `
  --assert-regex 'Cauldron FX CauldronMixing1: Cauldron_Mixed' `
  --assert-regex 'Wiggenwell mixed at CauldronMixing1'

# Дым в покое на каждой карте с CauldronMixing (по два прогона)
python tools/run_route.py cauldron-smoke-Adv12Chamber-final-A Verification/CauldronSmoke/slot-Adv12Chamber.json `
  --input Verification/CauldronSmoke/smoke-Adv12Chamber.input `
  --require-build '2026-12-28 23:16:49 +01:00' --flag=--verify-npc-ground `
  --assert-regex 'Cauldron FX .*: Cauldron_Neutral' `
  --assert-regex 'Cauldron bubbling .* played=True'
```

Аналогично для `Adv8Forest`, `Grandstaircase_hub`, `Grounds_hub`,
`Grounds_Night` (файлы `slot-<карта>.json` и `smoke-<карта>.input`), а также
повторные прогоны с суффиксом `-B`.

### Финальная сборка `23:16:49`

| Карта | Прогоны (код 0) | Что подтверждено | Кадры |
|---|---|---|---|
| `Entryhall_hub` | [final-A](../Routes/cauldron-smoke-final-A/player.log) · [final-B](../Routes/cauldron-smoke-final-B/player.log) | 3 котла: `Cauldron_Neutral` + `cauldron_bubbling played=True`; у `CauldronMixing1` после варки `Cauldron_Mixed`, `Wiggenwell mixed`, затем снова `Cauldron_Neutral` | [до варки](../Routes/cauldron-smoke-final-A/neutral-before.png) · [Mixed](../Routes/cauldron-smoke-final-A/mixed-1.png) · [Mixed позже](../Routes/cauldron-smoke-final-A/mixed-2.png) · [снова Neutral](../Routes/cauldron-smoke-final-A/neutral-after.png) |
| `Adv12Chamber` | [final-A](../Routes/cauldron-smoke-Adv12Chamber-final-A/player.log) · [final-B](../Routes/cauldron-smoke-Adv12Chamber-final-B/player.log) | `CauldronMixing0`: `Cauldron_Neutral` + `cauldron_bubbling played=True` | [кадр](../Routes/cauldron-smoke-Adv12Chamber-final-A/neutral.png) |
| `Adv8Forest` | [final-A](../Routes/cauldron-smoke-Adv8Forest-final-A/player.log) · [final-B](../Routes/cauldron-smoke-Adv8Forest-final-B/player.log) | `CauldronMixing0`: `Cauldron_Neutral` + `cauldron_bubbling played=True` | [кадр](../Routes/cauldron-smoke-Adv8Forest-final-A/neutral.png) |
| `Grandstaircase_hub` | [final-A](../Routes/cauldron-smoke-Grandstaircase_hub-final-A/player.log) · [final-B](../Routes/cauldron-smoke-Grandstaircase_hub-final-B/player.log) | `CauldronMixing0/3/4`: `Cauldron_Neutral` + `cauldron_bubbling played=True` | [кадр](../Routes/cauldron-smoke-Grandstaircase_hub-final-A/neutral.png) |
| `Grounds_hub` | [final-A](../Routes/cauldron-smoke-Grounds_hub-final-A/player.log) · [final-B](../Routes/cauldron-smoke-Grounds_hub-final-B/player.log) | `CauldronMixing7/8`: `Cauldron_Neutral` + `cauldron_bubbling played=True` | [кадр](../Routes/cauldron-smoke-Grounds_hub-final-A/neutral.png) |
| `Grounds_Night` | [final-A](../Routes/cauldron-smoke-Grounds_Night-final-A/player.log) · [final-B](../Routes/cauldron-smoke-Grounds_Night-final-B/player.log) | `CauldronMixing9`: `Cauldron_Neutral` + `cauldron_bubbling played=True` | [кадр](../Routes/cauldron-smoke-Grounds_Night-final-A/neutral.png) |

Всего проверено: **6 карт, 11 котлов `CauldronMixing`, 12 финальных прогонов**
по два на карту. В каждом финальном журнале есть строка
`Cauldron FX <имя>: Cauldron_Neutral` и `Cauldron bubbling <имя> played=True`;
в двух прогонах `Entryhall_hub` дополнительно проверена полная цепочка
`Neutral → Mixed → Neutral` при реальной варке зелья.

## Ограничения

- Радиус слышимости пузырения приближён: `16 UU * 32 * 0.0254` (около 13 м);
  громкость и высота взяты из `Cauldron_Neutral` (`224/255`, `90/64`).
- Смоук и звук относятся только к `CauldronMixing`; декоративные
  `CauldronSmall`/`CauldronStudent`/`CauldronTeacher` в оригинале не имеют
  собственного дыма и не изменены.
- Размещённый в `Grandstaircase_hub` отдельный `HermCauldronEffect` остаётся
  как был (его создаёт `MapParticleEffects` как размещённый `ParticleFX`).
- Цветные варианты `Cauldron_Blue/Green/Orange/Violet/Victory` в
  `CauldronMixing` не используются (оригинал переключает только
  `Neutral`/`Mixed`), поэтому не подключались.
