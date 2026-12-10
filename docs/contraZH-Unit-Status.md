# Selected-unit effects and action queue

This local prototype is enabled by `SmartAttackMove = Yes` in GameData.ini.

## Effects

* The selected unit's effects appear as circular pictures directly above the money display. With several units selected, the row combines effects from all visible selected units. Duplicate keys share one icon with the nearest finite expiry. After explicit Tab or cameo focus, the row describes that unit alone.
* Main-row effects appear at full opacity immediately on selection, focus change or activation. Removed effects fade out over 180 ms; selection changes and menus clear that presentation. Propaganda membership updates every simulation frame. Overlapping sources retain the bonus until the last eligible source leaves and heal only once per frame. The original pulse interval and healing amount remain unchanged.
* Pictures use the existing game icons, center-cropped into a round mask. The row follows the actual money window at different resolutions; additional effects wrap upwards.
* Circular pictures, discs and timer rings use subpixel coordinates with transparent edge fringes. Rings use smooth geometry instead of disconnected integer-rounded lines.
* Green borders indicate beneficial effects and red borders indicate harmful effects. Generic states and modifiers without a combat classification are omitted. Buff green RGB 0,182,0 and debuff red RGB 182,0,0 share the command markers' and Shift flags' color constants, including the duration rings and fallback effect symbols.
* Icons show levels, stack counts and circular timers. Their diameter is 32 UI units and the row sits sixteen UI units above money. Hovering an effect for one second opens its description and, when timed, remaining seconds. The card uses the active faction HUD texture and suppresses the world tooltip underneath. Menus hide the row and its cards. Pausing stops the countdown.
* Untimed effects have a full border and no text below the picture. `Active` is not displayed. No estimated expiry is substituted for a missing timer.
* Timed rings deplete clockwise from twelve o'clock. BuffTemplate, disabled, temporary weapon-bonus, status-damage, poison, fire, temporary stealth and detection adapters use their authoritative duration and expiry. A renewed effect restarts its ring when the game renews its duration.
* The collector reads BuffEffectHelper, native disabled states, weapon bonuses and bonuses against the unit, TempWeaponBonusHelper, StatusDamageHelper, PoisonedBehavior, FlammableUpdate, stealth and detection.
* A BuffTemplate's weapon flags are suppressed as duplicate icons when the named effect already represents them.
* Each occupant receives area bonuses at the current position of its transport or garrison. Horde membership uses the template threshold, eligible allied units and the researched upgrades. Troops entering separately can form a group inside, and troops on foot can join within range. Shared tunnel storage counts its own occupants without projecting their auras across the exits. Temporary effects retain their natural expiry when overlapping a group bonus.
* Horde uses a large upright, centered red star over a soldier background matching the Fanaticism cameo, within the unchanged badge diameter. Nationalism and Fanaticism use their original SSNationalism and SSFanaticism flag pictures. Ground markers are unchanged. The firing-speed ramp is named Firing acceleration; upgraded propaganda is named Enhanced propaganda. The shared PLAYER_UPGRADE badge and unused BOOST placeholders are omitted; the gameplay upgrades and flags remain intact.
* The row contains combat buffs and debuffs. Rank badges, occupancy, freefall, crew loss, power shortage, generic/script disables, teleport recovery and scenario/custom difficulty states are omitted. Their gameplay flags and native veterancy markers are unchanged. Levels of a combat effect share a picture and display their level.
* Permanent and temporary stealth share the native GLA camouflage-net picture `SUcamo` and one status key. Temporary stealth retains its real expiry; permanent stealth has no invented timer. Jammer Station grants are marked as an aura and show no repeating countdown while coverage remains. The underlying refresh and expiry remain unchanged. Detection uses the same net with a red duration ring. Being inside a transport does not add an occupancy or carrier-concealment icon.
* Known combat effects use the catalog picture. A custom BuffTemplate can supply its own DisplayIcon and nonzero combat disposition. Unclassified states without a combat picture do not receive a generic badge.
* Construction and production progress bars are private to the owner during play, including when another player selects the building.
* Effect information respects visible selection and fog of war. It does not reveal effects on hidden enemy objects.

