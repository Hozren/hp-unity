# Challenge 3 route verification after Windows rebuild

The previous verification inventory and route logs were absent after the
Windows rebuild at 02:40. The checkpoints used here survived in isolated
temporary QA profiles. This note records the new evidence. Build
`2026-12-08 02:40:36 +01:00` was used throughout.

| Route item | Status | Evidence |
|---|---|---|
| West ramp return after the bridge | Blocked | Walking from the bridge checkpoint stopped at `(-71.27, 4.40, -79.58)`. Saved `Block03` movers 44 and 45 were both at key 1 and z=-78.84. [Post-bridge run](../Routes/codex-stage3-west-bridge-return-ramp-1796694069/player.log) |
| West ramp return before the bridge | Passed | Starting in the Star3 checkpoint with both `Block03` movers at key 0, the player walked the same stretch and saved at `(-75.59, 3.99, -83.58)`. [Control](../Routes/codex-stage3-west-ramp-before-block-1796694109/player.log) |
| Descent after the barrier | Passed after QA placement | From the post-bridge save, the test placed the player beyond the barrier. The player descended to the lower west floor and saved at `(-45.20, -5.36, -82.00)`. [Descent](../Routes/codex-stage3-west-ramp-after-block-control-1796694123/player.log) |
| West floor to chapel ledge | Passed | From the descent save, the player walked to `(-14.81, -3.78, -84.41)` and saved. The slot retains collected stars 3, 7 and 12. [Ledge approach](../Routes/codex-stage3-west-lower-chapel-return-1796694154/player.log) |
| Drop into the chapel approach | Open | The jump from the ledge hit map geometry at `(-13.51, 4.71, -84.88)`. The last slot remains at the takeoff point. [Crossing attempt](../Routes/codex-stage3-west-lower-chapel-return-1796694154/player.log#L1339) |
| Ramp around the chapel ledge | Partially passed | The player walked from the ledge to `(-22.42, 1.15, -79.60)`. `Model1426` blocked the route toward the west doorway at `(-22.51, 1.15, -80.10)`. [Ramp approach](../Routes/codex-stage3-chapel-west-door-approach-1796694227/player.log) |
| West door vine | Passed after QA placement | From a start beside the west doorway, camera aim cut `DiffindoVines5`. Walking to its center reached `(-21.10, 0.74, -95.51)`. [Vine control](../Routes/codex-stage3-chapel-west-door-control-1796694255/player.log) |
| `Trigger19` contact | Open | The upper approach and a lower QA placement both left the relay active and unused. Movement on the lower approach stopped at `(-23.02, -3.91, -95.51)`. [Lower approach](../Routes/codex-stage3-chapel-rr03-lower-contact-1796694286/player.log) |
| `CutScene4` playback | Paired, direct QA event | Two direct `RR03` controls on the same build logged matching scene start and finish. [First run](../Routes/codex-stage3-chapel-rr03-direct-1796694306/player.log) and [repeat](../Routes/codex-stage3-chapel-rr03-direct-1796694311/player.log) |
| Chapel star and west branch pickups | Passed after QA placement | The player started at the base of the chapel approach, climbed the stairs and collected `ChallengeStar2` by contact. The saved set of remaining stars lost only Star2. Stars 3, 7 and 12 remained collected. [Chapel carry run](../Routes/codex-stage3-chapel-star2-carry-1796694328/player.log) |

## Drop platform and ChallengeStar8

| Route item | Status | Evidence |
|---|---|---|
| Rope aim from the lower west ledge | Blocked | The player walked to `(-10.80, -2.10, -79.09)`. Camera aim logged `PIT rim blocked`. [Lower approach](../Routes/codex-stage3-star8-west-aim-1796694390/player.log) |
| `DiffindoRope0`, `DropPlat` and `CutScene15` | Paired after QA placement | Two runs started from a QA placement on the upper ledge and cut the rope with ordinary camera aim. `Mover73` reached key 1 at y=0.20 and `CutScene15` completed in both runs. The saved star position moved from y=7.37 to y=1.07. [First run](../Routes/codex-stage3-star8-upper-rope-control-1796694420/player.log) and [repeat](../Routes/codex-stage3-star8-contiguous-1796694458/player.log) |
| `ChallengeStar8` pickup | Passed | The player stepped down onto the lowered platform and collected the star by contact. The pickup worked from a reload and in one run with the preceding rope cut. Both slots preserve the earlier collected stars, including 2, 3, 7 and 12. The route to the upper casting ledge remains open. [Reload pickup](../Routes/codex-stage3-star8-drop-platform-pickup-1796694440/player.log) and [continuous run](../Routes/codex-stage3-star8-contiguous-1796694458/player.log) |

## East planks and gallery

| Route item | Status | Evidence |
|---|---|---|
| Exit from the lowered star platform | Passed | The player stepped west from the `ChallengeStar8` save and reached grounded `(-11.82, -1.59, -78.82)` without a teleport. [Platform exit](../Routes/codex-stage3-star8-west-platform-exit-1796694529/player.log) |
| North plank from the chamber floor | Blocked | A QA start at `(8.40, 1.27, -62.40)` could not lock onto Rope11. Walking farther east dropped the player to y=-5.36, where Rope10 aim also failed. [Floor attempt](../Routes/codex-stage3-east-plank-north-ropes-1796694559/player.log) |
| North and south rope pairs | Passed after QA placements | The player started at the center of each plank and used camera aim to cut ropes 11 and 10, then 9 and 8. The saved south-run slot retains all four removals. The north plank moved from y=4.06 to y=-0.20, and the south plank moved from y=4.47 to y=0.20. Both carried the player down from y=5.72 to y=1.45. [North plank](../Routes/codex-stage3-east-plank-north-center-1796694601/player.log) and [south plank](../Routes/codex-stage3-east-plank-south-center-1796694622/player.log) |
| East gallery turn | Blocked | Two walks from the south side of the upper gallery stopped against `Model1385` at x=22.30, near z=-80.50 and z=-79.45. [First walk](../Routes/codex-stage3-east-gallery-star9-1796694642/player.log) and [offset walk](../Routes/codex-stage3-east-gallery-star9-center-1796694674/player.log) |
| `ChallengeStar9` pickup | Passed after QA placement | Starting beyond that turn at `(26.00, 7.65, -79.60)`, the player walked the gallery and collected the star at about `(27.65, 7.65, -40.59)`. The slot retains all earlier stars and the four rope removals. The only remaining pickups in that slot are `ChallengeStar1` and `FinalStar0`. The regular ascent to the gallery and the blocked turn remain open. [Gallery pickup](../Routes/codex-stage3-east-gallery-star9-after-turn-1796694699/player.log) |

## Central hall and challenge finish

| Route item | Status | Evidence |
|---|---|---|
| West descent from the east gallery | Passed | Walking reached `(24.24, 7.65, -40.59)`. From that slot, a jump west landed on the lower passage at `(20.93, -5.36, -40.59)` and preserved the collected stars. [Gallery edge](../Routes/codex-stage3-star9-gallery-descent-1796694773/player.log) and [west jump](../Routes/codex-stage3-gallery-west-jump-1796694804/player.log) |
| Return from the lower passage | Open | Two routes reached the northern corridor from the east but stopped near z=-31.14. [First route](../Routes/codex-stage3-gallery-to-central-1796694825/player.log) and [centered route](../Routes/codex-stage3-gallery-to-central-center-1796694853/player.log) |
| `ChallengeStar1` pickup | Passed after QA placement | Starting in the upper central hall, the player walked to Star1 and saved. Only `FinalStar0` remained. [Central pickup](../Routes/codex-stage3-central-star1-control-1796694884/player.log) |
| Central hall route to the final star | Open | Walking from the Star1 slot toward the northern corridor hit `Model827` near `(-15.26, -1.29, 12.75)`. [Central crossing attempt](../Routes/codex-stage3-central-final-star-route-1796694906/player.log) |
| `FinalStar0`, `Ch3DiffindoEnd.int` and return to the hub | Paired after QA placement | Two runs started near the finish from the same Star1 checkpoint. Contact with the final star started the scene, which finished in both runs. Both automatically saved `Grounds_hub` at `GState090`, with previous level `Ch3Diffindo` and a recorded challenge score of 3781. [First finish](../Routes/codex-stage3-final-star-end-control-1796694929/player.log) and [repeat](../Routes/codex-stage3-final-star-end-repeat-1796694966/player.log) |

The finish checks use checkpoints with earlier QA placements. The
continuous challenge route remains open.

## Handoff to GState100

| Route item | Status | Evidence |
|---|---|---|
| Load the post-Diffindo Grounds checkpoint | Passed | On build `2026-12-08 02:57:28 +01:00`, the stage 3 finish slot loaded at `SmartStart1` with previous level `Ch3Diffindo`. The Grounds startup scene completed at `GState090`. A fixed 15-second observation ended the player. [Grounds reload](../Routes/codex-stage3-grounds-return-observation-1796695097/player.log) |
| Walk from the GState095 Entryhall checkpoint to the ceremony | Passed | The surviving `green-E` checkpoint was saved after `Adv4Greenhouse`. On build `2026-12-08 02:57:28 +01:00`, `ThirdGoToHPCe.int` played on load. Walking to the ceremony started `HousePointCeremony.int`; `ChangeToGState100YesBeanRoom.int` then completed and saved `BeanRewardRoom` at `GState100`. [Entryhall run](../Routes/codex-stage3-entryhall-ceremony-walk-1796695138/player.log) |
| GState100 handoff on one build | Paired | Two runs from distinct surviving greenhouse slots (`green-E` and `green-F`) used the same isolated copy of build `2026-12-08 03:00:02 +01:00`. In both runs all three scenes finished, the player walked without a QA teleport or direct trigger, and the new slot recorded `BeanRewardRoom`, previous level `Entryhall_hub`, and `GState100`. [Green-E](../Routes/codex-stage3-ceremony-pinned-E-1796695236/player.log) and [Green-F](../Routes/codex-stage3-ceremony-pinned-F-1796695298/player.log) |

The Grounds reload and the Entryhall run use different starting saves.
The chapter 4 report still records the old route pairs. Their endpoint
saves survive under `%TEMP%\hp2-route-stage4-*`, including both Goyle,
Slytherin and Spongify route outputs. Their original verification logs
were absent when this note was updated.

## GState100 exit from the reward room

| Route item | Status | Evidence |
|---|---|---|
| `BeanRewardRoom` to `Grandstaircase_hub` | Passed | The existing movement verifier walked from the Green-E ceremony save on build `2026-12-08 03:00:02 +01:00`. The route entered `Transition`, finished `09030TransitionE.int`, crossed `Entryhall_hub`, and saved in `Grandstaircase_hub`. All checkpoints retained `GState100`. [Reward room exit](../Routes/codex-stage4-reward-room-exit-1796695406/player.log) |
| Staircase approach to the next scene | Open | The navigation query from the new Grandstaircase slot returned `PathPartial`. The player stopped at `(-143.01, 11.71, -6.93)` until the runner reached its time limit. [Staircase approach](../Routes/codex-stage4-grandstaircase-goyle-walk-1796695485/player.log) |
| `11040BitOfGoyle.int` and handoff to `GState110` | Passed after QA placement | A start on the upper landing let the player walk into the scene trigger. The first control timed out on the Ron walk cue. The traced repeat at twice the simulation speed showed a walk of about 210 m from Ron's loaded position and received the cue. The scene finished after about 176 simulation seconds and saved `Entryhall_hub` at `GState110`, with objective `PC_Hry_GoToGoyle_03`. [First control](../Routes/codex-stage4-grandstaircase-goyle-landing-1796695603/player.log) and [completed trace](../Routes/codex-stage4-grandstaircase-goyle-trace-1796695708/player.log) |
