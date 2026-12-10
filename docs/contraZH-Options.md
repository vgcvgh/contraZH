# Options.ini

Read at startup. Most can also be changed in game under Options > `Game Options` and apply on
Accept. `NewRadar` and `BlipSize` need a restart.

The menu's drop-down lists share the Resolution list's look and show every entry without a scrollbar.
`build/fix_option_combos_wnd.py` restyles them in `OptionsMenu.wnd` and orders them so each open list
draws over the rows below it; rerun it after adding a drop-down.

## Interface after match results

Victory and defeat in skirmish and multiplayer leave input and the cursor available.
The result notification does not capture input. Escape opens the menu immediately;
Options and Return to Battlefield remain usable. A result arriving while a menu is
already open leaves that menu open and does not cover it with the notification.
The match stays open until the player chooses Exit Game. Leaving a finished multiplayer
match does not issue another surrender. Local defeat while allies still play retains
the normal observer flow and does not stop the remaining match.

Campaign, replay and mandatory error-exit timers retain their existing behavior.

## Automatic attack in weapon range

`AutoAttackInRange = Yes` enables **Auto attack in weapon range** in Game Options by default
for the local Smart Attack package. Units acquire visible, attackable enemies already within
weapon range. Turrets can turn toward a visible enemy farther away without chasing it or
firing beyond their weapon range. An enemy that enters firing range takes priority over a
farther target being tracked.

Passengers in firing seats use their own weapons to acquire visible enemies, including
buildings, while the vehicle is travelling. Each passenger opens fire when its weapon
can reach the target. The driver continues along the ordered route. Stop and Hold Fire
also silence the passengers. After an autonomous turret shot, the turret can use another
ready weapon on the same mount if it can hit the target during the first weapon's reload.

Hold Fire, stealth acquisition restrictions, ability use, ammunition, deployment and
stationary-fire requirements remain in effect. Turning this off restores native autonomous
acquisition; explicit attacks and movement target retention still work. Accept both the Game
Options panel and the main Options screen to apply and save the choice. The preference is
sent as a player command and included in saves and simulation checksums. Multiplayer needs
matching gameplay builds; network validation is pending.

## Attack mode

* `AttackMode = Normal` offers `Normal` and `Smart` in Options > Game Options.
* `Normal` keeps the local attack-move behavior. Attackers stop for enemies along their route and
  continue toward the clicked point after combat.
* `Smart` prioritizes a visible, attackable enemy within 100 world units of the clicked point.
  Each attacker uses its own weapons and visibility checks. Buildings qualify.
  If none is available there, it uses the normal route behavior.
* Both modes treat captured neutral tech buildings as last-resort targets. Idle units, moving units and guards skip them during automatic acquisition. An explicit attack on the building takes priority.
* Choose a value, accept the Game Options panel, then accept the main Options screen. The next
  A order uses the new value immediately; existing orders keep their original mode. Back discards
  unaccepted changes. Defaults restores `Normal`.
* The local test package enables `SmartAttackMove = Yes` in GameData and supplies the menu's
  `AttackModeLabel` and `ComboBoxAttackMode`. Without that GameData flag, native attack move remains.
* The mode travels with each synchronized order, so players may choose different modes.
  Multiplayer still requires matching engine builds and gameplay data. Network play has not yet
  been validated for this local package.

The labels use `GUI:AttackMode`, `GUI:AttackMode0`, `GUI:AttackMode1` and `TOOLTIP:AttackMode`.
Missing translations fall back to English. The preference is saved to Options.ini.

The local package uses `SmartAttackCursorRadius = 100` and `AttackMoveAcquireRadius = 150`
in the `GameData` block. Cursor search no longer grows with the unit's vision or weapon range.
Both modes can approach incidental targets only within the smaller of the unit's acquisition
range and 150 world units. Targets already shootable remain eligible at the weapon's full range.
Distances use bounding-sphere edges, so clicking near a large building still selects it.
These limits affect automatic target acquisition; they do not reduce weapon range or replace
an explicit attack on an object. They are not a leash on an enemy already being pursued.

### Retargeting while moving

With `SmartAttackMove = Yes`, A replaces an active Move or Reverse Move in both Normal and
Smart mode. A unit with a valid target in weapon range stops to fire from its current position.
If the target is out of range or terrain blocks the shot, the unit approaches a firing position.
Each member of a selected group uses its own weapon range.

A over a visible enemy assigns that exact unit or building to selected units able to attack it.
Quick-cast, held A, manual A targeting and Shift+A use the same target selection. Nearby enemies
do not replace the chosen target. Shift+A retains its target through save/load and skips the
order if the target dies before execution. Unmodified A replaces the previous movement and queue.

A on ground keeps Normal or Smart area targeting. After combat, attack move continues toward
that destination. A on an empty area replaces the previous movement destination. Shift+A waits
for earlier queued orders.

A direct attack on an enemy object during an explicit Move or Reverse Move still updates
weapons while preserving the movement destination, path and Shift queue. Mobile-fire weapons
and firing passengers can shoot while moving. Stationary-fire weapons do not interrupt that
movement to fire. Targets must remain valid and visible.

Stop cancels movement and blocks firing until another explicit attack. Move, Guard and incoming
enemy fire do not re-enable attacks. Firing passengers and attached weapons follow the same rule,
and the state survives save/load. A, direct attacks, forced fire and queued attacks re-enable
firing when executed. After a preserved direct-attack movement finishes, an enemy already in range
can be engaged; the unit does not chase the old target back. Ctrl forced fire and hijacker capture
orders keep their separate behavior.

### Mixed armies during attack move

With `SmartAttackMove = Yes`, both Normal and Smart A orders keep nearby support behind
members of the same order who have stopped to fight. This includes A orders added with Shift.

