# HaxMechanical

HaxMechanical combines HaxDocking and HaxCollars. The existing [Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3859905832) supplies both sets of blocks. Enable it on the world and enable HaxMechanical in Pulsar. Disable any old standalone test plugins before loading. Back up test worlds before switching.

See the [spin collar guide](collars/README.md) for bearings and transfer gates.

## Landing on terrain

The fixed and telescoping connector docks can also park on solid voxel terrain. Use matching local blocks and plugin builds. Select the dock in the Control Panel and look for **Landing lock**. A standard passage or collar has no landing lock.

* **Connector only** is the default. Existing ships keep their original behavior.
* **Terrain** allows manual locking. Stop extension, close the iris, bring the yellow rim gently against level rock and press **Lock**. A connector in range gets first priority. If it is misaligned, line it up or move clear.
* **Auto-lock** attempts the same operation automatically. The dock can stay at any stopped extension. A terrain landing needs at least three of four rim contacts within 10 cm, relative speed at most 1.5 m/s and angular speed at most 0.25 rad/s.

To send a telescoping connector through a HaxBayDoors bay on the same grid, open the doors fully first. Keep the shaft clear of the frame and retract before closing. Without live door data, occupied bay cells still stop the connector.

**Unlock** releases the dock. Move clear to rearm automatic capture or deliberately press **Lock** again. A terrain lock keeps the iris shut. You can move a telescoping dock while anchored. Terrain does not carry cargo. Armor and station decks require a compatible connector. Connected ships can still transfer cargo with hatches open or closed.

The save records the mode, release inhibit and anchored position. Reloading checks local support before recreating a joint. Removing the supporting terrain releases the foot. Test landing and save recovery on a copy before depending on it.


