# HaxDocking · Docking Collars

Choose a compact cargo connection or give the crew a wider passage.

**This item includes four connector blocks. Powered hatch movement, telescoping travel and their controls require the separate HaxDocking plugin. The hatches do not seal atmosphere.**

## Install with Pulsar

1. Subscribe to the [HaxDocking blocks on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859905832). Wait for Steam to finish downloading them.
2. Enable **HaxDocking** in Pulsar Modern once [the catalog submission](https://github.com/StarCpt/PluginHub-SE2/pull/65) is merged. Until then the Workshop download supplies the blocks alone. Developers can use the local build instructions in the README.
3. Launch through Pulsar and activate the Workshop item under **Edit Settings → Mods** on a copy of your world. Leave any local copy of the same block project disabled. Pulsar supplies the plugin code, so leave off the `-plugins:` argument.

If the plugin reports missing or incomplete blocks, check that Steam finished updating and the item is active in this world, then reload. No placed block is required for this check.

## Install the block content

1. Enable HaxDocking for a new single-player Creative world or a copy of an existing save. This preview targets Space Engineers 2 **4.1.1.97** on Windows. The other Hax mods are optional.
2. Open **G** and search for **Hax Docking**. Open G → Movement → Parking. Choose Hax Docking and cycle variants with Ctrl+Shift+mouse wheel. Start with two fixed docks and check alignment before locking.

- Fit a compact dock to a standard 1.5 m connector or another compact dock.
- Pair two walk-through docks for a 2.30 m opening. Choose fixed or telescoping hardware for either size.
- Route conveyors through the four side ports. The native lock links cargo inventories independently of hatch position.

## Use the companion plugin

Close the last two metres between a ship and a berth with the companion plugin. Set the travel limits, stop the arm, then operate the iris from the rim.

**Before you run it** — A plugin runs code with access to your computer. Only use a build you trust. The Workshop download contains no plugin DLL. Enable the plugin for these controls.

If you have the source checkout, follow the build steps in the mod README. Close SE2 and launch with `./Start-Mod.ps1 -WithPlugin` from the mod folder in PowerShell 7. Use the local project in a separate test world with the equivalent Workshop copy disabled.

1. Build and power both ends. Choose the same family on each end or use a standard connector on the compact side. Leave room for the moving sleeves.
2. Aim at the rim and press **K**. In **Grid → Control Panel**, choose a telescoping dock to adjust velocity, limits and target position. For group travel select only telescoping docks.
3. Stop the arm before operating the hatch. Press **F** at the rim to operate it or at a side port to access inventory. Unlock before retracting.

## Limits and troubleshooting

The plugin stores hatch and arm state in the world. Keep it enabled when reopening an extended or locked dock. A partially occupied cell can prevent movement. Test clearance and transfer in a copy of your world before relying on a berth.

- **Missing block** — Check the world’s active mods, restart SE2 after the download, then search for **Hax Docking**.
- **Block visible, extra controls missing** — Check how you launched SE2 and whether the plugin was built for your game version. A normal Workshop launch supplies the content alone.
- **Reporting an issue** — Include the game build, mod version or update date, whether you used the plugin, the steps you took and what happened. Remove identifying details from screenshots and logs.

## Update or remove

Keep a separate backup before changing mods. Unlock, open and fully retract the docks before removing the plugin. Remove the custom blocks on a copy of your save while the content is still enabled. Save, exit and reopen that copy with the mod disabled. Check the grid before unsubscribing. To disable the local plugin, quit the game and start normally through Steam without the plugin launch option.