* A unit without a suitable target waits behind nearby fighting allies. If it has already
  passed them, it uses normal pathfinding to move back to a rear position.
* A new valid target takes priority over waiting. Short-range attackers can approach targets
  they can damage. Unarmed mobile support can wait without losing the original destination.
* The group resumes its route when nearby combat ends. An individual move, attack or Stop
  replaces that unit's order immediately. Changing the selection does not change the group.
* Coordination is local within 220 world units. An ally firing at a target more than 320 units
  beyond its bounding sphere does not hold supporters. Separate orders and fixed-wing jets
  do not participate in this holding rule. The rule does not create a rigid formation.

The simulation checks support positions five times per second. It stores the originating
command group and frame, so queued units can join the same attack at different times.
AIUpdate snapshot version 15 and attack-move state version 6 save this information.
Older snapshots initialize missing cohort data to empty. Use a new match when rolling back
to an older executable. Local headless gameplay tests cover cohesion and queue progression;
save/load and network play still require validation.

## Camera

* `UseCustomMaxCameraHeight = No` - (`Yes` lets `MaxCameraHeight` replace `GameData.ini`'s value, 670
in Contra. Also `Max Camera Height` in Options.)
* `MaxCameraHeight = 670` - (210 to 1000. Single player, skirmish and campaign. Multiplayer uses the
host's limit, or `GameData.ini`'s.)

The local camera renderer sizes and centers the terrain draw window from the camera frustum
and the map's height range. The far plane covers the map before that footprint is calculated.
This prevents black cutouts through existing terrain when zooming out or rotating. Buffer sizes
are rounded to tiles and retain one spare tile to avoid frequent reallocations. Camera limits,
map files and simulation rules are unchanged. The renderer does not extend land beyond the map.

## Display

* `RenderFPSLimit = 240` - (`30` | `60` | `120` | `240` | `0` for Unlimited. Also the FPS Limit
combo in the main menu's Graphics section. Accept saves the selection; Back discards it.
Without this key, the limit defaults to 240 FPS. VSync can impose a lower cap.
The render rate cannot drop below the current simulation rate, so faster game speeds and
60 Hz online matches can raise a selected 30 FPS limit. Replay fast-forward bypasses the cap.)

