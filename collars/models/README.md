# Spin collar models

| Small | Medium | Walk-through |
| --- | --- | --- |
| ![Small collar](RotorSmall.png) | ![Medium collar](RotorMedium.png) | ![Walk-through collar](RotorLarge.png) |
| ![Small rotating ring](RotorSmallHead.png) | ![Medium rotating ring](RotorMediumHead.png) | ![Walk-through rotating ring](RotorLargeHead.png) |

The stator and rotating ring share the same local +Y axis and SDK pivot at (0.125, 0.125, 0.125) metres. The first row shows both parts assembled. Only the outer ring turns. The assets export separately so that the engine can attach each to its own rigid body.

| Size | Face to face | Stator length | Ring length | Minimum radial gap between colliders | Ring sweep radius |
| --- | ---: | ---: | ---: | ---: | ---: |
| Small | 1.5 m | 1 m | 0.70 m | 34 mm | 0.797 m |
| Medium | 3 m | 1.5 m | 1.10 m | 44 mm | 1.524 m |
| Walk-through | 6 m | 3 m | 2.5 m | 64 mm | 3.474 m |
| Fly-through | 6 m | 2 m | 1.95 m | 64 mm | 3.355 m |

The walk-through core extends 250 mm past the ring on both ends. Adjacent collars leave 500 mm between centered 2.5 m attachments. The fly-through ring retains 25 mm of clearance at each end.

The medium end plates project beyond the shaft radius on both ends. Their inner faces are 110 mm beyond the rotating band's axial envelope. The walk-through core uses a pair of continuous cheeks and four end lintels. The rectangular opening stays clear through the fixed face.

Sweep radii round **up** to the next millimetre and include the projecting corners of the four radial port mounts. Allow extra clearance for blocks mounted to them. These are measurements from the exported convex hulls. Test actual placements and rotation in-game, since the engine can introduce its own tolerances.

The solid collars have one conveyor at each end and four on the ring. Each crew collar has four small ports around each stationary end and each ring doorway, plus two ring service ports. The ports follow the centre of each 0.5 m edge. The flat walk-through deck faces local −X. Both ±Z outlets align for boarding at the 0° lock.

## Rebuild and verify

Run from the HaxCollars directory in PowerShell with Blender 5 on PATH.

```powershell
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/keys.py
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/gates.py
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/collars.py -- --geometry
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/collars.py -- --icons
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/collars.py -- --preview
blender -b --threads 4 --factory-startup --python-exit-code 1 --python models/verify.py --
```

Append one or more of `RotorSmall`, `RotorMedium`, `RotorFly`, or `RotorLarge` to a generation command to limit its scope. The preview command creates the eight studio scenes and PNGs. The icons command generates the transparent 200 px thumbnails used by the game.

The geometry command writes 95 FBX files across 24 housing models. Each block has foundation, assembly and complete stages sharing a collider. The gate generator exports the six independent leaf and sleeve models. The verification command imports all housing FBX levels, checks bounds, UVs, tangents, triangle areas, references and conveyor alignment, and tests each convex hull for outward winding and full-rotation clearance. Run the SDK build after geometry changes to check the engine's independent polygon and collision budgets.
