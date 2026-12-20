# Hax personnel connectors

The compact version uses one centered Connector150 joint for two cases. With a standard large connector, the hatch stays closed and the joint is eligible for authorized cargo only. A second Hax collar can enable a crew route if both hatches, seal, pressure, oxygen, occupancy and clearance are verified. Small connectors cannot mate. No additional latch or second constraint is used.

The [physical layout](../native/Hax.Collar/CollarLayout.cs), [alignment checks](../native/Hax.Collar/ConnectorLayout.cs) and [docking controls](docking.md) run offline. Actual block registration, airtightness, cargo transfer and player traversal remain unverified.

## Compact footprint and measurement evidence

The proposed retracted body is **1.50 × 1.50 × 1.00 m**, or 6 × 6 × 4 quarter-metre cells. Local +Z points toward the other ship. The origin is the centered native pivot in the retracted position. The moving variant adds up to 2 m of axial travel within the same transverse footprint. The iris stays at the base while the seal and pivot move together.

| Feature | Local geometry in metres |
|---|---|
| Body front and rear mounting planes | Z = −0.01914036 and −1.01914036 respectively |
| Centered lock and seal | 1.00 m outer diameter, 0.96 m clear bore, 0.02 m radial seal band |
| Iris sweep | 1.40 m diameter × 0.10 m thick, centered at Z = −0.39414036 |
| Side conveyors | Four 0.50 m ports at Z = −0.76914036 on the ±X and ±Y sides |
| Rear conveyor | Centered 1.50 m interface. An opaque rear connection blocks personnel passage. Route cargo through side connections and keep the rear bore clear for a crew route. |
| Telescoping sleeve | 1.25 m outer diameter. Nine positions from 0 to 2.00 m in 0.25 m increments. |

Read-only inspection of the installed 4.1.1.97 `Blocks/Connectors/150/Connector150_BlockModelDefinition.def` found a pivot at (0.125, 0.125, −0.39414036) with identity rotation and 1 m X/Y scale. The large front and rear conveyor dummies have diameters 1.025 and 1.50 m and Z coordinates −0.375 and +0.60667956. Four 0.50 m side dummies center around the same X/Y origin near ±0.75 m at Z = 0.375. The modeled planes above snap the inferred body to 0.25 m cells. The small rear dummy offset is preserved here as measurement evidence.

**Exact occupied cells still require a game probe.** `BlockOccupancyGenerator.Generate` intersects model colliders with cells. `CubeBlockDefinition.SetOccupancy` stores the resulting groups and bounding box. Dummy positions alone cannot establish the collision hull, mount masks or full cell set. Compare the target stock block's transformed occupancy, mount points and world pivot before accepting placement compatibility. The outer bounds and sweeps here are conservative query volumes. Filling them with solid collision geometry would block the bore.

## Passage limits

`Characters/System/CharacterPhysics.def` gives radius 0.45 m, standing height 1.74 m and crouched height 1.24 m. Neither upright pose fits. An axially oriented nominal capsule has only 0.03 m radial clearance through a fully open 0.96 m bore. Test a real aligned zero-gravity controller sweep, including collision margins, suit and equipment, before allowing transit. The library's `FitsAxially` checks a geometric envelope. It does not grant access.

At contact, the nominal distance between the two chamber-facing iris surfaces is 0.68828072 m retracted and 2.68828072 m with both arms fully extended. A retracted pair cannot hold a whole engineer in the isolated chamber. Single-sided pressure cycling requires actual clearance to close behind the player. Only consider direct traversal with both cabins and the chamber independently verified compatible. Never close on an occupant or invent a pressure reading.

## Compact axial flight estimate

The [projection helper](../native/Hax.Collar/AxialFlight.cs) uses a conservative straight cylinder enclosing the character. The available radial margin is the bore radius minus body radius, midpoint offset and half the body length times the absolute sine of the tilt angle. The bound assumes a fully open iris, straight flight and a fixed pose.

For a 1.74 m long, 0.90 m wide body, only 30 mm of radial space remains when centered and perfectly aligned. This conservative estimate runs out at about 1.98° of tilt when centered, or 0.66° at a 20 mm offset. Passing these numbers cannot guarantee controller clearance, and exceeding them calls for a measured sweep. Jetpack input, collision margins, backpacks and orientation constraints remain unverified.

## Independent walk-through version