Custom modules that keep an effect entirely in private state need a read-only adapter in UnitStatus.cpp. The panel does not infer such effects from particles, colors or model animations. Persistent upgrades that do not expose an active status are still represented by the existing upgrade interface.

## Unit and passenger cameos

* Multiple selected objects fill a grid inside the right HUD frame, ordered left to right and then down, matching Tab order. More entries use smaller cards. Cards meet without gaps; when the last available row is occupied, its bottom edge meets the panel boundary exactly. The grid hides with gameplay overlays. A single selected object keeps its normal portrait, upgrades and production queue.
* Vehicles with personal upgrades keep individual portraits in mixed selections. Each upgrade appears over the vehicle that ordered it, with its remaining time. Clicking the upgrade cancels it on that vehicle and applies the normal refund while retaining group focus.
* Selected buildings retain individual portraits even in mixed selections. Building portraits omit their health bars. During multiple selection, each building shows queued unit or research icons across its complete card, ordered left to right and then down. One to four orders use a 2-by-2 grid; five or more use a 3-by-3 grid. Each building switches independently, including when a completed or cancelled order reduces its queue to four. Thin gold borders divide every cell, including empty ones. Unoccupied cells keep the building picture visible. The current order alone has centered remaining seconds, scaled to one quarter of the cell height, and smooth clockwise shading. Pressing a queued unit or research picture cancels that exact entry in its own building, retains the selection and its current focus, and uses the native refund. The factory does not gain focus or a highlight from cancellation; only clicking its portrait or pressing Tab changes focus. Completed and cancelled orders disappear and the remaining icons move forward. Extra entries are counted on the last visible icon. A single building retains its native production queue and current-order thumbnail. Paused production shows II; an uncertain blocked exit shows an ellipsis. Idle building cards keep their gold outline.
* A building under construction shows its actual completion percentage centered on the portrait. Holding Alt replaces it with remaining seconds to one decimal in the same font, color and position. Both modes use the actual construction progress, with clockwise dark shading and a translucent, flat 2-by-3 scaffolding grid covering the entire card. This works in the right-side single portrait and in each building's card during group selection, including non-producing structures. The indicator stops with construction and disappears on completion or cancellation. Menus hide it with the other gameplay overlays.
* The right-side portrait and selected-army grid do not draw effect badges. Native veterancy and unit counts remain visible.
* Transport/garrison passenger buttons retain a vertical column of rectangular effect pictures on the left. A 120 by 96 button uses 30 by 24 badges. A thin light strip shows the remaining effect time; veterancy remains on the right.
* Passenger overflow uses a +N badge. Unit and upgrade description cards remain available, independently of the removed text popups on the main effect row.
* A stealthed passenger retains its own stealth effect. Boarding or concealment by a carrier does not add a separate state badge. Other carrier buffs are not copied to passengers.

* Numbered control groups meet the outer left edge of the right HUD frame without a gap in columns of five. The first five groups extend upward from the bottom beside the frame; the next five extend upward from the bottom in the adjacent left column. Wrapping does not move earlier groups. Portraits are 15% larger and preserve their aspect ratio. They hide in menus and return with the gameplay HUD.

## Ability countdowns

`Seconds` is the default timer mode in Zero Hour and Reset Defaults. Explicit `None` hides digits and `Auto` uses minutes and seconds for longer timers.

With `BuildTimerDisplayMode = Seconds`, recharging special powers and weapon abilities show whole seconds remaining. The number rounds up until the action is ready, then disappears. The timer follows simulation frames and stops on pause. Actions with no finite recharge do not receive an estimated duration.

