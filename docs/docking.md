# Hax docking controller

M7 and M8 have a standalone .NET 9 controller and fixture tests. Physical capture, real cargo transfer, a playable collar block and independent-grid airtight passage remain **BLOCKED** pending game verification. No SE2 session, inventory or gas volume is touched by this code.

From the repository root, run the checks with PowerShell.

```powershell
dotnet build native/Hax.Docking.Checks -c Release -m:1 -p:UseSharedCompilation=false
if ($LASTEXITCODE -eq 0) { dotnet run --project native/Hax.Docking.Checks -c Release --no-build }
```

## Walk-through docking

Two large walk-through collars can mate with each other. Set both `Pair.Local` and `Pair.Mate` to `MateKind.Walkthrough` from the actual block definitions. A mixed pair faults, even if a nearby stock connector reports ready. The compact design remains the default local type.

1. Measure both faces with `WalkthroughLayout.Measure` and both floor edges with `WalkthroughLayout.ThresholdAligned`. Check the 20 mm step, lateral and gap limits at both ends of the 1.10 m threshold strip. Set `WalkthroughLockReady` only after confirming the large lock can engage this exact counterpart. The stock connector flag has no authority here.
2. Dispatch `CaptureWalkthrough` only to the large lock. Confirm its actual two-grid constraint through both `Latch.Locked` and `WalkthroughLockVerified`. Loss of the constraint or floor alignment faults the controller and expires cargo. Each transfer must pass the same independent route checks as the compact collar.
3. Prove a continuous, supported deck and a clear standing route through both open hatches. Set `ThresholdClearanceVerified` from measured floor and crossing geometry and `PassageClearanceVerified` from a complete player sweep. The proposed 2.30 m bore leaves about 1.97 m overhead at 0.45 m either side of center. A retracted chamber is 1.10 m long. Test actual equipment, headroom, gravity and safe shelter between moving doors before allowing staged passage. All seal, flow, gas, occupancy and hatch checks below also apply.
4. Verify both hatches shut, clear the passage and prove independent isolation. Dispatch `UnlockWalkthrough` only to the large lock. The optional telescoping actuator blocks lock requests while moving or between detents.

The standalone tests exercise geometry and controller decisions. A physical large-lock actuator, native conveyor link, walkable floor collision, live seal and safe traversal still require game verification.

## Compact collar and standard Connector150

The circular face uses a single centered Connector150 pivot. Both supported mates use the same capture and release operations. A is always a Hax collar. Select B explicitly in `Pair.Mate`. Unknown or smaller ports fail closed. Changing the block or mate kind invalidates the session.

| B side | Mechanical and conveyor service | Hatch and release requirements |
| --- | --- | --- |
| `Connector150` | Native large connector lock. Check route filters and capacity for every item. | Require A closed, B explicitly `Hatch.NotPresent`, `Seal.Absent`. No hatch opening, gas dose or crew passage. Verify local cabin isolation and a clear, empty vestibule for release. No second cabin reading is required. |
| `Collar` | Same single native lock and cargo checks. | Cargo stays available during normal hatch motion and passage. Both hatches must close before separation. Passage requires verified seal and gas readings. |

In the installed build, `ConnectorBlockDetailModelServer` calls `ConnectorComponent.RequestConnect()` and `RequestDisconnect()`. Use these terminal operations for `Capture` and `Unlock`. No custom attraction force, teleport or direct constraint creation is part of this controller. `RequestConnect` resolves its own counterpart. Require a unique matching target and revalidate it immediately before issuing the operation. Set `NativeCanConnect` only after verifying the exact reciprocal target, stock `CanConnectTo`, `IsAllowedCounterpart` and `IsAlignedWellEnoughToConnectWith`. The stock code requires another ConnectorComponent of equal ConnectorSize. It checks both pivots, power and readiness, existing grid connections and alignment. The measured controller limits apply in addition.

