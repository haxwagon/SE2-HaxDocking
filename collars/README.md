# HaxMechanical spin collars

Spin a habitat, centrifuge or tool carriage around a fixed conveyor trunk in Space Engineers 2. Local single-player prototype for Steam 4.1.1.97. The SDK content provides the paired mechanical blocks and native conveyors. The matching plugin provides speed control, indexed parking, dynamic motor demand and deck estimates.

[Open the local models and spin planner](preview.html) · [Construction and collision measurements](models/README.md)

| Spin Collar | Diameter × axial length | Trunk ports | Ring ports | Minimum sweep radius before payload |
| --- | --- | --- | --- | --- |
| Small | 1.5 × 1 m | 1 per end | 4 | 0.797 m |
| Medium | 3 × 1.5 m | 1 per end | 4 | 1.524 m |
| Fly-through | 6 × 2 m | 4 per end | 10 | 3.355 m |
| Walk-through | 6 × 2.5 m | 4 per end | 10 | 3.474 m |

## Transfer through a collar

Both crew versions have rectangular outlets flush to the shaft edges. The fly-through frame is 2 × 2 m with 1 × 1 m clear. The walk-through frame is 2.5 × 3.5 m with 1.5 × 2.5 m clear. Both leave a 0.5 m mounting rim around the opening. The local −X side is the floor. Each stationary end and each radial doorway has one small port at the midpoint of each edge. The ring also carries two side ports.

1. Enable HaxMechanical and its matching Workshop blocks. Mount the matching **Extendable Passage** on a ring outlet, centred on the seal. The barrel sits flush against the ring. The moving head points outward. Front is local −Z and rear is +Z.
2. Press **F** on the two-bar **Park and lock** key beside either inside gate or select **Align and lock** on the collar and wait for 0°. The deck faces the wrong way at 180°. Mount the walk-through barrel with the tall edge along the collar's local X direction.
3. Aim at the closed door and press **F** from either side. The matching piston stops and locks automatically. The sleeve seats before the two gates open. On the walk-through collar you can open both outlets independently. Use **Open front** and **Open rear** to open all four gates while locked. They remain open until closed or a safety condition changes. The fly-through permits one outlet at a time and closes a bare outlet after 15 seconds. Check the space beyond the gate first.
4. Clear the route. Press **F** on a jamb to close that side or choose **Close all gates**. The two gates shut before the sleeve retracts. Keep the piston locked while crossing. Spin and unlock requests are refused until the joint is clear.

5. Once both gates and sleeves are closed, press **F** on the triangle **Resume spin** key. This uses the last signed motor speed, or 2 rpm on a new collar. A saved locked ring stays locked when loaded.

Build onto either flat end of the fixed core to continue the passage. Align the four small conveyors on the rim. Use the rotating ring outlets for moving sections. A 2.5 × 3.5 m walk-through frame needs 0.25 m extra space on each edge compared with the previous version.

The controller checks attachment, size, orientation and both locks. It requests closure on power loss or loss of the selected passage. Obstructions pause motion. Test crew clearance in a disposable world. An interruption or reload starts with the gates closed. Save with the crossing clear.

### Airtightness plan

The stationary trunk and rotating ring each have their own collision doors. Both doors default to closed and must stay closed during rotation. A deliberate manual opening can expose the trunk to space. The plugin does not calculate gas pressure or certify the route as airtight. Once the game exposes pressure boundaries, register each gate and the passage walls independently. Join the volumes only after confirming a seated sleeve, intact matching end faces and safe pressure on each side. Split the volumes before withdrawing the sleeve. A broken seal must isolate the intact chamber and prevent unlocking until the joint is clear.

## Building the collar

## First spin

1. Open **G → HaxMechanical · Spin Collars**. Place the base on a powered, owned grid with clear space around it. Start with a stationary test rig. The native motor spawns a matching ring if there is room. Complete the ring and attach structures to its outer pads.
2. Connect a cargo container to a small yellow axial port. Connect a second container through a radial pad on the ring. Verify a manual item transfer both ways, parked and turning. The game supplies the mechanical conveyor bridge. Automation across subgrids is a separate inventory-manager policy.
3. Add two opposite passages with balanced payloads. A free hub can counter-rotate. The core is fixed relative to its supporting grid. Rigidly attaching both halves to the same structure prevents rotation.
4. Select the base in **Control Panel → Spin control**. Keep native local angle limits off. Begin at 1 rpm and select **Spin up**. A negative speed reverses rotation. **Stop** brakes without locking. **Park and lock** takes a chosen angle, including quarter-turn presets. Wait for **Locked** and verify alignment before crossing. **Unlock** releases the joint at a zero setpoint. Spin up unlocks it automatically. Close the transfer before unlocking. The locked passage may stay extended.
5. Enter **Deck radius** in metres from the bearing axis to the floor. A gravity preset fills in the speed. Press **Spin up** to apply it. At 30 m, 1 g takes about 5.46 rpm and the rim moves at 17.15 m/s. Put the floor on the outer wall, with the ceiling toward the shaft.
6. A save made during a controlled spin or park carries the setpoint or index. The plugin also records a parked lock. Verify these in a copied save before relying on them. The target fields are command inputs. Native controls can take over and cancel a pending command.

## How the simulation works

The engine moves a real subgrid. Apparent gravity comes from the floor pushing the occupant toward the axis. There is no added radial gravity field. In free fall an airborne player or loose object keeps moving inertially until another force or contact changes that motion. Magnetic boots need a supporting surface. Use a low initial speed to test contact, jumping and boarding. The planner estimates rotation alone and excludes planetary acceleration, translation, wobble and local velocity limits.

The controller uses the moving head grid's inertia about the joint, including the offset from its centre of mass. The estimate includes downstream piston grids at their current positions, up to 64 driven grids. Other joint types and flexible payloads are outside the estimate. Torque bounds changes in angular momentum. Peak commanded acceleration is 1 rpm/s, subject to native motor force, an available electricity check and a ±60 rpm input limit. Power is estimated from the increase in rotational kinetic energy at 90% efficiency, plus 0.5 kW idle and an assumed loss of 0.1% of stored energy per second. Braking dissipates energy without generating electricity. Dynamic demand applies while the plugin drives the joint. The native slider alone does not run the plugin governor. The game can impose tighter speed, collision and motor limits.


See the [combined build instructions](../README.md).