* `HealthBarDisplayMode = Classic` - (`Classic` | `Damaged` | `Always`. `Damaged` shows bars only on
hurt objects, `Always` on everything.)
* `AlliedDecalMode = House` - (`Hidden` | `House` | `Army`. Shows allies' general power decals once
fired, tinted in player colour (`House`) or faction colour (`Army`). `Hidden` is retail. Enemy
decals stay hidden. Needs `ComboBoxAlliedDecals` and `AlliedDecalsLabel` in `OptionsMenu.wnd` for
the menu control.)
* `NumericalHealth = No` - (Yes prints hit points beside the health bar, wherever a bar shows.)
* `SelectionCircle = Yes` - (Yes draws a green ring under selected objects. The D3D9 build draws
a hexagon fitted to the object's collision shape with a shader instead, on cards with `ps_2_a`.
With the local `SmartAttackMove` prototype, D3D9 uses the native glowing footprint outline in white.
Mobile units have a short forward point and a flat rear edge. Vehicle outlines use visible mesh bounds
within box collision limits. Buildings have a continuous rounded outline around the walls and fences at ground level with the native
glow and moving highlights. Explicit Tab or portrait focus tints only the current object in its player's color.)
* `DefensesRangeCircle = Yes` - (Yes shows the available weapon range while placing a structure.
Only purchased upgrades count; future turret upgrades and utility weapons do not add attack rings.
Selected construction sites use the same rule. Wall pieces get one ring each. The D3D9 build draws the ring with the
same shader as `SelectionCircle`, on cards with `ps_2_a`.)
* `ObjectDecals = Yes` - (No hides ground decals requested with `DisplayDecal`. Independent of shadow
settings.)
* `SmartPips = No` - (Yes keeps ammo and passenger pips visible on own units whenever there is
something to show.)
* `BuildTimerDisplayMode = Seconds` - (`None` | `Seconds` | `Auto`. Zero Hour and Reset Defaults use `Seconds`; explicit choices are preserved. Countdowns on build queue and special
power and weapon-ability cameos. `Auto` switches to MM:SS past a minute. With the local `SmartAttackMove` prototype, countdown digits are centered and scale with button height. Hover tooltips always show build time,
including power penalties, regardless of this setting.)
* `NewRadar = No` - (Yes gives an RA3 style radar: outlined blips, larger structures, dark
waterline, flat ground in three tones (olive, tan for desert sand, grey for rock and pavement),
256x256 grid.)
* `BlipSize = Large` - (`Small` | `Large`. `Small` is 3/5 px unit/structure, `Large` 5/7. Only with
`NewRadar`.)
* `BorderlessWindow = No` - (Yes runs a frameless centred window at the selected resolution. Also
the Borderless checkbox beside Resolution. `-win` still gives a captioned window.)
* `Windowed = No` - (Yes runs a movable window with a title bar at the selected resolution, like
`-win`. Also the Windowed checkbox beside Borderless; checking one clears the other. `-win` still
forces it on. Needs `CheckWindowed` in `OptionsMenu.wnd` for the menu control.)

Notes:
* A blue bar under a building's health bar shows production progress; on supply gatherers it shows
cargo. Own objects, when selected or moused over, or always with `HealthBarDisplayMode = Always`.
* With local controls, hold Alt to see the first two visible production portraits above each owned building. The active portrait shares the right queue's countdown, shading and pause indicator. Release Alt to restore the blue production bar.
* `Damaged` and `Always` bars and `SmartPips` hide while a script letterboxes the screen, as campaign
cinematics do.
* `NewRadar` cannot hide roads, since they are painted into the terrain textures. Bridges still
draw.
* `SelectionCircle` and `DefensesRangeCircle` need a mod-side `PlainRingSelection.tga` (white or
greyscale ring with alpha). The local selection mode supplies `SelectionRingLocal32.tga` and
`SelectionFocusLocal32.tga`; Alt uses `AttackRangeLocal32.tga`.
* `DisplayDecal` needs the `.tga` named by `DecalTexture`; there is no default.
* The `DefensesRangeCircle` checkbox needs `CheckDefensesRangeCircle` in `OptionsMenu.wnd`.

## Screen-edge scrolling

* `ScreenEdgeScrollEnabledInWindowedApp = Yes` enables scrolling at the window edges.
* `ScreenEdgeScrollEnabledInFullscreenApp = Yes` enables the same behavior in fullscreen.
* `CursorCaptureEnabledInWindowedGame = Yes` keeps the pointer inside the active game window. Edge scrolling requires cursor capture. Menu capture is configured separately.
* The local test profile enables windowed edge scrolling. Camera speed still uses the existing scroll-speed setting.

## Hotkey overlay

Draws each cameo's hotkey letter on the cameo.

* `KeyboardOverlay = Yes` - (Yes shows the letters.)
* `KeyboardOverlayRed = 255` - (Letter colour, 0-255 per channel.)
* `KeyboardOverlayGreen = 255`
* `KeyboardOverlayBlue = 255`
* `KeyboardOverlayBackdrop = Yes` - (Draw a translucent plate behind the letter.)
* `KeyboardOverlayBackdropRed = 0` - (Backdrop colour, 0-255 per channel.)
* `KeyboardOverlayBackdropGreen = 0`
* `KeyboardOverlayBackdropBlue = 0`
* `KeyboardOverlayBackdropOpacity = 128` - (0-255; 128 is 50%.)

Shows the hotkey actually registered, so a dropped duplicate is not advertised.

## Grid hotkeys

Keys each cameo by **its slot in the command bar** instead of its ampersand letter, so keys stay put.

* `GridHotkeys = No` - (Yes keys cameos by slot position.)
* `GridHotkeyLayout = QWERTYUIOASDFGHJKL` - (The options screen offers `QWERTYUIOASDFGHJKL`
(QWER / ASDF), `ASDFGHJKLZXCVBNM,.` (ASDF / ZXCV) and `QWERTYUIOZXCVBNM,.` (QWER / ZXCV).)
* `GridHotkeyUnitOrders = Yes` - (Unit orders keep their own letters.)

The layout splits evenly over the command bar's rows, top row first. Rows and columns come from where
the bar's buttons sit, so any bar shape works; columns past a row's share of the layout keep their
string file letter.

With `GridHotkeyUnitOrders` on, Stop, Guard, Attack Move and Evacuate keep their string file letter. A
grid slot on the same key swaps with them and takes the unit order's grid key. Production buildings
have no such buttons, so the whole grid works unchanged. Off, unit orders take their slot's grid key
like any other button.

## Hotkeys screen

**Options > Hotkeys** rebinds keys and writes them to `Hotkeys.ini` in the user data folder, beside
`Options.ini`. Ported from Zero Hour Reforged.

* Left: **USA**, **CHINA**, **GLA**, then **GENERAL** and **KEY CONFLICTS** (red while any key is shared).
* Middle: a general picker, then the general's heroes, buildings and units as icons.
* A general that picks a path at the start is listed once per path, e.g. Superweapon General:
  Classic and Futuristic tech, Cyborg General: Spiders and Angels. Each entry shows the cards that
  path's upgrade swaps in and leaves out the units only the other path builds. A path is a player
  upgrade on a card whose rival upgrades swap the command sets of the same buildings.
* Right: the picked object's portrait, name and command card, showing slots 1Р В Р вЂ Р В РІР‚С™Р Р†Р вЂљРЎС™18 in two rows of nine,
  each button showing its letter. **Quick filter** narrows the icons or commands by name.
* Click a card button, then press its new letter. Backspace takes the key off, Esc cancels.
* Mouse inputs bind like keys, to commands and card buttons alike: the middle button, the two side
  buttons and the wheel up or down. Card corners show `M3`, `M4`, `M5`, `WU` or `WD`.
  * The middle button fires on a quick click that did not drag, so middle-drag camera rotation still
    works. A click that fires a binding does not reset the camera.
  * A wheel direction that fires a binding does not zoom; every unbound combination still zooms, so
    Ctrl + Wheel up can take a command while the plain wheel keeps zooming.
  * A binding fires once per whole wheel notch, so a touchpad swipe does not repeat it.
  * A wheel notch over a menu or list still scrolls it and fires nothing.
* **GENERAL** lists every command that needs no unit (selection, control groups, camera, chat,
  beacons, holds such as Force Attack). **Change**, a double click or Enter waits for a key; **No key** unbinds.
* A hold command (Force Attack, Waypoints, Prefer Selection) also takes Ctrl, Alt or Shift alone:
  press it and let go with no other key. It does not take the middle button or the wheel.
* **KEY CONFLICTS** lists every card with a shared letter and every shared command chord; a double
  click opens it.
* Card borders: gold for the selected button, red for a shared letter, amber for a changed one.
* **RESET TO DEFAULT** restores the selected object's card or the selected command. **RESET ALL**
  restores everything.
* **SAVE** writes the file and applies it at once, also from Esc > Options in a match. **BACK**
  leaves without saving.

A button's letter applies on every bar that has the button. With grid hotkeys on, most slots still
take their grid key; unit orders use the letter set here while `GridHotkeyUnitOrders` is on. Tooltips mark
the new letter.

`Hotkeys.ini` holds only what differs from the game:

```ini
CommandMap SELECT_ALL
  Key = KEY_Q
  Transition = DOWN
  Modifiers = CTRL
  UseableIn = GAME
End

CommandButtonHotKey Command_ConstructAmericaBarracks
  Key = K
End
```

* `CommandMap` blocks use `CommandMap.ini` syntax, plus `KEY_MOUSE3`, `KEY_MOUSE4`, `KEY_MOUSE5`,
  `KEY_WHEELUP` and `KEY_WHEELDOWN`. `Key = KEY_NONE` with `UseableIn = NONE` unbinds.
* `CommandButtonHotKey <button>` takes one letter, a mouse key (`MOUSE3`, `MOUSE4`, `MOUSE5`, `WHEELUP`,
  `WHEELDOWN`) or `NONE` for no key. Digits are left out because they are control group keys.
* Not part of the multiplayer checksum. A block that fails to parse drops the keys from there on.
* Needs no files: the exe builds the screen in the look of the options menu beneath it, adds the
  Hotkeys button right of Shaders when `OptionsMenu.wnd` has no `ButtonHotkeys`, and shows built-in
  English for any `GUI:Hotkeys*` label the string file lacks.

### Limitations

Notes:

* **Grid keys win over bare-letter commands.** With grid hotkeys on, a command bound to a bare grid
  letter does nothing while a visible cameo sits on that letter. Example: Next Idle Worker on plain
  `I` (in `QWERTYUIOASDFGHJKL`) fails whenever a worker or building is selected. Use a modifier
  (Ctrl + I) or a key outside the grid layout.
* **A bare-letter command and a cameo on the same letter both fire.** Without grid hotkeys, the
  command fires on key down and the cameo on key up. KEY CONFLICTS does not report this clash; it
  only checks cards against themselves and commands against each other.
* **Cameo keys ignore Ctrl and Alt.** A card button fires on its letter alone or with Shift
  (Shift batches production), so a card cannot take Ctrl + letter.
* **Only path upgrades show their swapped cards.** A general's starting path choice (Superweapon's
  tech, Cyborg's Spiders or Angels) gets its own entry with the cards it swaps in. Every other
  command set swap, from an Overlord add-on, a mines or promotion upgrade, or a state change, is not
  listed: cards show each object's own `CommandSet`. Letters still carry over to a swapped set for
  every button it shares, but its new buttons cannot be set here; add them to `Hotkeys.ini` by hand.
* **Path detection follows the INI.** A path is a player upgrade on a card whose rival upgrades swap
  the command sets of the same buildings. A mod that builds a choice another way, such as through a
  science or an object upgrade, is listed as one general.
* **Mouse binds have no hold on the middle button or the wheel.** Both fire once per click or notch;
  only the side buttons can hold a command such as Force Attack.
* **Hand edits during a session are overwritten.** SAVE writes the screen's keys, which were read
  when the game started; edit `Hotkeys.ini` by hand only while the game is closed.

## Reverse move hotkey

Caps Lock arms a reverse move for the whole selection; the next terrain click drives there in
reverse, like the `REVERSE_MOVE` button. Pressing Caps Lock again or arming attack move cancels it.

* `TOGGLE_REVERSEMOVE` in CommandMap.ini rebinds it. The Caps Lock default only fills an empty slot.
* `KEY_CAPS` is a new CommandMap key name. The Caps Lock state still toggles.
* The cursor uses a `MouseCursor ReverseMove` block from Mouse.ini if present (e.g. `Image = SCCMove`,
`Texture = SCCMove`), else the move cursor.

Needs a locomotor with `CanMoveBackwards = Yes`. Each selected unit backs up while turning its
rear toward the path, even when units start facing different directions. Tanks keep at least a
quarter of their requested reverse speed during sharp turns, subject to destination braking.
Manual reverse orders ignore `BackwardsMoveAngleThreshold` and `ReverseMoveIgnoreAngleThreshold`.
During manual reverse orders, units check collisions in their direction of travel and yield when blocked.
Packed selections, formations, and routes around obstacles keep their reverse order.
Automatic reversing keeps its existing movement and collision behavior.

## Smart selection

The local Zero Hour build shows the selected-unit grid inside the right HUD frame. It uses
as many columns as needed to fit the selection, arranged left to right and then down.
The Pro HUD right panel is 25% wider and taller, anchored to the bottom-right corner.
Its original faction frame, portrait, upgrades, production queue, experience meter and
collapse/promotion controls scale together. The twelve shortcut buttons fit above it.
The grid uses the fewest columns that fit at the native cameo aspect ratio. Cards share their
edges horizontally and vertically, and fill each complete row without spacing. More entries
produce smaller cards, without a 16-entry limit; unused cells remain in the final row. Counts
use larger lower-right badges and scale down with small cards.
When the last available row is occupied, row boundaries share the full panel height so no
strip of the faction background remains below the cards or their production overlays.
Adjacent full-width cells meet without gaps. The original faction background remains visible in unused space. The grid replaces the large
portrait and native production queue only during multiple selection. A single selected object
retains its normal portrait, upgrades and production queue.

Mobile units share one cameo per type with a count; a single-type selection shows individual
objects. Buildings always have separate cameos. Building cameos have no health bar and show
their production or research queue in a grid spanning each complete card during
multiple selection. Each building uses a 2-by-2 grid for one to four orders and a 3-by-3
grid for five or more. It returns to the larger cells when completion or cancellation
reduces the queue to four. Thin gold borders divide all cells, including empty ones.
Unoccupied cells keep the building picture visible. Icons meet without gaps from
left to right, then down. Each factory displays its
own orders. Only its current order has a centered countdown and smooth clockwise shading.
Completed and cancelled orders close the gap; queues exceeding nine entries show an overflow
count on the last visible icon. Idle factories retain the gold card outline. A single selected building keeps
its native production queue and current-order thumbnail. A vehicle with personal upgrades has its own card even in a mixed selection. Its active upgrade shows the remaining time and accepts a click to cancel that vehicle's upgrade. Mobile cameos retain
health, ammo and veterancy. Ammo clips with up to six shots show segments; larger clips show
a continuous fill bar. Counts past 999 show no badge. Reskins share
a cameo. No type or object gets command focus until the player clicks a cameo or presses Tab.

An unfinished building's portrait shows a translucent, flat 2-by-3 scaffolding grid across
the entire card, clockwise dark shading and a
centered percentage taken directly from its actual build progress. This appears for both
single and multiple selection, including buildings that do not produce units. The percentage
stops when construction stops and clears when the building finishes or is cancelled.
Construction overlays hide with the rest of the gameplay UI behind menus.
Holding Alt adds the remaining build time in parentheses after the world-space Building
percentage, with the same font, size and white color. The time uses one decimal place.
It shows the full duration before construction starts, counts down with actual build progress,
freezes when work stops, and continues when work resumes. The label clears when construction
finishes. Releasing Alt removes only the time; the native percentage remains visible.
The left minimap keeps its plain HUD background while radar is unavailable. Faction emblems
remain in the right panel. Radar and mission videos retain their normal display.

* `SmartSelection = Yes` - (No hides the grid and unbinds its keys.)
* `SmartSelectionUseMouse = Yes` - (Yes keeps only a cameo's units on double click, No on
Ctrl+Shift+click.)

* Left click: show that type's (or object's) command set. The whole group stays selected; map
orders go to everyone, bar commands go to the focused object or type. Plain orders (move, attack
move, guard, stop, scatter, cheer, formation, waypoints, enter, dock, repair, heal) always go to
everyone. A building placed from a focused dozer is built by it, with the other dozers helping.
* Right click the pushed-in cameo: back to the group's common commands. Right click another cameo:
drop it from the selection.
* Double click (or Ctrl+Shift+click with `SmartSelectionUseMouse = No`): keep only that cameo's
units.
* Tab and Shift+Tab (`SMART_SELECTION_NEXT_TYPE` / `SMART_SELECTION_PREV_TYPE` in CommandMap.ini)
step the focus left to right through each grid row, then down.