The stock calls return void. Confirm reciprocal connected entities and `IsConnected` before reporting a lock. Recheck the actual partner before release. A disabled or damaged connector may separate independently. Invalidate service on the next observation and at the transaction boundary. Live tests still need to establish that all terminal, hotkey and remote disconnect paths obey the collar interlocks during passage. Leave passage disabled until that is proven.

`Status.CanMoveArm` permits a motion request only on a free, idle, closed and disconnected face. The actuator still needs fresh physical limits, sweep clearance and server ownership. Hold it stationary during capture and until actual separation and conveyor disconnection.

## Player clearance between compact collars

On 4.1.1.97, `Characters/System/CharacterPhysics.def` specifies 1.74 m standing height, 1.24 m crouching height and 0.45 m radius. In `Game2.Simulation`, `CharacterPhysicsEntityComponentDefinition` allocates both poses with the same radius. The managed `PhysicsCollidersExtensions.AllocateStandingPencil` in `VRage.Physics` defines a tapered hull with a 0.90 m maximum nominal diameter.

Neither upright pose fits through a 0.96 m circular aperture. Head-first or feet-first travel along the axis in zero gravity would have only **30 mm of nominal radial clearance**. Collision tolerances, equipment, angular error and the player's ability to hold that orientation in flight still need a live test. Never shrink the player collider. Set `Reading.PassageClearanceVerified` only after proving a usable route through both actual openings at the measured pose. If it is false, passage and equalization remain disabled.

The retracted layout leaves approximately 0.69 m between closed irises. A character cannot wait there for a staged transfer. Use the simultaneous `OpenBoth` path only with verified matching atmospheres and clearance. Extension can increase the space between the irises. Require an independent `Reading.ChamberFitsOccupant` check for the complete player envelope, including room to close both hatches safely, before single-sided access. Both clearance proofs default to false.

## Operating contract

One server-owned `DockController` controls one pair of distinct grids. Supply a fresh `Reading` every simulation step and at most one `Command`. The returned immutable `Status` includes the observed latch, hatches, seal, gas readings, conveyor service state, pending operation and any refusal. The UI may observe this result. Only the owner may apply an operation, once, in the same validated phase. Drop it on any change to the underlying reading. Cancel pending actuation and inhibit gas and inventory service on fault, unload or lost authority.

- Generate world, grid, block and topology tokens from current lifetimes. Reuse of a cell or name cannot identify a port. Replace the controller after a split or world change. Call `EndWorld()` before discarding it. Never persist pending commands or trust a previous seal. A controller starting on a locked pair faults until inspected and acknowledged with all installed hatches closed and the passage empty.
- `Operational` includes two live powered ports. `Authorized` requires current ownership and actor permission at both ends. Measure pose and velocity at both sockets with Hax.Collar. Require confirmed collision clearance, clear hatch sweeps and an empty vestibule for capture. A capture request must be followed by confirmation of an actual constraint to this counterpart, verified relative geometry and distinct bodies.
- For two compatible Hax docks, `CargoEnabled` stays available with either or both hatches open, closed or moving and through normal pressure equalization. A standard Connector150 has no crew passage, so its mating collar remains isolated. The controller requires a verified lock and live conveyor service. Faults, cancellation and release preparation inhibit transfers. Each shipment still requires an authoritative route. Reserve and call `TakeForCommit` with the same tick and freshly resolved route under an exclusive native transaction. Bind the actor, direction, item and both inventory identities to those ports. Verify permissions, reachability, filters, item size, stock and receiving capacity at commit. Use positive, strictly increasing request numbers within a session. An attempt consumes the pending reservation. The returned shipment permits one native transaction. Reconcile both inventory deltas and cancel on failure. Invalidate queued work on disconnect and never replay requests across loads.
- `Seal.Verified` requires a physical seal or validated vestibule. `Stable` means a measured hold interval with flow off. `Breathable` requires native character-environment confirmation. Unknown measurements must remain unavailable. The fixture permits a 500 Pa pressure difference, 250 Pa oxygen partial pressure difference and 10 Pa/s equivalent leak rate. These are development values.
- For unequal cabins with enough vestibule space, match the chamber to A with `EqualizeA`, wait for measured readiness and request `OpenA`. Enter the vestibule, clear the hatch sweep, close and confirm. Repeat for B. Reverse the sequence for B to A. Both may open together only when all three volumes pass pairwise checks. A person in the vestibule blocks release. Any sweep obstruction faults the controller.
- A dose requests a metered pulse from a separate supply or into recovery. The approximate isothermal pressure-volume budget in Pa·m³ is `(targetPa - chamberPa) × chamberM³ + leakPaM³PerSecond × seconds`, limited by available supply or recovery capacity and the measured flow bound. The controller never changes a gauge. Measure the next pressure and gas composition independently. If the game cannot supply this model or an equivalent native transfer, leave equalization disabled.
- `PrepareRelease` inhibits cargo and requests physical isolation. Require measured closure and a clear passage. A peer collar also needs all three volumes holding pressure and valves shut. Set `ReleaseIsolationVerified` only after verifying independent cabin isolation and safe vestibule pressure relative to the outside. A separate `Unlock` command is required after readiness. Confirm actual separation. A broken hatch can defeat containment, so faults inhibit actuation and never promise closure or automatically release the grids.

