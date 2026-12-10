# CommandButtons & Selection

## Shift action queue

The local prototype supports mixed queued orders with Shift, brief world flags and a HUD action strip.
See [Selected-unit effects and action queue](contraZH-Unit-Status.md) for supported orders, completion rules and testing limits.

## Group abilities

Zero Hour includes matching unit special powers and weapon abilities in the group command bar,
even when their buttons omit `OK_FOR_MULTI_SELECT`. Every selected unit must share the command
in the same slot. Script-only powers remain hidden. Availability, science requirements and
cooldowns are checked for each unit by the normal command handlers.

Close-range abilities that place persistent ground objects assign separate reachable positions
around the clicked point. Poisoners therefore place separate toxin traps instead of blocking
each other at one position. Units whose ability is recharging do not receive a new placement.
Jumpjet formation destinations and attached special objects retain their own handling.

## Smart attack move

The local mod package places Infantry General Helix's attack command in slot 15,
matching the other units. Selecting it together with an army shows one attack
button. Its passenger, combat-drop, Guard and Stop commands retain their slots.

Zero Hour can opt into automatic target selection for player-issued attack-move orders.

```ini
GameData
  SmartAttackMove = Yes
End
```

For a standalone `-mod` package, put that block in
`Data\INI\AIData\ContraSmartAttack.ini` inside the BIG. The engine reads its
main GameData before mounting `-mod` archives. AIData supplements load after
mounting and are included in the gameplay INI checksum. A GameData.ini supplied
only by `-mod` will therefore not enable this option at startup.

The default is `No`. With the option enabled, the `Normal` attack mode gives
one continuing order with A followed by a ground click to each selected attacker. It works with infantry, vehicles,
aircraft and immobile attackers that can receive this command.

- Mobile attackers move toward the clicked position and acquire visible enemies
  around themselves along the route. Enemies near a distant destination do not
  redirect the unit before it approaches that area.
- Each attacker prefers enemies already within firing range, favouring those
  closest to the ordered destination. Otherwise it approaches a nearby target
  to its normal firing range. Both units and buildings are eligible.
- The attacker stops to engage its target. After the target dies it handles other
  nearby enemies, then resumes movement toward the original clicked position.
  On arrival, enemies within acquisition range remain eligible. Immobile attackers
  engage targets within firing range and do not move.
- The search uses the attacker's normal acquisition range or largest weapon
  range, whichever is larger. It never searches the entire map or uses the
  cursor decal's radius.
- Diplomacy, fog, undetected stealth, weapon restrictions, hold fire and configured
  line-of-sight checks still apply. Damage, weapon ranges and guard orders are unchanged.
  Aircraft keep their existing ammo and return-to-base logic.