In the local prototype, countdowns are centered on their button in bold white text without a rectangular backing. Digits are half their previous size after language/font scaling. Production and research countdowns use the same presentation. `Auto` keeps the optional minutes-and-seconds format; `None` hides countdown digits.

## Alt information

* Holding Alt shows a transparent minimap worker icon centered above the current crew count over each visible owned mobile GLA supply stash, including with no selection. The display uses `N / 6`; six is a staffing reference, not a gameplay limit. It counts living workers gathering for that drop-off site throughout pickup and delivery. Returning a worker to resources restores its contribution. Idle workers, builders and workers delivering elsewhere are excluded; an empty stash shows zero. The icon and text are drawn directly over the terrain. The overlay hides on Alt release, in menus, off screen, inside containers and in fog; enemy stashes are not shown.

* Holding Alt shows the outer attack radius and active healing/propaganda aura ranges for every visible selected object, including mounted aura emitters. Releasing Alt hides the rings. Selection focus does not limit which selected objects receive a radius.
* The radius follows the longest ordinary weapon range in the current weapon set, including range bonuses, firing passengers and attached weapons. Unarmed objects do not receive a circle. It does not alter weapon range or targeting rules.
* D3D9 draws informational ranges with a thin white antialiased analytic ring, soft native glow and subtle moving highlights. The interior remains transparent. Thickness is independent of range. It follows current weapon range when that range changes. The 2048px texture remains a fallback for renderers without the required shader.
* Alt adds no upper-left information panel, health text or vision/detection circles. Hovering an ability or weapon command shows its known cast or firing range separately, using loaded module and weapon data. Instant effects centered on the caster can show their configured area; targeted impact areas follow the targeting cursor. Leaving the command clears its hover range.
* While Alt is held, the world construction label adds remaining seconds in parentheses after its native Building percentage, using the same font and color. On the portrait, seconds replace the percentage. Before work starts the full duration is shown; time decreases with actual progress and freezes when work stops. Menus hide the additional display.
* Alt does not enter legacy waypoint mode or start smart-garrison. Shift remains the action-queue modifier. Explicit Alt keyboard shortcuts retain their bindings.
* Visibility, target categories, obstacles and minimum weapon range still constrain attacks. An outer ring does not guarantee a legal shot.

## Group focus

Initial group selection does not choose an individual focus. Clicking a portrait or pressing Tab chooses the current representative. Cancelling production inside a factory card preserves the previous focus, including the absence of focus.

Portraits, command buttons and control-group cards use a light outline for selection and a muted gold outline for hover. They do not cover the picture with a translucent white fill. The factory focus border is drawn above its production grid.

## Selection and camera

* With `SelectionCircle = Yes`, local D3D9 mode uses the native glowing footprint outline in white. Unselected, contained and dead objects have no outline. Native mode retains its original selection style.
* Explicit Tab or portrait focus tints only the current representative in its player's color. Other selected objects remain white. Initial group selection has no individual focus. Changing focus does not change group-order behavior.
* Mobile outlines have a forward point, a flat rear edge and the native side openings, antialiasing and glow. Their orientation follows the body. Ground vehicle outlines follow the visible ground-contact bounds within box collision limits. The resting chassis sets the size and center of each vehicle outline. Repeated clicks and double-clicks keep the same footprint while a dozer builds or a turret turns. Infantry use a compact footprint. Buildings use a continuous rounded outline spaced four world units from the combined ground-level bounds of the visible model parts, including separate fences, platforms and asymmetric foundations, with the native glow and moving highlights. During construction the outline uses the finished foundation from the first frame through scaffold removal. Rally destinations share this outline. Several producers share one outline on their destination. Selecting the destination preserves its outline and applies the normal selection color. Decals follow terrain and retain scene depth; existing decals are reused. Textures remain a fallback for renderers without the required shader. A white selection outline uses the native thin health bar. The individually focused object with the player-colored outline has a slightly lighter, thicker health bar. Switching focus moves the emphasis to the new object.
* `SelectionCircle`, `DefensesRangeCircle` and `KeyboardOverlay` default to Yes in Zero Hour, including Reset Defaults. Explicit saved choices remain respected.
* Construction previews show the maximum potential weapon range, including secondary and upgraded weapons, or a configured propaganda/healing radius. Selected buildings under construction also show these template ranges. Rings follow placement and geometry changes with the same thin white outline and soft glow as Alt and ability-hover ranges. Templates without a known positive range receive no invented circle.
* The local profile enables `ScreenEdgeScrollEnabledInWindowedApp = Yes` and `SelectionCircle = Yes`. Fullscreen edge scrolling and in-game cursor capture remain enabled. Moving the pointer to an edge scrolls the camera through the native camera controls.
* Edge scrolling requires the game to capture its cursor. It does not move the camera from an unfocused window or a menu that releases the cursor.

