# HaxMechanical · Docking Collars

Choose a compact cargo connection or give the crew a wider passage.

**This item includes four docks and two telescoping passages with moving heads. Powered hatch movement, telescoping travel and their controls require the separate HaxMechanical plugin. The hatches do not seal atmosphere.**

## Install with Pulsar

1. Subscribe to the [HaxMechanical blocks on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859905832). Wait for Steam to finish downloading them.
2. Enable **HaxMechanical** in Pulsar Modern once [the catalog submission](https://github.com/StarCpt/PluginHub-SE2/pull/65) is merged. Until then the Workshop download supplies the blocks alone. Developers can use the local build instructions in the README.
3. Launch through Pulsar and activate the Workshop item under **Edit Settings → Mods** on a copy of your world. Leave any local copy of the same block project disabled. Pulsar supplies the plugin code, so leave off the `-plugins:` argument.

If the plugin reports missing or incomplete blocks, check that Steam finished updating and the item is active in this world, then reload. No placed block is required for this check.

## Install the block content

1. Enable HaxMechanical for a new single-player Creative world or a copy of an existing save. This preview targets Space Engineers 2 **4.1.1.97** on Windows. The other Hax mods are optional.
2. Open **G** and search for **Hax Docking**. Open G → Movement → Parking. Choose Hax Docking and cycle variants with Ctrl+Shift+mouse wheel. Start with two fixed docks and check alignment before locking.

- Fit a compact dock to a standard 1.5 m connector or another compact dock.
- Pair two walk-through docks for a 2.30 m opening. Choose fixed or telescoping hardware for either size.
- Route conveyors through the four side ports. The native lock links cargo inventories independently of hatch position.

## Use the companion plugin

Close the last two metres between a ship and a berth with the companion plugin. Set the travel limits, stop the drive, then operate the iris from the rim.

**Before you run it** — A plugin runs code with access to your computer. Only use a build you trust. The Workshop download contains no plugin DLL. Enable the plugin for these controls.

1. Build and power both ends. Choose the same family on each end or use a standard connector on the compact side. Leave room for the moving sleeves.
2. Aim at the rim and press **K**. In **Grid → Control Panel**, choose a telescoping dock to adjust velocity, limits and target position. For group travel select only telescoping docks.
3. Stop the drive before operating the hatch. Press **F** at the rim to operate it or at a side port to access inventory.

## Use the moving end as a lift

Point a telescoping dock or a telescoping passage down from the ship. Keep the entire shaft and landing clear. Extend first, stop, then close the iris while the opening is empty. Stand on the inside face and retract slowly. For a first test, use 0.25 m/s in gravity with the jetpack off. Step onto a fixed floor before opening the iris. Check overhead clearance yourself. The drive cannot guarantee protection against crushing.

Inside a telescoping dock, face the three-button panel. Press **F** on the middle door symbol to toggle the iris. The arrow toward the ship retracts the dock. The opposite arrow extends it.

The telescoping dock carries its round iris just behind the yellow mating face. Both rectangular passages have a four-leaf iris flush with the moving frame. Paint the passage head to match the hull. Press **F** at the rim or on the closed leaves. The passage requires a working powered base. Its native piston controls travel. The iris has separate controls on the head. These doors do not provide a pressure seal.

## Limits and troubleshooting

The plugin stores hatch and travel state in the world. Keep it enabled when reopening an extended or locked dock. A partially occupied cell can prevent movement. Test clearance and transfer in a copy of your world before relying on a berth.

- **Missing block** — Check the world’s active mods, restart SE2 after the download, then search for **Hax Docking**.
- **Block visible, extra controls missing** — Check how you launched SE2 and whether the plugin was built for your game version. A normal Workshop launch supplies the content alone.
- **Reporting an issue** — Include the game build, mod version or update date, whether you used the plugin, the steps you took and what happened. Remove identifying details from screenshots and logs.

## Update or remove

Keep a separate backup before changing mods. Unlock, open and fully retract the docks before removing the plugin. Remove the custom blocks on a copy of your save while the content is still enabled. Save, exit and reopen that copy with the mod disabled. Check the grid before unsubscribing. To disable the local plugin, quit the game and start normally through Steam without the plugin launch option.


## Small telescoping connector

Choose the compact telescoping dock in **HaxMechanical Docks** and press **R**. Mount the 0.5 m block by its back or four side ports. Extend the yellow face up to 3 m and stop. Lock it to a matching 0.5 m connector for cargo transfer. Choose **Terrain** or **Auto-lock** for landing on rock. A connector takes priority and only a connector carries cargo. Aim at the small face at any extension and use **F** for inventory or **K** for the Control Panel.

### Reading the lights and pulling a ship

The rim and housing use SE2's standard connector lights. Idle is dark, ready to align is cyan, alignment flashes amber, ready to lock is white, and connected is green. A disabled connector shows red. Loss of power gives a dim red pulse. Terrain uses the same white and green lights for ready and anchored.

Use **Retract** while locked to pull toward a station or rock. Both ships move if both are free. Use **Extend** to push away. Locked travel is limited to 1 m/s and stops under excessive resistance. If you disconnect, travel releases any remaining magnetic attraction.