The `Smart` choice in [Options > Game Options](contraZH-Options.md#attack-mode) first searches
around the clicked position and chooses the nearest eligible enemy there. Idle and approach
turret scans cannot divert this explicit priority. If there is no eligible target around the
click, it falls back to normal route acquisition. Group arrival slots do not move the shared
targeting point. The decal remains purely visual.

Both Normal and Smart orders pass the selected target to firing passengers and attached
weapons, including Laser Thor's separate laser turret. Controlled spawned units also
receive the order; independently controlled units keep their autonomy.

While carrying out a player-issued attack, a transport retries its current target for
passengers that could not fire earlier. They can therefore begin firing after the transport
approaches or moves away from a weapon's minimum range. This also applies to direct attacks.
An existing attack on the same target is not restarted, so aim and reload timing are preserved.
Containers that prohibit passenger fire, disabled passengers and other players' units are excluded.
Each passenger retains its weapon restrictions, including minimum range. A grenadier inside
the dead zone still needs a valid firing distance; the carrier does not gain a new retreat rule.

Both enhanced modes select an initial target before requesting a movement path. This avoids
the two-second attack-path retry caused by building a movement path and then immediately
replacing it with an attack path. Movement destinations and pathfinding retry limits are unchanged.

A resolved LMB command cancels the preceding held movement or attack gesture on press.
After A on the ground, clicking an enemy keeps that exact target even if A is still held
while the pointer moves away. Releasing LMB cannot issue the previous ground order again.

Target selection runs in game logic through the existing attack-move message, which carries
the chosen mode. Older messages without the optional mode argument use `Normal`.
Every participant in a multiplayer match needs the same engine build and gameplay
configuration. This is a local test feature until those builds are coordinated.
Saved attack-move states preserve their original command source, mode and targeting point.

### Fire during movement

With `SmartAttackMove = Yes`, a player movement command preserves a turret's existing
enemy target. This applies after direct attack, Normal attack move and Smart attack move,
including reverse movement and player paths. The chassis follows the movement destination
while the turret continues its attack within normal range. Repeated movement clicks do not
restart turret aim or weapon reload. A new attack order can replace the target.

All mobile attackers retain their enemy through a player movement order, including infantry,
artillery and aircraft. When movement ends, they resume their normal attack if the enemy is
still visible, attackable and in range. This does not send a retreating unit back across the map.
Stop, a new attack and other explicit non-movement orders cancel the remembered target.
Repeated movement orders keep it. Repeating an unlimited direct attack on the same current target
does not restart its firing sequence. Dead, friendly and undetected enemies cannot be resumed.
The target ID is included in save snapshots and simulation checksums.

Units configured with `NotWhileMoving` retain their requirement to stop before firing.
Weapons without an independent turret resume after movement rather than gaining moving fire.
Native aiming, deployment, ammunition, reloading and aircraft flight rules still apply.
Friendly force-fire and ground-fire orders are not preserved by this movement rule.
Turret shots only inherit a changed target from the chassis when firing actually transfers
the victim, such as a destroyed GLA structure turning into a hole.

The local **Auto attack in weapon range** option shortens autonomous target checks to three
simulation frames. Turrets retain their aim through movement and immediately leave an old
firing state when the player changes targets. See [automatic attack](contraZH-Options.md#automatic-attack-in-weapon-range).

### Attack cursor

Both Normal and Smart attack retain the original four-arrow SCCAttack aiming cursor.
Ctrl force attack uses the same four broad arrows with shallow rectangular notches
at their outer edges, for both ground and object targets. Each native frame changes
eight red pixels to black. The original outline, silhouette, center, palette,
transparency, animation and Windows hotspot remain intact. The first frame occupies
20x20 pixels on the 32x32 canvas. The local Mouse INI defines
the two appearances independently. Aiming and command behavior are unchanged;
no separate ground preview follows the cursor.

Confirming either attack mode or Ctrl force attack shows a red copy of the stock
rotating movement marker, including commands from immobile attackers. Ground force
attack uses the commanded location; force attack on an object uses that visible
object's position. Missing or hidden object targets do not create a marker.
The stock geometry and materials retain the movement marker's appearance. Its stable
pose rotates from elapsed render time, independently of simulation frames. Repeated
orders retain the rotation phase and refresh the disappearance timer. Only the latest
ground confirmation remains visible. After the last order it fades smoothly and expires
at 1.5 seconds. Rotation decelerates from 14 to 1 radians per second; opacity fades smoothly during the final 0.8 seconds. A new gesture after expiry starts a fresh rotation. The rendering path
supports 60 Hz and higher without changing simulation speed.

Visible enemy buildings that the selection can attack glow red under the A cursor and
flash red after confirmation. This highlights the target without replacing the selection.
Friendly, dead, shrouded and unattackable buildings do not receive this highlight.

The stock model's depth testing lets aircraft, vehicles and buildings occlude the
confirmation marker. Its position follows terrain, bridge decks and water surfaces.
Expiry and map reset remove it. The local package provides SCMovHint0 and SCAtkHint0
with emissive green RGB 0,182,0 and red RGB 182,0,0. Removing ambient, diffuse and specular
contributions prevents map lighting from changing these colors relative to Shift flags.
The green value matches the movement-marker foreground in the supplied screenshot.
G uses a white pixel-art shield cursor with a black outline at the native attack cursor scale. The shield remains visible over terrain while G is held and during manual Guard targeting. Releasing G restores the normal contextual cursor; other commands and menus clear the held preview. Pressing G shows the selected unit's guard radius around the ordered point. A thin white glowing ring marks the full radius. A smaller shield at the center identifies the order. After a Guard order, the ring and shield fade together with the ground marker. Reissuing Guard restarts the fade at the new point. The manual Guard command previews the same radius while aiming. Keyboard G quick-casts at the pointer in every cast mode; using the command button retains manual targeting. Markers keep their rotation across repeated clicks, last 1.5 seconds and fade with decelerating rotation. Their terrain clearance, scene depth and menu hiding are shared. Artillery keeps the native configured impact decal for mouse and hotkey targeting; normal, quick and indicator dispatch all create red confirmation feedback.

Capture uses a pointed yellow pennant on the native 32x32 cursor grid. It appears during manual targeting and while the successful C hotkey is held. A confirmed capture places a yellow flag at the pointer. It uses the normal movement marker size and fades on the same 1.5-second timer. Quick-cast, building clicks and nearby-ground targeting share this feedback. Lotus capture uses the flag without changing her other hacking cursors. Automatic combat does not interrupt an active building-capture approach.

Attack move suppresses the button's old RadiusCursor decal while choosing a destination.
The local asset package is required; no command-message field changes are needed.
Attack move still waits for a confirming click with quick cast enabled when smart attack
move or a button decal is configured. Other commands retain their selected cast mode.
This feedback is client-only and does not change attack targeting or movement.

### Cancel with Space

Press Space during a match to stop the selected units and clear their pending Shift
orders. It also cancels an armed A/reverse-move cursor, targeting a special ability,
a quick cast waiting for recharge and a building-placement preview. Units remain
selected. This uses the native Stop command; it does not delete existing structures
or cancel a building's production queue.

Space acts on key down, ignores repeat events and also works while Shift is held.
It takes precedence over the old Space camera binding in active gameplay. Chat,
focused text fields, menus, paused games and observers keep their normal input.
Ctrl/Alt combinations are unaffected. Existing Stop bindings remain available and
also cancel the pending targeting/placement mode.

### Local mouse and keyboard controls

Mouse button transitions remain queued through slow frames and input bursts. Each consumed release removes only its own click. Selection after a command or held movement is preserved even when several gestures arrive in one frame. Context orders resolve against the selected units at that point in the input sequence. Input reset clears stale button state; a release without a matching press cannot create a selection.

With `SmartAttackMove = Yes` and the standard `UseAlternateMouse = No` setting, LMB selects units and issues context commands. Dragging LMB selects an area. A stationary 450 ms hold on empty ground starts repeated movement; dragging before that threshold keeps box selection. A normal click has no added timer delay. An armed attack starts on press. Repeated orders update at most once every 120 ms when the pointer moves at least three world units; a stationary pointer does not restart the same order.

Press A during held movement to switch that gesture to attack. `AttackQuickCast = Yes` in Options.ini, or **Quick attack at cursor** in Game Options, lets A issue an attack at the cursor without another click. Holding A updates its destination. Shift+A appends one attack to the queue. With quick attack off, A arms targeting for the next left press.

Command hotkeys and push buttons fire on press, not release. Pending targeted commands and direct attack, repair, enter and resume-construction clicks dispatch on the left-button down event. A context rally confirms on release after a short click; a drag selects an area. The matching release is consumed to avoid a second order. Keyboard repeats do not duplicate purchases or abilities. Alt can stay held while issuing command hotkeys; a visible command hotkey takes priority over an Alt binding using the same letter. Ctrl bindings remain separate. Construction placement retains its anchor-and-release gesture so buildings can still be rotated.

Releasing the mouse over the interface ends the gesture. Another ability, Stop, selection changes, a menu, pause or loss of focus cancels repeated orders. Right-click cancels targeting or clears selection. Right-drag moves the camera without clearing selection. Camera edge scrolling remains available. In local mode a ground double-click follows the ordinary click action and does not issue Guard; double-clicking a unit still selects its type.

### Local icon cards

With `SmartAttackMove = Yes`, hovering the same command, ability, portrait, passenger, upgrade or resource display for 1 second opens its description. Changing the item or its focused object restarts the delay; leaving it hides the card. The rendered HUD checks the hovered window each frame, so a stationary pointer needs no additional mouse event. Introductory military subtitles do not suppress these compact cards. Periodic refresh only updates an already visible card. Native cursor tooltips and queued-action hints also wait 1 second.

Compact cards use an opaque USA-blue, China-brown or GLA-olive surface selected by the current HUD scheme, with a thin neutral frame. A proportionally scaled portrait fits a 72 by 58 UI-unit header box. Trebuchet bold titles sit beside it; price and build/research time appear under the title. Cost uses the same upright dollar font and baseline as its value; time uses a stopwatch. Both header values are enlarged: price is green and production/research time pale blue. Arial body text and values have no shadow. Cards stay 326 UI units wide at each scale. Native font measurements determine line wrapping and keep content inside the viewport.

The footer shows health, damage, movement speed, attack interval and range in that order, with up to five equally spaced cells. Power, science points and passenger capacity use a supplementary row when needed; unavailable values and empty rows are omitted. Close icon/value pairs share their vertical center and warm pale color. Antialiased 68-pixel glyphs render at 16 UI units: a filled heart, sword, running silhouette, swinging sword, compact crosshair and stopwatch. Long descriptions are shortened only when required to stay inside the viewport. Redundant resource labels, repeated hotkey suffixes, empty paragraphs and repeated power requirements are removed; prerequisites remain.

Values come from loaded templates. Combat stats require a damaging weapon that can affect enemies. Hazard cleanup, disarming, healing, deployment and self-only utility weapons do not expose damage, reload or range. Occupancy comes from the actual transport, tunnel or garrison module; add-on and drone containers do not count as passenger seats. Unit cards show base health, the first direct damaging weapon's per-shot damage, reload, range and normal movement speed. Purchase cards add the player's current price and production time, including power penalties. Power output and general-promotion costs retain their signed values and point costs. Upgrade cards keep their descriptions after research. General-promotion cards use the science name and description for the displayed tier, including locked and learned entries. Unlearned entries show their point cost. The promotion panel permits only its own tooltip anchors; gameplay overlays and underlying HUD cards remain hidden. Closing the panel immediately suppresses its card. Hover ownership and tier changes reset the delay.

Special-power cooldowns above the one-frame command lockout appear in the footer; positive costs appear in the header. Mine-drop damage comes from its normal or high-explosive weapon template. Remote-charge damage and placement duration come from the selected unit's ability and bomb modules. Its description states that one charge is allowed at a time and there is no cooldown after detonation when the configured cooldown is zero. An English countdown line is removed when the footer already shows it.

These are base weapon values, not predicted damage against a particular target. Armor, live bonuses, alternate weapon sets and aggregate damage from spawned units are not presented as calculated totals. Weapon footers require a combat-capable object and a usable weapon slot. Self-only damage, healing, non-health-damaging status weapons, sub-point helper weapons and synthetic mob-coordinator health are omitted. Supply centers and other noncombat buildings do not inherit attack stats from internal self-destruct weapons. Tooltip reads never sample the logic random number generator.

Unit-selection shortcuts with a native fire-weapon command mirror its reload seconds and radial shading. Death Hand B therefore matches F without requiring the gun to stay selected. The shortcut remains clickable. For multiple guns the earliest ready weapon supplies the countdown; a ready gun clears it. Dead, sold and unfinished units are excluded. This overlay hides in menus and respects the timer display setting.

Money, power and general experience use the same complete layout path as commands. They anchor to their own counter, omit the picture, reset the previous picture and reserve no empty icon space. Card placement is clamped to the screen.

Upper-left key badges retain the compact dark plate with a thin gray-green border and an off-white letter. A 120 by 96 icon uses a 20 by 19 plate for ordinary letters. Mouse bindings may use a wider plate. Keys are shown only for actual bindings. The control-group number and lower-right unit count use the same compact plate and smaller off-white digits.

### Local tooltip and status layers

Card pictures fit their source aspect ratio inside the header. Local cards draw above floating effects, portraits and command panels. Commands, resources, portraits, passengers and upgrade pictures receive frame-based hover checks, including unavailable upgrades; availability continues to control their visual state. This does not make an unavailable upgrade purchasable.

Effect badges are hidden on the right-side portrait and selected-army icon row. Transport/garrison passenger buttons retain their rectangular badges and thin duration strips. The smaller main status row sits directly above money, with circular icons and timers. Effect hover cards appear after one second and use the current faction HUD skin. Ranks keep their native position and scale.

## Power requirements

`Options = REQUIRES_POWER` disables a button when its owner lacks sufficient power. It also applies to units using `PoweredBehavior`, whose movement and weapon penalties replace the normal `POWERED` disable. Buttons without this option keep their current behavior. `REQUIRES_POWER` takes precedence over `IGNORES_UNDERPOWERED`.

`Options = IGNORES_UNDERPOWERED` lets an OCL special power activate when low power is its only disable reason. EMP, hacking, subdual, and other disable reasons still block activation. A power that was ready before the shortage remains usable. An unfinished recharge stays paused until power returns, and using the ability starts a new recharge without crediting the earlier pause again.

```
CommandButton Command_ElectricityNet
  Command = SPECIAL_POWER
  SpecialPower = SuperweaponElectricityNet
  Options = IGNORES_UNDERPOWERED
End
```

The UI checks `REQUIRES_POWER` for every command type. Object command-button dispatch and special-power dispatch also check it during execution. Other command types still need execution-path validation before this option can be treated as a general simulation-side restriction.

## New CommandButton Commands

### HOLD_FIRE

Suppresses **automatic target acquisition only**; explicit attack orders still fire. Covers the
unit, its addons and sub-turrets, and contained infantry.

```
CommandButton Command_HoldFire
  Command       = HOLD_FIRE
  Options       = CHECK_LIKE     ; required, or the button never renders as toggled on
  TextLabel     = CONTROLBAR:HoldFire
  ButtonImage   = SNHoldFire
  DescriptLabel = CONTROLBAR:TooltipHoldFire
End
```

Per-object parameter:
* `HoldFireAllowsRetaliation = Yes` - (Default. `No` stops the unit returning fire even when attacked.)

Note: garrisoned buildings cannot hold fire (most have no AI module). Infantry inside a *unit* are
covered.

### TOGGLE_FIRE_WEAPON

Like `FIRE_WEAPON`, but a second click stops it.

```
CommandButton Slth_Command_JammerStationActivate_HumanPlayer
  Command          = TOGGLE_FIRE_WEAPON
  Options          = CHECK_LIKE     ; required, or the button never renders as toggled on
  WeaponSlot       = SECONDARY
  MaxShotsToFire   = 60
  TextLabel        = CONTROLBAR:GLAJamm
  ButtonImage      = SUJPulse
  ButtonBorderType = ACTION
  DescriptLabel    = CONTROLBAR:ToolTipGLAFireJamm
End
```

Notes:
* The button reflects the unit's real state, switching off once `MaxShotsToFire` is spent.
* Stopping ends only the firing; a move order survives.
* Stays clickable while reloading between shots.
* In a mixed selection, if any unit is firing, the click stops all.

### AUTO_FILL

Selects nearby infantry and orders them into the selected container.

With the local `SmartAttackMove` prototype, the transport stops for recruited infantry and waits for boarding before executing the next Shift order. Recruited infantry abandon their previous queued orders. Multiple transports reserve separate passengers. Canceled or failed boarding releases the wait; an ordinary movement command overrides it.

```
CommandButton Command_AutoFill
  Command       = AUTO_FILL
  Options       = OK_FOR_MULTI_SELECT
  TextLabel     = CONTROLBAR:AutoFill
  ButtonImage   = SNAutoFill
  DescriptLabel = CONTROLBAR:TooltipAutoFill
End
```

Takes uncontained infantry not already in the group, nearest first. They break off whatever they are
doing.

### EVACUATE_TO_WORK

Evacuates like `EVACUATE`, then sends the supply gatherers among the passengers back to gathering.

```
CommandButton Command_BackToWork
  Command       = EVACUATE_TO_WORK
  Options       = OK_FOR_MULTI_SELECT
  TextLabel     = CONTROLBAR:BackToWork
  ButtonImage   = SNBackToWork
  DescriptLabel = CONTROLBAR:TooltipBackToWork
End
```

Notes:
* Applies to passengers with a `WorkerAIUpdate` or `SupplyTruckAIUpdate`; other passengers exit and idle.
* A gatherer returns to the dock the player last assigned it, else the nearest warehouse.
* A gatherer carrying boxes delivers them to a supply center first.
* Greyed out under the same conditions as `EVACUATE`.

### TOGGLE_DEPLOY
New command for deploying artillery, replacing the old trick of pointing a `FIRE_WEAPON` button at a dummy
weapon slot. That worked, but it went through the weapon lock and brought its bugs with it.

```
CommandButton Command_Deploy
  Command           = TOGGLE_DEPLOY
  Options           = OK_FOR_MULTI_SELECT
  ButtonImage       = SNNukeCannonDeploy
  ButtonBorderType  = ACTION
  TextLabel         = CONTROLBAR:ToolTipDeploy
  UnitSpecificSound = NukeCannonVoiceDeploy
End
```

`TOGGLE_DEPLOY` needs no `WeaponSlot`. It flips the object between deployed and packed, and the button shows
as toggled on while deployed. It works on any object with a `DeployStyleAIUpdate`; on anything else the
button is unavailable.

Manual deploy holds the unit stationary until another order. An in-range attack fires from the deployed
position; an attack that requires movement packs the unit first, approaches, then deploys to fire.
Pressing deploy again cancels the current attack, centers the turret, and packs the unit. It stays packed
until another order or another press of the deploy button, even with enemies nearby.
Automatic deploying when a target comes into range is unchanged outside the manual packed stance.

Selecting a mixed group and pressing the button moves the whole group to one stance rather than flipping each
unit separately, so a second press does not undo half of them.

### Queue reorder

Off by default; enable with `QueueReorder = Yes` in the `GameData` block of GameData.ini.

* Ctrl+click a queue cameo moves it one place earlier. The displaced entry restarts its build time;
finished units of a batch stay finished.
* No effect on the first entry or a finished unit waiting to exit.
* Plain click still cancels; Shift+click still cancels all of that type.

## New CommandButton Options

### SKIP_CLEAR_PATH_CHECK

For `SPECIAL_POWER_CONSTRUCT` and `SPECIAL_POWER_CONSTRUCT_FROM_SHORTCUT` on a unit. The placement
cursor normally turns red where the unit cannot path to, so a unit on an island cannot use the
command at all. Structures never had that check. With the option the unit skips it too; every other
placement rule still applies.

```
CommandButton Command_Dig
  Command       = SPECIAL_POWER_CONSTRUCT
  Options       = NEED_SPECIAL_POWER_SCIENCE SKIP_CLEAR_PATH_CHECK
  SpecialPower  = SpecialPowerDig
  Object        = GLASneakAttackTunnelNetwork
  TextLabel     = CONTROLBAR:Dig
  ButtonImage   = SUDig
  ButtonBorderType = ACTION
  DescriptLabel = CONTROLBAR:ToolTipGLADig
End
```

A unit power that places its object through an `Attack` nugget and the weapon's `FireOCL` now
spawns that object at the placed spot and rotation. See
[Attack nugget: placed shots](contraZH-Object-Creation-List.md#attack-nugget-placed-shots).

## REVERSE_MOVE hotkey

Caps Lock arms upstream's `REVERSE_MOVE` order for any selection, without the button. See
[Reverse move hotkey](contraZH-Options.md#reverse-move-hotkey).

## Structure Multi-Select

Structures of one type can be selected together.

* The select-matching key (E by default) picks same-type structures on screen, or map-wide with Alt.
* Shift+click and Shift+double click add a same-type structure.
* Shift plus a team number (0 to 9) adds that team if it holds only that structure type.
* Mixing with units or other structure types still replaces the selection.

The bar shows shared commands. Build and upgrade commands every producer has are enabled even without
`OK_FOR_MULTI_SELECT`. The queue shows the nine entries closest to finishing.

* Click a unit or upgrade: queue it on the producer that finishes first.
* Shift+click a unit: queue five, spread across producers, stopping at money or unit limits.
* Shift+click an upgrade: queue it on the five fastest producers.
* Shift+click a queue entry: cancel that type everywhere.

## Local Alt information

With `SmartAttackMove = Yes`, holding Alt shows attack radii for all selected armed objects. It no longer enables legacy waypoints or Alt smart-garrison. Shift appends actions. A visible command hotkey takes priority over an Alt shortcut using the same letter; other Alt shortcuts keep their bindings. See [Selected-unit effects and action queue](contraZH-Unit-Status.md#alt-information).

## Local capture coordination

With the local prototype, ground Hijackers and flying Sky Raiders share one capture coordinator.
A near enemy vehicles assigns each thief a separate eligible vehicle within 180 world units of
the requested area. Native capture eligibility and detection rules still apply. Repeated A at
the same area keeps existing assignments and approach paths. A new direct capture target takes
priority. Flying thieves descend near their assigned vehicle and trigger capture on contact;
they cannot board an enemy tank as ordinary passengers.

A lost hijacker releases its reservation; a lost vehicle causes reassignment. Spare thieves
wait for an eligible vehicle to become free. A ground thief that stops behind a vehicle
attempts a side approach before retrying its target. Stop or an ordinary replacement order cancels
the assignment. Active assignments persist through save/load. Captured vehicles still obey
normal collision and movement rules.

### Workers and tunnels

With standard mouse controls, a left click on a damaged allied tunnel repairs it. A short
right click orders selected GLA workers to enter it, including when it is damaged. Other unit
types in a mixed selection receive no entry order. Right-drag remains camera movement;
canceling an armed command takes priority over entering a tunnel.


Replacement player commands clear the previous path retry delay. Direct-fire vehicles use their pristine muzzle height for terrain line-of-fire checks, allowing the existing approach path to find a clear position on traversable slopes. Weapon ranges, impassable terrain, arcing weapons and ignore-line-of-sight weapons retain their rules.

### Area ability targeting from hotkeys

Area abilities retain an aiming phase when activated through a command button or a hotkey,
even with quick cast selected. Their native impact decal appears at the cursor and their
known casting or firing range appears around the caster. Offensive actions use the red
attack cursor and a red rotating confirmation marker after the target click. Cancel removes
the aiming displays. Quick attack with A retains its separate setting.


## Local capture shortcut

C on a selected infantry-capture or Lotus-capture command captures a valid building under the pointer or finds the nearest eligible visible building to the terrain point under the pointer. On open ground, group members reserve separate targets. An explicit building click directs eligible infantry or Lotus to that building, including when they are already approaching another capture. Validation uses the native command and special-power rules. Clicking the capture button instead arms manual targeting: a building click selects that building, and empty ground selects the nearest eligible building to that point. If the shortcut finds no eligible target, normal targeting remains available. Once a capture order is issued, the pointer immediately returns to its normal context, even while C is held.

## Local rally routes and air guard

* R appears in mixed selections with an active anti-air weapon. Air-only Guard affects only eligible defenders and preserves the other units' orders. Shift+R uses the same filtering.
* Context rally placement confirms on release after a short click and remains unchanged during drag selection. A producer can point at a friendly tunnel, Internet Center or another native container. Spawned units enter if the native eligibility and capacity checks pass; otherwise they stop nearby.
* The Assault Scrap Factory has an outgoing rally point. Vehicles reserve separate native scrap crates and continue after their applicable upgrades. Aircraft and vehicles that cannot use scrap continue to the outgoing point.
* Alt+V on the Evacuate button toggles AUTO EXIT. Normal V evacuates manually. Automatic exit keeps an existing evacuation order and uses the same exit path as a manual command. Exiting units follow that tunnel's rally. Removing the last auto-exit tunnel preserves the remaining network. Automatic routes stop on invalid targets or routing loops. A new player order takes control immediately.
* Stop, including the existing Space shortcut, clears a selected building's rally. Each preview meets the visible base of the gate on its exit axis, continues out past the selection outline, then heads to the destination. Flags behind the building take the shorter way around the visible foundation, with rounded turns and a four-world-unit gap along the sides. Ground flags placed within that margin are displayed on its edge. Each producer has a separate white glowing line. The marker base follows the surface at the destination. Rally lines have no direction arrows. Traffic does not reshape the preview.
* Ground units choose a reachable tunnel side and spread entry points along it according to their approach. Moving traffic does not remove a side from consideration; actual movement still obeys collision and capacity limits. Boarding completes at contact without braking at the doorway. Production routing hands off to entry as soon as the unit clears its factory exit. Other containers keep their native entrances.
* Object-linked rally destinations and in-progress routing survive save/load. The local snapshot versions are Object 12 and AIUpdate 16; older executables cannot load these new saves.