### Command group row

A row on the command bar frame with one cameo per non-empty command group (1-9, then 0). Each shows
the group's most common unit, its number and live member count. Shown whenever any group has
members.

* `SmartCommandGroup = Yes` - (No hides the row. `SmartSelection = No` hides it too.)

* Left click selects the group; double click also centres the camera on it.

## Action lines

A faint line from each selected unit to where its order sends it, fading in from the unit and
ending in a small dot. Units moving together share one line. Lines last as long as the order and follow a
chased target.

* `ActionLines = Off` - (`Off` | `All` | `AttackOnly`. Game Options > Action lines. `AttackOnly` draws
attack and attack move orders only.)

* Green: move, enter, dock, repair. Pink: attack move. Red: attack. Blue: guard.
* No line draws to a target in fog or shroud.
* A waypoint path draws one line per leg. With `All` it replaces the white path shown while Alt is
held.
* Credit to olcayseygan, author of Generals Reforged.

## Input

* `CastMode = Normal` - (`Normal` | `QuickCast` | `QuickCastWithIndicator`. `QuickCast` fires a
targeted ability at the cursor on the hotkey press. `QuickCastWithIndicator` aims with a decal while
held and fires on release.)

Notes:
* Superweapons, structure placement, rally points and beacons are excluded from quick cast.
* A cast pressed during cooldown is queued and fires when the ability is ready, never earlier.
* Shift+click queues six workers at a GLA supply stash and five units for other production.
Shift+click a queue entry cancels all of that type; Shift+click a passenger cameo unloads all
of that type.

