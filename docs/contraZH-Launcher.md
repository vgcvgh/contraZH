# Local Dev and Merser launcher

The local launcher can use the synced Dev !010 folder as the base for Merser. At update time it combines the current Dev files with the sealed Merser overlay, verifies the result and installs it transactionally. Players need access to both source folders.

## Automatic updates

New and changed resources are included, and removed Dev resources leave the generated base archive. Contextual patches preserve Merser changes in shared text files. Modified BIG archives inherit the current Dev entries and apply the declared Merser differences. Unchanged results are reused from a verified local cache.

A conflicting edit, a removed patch target, a changing source or a new Dev engine prevents installation. The installed files remain intact. Engine changes need a compatible Merser build because the custom executable cannot be merged as data. The launcher never replaces it with the unmodified Dev executable in Merser mode.

Before installation, merged CommandSet entries are checked against CommandButton definitions, including their INI includes. An unknown button reports its command set and name and preserves the installed version. The Merser overlay corrects six Command Truck upgrade references in the current Dev data.

## Release data

`__ContraUpdater/merser-release.json` enables this mode with `FollowDev`. `Merser/DevOverlay.json` declares the compatible Dev engine hash, exact Merser file overrides, shared text patches and additional archive entries. The policy is covered by the release manifest. `ReleaseTool` enables `FollowDev` when the policy exists.

Keep merge rules current when publishing new Merser changes. Test the combined content and publish the payload before its manifest. The launcher does not write to either shared source. Existing sealed releases without `FollowDev` retain their previous behavior.
