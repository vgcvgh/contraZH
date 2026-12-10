# Contra data changes

The gameplay and control-bar directories hold reviewable configuration edits from Merser v152. Paths inside each directory are relative to the game's data archive. Review each JSON hunk as a before/after replacement. Keep surrounding lines so the launcher can check that each match is unique. The matching routine is in the launcher source under src/MerserBaseSync.cs. Side-by-side review is useful for the per-faction command sets and the Rules menu.

The resource inventory lists the shipped SHA-256 for each participating file. It distinguishes supplied art, mapped images, edit records and resources to obtain from an existing installation. The standard game, the developer's online package, stock models and converted stock cursors are external inputs. For loose Merser cursor overrides, use the matching data/cursors entries. The control-bar diffs apply to the corresponding existing Contra assets. Inspect the paths and use a scratch copy when porting to a newer data layout.

The optional minimap source directory contains the authored tiles. Supply the three native portrait fallback tiles identified in cells.json as centered 64 × 64 RGBA PNGs. Run assemble.py with Pillow installed to build the color and player-outline atlas. The mapped-image coordinates are supplied under gameplay/files. Runtime selection of icons and building dots is in the radar engine topic.