### Ability targeting cursors

Targeted abilities retain their configured cursor when activated from a button or hotkey and
while aiming. Mines, traps and charges keep their distinct valid and invalid cursors.
Multi-point abilities retain their configured second-stage cursor. Offensive commands use the
generic attack cursor only when no recognized cursor is configured.
Guard and capture keep their local white-shield and yellow-pennant cursors.
The existing impact-area decal and ground confirmation marker remain separate from the pointer.

### Queued abilities in fog

With the local `SmartAttackMove` controls enabled, Shift accepts targeted unit special powers
at a ground point in fog or shroud. Shift+C queues capture at the pointer; the capture button
with Shift and a click uses the same queue. Plain C uses a valid building under the cursor,
otherwise it chooses a nearest visible eligible building. Clicking a specific building after C
overrides that automatic target. The explicit target receives the native selection-color flash.

An unseen object is not stored as the target. After earlier orders finish, the unit approaches
the requested area if it is still hidden, then chooses a visible eligible target near the point.
The ability keeps its normal cooldown, ownership and target restrictions. If no eligible target
is available after the approach, the queue continues. Stop or a replacement direct order cancels
the pending action. These location-based orders survive save/load.

### Local rally routes and tunnel evacuation

Context rally flags and their lines update together on LMB release after a short click.
Dragging selects an area without moving the rally point, including with a building selected.
Resolved unit commands such as worker resource collection still dispatch on press. White glowing lines follow the ground from each doorway to its flag. After crossing the selection outline at the exit, the preview follows the shorter way around the visible foundation when necessary, leaving a four-world-unit gap along the sides. Moving units do not change this preview. Ground units choose an accessible tunnel side for their approach and width. Other containers use their native entrance.
Ground units receive the entry order directly and enter through the selected side without
a separate staging move or a detour to the center. Production-to-rally and queued movement
transitions run before movement cleanup, preserving speed at intermediate destinations. The
final move destination still stops the unit. Stop or a replacement direct command cancels the
route. Individual turns and transient traffic can shift a unit from the preview line. Tunnel
models and exit animations remain unchanged.
Ground destinations keep their flag. Compatible building destinations show the same continuous
outline and the native green boarding cursor on hover. Accepting a destination with a short click
triggers its native selection-color flash; the fade restores the original material color.
Enemy, self and unrelated building targets are excluded. Producers must have at least one unit
compatible with the destination. Full containers keep their route and arriving units stop nearby.
Units routed to an unfinished building wait nearby and resume boarding when construction finishes,
including after a long construction pause. A new direct order or Stop cancels the unit's waiting
route. Removing or losing the destination cancels it as well. Waiting routes survive save/load.
Local saves include the AI order extension; older saves remain readable. New local saves require
the updated executable. The retail checksum layout remains unchanged.
Stop clears the rally route; destroying a destination removes its marker and outline.

