# HaxMechanical roadmap

The SDK defines four native connectors. The single-player plugin animates the sleeves, shutter collision and lock pivot. Live tests are still required.

## Work to verify on the prototype

- [ ] Test manual save, autosave, backup restore, blueprint paste, and reload of a locked pair with different extensions. Check partially open hatches, unpowered docks, terminal limits and speed, stopped versus running motors, and an older save without state.
- [ ] Replace the diagnostic metadata suffix with a supported per-block storage component when available. Import the version 1 data from existing saves.

- [ ] Place, rotate, weld, damage and reload both compact and walk-through designs in fixed and telescoping versions. Check the rendered openings against the actual colliders and optimize the meshes and collision shapes.
- [ ] Test compact capture with an ordinary large connector using its normal approach, lock and unlock controls. Keep the stock pairing cargo-only with the personnel hatch isolated. Reject small connectors. Test a compact pair separately.
- [ ] Prove that all four centered 0.50 m side ports on each housing connect to the ship conveyor network. Transfer an allowed item in both directions, test a blocked item and disconnect during a request. Verify exact inventory deltas.
- [ ] Measure a suited character's clearance through the 0.96 m compact opening at several flight angles. Record which poses fit. Demonstrate a continuous floor and standing passage through the 2.30 m walk-through opening under gravity.

## When SE2 exposes block controls, moving parts and grid constraints

- [ ] Verify the dedicated walk-through lock at each extension. Reject mixed pairs. Require a real constraint, aligned floors and matching partner identities at both ends.
- [ ] Verify iris and sleeve collision, then add dedicated moving deck and piston detail colliders. Keep pistons visible through the full 2 m stroke. Test all nine stops, obstructions and power loss. Fixed versions must have no extension control.
- [ ] Allow movement only when unlocked with hatches shut. Prevent capture mid-stroke. Stop if someone enters the swept volume. Verify the actual position after reload before enabling controls.
- [ ] Move the controller and permissions to supported mod interfaces as they become available. Keep block IDs stable and test saves made with the prototype.

## When independent grids can hold and exchange air

- [ ] Read room pressure, breathable oxygen, leak rate, hatch state and occupant location on each ship and in the vestibule. Require a measured seal in vacuum with flow off. Keep crew access disabled when measurements are missing.
- [ ] Equalize from actual supplies and recover vented gas where supported. For unequal cabins, cycle one hatch at a time. Open both only after all volumes are compatible. Verify breathing conditions at the character throughout the crossing.
- [ ] **Keep cargo independent of normal hatch and pressure cycles.** With a valid lock, authorized inventories and a live item route, transfer with hatches open, closed and moving, and while equalizing. Stop on faults, release preparation or loss of route.
- [ ] Test a jam, damaged seal, vacuum breach, occupied threshold and lost power. Require verified isolation, closed valves and a clear passage before a separate unlock command. Never release automatically on a fault.

## When multiplayer exposes authoritative block state

- [ ] Have the server validate both ships' permissions and own the joint, actuators, atmosphere and transfers. Replicate travel, locks, hatch positions, pressure and faults to both crews.
- [ ] Join mid-extension, reconnect during equalization and race an unlock against a cargo request. Verify a single joint, no duplicate gas or cargo, no crushed occupant and no replay of a stale command.

## Recording a pass

Keep each box open until the behavior works in game. Record the SE2 build, mod revision, test world, steps and observed result here or in a linked test log. For multiplayer, include host and client observations. Test a dedicated server separately before claiming support.