## BuffTemplate presentation

These fields are optional and do not change the effect's gameplay.

```ini
BuffTemplate ExampleSlow
  DisplayName = "Movement slow"
  DisplayIcon = ExistingMappedImageName
  DisplayDisposition = -1
  ValueModifier
    MovementSpeedScalar = 0.5
  End
End
```

`DisplayDisposition` accepts a negative value for a debuff, a positive value for a buff, or zero for automatic classification from value modifiers and weapon flags. An unspecified name falls back to the template name. Known combat effects have a catalog icon. Other effects need DisplayIcon and a nonzero combat disposition to appear; a specified but unavailable image falls back to a category symbol.

## Shift orders

* Issue an order normally, then hold Shift while issuing further orders. Each unit stores up to 64 pending orders.
* Supported orders include move, reverse move, force move, Normal/Smart attack-move, direct attack, force attack, guard, enter, repair, heal, construction, resume construction, special powers and weapon abilities.
* Weapon switches, deploy/fire toggles, evacuation, combat drop, auto-fill and internet hacking can also be queued. Indefinite activities wait until interrupted.
* A transport waits for active boarding or exit requests before starting its next Shift order. Completed, canceled, invalid and dead passengers release the wait through the native containment logic. A new plain move or Stop replaces the queue.
* Auto-fill stops a moving transport when it recruits infantry and clears the recruited soldiers' old action queues. Transports reserve different infantry, including when several queued auto-fill commands execute separately. Air transports may land and open their doors while waiting.
* Shift plus an available command hotkey takes precedence over a conflicting Shift shortcut, including with grid hotkeys disabled. Ctrl and Alt shortcuts retain their bindings.
* Shift can queue a hotkey ability marked temporarily not ready. Hidden, restricted or unaffordable buttons remain unavailable. Queued special powers wait for their recharge before execution.
* Builders finish their current construction before starting the next site. With several builders selected, a queued placement belongs to the first eligible builder and does not create duplicate sites. Costs and placement validity are checked when that queued order starts; no foundation is reserved in advance.
* Location, object and multiple-location special powers retain their original arguments and source unit.
* The next order is dispatched when the preceding action finishes. An invalid or destroyed target is skipped.
* Entered units retain their queue while contained. Disabled units wait and continue after recovering.
* Guard and indefinite ground bombardment remain active until interrupted. They do not have a natural completion point.
* A plain replacement order or Stop clears pending orders. Selecting other units does not transfer the queue to them.
* Circular action pictures mark outstanding Shift destinations for selected owned units. Alt shows links through the current and pending destinations using the same terrain-projected renderer and width as rally lines; releasing Alt hides the links. Guard links are white, attack red and movement green. Shared group segments draw once. Hidden targets, deselection and menus hide their routes. These links connect orders rather than showing pathfinder detours.
* A queued action keeps its spatial icon until it completes, is skipped or is canceled. The first ordinary move retains only its brief confirmation marker. Loaded saves restore pending destinations; the presentation timestamp for a previously queued active destination is not serialized.
* Spatial actions use the same circular command pictures as the queue. Normal Guard and air-only Guard match their actual command mode; construction uses the building image. Every marker stays inside the tactical viewport.
* The circular row above the effects includes pending movement, attack, construction and ability orders. Movement uses a green arrow with concentric rings; attack uses the matching red picture. The first pending order has a larger green rim; later orders have smaller gray rims. Every circle has a matching right-pointing tab. The current ordinary order, `NOW` and sequence numbers are not displayed.
* Abilities use their command-button pictures and construction uses the building picture. Hovering identifies the action. Long queues have an additional-count circle.
* Location-based weapon abilities preserve the optional object under the cursor. Losing that incidental object does not cancel the queued ground ability.
* Production queues, upgrades and other unsupported commands keep their existing controls. This is not a replacement for the building-production queue.