Alt+V toggles automatic exit on the tunnel's existing Evacuate button. Red corner brackets and
a compact AUTO badge with repeat arrows mark the enabled mode. The decoration disappears when
the mode is off and follows the button's UI layer. A group shows the indicator only when all
selected tunnels have automatic exit enabled. Normal V evacuates passengers. Empty tunnels retain this button so the mode
can be changed before units arrive. Multiple selected tunnels toggle together. The separate
AUTO EXIT button and B shortcut are removed.

### Capture confirmation

The yellow capture flag on the ground has a compact footprint and crisp pixel edges. It fades
out over 1.5 seconds. Its sampling is applied only while drawing the ground marker; the cursor
and other scene textures retain their own filtering.

The capture progress bar counts only the capture itself. It disappears on the frame when the
building changes owner. Folding the flag and other recovery animations do not extend the timer.

### Capture and selection flashes

A capture order flashes its target in the capturing player's colour. The same colour is
used during capture and when ownership changes, including quick C, manual targeting,
infantry and Black Lotus. Neutral buildings use the incoming player's colour as well.

Color flashes return to the original material after capture, recapture or an interrupted tint.
Overlapping colors decay toward neutral and cannot accumulate an inverted tint when the frame
rate changes. This does not change capture timing, ownership or player colors.

## Clipboard paste

`Ctrl + V` pastes into any text field: in game chat (Enter, Shift+Enter for allies), lobby chat,
names, and so on.

Notes:
* Pastes obey the field's filters; hidden fields still show asterisks.
* Text is truncated to fit the field.
* A multi-line paste stops at the first line break.

## Command line

* `-loadreplay <file>` starts straight into a replay with menus and Options loaded. `<file>` is a
name in the Replays folder or an absolute path. Unreadable replays or missing maps show a message
box.
* `-loadsave <file>` also accepts an absolute path, and shows a message box on failure.
* `-live` checks the loose file before the `.big` on every read. Without it, a file
first found only in a `.big` keeps loading from there, so a loose override dropped into the game
folder while the game runs needs a restart. Loading opens fewer files without the flag.

## Rendering

TheSuperHackers' texture filter option replaced this fork's version in the August 2026 merge:

* `TextureFilter = Bilinear` - (`None` | `Point` | `Bilinear` | `Trilinear` | `Anisotropic`. Also in
the in-game options menu.)
* `AnisotropyLevel = 2` - (`2` | `4` | `8` | `16`. Only with `TextureFilter = Anisotropic`.
**Renamed from the pre-merge `AnisotropicLevel`** Р В Р вЂ Р В РІР‚С™Р Р†Р вЂљРЎСљ update Options.ini by hand; the old key is
silently ignored.)

Notes:
* An unknown `TextureFilter` value falls back to `None`, so typos are visible. `AnisotropyLevel`
rounds down to a valid step.
* The level is clamped to what the device supports.
* Fork fixes on top: settings survive a device reset (alt-tab, window toggle), and a driver that
supports anisotropic for only min or mag filtering falls back to linear for the other.
* The terrain follows `Anisotropic` too, blend edges and the lower detail settings included, so distant
ground stays sharp. It used to keep the mod's filtering. In the other modes the terrain still filters
as the mod's `BilinearTerrainTex` and `TrilinearTerrainTex` say.
* Roads follow `Anisotropic` as well. Their mips blend smoothly even with `TrilinearTerrainTex = No`,
and their bump maps stay sharp in the distance.

Shadow mapping, specular, terrain glint, HQ sky cloud shadows, stochastic terrain, normal and glow maps, per-pixel lights, soft particles, flame
and laser shading, per-map colour grading, planar mirrors and the other features that need the Direct3D 9 build are on [Direct3D 9 Features](dx9feat.md).

HQ sky cloud shadows preserve the contrast of object shadows as clouds pass over them.

### Bloom

Soft glow around `Add` blended object meshes, such as building lights, and object textures with
`_emi` glow masks. Additive particles also feed bloom unless their particle system sets `Bloom = No`.
Ordinary opaque surfaces, smoke and alpha blended effects do not feed bloom. Needs no shader support.

* `Bloom = No` - (Yes turns the glow on. Also `Bloom` on the Graphics page,
applied on Accept.)
* `BloomStrength = 0.5` - (0 to 1. 0 is off. The box beside `Bloom` on the Graphics page.)
* `BloomThreshold = 0.0` - (0 to 1. Only source brightness above this value feeds the glow.
Uses the brightest RGB channel and preserves its color. `Threshold %` on the Graphics page,
from 0 to 100. Requires the Direct3D 9 pixel shader.)
* `BloomSize = 1.0` - (0.25 to 4. Multiplies the glow radius. 1 keeps the original size.
`Size %` on the Graphics page, from 25 to 400.)
* `BloomDebug = No` - (Yes shows only the blurred glow buffer on black, to see what feeds it.
`Bloom debug view` on the Graphics page. Cheat builds only: a release build hides the checkbox and
ignores the key.)

