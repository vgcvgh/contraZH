# Merser changes for Contra maintainers

Start with the [behavior catalogue](BEHAVIORS.md) to look up one change by what a player sees. Each entry links to its implementation. The table below also links a one-commit diff for every topic.

## Ready for separate review on current main

- [Remember the LAN host camera height](https://github.com/triatomic/contraZH/pull/340). The host can type 700, leave the room and retain both the height and checkbox state on the next launch.
- [Keep turret rotation smooth at a frame boundary](https://github.com/triatomic/contraZH/pull/341). The renderer keeps the last yaw and pitch sample when it finishes a logic tick.

Both ports were compiled as individual Zero Hour translation units using MSVC x86 Release and the D3D9 configuration at upstream revision 8688cad. The full current game and a multiplayer session were not run for these two ports. Their descriptions include in-game reproduction steps.

## How to take one change

Each topic branch has a single commit whose parent is the [original engine baseline](https://github.com/triatomic/contraZH/commit/40992ac649c304cf9e6112accd48824b37ce18cb). This makes its diff readable without including earlier topics. Topics touching shared interfaces may need companion changes. The two pull requests above use the newer upstream base and can be evaluated independently.

For example, fetch the turret port and cherry-pick it on your review branch.

~~~sh
git fetch https://github.com/vgcvgh/contraZH.git refs/heads/merser/turret-render-sample
git cherry-pick FETCH_HEAD
~~~

For a historical topic, use a fresh branch at its baseline to inspect it. To port it to a newer main, compare the affected functions against current upstream and carry over the required interfaces in the third column. For the complete source, check out the contributions branch. The engine sources in that branch reconstruct the released Merser v152 source tree exactly after normalization of line endings.

## Source topics

| Topic | One-commit diff | Related code or prerequisite |
| --- | --- | --- |
| Persist gameplay and interface preferences | [options](https://github.com/vgcvgh/contraZH/commit/ef5c4e4340869e7d944d16f21f468f3b25e3637c) | Option consumers and their existing defaults. |
| Remember the host camera height across LAN lobbies | [lobby](https://github.com/vgcvgh/contraZH/commit/e262163a988c0e655d23f463461f3a96a91e360c) | Self-contained upstream port in #340. Historical preference code uses the existing LAN preference store. |
| Resolve attack orders, weapon range and explicit targets | [orders](https://github.com/vgcvgh/contraZH/commit/ec0253eac825dc7d28a17c0bfebc7c044dd46b32) | Input translation, player-order dispatch and weapon state. Review passenger and guard interactions in mixed groups. |
| Acquire legal targets for firing passengers and transports | [passengers](https://github.com/vgcvgh/contraZH/commit/3ff63e978d42d2c34b7fb0a92d28ea20670cdd4c) | Order precedence, weapon eligibility and Stop state. Includes transport-specific call sites. |
| Preserve explicit capture targets and hijacker reservations | [capture](https://github.com/vgcvgh/contraZH/commit/59a3af8049dfc6d2975cc3c7094b5ecd8d6a6a47) | Context input, object ownership and player-order dispatch. |
| Preview guard range and fade command feedback | [guard](https://github.com/vgcvgh/contraZH/commit/178806ad2f14824652384b1e810b8dbfdd2bb398) | Input targeting, projected range rendering and HUD feedback. |
| Keep GLA supply crews assigned until manually redirected | [crews](https://github.com/vgcvgh/contraZH/commit/8338f03f919b1acaa5f216648d69eeec29a42ea2) | Resource gathering, mobile production exits and manual-order dispatch. |
| Continue exit orders and handle production state | [production](https://github.com/vgcvgh/contraZH/commit/50bc4a0039d40253aa967add3c1ade4a01815bf3) | Producer queues, exits and rally orders. |
| Use shared tunnel evacuation and boarding orders | [tunnels](https://github.com/vgcvgh/contraZH/commit/8642a12407c8407fb70290c9b58b7e2c50ad55ee) | Production exits, rally targets and containment state. |
| Draw rally paths from producer footprints to destinations | [rally](https://github.com/vgcvgh/contraZH/commit/b6197eb99fbd5b80ddeac13ce43d9aed849fdaa7) | Selection foundations, order dispatch and terrain rendering. |
| Improve construction placement and builder approaches | [construction](https://github.com/vgcvgh/contraZH/commit/a014e2c1e1eb34ab9d35e0f46fb93ed127c4d7e6) | Builder AI, occupancy queries and preview rendering. |
| Distinguish selection gestures and queued commands | [input](https://github.com/vgcvgh/contraZH/commit/df3c7fa8c55a72dbbb13cdf00b1ad68aa0412193) | Message definitions, command dispatch and per-player settings. |
| Show selected armies and control groups in the command bar | [army](https://github.com/vgcvgh/contraZH/commit/8dba61dbc579cb2c388ac0cf682d0a507b603ee3) | Selection input, queue UI and HUD layout. |
| Show production per producer and cancel individual orders | [queues](https://github.com/vgcvgh/contraZH/commit/de869ba096acf26b3aa616e344b63daa7a5c2ac7) | Producer state, army selection, HUD layout and queue cancellation dispatch. |
| Render contextual command and object tooltips | [tooltips](https://github.com/vgcvgh/contraZH/commit/1c7ed1e8fc5ecdb446480c2874fcdec483d722cf) | Control bar, text rendering and stat icon mappings. |
| Show readable minimap unit and neutral structure markers | [radar](https://github.com/vgcvgh/contraZH/commit/2e196b6cbf1d4f830f1eff7a279ef37892c6384c) | Mapped images and minimap art for icon mode. |
| Interpolate drawn turret angles between simulation updates | [turrets](https://github.com/vgcvgh/contraZH/commit/f5d9a517f910d7bf6ebfd3aad9d075ead5243858) | Renderer and weapon AI changes are distinct. Standalone endpoint fix in #341. |
| Fit selection outlines and health indicators to objects | [selection](https://github.com/vgcvgh/contraZH/commit/d83916905f07d4bd1372f011381403b418605c27) | Drawable state, W3D draw module and footprint shader. |
| Track active effects, including units inside transports | [buffs](https://github.com/vgcvgh/contraZH/commit/d69cdaff1a407dbda64333a0f0706722aef3a251) | Simulation modules, containment queries and unit-status presentation. |
| Display unit status, activity and ability cooldowns | [hud](https://github.com/vgcvgh/contraZH/commit/55f0208578a5c00c7186337744b017bf8038c1ca) | Shared rendering, activity and command-bar interfaces. |
| Integrate command and status changes with game objects | [simulation](https://github.com/vgcvgh/contraZH/commit/c221739ab4afce3c6d8e8fbb442dffeb2effef40) | Shared state and dispatch used by several gameplay topics. |
| Extend local game inspection commands and fixtures | [tools](https://github.com/vgcvgh/contraZH/commit/5f61a49c720d5a082e6003ef85c389af9e429688) | Optional local game inspection commands. See the existing game MCP build option. |
| Register engine sources and document combined behavior | [integration](https://github.com/vgcvgh/contraZH/commit/6ddcbc0a981aaa51235b21f5360da47caa93afdd) | Build registrations and cross-topic documentation. |
| Stage, verify and roll back launcher updates | [launcher-sync](https://github.com/vgcvgh/contraZH/commit/aec065f747b25a11ec1aea695143405e375a4435) | Base file transactions, installer and channel interfaces. |
| Select and validate the versioned Generals Online package | [online-package](https://github.com/vgcvgh/contraZH/commit/20947299d08f64cd712966f573aca1d05b16df0b) | Used by the launcher channel code. The upstream GPK is supplied externally. |
| Select Dev and Merser sources and reapply local overrides | [channels](https://github.com/vgcvgh/contraZH/commit/2e354c34645a5014b749150dd162bbe62c5ecbe7) | Launcher sync and the numeric online package selector. |
| Integrate the updater, installer UI and launcher probes | [launcher-ui](https://github.com/vgcvgh/contraZH/commit/96cc6bea383366762fda647a4d1781dd35e623ed) | Launcher sync, channels, Mono.Cecil and a developer-supplied original launcher. |
| Review gameplay rules, command sets and control-bar data edits | [config](https://github.com/vgcvgh/contraZH/commit/68c496bf66b920891f033a051186bea09f086f5b) | Matching Contra data archives. Individual before/after hunks can be reviewed and ported by path. |
| Supply selection, command and status artwork and attribution | [art](https://github.com/vgcvgh/contraZH/commit/351a957cf98fffa17063226f4d12fc304bb22e5f) | Mapped images in config. Lucide attribution accompanies the stat glyphs. |
| Supply authored minimap tiles and regenerate the runtime atlas | [minimap-art](https://github.com/vgcvgh/contraZH/commit/5d86db20416aac466de18c3a26e0df7f4c4f1a0f) | Radar mappings, Pillow and three stock fallback portraits. |
| Enlarge the Pro HUD by 25 percent and align faction layouts | [pro-panel](https://github.com/vgcvgh/contraZH/commit/2d4549906f3f7fd35b5206e6adf23da944a6b572) | Config includes the main controlbar.wnd edits. Army/queues supplies input and rendering. |
| Supply the original GLA worker, stash, RPG and rebel sprites | [supply-icons](https://github.com/vgcvgh/contraZH/commit/088273c368534ad36651e9c4e9fa7864eb42c3fd) | Radar and mapped-image names in config. |

## Reviewing the data and launcher

The [data inventory](data/resource-inventory.json) identifies the release resources by archive path and SHA-256. The [data notes](data/README.md) describe how to apply the text changes. The [panel patches](data/control-bar/diffs) show the layout edits for all four HUD skins. The [launcher build instructions](launcher/BUILD-EN.txt) cover compiling against an original launcher and running its fixture tests.

The developer’s Generals Online executable and versioned GPK are upstream dependencies. Installers, compiled engines, account-specific update folders and original game archives are outside this source series.