The queue and automatic rally routing use AIUpdate snapshot version 16. Object snapshot version 11 stores the object-linked rally target. Older layouts initialize missing fields. New saves require the new executable; rollback requires a new match. A v69 rally save/load round trip was verified in a private game.

The active queued-marker timestamp remains presentation-only and is excluded from serialization and CRC.

All multiplayer participants would need the same executable and gameplay data. Multiplayer compatibility remains untested; this package is for local testing and has not been published to the shared mod folder.

## Ability progress

The selected or explicitly Tab-focused unit shows a circular command icon overlapping a gray shrinking bar with a black border and small centered seconds in the action-queue HUD area. Pending orders appear below the bar when both are present. Deselecting hides it. Pause, Options, promotion and modal menus suppress it. The adapters read actual capture/hacking, charge-placement, teleport, battle-plan and particle-cannon timers. Capture includes the remaining finish animation in its countdown. When ownership changes, the label becomes Finishing and the bar continues until the unit is released. Other packing, unpacking and post-teleport recovery do not show an ability-use bar. Positive remaining time rounds up to the next tenth of a second. Canceled and completed actions hide the bar. Unknown durations have no guessed timer.

## Validation

Private silent game tests cover logic, effect timers, queued commands, GPU screenshots, native key messages and a rally save/load round trip. They do not control the user's desktop. Live multiplayer remains untested.

The v35 tests cover the actual mouse and hotkey handlers, stationary hold versus box selection, immediate attack, cancellation and release. Right-button checks cover target cancellation, deselection and camera-drag event forwarding. The compact badge is checked with native Windows Arial at five icon sizes, including multi-character mouse bindings and menu-scale independence. Renderer mesh tests cover alpha fringes, winding, fractional timers, atlas bounds and rotated images using the actual draw methods. GPU appearance and physical mouse input remain pending the user's local test.

Asset checks verify that both movement and attack hint models retain the stock geometry, normals and animation channels. Both A modes retain the original four-arrow aiming cursor; Ctrl adds shallow notches to the original pixel frames. Force-attack feedback handles typed ground/object targets and rejects missing or hidden objects. Automated queue checks do not replace an in-game GPU appearance check.

The v30 duration fields use Object snapshot version 10, TempWeaponBonusHelper and StatusDamageHelper version 2, and StealthUpdate version 5. Older saves initialize missing full-duration metadata to zero; their known remaining time still displays, but no original duration is invented. New saves require a compatible executable.

The v34 checks cover the actual countdown renderer, per-frame focus refresh, cameo resolution, grouped-effect counts and overflow at four sizes. Nine isolated runtime checks cover infantry boarding, passenger Nationalism, stealth, concealment, detection and expiry. Final GPU appearance requires a local playtest.

The v36 checks exercise actual card layout at 36 screen positions, portrait and passenger badge bounds, explicit focus and Tab cycling, upgrade hover in both availability states, top-layer callbacks and ground double-click routing. Six separate silent runtime checks cover startup, command images, quick attack and attacks on buildings.

The v37 build and actual-code selection tests pass for no initial rings, first and repeated Tab, reverse cycling, one grouped representative, focus reset, death, containment and disabled circles. The single-unit effects focus and native mode are preserved. Final appearance remains subject to local playtesting.

