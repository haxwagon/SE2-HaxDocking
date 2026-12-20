"""Prepare the dock shells in memory for the FBX and rigid animation bakes."""
import math
from mathutils import Matrix


def iris_mount(obj, closure=0.0):
    """Pose a walk-through leaf in its corner pocket, in block coordinates."""
    name, _, number = obj.name.partition('.')
    if name not in {'Main leaf', 'Sliding leaf', 'Hub plate', 'Lock', 'Index band'}:
        return Matrix.Identity(4)
    sector = int(number or 0)
    if name == 'Index band':
        sector //= 2  # Two inlaid bands move with each main leaf.
    assert sector < 24
    # The 24 leaves have a 15 degree pitch when deployed. In the open pose
    # they sit one pitch behind their closed azimuth. Park six per corner,
    # retaining the full aperture and the original widths of the closed leaves.
    corner, slot = divmod(sector - 1, 6)
    pocket = 90*corner + 45 + 2*(slot-2.5)
    turn = math.radians(pocket - 15*(sector-1))
    t = max(0.0, min(1.0, (closure-.375)/.625))
    spread = t*t*(3-2*t)
    result = Matrix.Rotation(turn*(1-spread), 4, 'Z')
    # The two stacks of three have otherwise identical depth layers.
    # Give adjoining leaves a small lap at the centre despite key rounding.
    a = math.radians(15*sector)
    result.translation = (-.002*spread*math.cos(a), -.002*spread*math.sin(a),
                          .0021 if slot >= 3 else 0)
    return result


def solidify_dock(scene):
    if scene.get('_dock_walls_prepared'):
        return
    crew = any(o.name.split('.')[0] == 'Pressure frame' for o in scene.objects)
    edge = 1.25 if crew else .75
    frame = 'Pressure frame' if crew else 'Structural shroud'
    # Bury the side plates in the shell. Keep detail faces at the block edge,
    # 5 mm above the plates and 11 mm above the recessed structural frame.
    plates = {'Maintenance lid', 'Skin'}
    marks = {'Slit', 'Inspection strip', 'Service seam'}
    # Inner and outer radii in metres. The visible lining owns the bore.
    # Backing rings must overlap it without sharing its visible surface.
    radii = ({
        'Tunnel liner': (1.154, 1.167),
        'Stationary iris cover': (1.158, 1.237),
    } if crew else {
        'Passage liner': (.480, .505),
        'Barrel': (.684, .710),
        'Rear guide': (.484, .514),
    })
    for obj in scene.objects:
        if obj.type != 'MESH' or obj.hide_render:
            continue
        name = obj.name.split('.')[0]
        mesh = obj.data
        # All annular sections in these rigs use two 64-sided closed loops.
        # Check the signed volume so an already corrected ring stays intact.
        ring = len(mesh.vertices) == 256 and len(mesh.loop_triangles) == 512
        if not ring and name != frame and name not in plates and name not in marks:
            continue
        if mesh.users > 1:
            obj.data = mesh = mesh.copy()
        world = obj.matrix_world
        points = [world @ v.co for v in mesh.vertices]
        if ring:
            volume6 = math.fsum(points[a].dot(points[b].cross(points[c]))
                                for a, b, c in (t.vertices for t in mesh.loop_triangles))
            if volume6 < 0:
                mesh.flip_normals()
            if name in radii:
                inner, outer = radii[name]
                rs = [math.hypot(p.x, p.y) for p in points]
                mid = (min(rs) + max(rs)) * .5
                for p, r in zip(points, rs):
                    scale = (inner if r < mid else outer) / r
                    p.x *= scale
                    p.y *= scale
            else:
                mesh.update()
                continue
        elif name == frame:
            for p in points:
                if max(abs(p.x), abs(p.y)) > edge - .01:
                    for axis in (0, 1):
                        if abs(p[axis]) > edge - .01:
                            p[axis] = math.copysign(edge - .011, p[axis])
                elif not crew:
                    # Leave the compact bore to the overlapping passage liner.
                    scale = .492 / math.hypot(p.x, p.y)
                    p.x *= scale
                    p.y *= scale
        else:
            axis = max((0, 1), key=lambda i: abs(sum(p[i] for p in points)))
            lower, upper = ((edge-.023, edge-.005) if name in plates else (edge-.009, edge))
            values = [abs(p[axis]) for p in points]
            low, high = min(values), max(values)
            for p, v in zip(points, values):
                p[axis] = math.copysign(lower + (v-low) * (upper-lower) / (high-low), p[axis])
        inverse = world.inverted()
        for vertex, point in zip(mesh.vertices, points):
            vertex.co = inverse @ point
        mesh.update()
    scene['_dock_walls_prepared'] = True