**Space Engineers 2 · Single-player preview** · [Contribute](CONTRIBUTING.md) · [Report a problem](https://github.com/haxwagon/SE2-HaxMechanical/issues) · [MIT license](LICENSE)

[Player guide](Workshop/PlayerGuide.md) · [Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859905832) · [Release checklist](Workshop/Checklist.md)

[Feature roadmap and in-game acceptance checks](ROADMAP.md)

Compact and walk-through docks come in fixed and telescoping versions. Compact models accept the standard 1.5 m connector. Walk-through models share a separate connector size. The clear bore is 0.96 m for compact and 2.30 m for walk-through.

[SDK project](Mod/HaxMechanical/HaxMechanical.vrgproj) · [Local design gallery](preview.html)

![Compact · retracted](models/Hax-DockStowed.png)

## Telescoping small connector

In **G**, choose **HaxMechanical Docks** and select **Hax Compact Dock (Telescoping)**. Press **R** to switch to **Hax Small Connector (Telescoping)**. The small size fits a 0.5 m cube when retracted. Its four side faces and rear face each carry a small conveyor port. Point the yellow ring toward the mating connector.

Set the speed, travel limits and target in the Control Panel. Extend up to **3 m** (3.5 m overall) and stop before locking. Use a stock 0.5 m connector or another small telescoping connector for inventory transfer. The fixed rear wall stays in place. This size has no hatch or buildable head.

The **Terrain** and **Auto-lock** landing options also work on the small size. A matching connector takes priority over terrain. Ground contact cannot transfer cargo. Aim at the small connector face or a fixed port and press **F** for inventory or **K** for the Control Panel.

### Pulling while locked

Extend, stop and lock. Use **Retract** to pull your ship up to terrain or a station. Between two free ships, both can move. **Extend** pushes the bodies apart. The connector link stays active. The drive caps locked travel at 1 m/s and stops if the joint falls behind or an obstruction blocks travel. If both grids are fixed, release the lock first. A travel command after disconnect cancels residual magnetic attraction.

The rim and housing use SE2's standard connector lights. Idle is dark, ready to align is cyan, alignment flashes amber, ready to lock is white, and connected is green. A disabled connector shows red. Loss of power gives a dim red pulse. Terrain uses the same white and green lights for ready and anchored. Loading an older small connector at its default limit preserves its extension and raises that limit to 3 m. Set the maximum back to 2 m if you need that stop.

| Retracted | Partly extended |
| --- | --- |
| <img src="docs/conveyor-closed.png" width="240" alt="Small connector with yellow mating rim"> | <img src="docs/conveyor-extended.png" width="240" alt="Connector on nested sleeves"> |

The earlier experimental conveyor piston and its separate head have been retired. Use a backup if your save contains either block.

To regenerate, run `blender -b --factory-startup --python-exit-code 1 --python models/conveyor.py -- "<SDK>/GameData" --preview`, then `node tests/conveyor.cjs` and `./Build-Mod.ps1`.

## Telescoping passages

Choose **HaxMechanical · Telescoping Passages** in the G menu. The fly-through frame is 2 m square with a 1 m square opening. The walk-through frame is 2.5 m wide by 3.5 m tall with a 1.5 m by 2.5 m opening. Allow 0.25 m more clearance on every edge when updating an older walk-through build. Back up the world before upgrading. The base and moving head have a 0.5 m mounting rim on all four edges. Each has one port centred on each side wall and one small end port centred on each of the four edges. Both have a 1.5 m barrel, a 0.5 m moving frame and four sleeves for up to 5 m of extension. Use the native piston controls for speed, limits and direction.

Aim at an inside wall panel and press **F** on the upper chevron to extend or the lower chevron to retract. These controls are on both sides of the base and moving head. Each telescoping dock with a hatch has a single horizontal panel. Press **F** on the centre split-door symbol to toggle the iris, on the arrow toward the mating end to extend, or on the arrow toward the ship to retract. Fixed docks have no travel buttons. The passage travel buttons follow the piston’s limits and release its lock when you command motion. Collar controls and transfer doors leave the piston lock and speed alone. Clear the crossing before moving.

Build a cabin on the outer face of the moving head, keeping the centre clear. The passage has its own end iris and accepts building blocks. Use a dock for a connector latch. Power and conveyor continuity use the native mechanical connection. Verify both in a test world before loading the passage.

For rotating habitats mount the stationary end flush and centred on a matching collar ring outlet. Point the moving frame away from the bearing. Use the collar controls to index and open the transfer. Clear the transfer before closing it and starting rotation. Balance the payloads and leave clearance throughout the full stroke and sweep. The collar provides the two transfer gates. The head iris operates independently of the collar gates.

## Use the moving end as a lift

Point a telescoping dock or a telescoping passage down from the ship. Keep the entire shaft and landing clear. Extend first, stop, then close the iris while the opening is empty. Stand on the inside face and retract slowly. For a first test, use 0.25 m/s in gravity with the jetpack off. Step onto a fixed floor before opening the iris. Check overhead clearance yourself. The drive cannot guarantee protection against crushing.

Fixed and telescoping docks carry their iris at the yellow mating face. The center of the blade stack sits 45.5 mm behind the face on compact docks and 44.45 mm behind it on walk-through docks. Both rectangular passages have a four-leaf iris flush with the moving frame. Paint the passage head to match the hull. Press **F** at the rim or on the closed leaves. The passage requires a working powered base. Its native piston controls travel. The iris has separate controls on the head. These doors do not provide a pressure seal.

## Install with Pulsar

1. Subscribe to the [HaxMechanical blocks on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3859905832). Wait for Steam to finish downloading them.
2. Enable **HaxMechanical** in Pulsar Modern once [the catalog submission](https://github.com/StarCpt/PluginHub-SE2/pull/65) is merged. Until then the Workshop download supplies the blocks alone. Developers can use the local build instructions in the README.
3. Launch through Pulsar and activate the Workshop item under **Edit Settings → Mods** on a copy of your world. Leave any local copy of the same block project disabled. Pulsar supplies the plugin code, so leave off the `-plugins:` argument.

If the plugin reports missing or incomplete blocks, check that Steam finished updating and the item is active in this world, then reload. No placed block is required for this check.

## What works

The SDK supplies a native connector, inventory, conveyor and four side access panels on every variant. The yellow mating band moves with the connector head. Aim at a closed shutter from either side to highlight its blades and press **F** to open. Aim at a side port to highlight it and use **F** for inventory. The native lock connects conveyors independently of hatch state. The single-player plugin drives the collision shapes, moving pivot, controls and animation. See the [design](docs/docking.md) and [geometry](docs/collar.md) for the offline controller and design targets.

## Build and test

Use Windows, PowerShell 7, the .NET 9 SDK, Node.js 20 or newer, Steam Space Engineers 2 and its Mod SDK. This project targets game and SDK **4.1.1.97**. No sibling repository is required.

```powershell
./Build-Mod.ps1
./Test.ps1 -Plugin
./Start-Mod.ps1 -WithPlugin -CheckOnly
```

Local launcher builds put the English labels in the startup `Core` definition set. Use these packages with `-projectPaths` at startup. The editable SDK source keeps the `World` set for later loading. Existing custom block names are preserved.

The SDK build stages a copy in `bin/build-<timestamp>/HaxMechanical` and prints its project path. It checks the compiled meshes, nine definitions per block and both caches. The local builder loads Keen's pipeline from the installed Editor. It stages the SDK templates listed in `tools/sdk-inputs.txt` outside the package. Use `-FullSdk` for a complete SDK scan or `-SdkRoot 'D:\SteamLibrary\steamapps\common\Space Engineers 2 - Mod SDK'` for a separate installation. Review `build.log` for material, mesh, triangle and level-of-detail warnings and the collision complexity warnings for the 16 segments around each bore.

Run `./Test.ps1` for the offline checks. The optional `-Plugin` switch builds the local instrument plugin, tests its embedded models and checks references against the game. Supply `-Game2Dir` to select an installed Game2 directory. Add `-Blender` for the rig tests with Blender 5 on PATH.

## Local gameplay test

Extend a powered telescoping dock, stop it partway, then extend fully. Test the outside wall and clear bore separately. During travel and after stopping, both scenes cast a ray across the outer sleeve to check that the physics world can detect it. Look for `Client sleeve contact verified` and `Server sleeve contact verified` in the HaxMechanical log. A missing contact triggers a second check on the next physics step. The dock keeps its collider mounted between operations. Confirm character collision in game as well.

In **G → Movement → Parking**, drag the **Hax Docking** group tile onto one toolbar slot. Select the slot and use **Ctrl+Shift+mouse wheel** to cycle its variants. Individual tiles select a single variant.

Close the game first. Run `./Start-Mod.ps1` for the latest local content build, or `./Start-Mod.ps1 -WithPlugin` to include the prototype. The check-only command above checks local files without launching. Use a disposable creative world. Search the build menu for **Hax** and verify placement, collision, rotation and reload before relying on a block. In-game loading of this separate package is unverified.

Press **Left Alt+C** while aiming at a connector to inspect the conveyor network. The plugin reads the network without transferring items.

**Left Alt+G** cycles the inspection models. Keep Left Alt held and press **Shift+P** to pin a preview, **Shift+O** to toggle playback or **Shift+X** to clear it. The preview has no collision. Game shortcuts can also respond to these keys.

## Placed dock controls

Run with `-WithPlugin` or the Hax launcher. Aim at the stationary rim on either face of a fully built dock. **F** operates the hatch and **K** opens the terminal with default bindings. A ray through the open center can miss the frame.

In **Grid → Control Panel**, select one fully built, powered dock on a grid you own. All four variants use the functional block list. Opening the terminal directly on the rim also exposes **Grid → Docking**.

Select several docks in the Control Panel to use shared controls. Select only telescoping variants to extend or retract them together. Each dock still checks its own locks and limits.

All four variants have **Open**, **Close** and **Stop**. The telescoping pair also have **Extend**, **Retract**, **Reverse**, signed **Velocity**, **Minimum length**, **Maximum length** and **Target position**. Dragging velocity starts movement. Zero stops it. Adjust target position and choose **Move to target** for a specific extension. Try 0.50 m, then reverse and stop partway. Choose **Reset** to restore the default pose.

Aim at the frame of a fully built dock within 12 m and press **Left Alt+Insert**. The small readout shows the selected operation, current travel, signed velocity and percentage open. Keep **Left Alt** held for each control.

| Key | Action | Binding ID |
| --- | --- | --- |
| Insert | Select another dock or hide the readout | `dock` |
| Up / Down | Choose Extend, Retract, Target, Speed, Lower limit, Upper limit, Hatch or Reset | `previous`, `next` |
| Left / Right | Adjust target and limits in 5 cm steps or speed in 0.01 m/s steps | `decrease`, `increase` |
| Enter | Start the selected move, operate the hatch or reset this dock | `apply` |
| Backspace | Stop travel and hatch motion immediately | `stop` |
| E | Open, close or reverse the hatch | `hatch` |

Fixed docks offer Hatch and Reset. Compact and walk-through telescoping docks allow 0–2 m of travel at 0.01–2.00 m/s. At the default 2 m/s the full stroke takes one second in either direction. In the block’s Control Panel, positive velocity extends, negative retracts, and zero stops. Changing a limit past the current extension drives the dock toward the nearest allowed position at the selected speed. Stop or a blockage holds the actual position. Clear the obstruction and command travel again. The motor limits locked travel to 1 m/s. Stop the extension before operating the hatch. Hiding the readout leaves the operation running. Travel can continue in the background while the simulation runs. Reset opens and retracts the dock through the normal obstruction checks. The four-dock limit has been removed.

## Event controllers

Choose **Block Piston Distance** to monitor extension in metres. For a telescoping passage, select the piston base. For a telescoping dock, select the connector itself. The measurement follows actual extension, including a stop partway through travel.

The stock passage piston uses **Min Distance** and **Max Distance**. It corrects its position when powered, attached and unlocked. For telescoping docks, set **Minimum length** and **Maximum length** in the Control Panel. Use **Forward** to extend to the maximum, **Backward** to retract to the minimum, or **Stop** to hold. These actions also work on the toolbar. A cycling hatch prevents travel.

## Save and reload

With the plugin enabled, each complete Hax dock stores its hatch position and direction, extension, active destination, configured setpoint, speed and limits in the world save. Stopped mechanisms stay stopped. Active motion can resume subject to power, ownership, clearance and native locking checks. SE2 retains control of the connection itself. The plugin sets the pivot before link creation and restores collision when the grid registers. Large grids may take several ticks to finish loading their docks.

This prototype uses a versioned suffix on the server entity builder's diagnostic name. It leaves the terminal display name and the component list intact. The record travels with the block and may carry over to blueprint copies. Old saves without a record start open and retracted. Grinding a dock below completion clears its saved pose. Keep the plugin enabled when loading ships saved in an extended or locked state.

**Test in a fresh world or a copy.** Older walk-through blocks used a structural passage and may need replacement. Before relying on an extended lock, test a save and reload on a copy. Check both ends for correct separation, collision, lock state and cargo transfer. The sleeve uses five hollow collision stages and the iris uses moving convex blade hulls. The hatch stays inside the block footprint. Sleeve travel checks occupied 25 cm cells ahead of the dock on the same grid, so even a partly filled cell can stop travel. External objects and characters use physics overlap checks. Before relying on the prototype, test clearance, stop on obstruction, extended capture and inventory access in both hatch states. Hatches do not provide atmospheric sealing.

## Editing

Edit the Blender sources under `models/blocks`. Run the following commands from the repository root to regenerate the SDK geometry and the inspection models.

```powershell
blender -b --factory-startup --python-exit-code 1 --python ./models/inspection.py
blender -b --factory-startup --python-exit-code 1 --python ./models/export.py
```

Run inspection first. The exporter writes 12 assemblies, four separate closed shutters, 78 moving parts and the matching model IDs in `Plugin/Game/DockAssets.cs`. Rebuild the plugin and content together. Use `./Test.ps1 -Blender` to compare the exported assemblies with the collision tracks.

A retracted dock keeps its original housing and inventory ports throughout the hatch cycle. The iris uses individual blades during motion and a separate shutter model when closed. The telescoping sleeves move independently between end stops. Fully extended poses use an assembled model. The first swap to an uncached model may briefly leave the dock invisible while the game loads it.

For flicker testing, temporary models use SE2’s third-person render flag. This removes them from the ray-tracing scene and normal directional shadow cascades, which may change their shadows. The housing keeps its normal flags. The plugin logs housing changes and counts of moving parts under HaxMechanical in the SE2 profile.

Keep project and asset IDs stable. Commit the source assets and their metadata together. Generated SDK references, packages and plugin binaries are ignored. The bundled prototype helper code is covered by [Keen's license](licenses/Keen-prototype.txt).

## Source distribution

This is a development build for Windows. Use a copy of your world. The SDK project supplies the block content. The companion plugin supplies the live behavior. The [contributor guide](CONTRIBUTING.md) explains how to build and test with a local Pulsar source folder. PluginHub and Workshop publication are separate steps.

Original Hax work is available under the [MIT license](LICENSE). Retain the [Keen prototype notice](licenses/Keen-prototype.txt) for the bundled helpers. External dependencies, the game, the SDK and assets referenced from the game keep their own terms.

## Profile files

For custom key bindings use `%APPDATA%/SpaceEngineers2/HaxMechanical/keys.json` or the `HaxMechanical` folder under your custom `-appData` path. Copy any existing bindings from your previous plugin folder. The same folder contains `keys.log` and up to five session logs. Input uses Windows APIs. The catalog lists Windows only until Proton has been tested.


## Control panel groups

Select telescoping docks together to change travel limits and speed. Hatch doors share Open and Close with bay doors and stock doors. A group of Hax hatches and bay doors can also Hold. Collars have separate front and rear gate controls. Each gate still checks alignment and lock. Mixed means the selected blocks have different settings. Choose a value to apply it to the group.