Menu controls need `CheckBloom`, `TextEntryBloomStrength` and `CheckBloomDebug` in `OptionsMenu.wnd`;
`build/move_bloom_to_shaders_wnd.py` moves them onto the Graphics page and `build/bloom_row_wnd.py`
puts the strength box beside the checkbox.
`python scripts/add_bloom_controls.py <game-folder>` adds the threshold and size rows and their
labels to the loose menu and string files, keeping copies under the game folder's sibling
`_bak_to_delete` directory.
Cheat builds also let you adjust threshold and size live in the
[`Ctrl + Shift + Tab` panel](contraZH-Debug-and-Cheats.md#debug-panel), without saving them.
The FX tuner's `Bloom` checkbox updates its previews and writes the global `Bloom` setting to
`Options.ini` immediately. Choose that file in the tuner's Configuration page. The game reads the
setting when options reload or at launch; the preview uses its strength, threshold and size.

Notes:
* Replays the glowing object meshes, then blurs the glow at half resolution and adds it to the scene.
* Off while `AntiAliasing` is above 1 on the Direct3D 8 build. The Direct3D 9 build glows with MSAA
on too, and blurs through a pixel shader where the card has one.
* Particle systems can opt out with [`Bloom = No`](contraZH-ParticleSystems.md#bloom).
Their normal drawing and any glow painted into their textures stay unchanged.
* Additive meshes on skinned models (infantry and other bone-deformed meshes) do not glow.
* Retail night models keep their lights in the opaque pass and add the lit skin on top. The game
swaps the two passes at load, so the lights glow and the walls do not.

### Vertical sync

* `VSync = Yes` - (Waits for the monitor's refresh before showing each frame, which stops tearing.
No shows frames as soon as they are drawn. Without the key, vsync is on in fullscreen and off in a
window, as before. Also `Vertical sync` in the advanced display options, applied on Accept. Needs
`CheckVSync` in `OptionsMenu.wnd` for the menu control.)

### Anti-aliasing

* `AntiAliasing = 0` - (Multisample anti-aliasing: 0 off, 2, 4 or 8 samples. Also `Anti-aliasing` under
Detail in the options menu, applied on Accept without a restart; a sample count the card lacks falls
back to off. Needs `AntiAliasingLabel` in `OptionsMenu.wnd` and `ComboBoxAntiAliasing` not hidden
for the menu control. Ambient occlusion is off while it is on.)

### Low latency mode

* `LowLatency = No` - (Yes lets the game prepare at most one frame ahead of the graphics card, instead
of the driver's usual three, so the screen answers the mouse sooner. Can cost a little frame rate. Also
`Low latency mode` in the advanced display options, applied on Accept. Needs `CheckLowLatency` in
`OptionsMenu.wnd` for the menu control. Direct3D 9 build only.)

### Smooth unit motion

The game logic runs 30 times a second. Above that frame rate, units, projectiles and turrets draw
between their last two logic positions instead of jumping once per logic frame, so they move smoothly
at 60, 144 Hz and up. Health bars, status icons, attached effects and the camera lock follow the drawn
model. Only drawing changes; the simulation does not, so it cannot desync.

* `SmoothUnitMotion = Yes` - (No draws units at their logic positions, as before. Also `Smooth unit
motion` in the advanced display options, applied on Accept. Needs `CheckSmoothUnitMotion` in
`OptionsMenu.wnd` for the menu control.)

Skirmish, campaign and replays run the logic at the game speed and render up to `FramesPerSecondLimit`
from `GameData.ini`. The skirmish game speed slider sets the logic rate, 30 being normal speed; the
campaign starts at 30. Mission scripts that set an FPS limit change the logic rate the same way, and
the main menu map always runs at 30. Setting the slider to `--` leaves the game uncapped, with the
logic stepping once per drawn frame, so there is nothing to smooth.

Notes:
* Units are drawn up to one logic frame (33 ms) behind the simulation. Turret yaw and elevation keep their last sampled angles at the final frame of a network tick so rotation continues smoothly into the next tick.
* Single player, skirmish, replays and network games use smooth motion. Network games interpolate
  with the render phase at the negotiated network logic rate. Packet scheduling and game speed are
  unchanged. During a network stall the drawn position never extrapolates beyond the latest logic
  position.
* Teleports, transport and tunnel exits, garrison exits and newly spawned objects snap into place.
* The environment variable `CONTRA_INTERPOLATION=0` turns it off regardless of the option.

### Model animations between keyframes

Model animations advance every drawn frame and blend between keyframes, independent of `Smooth unit
motion`. A bone that holds still and then jumps, such as a runway light stepping from bulb to bulb,
jumps instead of sliding along the runway.

Notes:
* A step counts as a jump when it is at least 1 unit long and more than 4 times the steps before and
after it, so loop restarts and bones hidden by moving them away jump too. Two such steps in a row
count as one jump split over two frames.
* Applies to uncompressed animations; compressed ones mark their jumps in the file.
* Rotation still blends.

### Laser ground glow

Each laser beam lights the terrain along its length with up to twelve dynamic lights in the beam's
colour (house coloured when the laser asks). Terrain only; units, buildings and roads are not lit.
The Direct3D 9 build lights it with a shader instead, see
[Laser ground glow](dx9-Effect-Shaders.md#laser-ground-glow).

* `LaserRef = No` - (Yes turns the glow on. Also `Lasers light the ground` on the Graphics page, applied
on Accept. Needs `CheckLaserRef` in `OptionsMenu.wnd` for the menu control.)

Colour and intensity come from `GameData.ini`, overridable per `W3DLaserDraw` module with
`GroundGlowColor` and `GroundGlowIntensity`. A non-zero module value wins, then `GameData.ini`, then
the default:

* `LaserGroundGlowColor = R:0 G:0 B:0` - (Light colour. Black derives it from the beam layers'
colours weighted by width, times the laser texture's average colour, normalised to full brightness.)
* `LaserGroundGlowIntensity = 70%` - (How strongly the colour is added to the ground.)
* `LaserGroundGlowRadius = 0` - (How far the light reaches from the beam, in world units. 0 takes it
from the beam, as below. Also `GroundGlowRadius` on the module.)

Notes:
* Each light's reach is `GroundGlowRadius` on the module, else `LaserGroundGlowRadius`, else the
laser's `OuterBeamWidth`, at least 15, plus a 6 unit soft edge. Long beams spread and dim their twelve lights.
* The terrain takes up to 64 dynamic lights a frame, of all kinds.
* In the Direct3D 9 build, beams whose glows overlap light the ground together, so a spot several
lasers hit brightens modestly instead of compounding. `LaserGroundGlowOverlap = No` in
`GameData.ini` lights each beam on its own. See [Laser ground glow](dx9-Effect-Shaders.md#laser-ground-glow).

## Drag Selection

### EasyMilitaryDrag

* `EasyMilitaryDrag = No` - (Yes leaves builders out of a drag selection, so boxing over a base picks
up the army without dragging workers along.)

Builders are `KINDOF_DOZER` and `KINDOF_IGNORES_SELECT_ALL`, as for Select All.

`KindOf = NOT_MILITARY` marks any other unit as a builder for this option only. Select All still
picks it up.

Notes:
* Ctrl while dragging selects **only** builders.
* A drag that would select only structures ignores the filter.

## Local quick attack

With the local `SmartAttackMove` controls enabled, Game Options includes **Quick attack at cursor** (`AttackQuickCast = Yes` in Options.ini). Press A to issue an attack at the pointer and hold it to update the destination. Shift+A appends one attack. Turning this option off restores A followed by a left click. The local package enables this option in the player's Options profile.

With `UseAlternateMouse = No`, local controls use LMB for selection, box selection and context commands. RMB cancels targeting or clears selection; right-drag moves the camera. Edge scrolling remains enabled. A stationary 450 ms hold distinguishes repeated movement from immediate box selection. Command hotkeys commit on key down, including when Alt is held. This also applies when the legacy CastMode setting is QuickCastWithIndicator. Building placement anchors on LMB down, rotates while LMB is held and commits once on release. Wall-line placement retains its drag gesture. Production, research and their cancellation dispatch on press. Resolved object commands also dispatch on LMB press, including supply collection, repair, healing, boarding, hijacking, salvage and capture. Releasing over another target does not repeat or redirect the pressed command. Ordinary friendly selection and box selection retain their drag behavior. Cancelled queue entries disappear and the remaining icons shift immediately, including rapid clicks and Shift cancellation across producers. The native game command still performs cancellation and refunds; pending display changes reconcile with its result. Ctrl queue reordering remains unchanged. Focused buttons accept Enter and Space on key down without repeating on keyboard auto-repeat or release. RMB cancels targeting on press; its later release does not cancel a new command armed meanwhile. KeyboardOverlay displays the actual binding on each bound command icon; passive upgrades have descriptions rather than action keys.

`UseDoubleClickAttackMove` defaults to No in the local Zero Hour build. Enabling it restores ground double-click Guard in the active mouse-control mode. Unit type selection by double-click remains available. Group focus highlighting begins with Tab rather than selecting a member automatically.


### GLA supply crews

Workers produced by a mobile GLA supply stash start facing their exit path. The next
gathering or following order is assigned as soon as that path ends. They no longer wait
for a moving stash to get 60 units away before following. Native turning and acceleration
still apply. Once a worker reaches a supply pile, it keeps working there while its stash moves. It prefers its own parked stash for deliveries, can use another available center and waits with its load if none is available.

A manual move, Stop, construction, repair, boarding or resource-gathering order clears
the former home assignment. Construction continues when the original supply moves, and
completion does not restore the assignment. An explicit delivery order to a mobile
stash assigns that chosen vehicle. Back to Work assigns the vehicle the worker leaves.
Workers whose home is destroyed can gather using another available center. Assignments
survive save/load. The behavior applies to all four GLA factions.

### GLA command-truck and headquarters followers

Units produced by GLA command trucks and headquarters follow their producer until given
a manual order. Movement, Stop, construction and Shift orders release that assignment.
Finishing a manual task does not restore following. An explicit production rally takes
priority over this default. Producer loss releases followers; containment suspends
following. The assignment survives save/load for all four GLA factions.

The producer's AI module enables this behavior with `ProducedUnitsFollow = Yes`. Other
producers retain their existing behavior.

### Local minimap unit pictures

Faction buildings, including defenses, tunnels and mobile headquarters, use the original
player-coloured radar dots in both radar modes. Attached weapon crews share the building's marker.
Assault GLA units use small 2D minimap pictures with natural colours
and a silhouette outline in the owner's player colour. The shared GLA worker, RPG,
Rebel, supply truck and starting scout also use these pictures.
Useful neutral structures have individual pictures, including oil, hospital, repair,
reinforcement, radar, tactics and artillery sites. Civilian houses and garrison buildings
retain their normal markers. Both radar modes preserve fog, disguise and enemy stealth
visibility rules. Templates without a matching picture retain their normal marker.

### Local starting scout offset

The local PlayerTemplate data places the starting GLA propeller scout 130 world units left of
the headquarters for all four GLA factions. The normal worker spawn is unchanged.
`StartingUnitOffset0` through `StartingUnitOffset9` accept `X`, `Y` and `Z` world-space offsets
from the starting building. A zero or absent offset keeps the original starting-unit placement.
Configured positions are clamped inside the map and checked for a valid nearby spawn; if no
position is available, the original placement is used.