[WalkthroughLayout](../native/Hax.Collar/WalkthroughLayout.cs) defines a separate 2.50 × 2.50 × 1.25 m body. Its 2.40 m mating ring and 2.30 m bore accept only an identical walk-through partner. The compact and stock connections remain separate. This layout requires its own lock, continuous floor, sealed joint and validated collision geometry.

A level deck sits 0.91 m below the center of the bore. Its width across the circular opening is 1.406 m. For a person centered in the passage, each shoulder at X = ±0.45 m has 1.968 m of vertical clearance. This leaves 0.228 m above a rectangular 0.90 × 1.74 m envelope. With 0.10 m of extra space required on each side and overhead, the envelope passes at center and 0.10 m off-center. The check accounts for both the floor edges and narrowing overhead arc.

The mockup allows 2 m of outward travel. The stroke check reserves the full moving ring and deck envelope in either direction. The fixed hatch is centered 0.60 m behind the mating plane and is 0.10 m thick. The retracted chamber spans 1.10 m between opposing inner hatch faces, growing to 5.10 m with both sleeves fully extended. Check actual occupancy before any hatch moves.

Require matched walk-through identities and fresh sweeps for both bodies. Evaluate full-face alignment and check both ends of a 1.10 m threshold strip in each frame. The fixture rejects lateral mismatch, vertical steps or forward gaps above 20 mm and rejects overlap. Verify real floor continuity, occupant clearance, latch engagement, airtightness and pressure separately. No live walking or gas retention has been demonstrated.

## Side connections

Both dock sizes carry one 0.50 m square socket on each of the four fixed sides. The walk-through sockets sit at X or Y = ±1.25 m and Z = −1.00 m, flush with the rear two grid cells. The compact design uses the stock side port locations above. The compact Blender origin is the front plane, so its side markers have Z = −0.75 m. Each block source contains four named SmallConveyor markers with the measured stock dummy type. Both sizes export at local Z = 0.375 m. Test each side with a 50 cm conveyor in game.

The intended route links the two ships' reachable inventories in either direction while locked, powered and authorized. Normal hatch motion, opening either or both hatches and pressure equalization leave the cargo route available. The passage stays isolated when mated to a stock connector. It respects direction, item size, filters and available capacity. A release, lock fault or loss of the conveyor link invalidates pending transfers. The physical latch alone cannot prove a route. Test each side independently with no alternative connection between the grids.

## Compact native lock and shared safety checks

- `ConnectorComponent.IsAllowedCounterpart` requires matching native connector sizes. The proposed block needs a native Connector150 component, the same size identity and one matching pivot dummy. `MechanicalBlockHelper.GetPivotMatrix` selects the first matching dummy.
- `ConnectorComponent.GetConnectionAlignmentLimits` sets 0.10 m Euclidean pivot reach, 5° opposing forward tolerance, a 0.10 m facing penetration allowance and no up-angle limit. Use measured `WorldSpacePivotTransform` on both sides. The fixture additionally rejects negative gaps, lateral offset over 0.05 m, pitch or yaw over 0.035 rad, closing speeds outside 0–0.20 m/s, tangential speed over 0.10 m/s and relative spin over 0.05 rad/s. Collar pairs also require roll within 0.035 rad. A stock circular connector may twist around its normal.
- Feed `ConnectorLayout.Measure` current world pivot poses and fresh obstacle sweeps. The optional arm must be stationary and braked at the selected detent. Revalidate `CanConnectTo`, `IsAlignedWellEnoughToConnectWith` and the exact target before requesting a lock. `RequestConnect` uses the engine's counterpart finder. Reject ambiguity. Confirm reciprocal `ConnectedEntity` values and `IsConnected` on the native shared fixed constraint before activating services.
- Verify `MechanicalConveyorComponent.IsConnected`, route permissions, item size, stock, capacity and inventory deltas separately. Read both `DoorComponent.DoorOpeningData` states and current sweep occupancy on a collar pair. A missing pressure, leak, oxygen or seal sensor leaves the hatches closed. The inspected `AirData` exposes density and a resource identifier. No verified cross-grid room seal, vestibule leak or occupant pressure path was found.
- Before any game claim, validate independent stock pressurized rooms in vacuum, characterize retention with flow off, and prove a complete safe traversal and unlock in both directions. No game definition has been installed or emitted while asset binding, runtime registration and pressure controls remain unresolved.

Run `dotnet run --project native/Hax.Collar.Checks -c Release` for the offline checks.