## Cooldown shading

Ability, weapon, production and research buttons retain fractional timer progress. In local mode, the clockwise shading has a 1.75-pixel soft moving edge clipped to the icon. It uses the authoritative progress on each frame, so pause and recharge resets do not need a separate animation timer. Countdown numbers remain above the shading.

The v38 checks cover 8,008 actual clockwise meshes at four icon sizes and actual button setters, including fractional steps, bounds, winding, coverage, reset and completion. Eight silent runtime checks cover hidden statuses, boarding and retained timed effects. Final GPU appearance remains subject to local playtesting.

The v41 build passes 288 actual card-layout cases, one-second hover lifecycle checks, native texture draw bounds, group-effect merging and placement weapon-set coverage. The compiled ring shader was rendered on D3D9 without a visible window; coverage stayed near one pixel at three widely different world radii. Final appearance on terrain and physical controls require a local playtest.

## Local UI behavior

* In-match windows open and close immediately. Back transitions initialize their windows and complete every reverse state, so Return to Battle hides the pause menu even after repeated use. The shell keeps its animations.
* Status, queued-action and cameo overlays do not draw above settings, pause menus or modal windows. Hidden overlays do not keep their hover cards open.
* Movement, attack/Ctrl and Guard use the stock rotating confirmation geometry in green, red and white. G keeps the native shield cursor with a white center. Confirmations last 1.5 seconds, slow down and fade over the final 0.8 seconds; repeated movement and attack clicks preserve the rotation angle. Queued circular action markers remain independent.
* Q includes units with hazard-cleanup or healing weapons even when their template excludes ordinary army selection. Workers, gatherers, money hackers, structures and all other selection filters retain their exclusions.
* Quick attack is on by default. Pressing A immediately selects the native red attack cursor. Armed targeting, held quick attack and held mouse attack retain that cursor after a command is dispatched. Double-click Guard is off by default but follows its option when enabled. LMB commands work while RMB scrolls the camera.
* Targeted artillery and other offensive commands use their configured impact radius. Weapon commands without a cursor declaration use their native damage area. Valid command confirmation refreshes the red rotating ground marker and highlights a targeted building. Support and healing commands do not receive attack feedback.

The minimap uses the same faction emblem as the right HUD while radar is unavailable. It scales uniformly with the source aspect ratio preserved; unused space above and below keeps the HUD background. When radar becomes available, the normal map replaces the emblem. Mission videos retain priority.

The Zero Hour display renderer clamps image texture sampling at the image texture's outer edges. This prevents the bottom edge of the HUD background from wrapping into its transparent top edge and drawing a dark horizontal seam across the battlefield. The override applies only during the UI draw and restores the original texture filter immediately afterwards; world texture addressing is unchanged.

## Production countdowns

During play, factory queues, construction progress and active ability timers are private to the owner. Observers can inspect production in their permitted view.

Both single-factory and grouped queues use the production module's read-only completion estimate. The display includes assembly, outstanding exit delay and door opening, including doors already opening or held open. It ends when the production entry is removed and the unit is created. Blocked reservations have an ellipsis instead of zero. Helipad production does not inherit hangar opening time. Research has no unit-exit delay.

Contained producers pause unit and upgrade queues, including door and release delays. They retain completed progress and resume after leaving the tunnel or transport. They cannot finish a queued unit or grant a queued upgrade while contained. A change in production speed or exit availability updates the estimate. Serialized state is unchanged. A blocked exit has no promised completion time.

The v44 build and actual-source transition/layout tests pass. Eight isolated runtime production cycles cover China and USA dozers and China and GLA infantry. GPU rendering, physical input, save/load and multiplayer still require playtesting.

## Recycling wrecks

GLA recycling wrecks do not display floating lifetime bars. Their expiry and recovery logic is unchanged. Health bars for living units and progress bars for other abilities remain available.