## Local capability evidence and next game checks

Keen introduced suit oxygen separately from room pressurization in the [VS2.2 release notes](https://2.spaceengineersgame.com/space-engineers-2-vs2-2/). A check of the installed 4.1.1.97 managed types and block definitions found no native air vents or room pressure system. The [4.1.1.97 hotfix notes](https://2.spaceengineersgame.com/space-engineers-2-hotfix-4-1-1-97/) announce no change to that behavior. Pressure and oxygen fixtures below are offline design tests. Never treat their values as in-game proof of breathable air.

Read-only inspection of the installed Keen managed assemblies for 4.1.1.97 found the following leads in Game2.Simulation.

| Area | Observed members | Remaining verification |
| --- | --- | --- |
| Mate | `ConnectorComponent.IsAllowedCounterpart` | Confirm a native two-grid constraint without a jump, including independent lock and partner feedback. |
| Cargo | `ConveyorSystemComponent.AreSystemsConnected`, `IsInventoryRegistered`, `DoesLinkAllowResource`, `TryLinkConveyors`, `TryUnlinkConveyors` | Verify item-specific routes, permissions and transactional movement in both directions. Prove a disconnect aborts pending work and isolates this exact connection. |
| Hatch | `DoorServerComponent.ToggleOpenState(bool?)`, `DoorComponent.DoorState`, `DoorState` values Closed, Opening, Open, Closing | Verify authoritative state feedback, obstruction checks, occupancy and all alternate control paths. |
| Air | `CharacterLifeSupportComponent` and `AtmosphereGeneratorComponent` exist | No confirmed independent-grid room, pressure, oxygen, leak or metered vent contract. Presence of life support or a ranged atmosphere effect cannot establish a seal. |

After the loader gate, test a disposable world with two independently pressurized stock rooms. Confirm each pressure and oxygen reading against the actual character environment, with flow off in vacuum. Check closure, transfer and separation under changing pressure, obstructions, split, power loss and reload. Validate registration, collision, access, seal geometry and native conveyor sockets for a custom collar before claiming a playable block. Record inventory deltas and pressure histories separately from the offline check results.

## Fixed and telescoping blocks

Use one of CompactFixed, CompactTelescoping, WalkthroughFixed or WalkthroughTelescoping. Select the local face with Pair.Local and the actuator with Pair.Telescoping. Both fixed blocks default to zero travel. The two moving blocks provide 2.00 m of axial travel at nine positions, with a 0.25 m step. The swept clearance check includes the entire front face and corner actuators. Use DockHardware.Step to gate capture and issue motor decisions with one sample. The actuator must confirm its actual brake and travel position. The visual fully extended state with an open iris illustrates a stationary, already secured passage. Motion is forbidden during lock or while an iris is open.
