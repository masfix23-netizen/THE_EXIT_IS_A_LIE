# Rigs and animates Assets/supervisorcharacter.fbx and exports Assets/FindTheExit/Resources/Supervisor/SupervisorRigged.fbx.
# Check renders:  blender -b --python Tools/Blender/supervisor_rig.py
# Export:         blender -b --python Tools/Blender/supervisor_rig.py -- export
import bpy, bmesh, math, sys, os
from mathutils import Vector, Matrix, Quaternion

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SRC = os.path.join(ROOT, "Assets", "supervisorcharacter.fbx")
OUT = os.path.join(ROOT, "Assets", "FindTheExit", "Resources", "Supervisor", "SupervisorRigged.fbx")
SP = os.path.join(os.path.dirname(os.path.abspath(__file__)), "renders") + os.sep   # the check renders go here
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
EXPORT = "export" in argv

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath=SRC)
sc = bpy.context.scene
sc.render.fps = 30

# ---------------------------------------------------------------- flatten the import
meshes = [o for o in bpy.data.objects if o.type == 'MESH']
for o in meshes:
    mw = o.matrix_world.copy()
    o.parent = None
    o.matrix_world = mw
for o in list(bpy.data.objects):
    if o.type != 'MESH':
        bpy.data.objects.remove(o, do_unlink=True)
bpy.ops.object.select_all(action='DESELECT')
for o in meshes:
    o.select_set(True)
bpy.context.view_layer.objects.active = meshes[0]
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)

body = bpy.data.objects["SmokeMan_Body"]
head = bpy.data.objects["SmokeMan_Head"]
hands = bpy.data.objects["SmokeMan_HandSmoke"]

# ---------------------------------------------------------------- the skeleton (Blender: Z up, he faces -Y; .L is +X)
B = {
    "root":       ((0, 0, 0.0),        (0, 0, 0.25),      None),
    "hips":       ((0, 0, 0.95),       (0, 0, 1.05),      "root"),
    "spine":      ((0, 0, 1.05),       (0, 0, 1.25),      "hips"),
    "chest":      ((0, 0, 1.25),       (0, 0, 1.42),      "spine"),
    "neck":       ((0, 0, 1.42),       (0, 0, 1.50),      "chest"),
    "head":       ((0, 0, 1.50),       (0, 0, 1.85),      "neck"),
}
for s, x in (("L", 1), ("R", -1)):
    B["upper_arm." + s] = ((0.25 * x, 0, 1.40), (0.275 * x, 0, 1.12), "chest")
    B["forearm." + s]   = ((0.275 * x, 0, 1.12), (0.29 * x, 0, 0.86), "upper_arm." + s)
    B["hand." + s]      = ((0.29 * x, 0, 0.86), (0.29 * x, 0, 0.74), "forearm." + s)
    B["thigh." + s]     = ((0.10 * x, 0, 0.95), (0.10 * x, 0, 0.53), "hips")
    B["shin." + s]      = ((0.10 * x, 0, 0.53), (0.10 * x, 0, 0.13), "thigh." + s)
    B["foot." + s]      = ((0.10 * x, 0, 0.13), (0.10 * x, -0.15, 0.06), "shin." + s)

arm_data = bpy.data.armatures.new("SupervisorRig")
rig = bpy.data.objects.new("SupervisorRig", arm_data)
sc.collection.objects.link(rig)
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='EDIT')
for name, (h, t, parent) in B.items():
    eb = arm_data.edit_bones.new(name)
    eb.head = Vector(h)
    eb.tail = Vector(t)
    eb.roll = 0
for name, (h, t, parent) in B.items():
    if parent:
        eb = arm_data.edit_bones[name]
        eb.parent = arm_data.edit_bones[parent]
        eb.use_connect = (Vector(arm_data.edit_bones[parent].tail) - Vector(h)).length < 1e-4
bpy.ops.object.mode_set(mode='OBJECT')

# ---------------------------------------------------------------- weights
def islands(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bm.verts.ensure_lookup_table()
    seen = set(); out = []
    for v in bm.verts:
        if v.index in seen: continue
        stack = [v]; comp = []; seen.add(v.index)
        while stack:
            x = stack.pop(); comp.append(x.index)
            for e in x.link_edges:
                y = e.other_vert(x)
                if y.index not in seen:
                    seen.add(y.index); stack.append(y)
        out.append(comp)
    bm.free()
    return out

def ramp(z, a, b):
    """0 at a, 1 at b (clamped)."""
    if b == a: return 1.0 if z >= b else 0.0
    return max(0.0, min(1.0, (z - a) / (b - a)))

def groups(o):
    g = {}
    for name in B:
        g[name] = o.vertex_groups.new(name=name)
    return g

def add(g, name, idx, w):
    if w > 0.001:
        g[name].add([idx], w, 'ADD')

# Body
g = groups(body)
vs = body.data.vertices
for comp in islands(body):
    pts = [vs[i].co for i in comp]
    zmin = min(p.z for p in pts); zmax = max(p.z for p in pts)
    xmin = min(p.x for p in pts); xmax = max(p.x for p in pts)
    xc = (xmin + xmax) / 2
    side = "L" if xc > 0 else "R"
    if zmax < 0.16:                                   # shoes
        kind = "shoe"
    elif zmin < 0.2 and zmax > 0.9:                   # legs
        kind = "leg"
    elif abs(xc) > 0.2 and zmin > 0.8 and zmax > 1.4: # arms (and shoulder pads)
        kind = "arm"
    elif abs(xc) > 0.2 and zmax < 0.9:                # shirt cuffs
        kind = "cuff"
    else:
        kind = "torso"
    for i in comp:
        p = vs[i].co
        z = p.z
        if kind == "shoe":
            add(g, "foot." + side, i, 1.0)
        elif kind == "leg":
            t = ramp(z, 0.45, 0.61)          # 0 = shin, 1 = thigh
            add(g, "thigh." + side, i, t)
            add(g, "shin." + side, i, 1 - t)
        elif kind == "arm":
            if z > 1.38 and abs(p.x) > 0.3:  # top of the shoulder pad moves a little with the chest
                add(g, "chest", i, 0.25); add(g, "upper_arm." + side, i, 0.75)
                continue
            u = ramp(z, 1.04, 1.2)           # 1 = upper arm, 0 = forearm
            h = ramp(z, 0.9, 0.82)           # 1 = hand
            add(g, "upper_arm." + side, i, u)
            add(g, "forearm." + side, i, (1 - u) * (1 - h))
            add(g, "hand." + side, i, (1 - u) * h)
        elif kind == "cuff":
            add(g, "forearm." + side, i, 0.4); add(g, "hand." + side, i, 0.6)
        else:
            if z > 1.42:
                add(g, "neck", i, 1.0); continue
            c = ramp(z, 1.18, 1.3)           # chest
            s = ramp(z, 0.95, 1.08) * (1 - c)
            hp = 1 - c - s
            add(g, "chest", i, c)
            add(g, "spine", i, s)
            if hp > 0:
                # The jacket's skirt: the front drapes over the thighs when he sits.
                f = ramp(z, 0.97, 0.76) * (0.85 if p.y < -0.02 else (0.4 if p.y < 0.03 else 0.0))
                legside = "L" if p.x > 0 else "R"
                if abs(p.x) < 0.02:
                    add(g, "thigh.L", i, hp * f * 0.5); add(g, "thigh.R", i, hp * f * 0.5)
                else:
                    add(g, "thigh." + legside, i, hp * f)
                add(g, "hips", i, hp * (1 - f))

# Head: rigid on the head bone.
g = groups(head)
for v in head.data.vertices:
    add(g, "head", v.index, 1.0)

# Smoke hands: by side.
g = groups(hands)
for v in hands.data.vertices:
    add(g, "hand." + ("L" if v.co.x > 0 else "R"), v.index, 1.0)

bpy.ops.object.select_all(action='DESELECT')
for o in (head, hands, body):
    o.select_set(True)
bpy.context.view_layer.objects.active = body
bpy.ops.object.join()
body.name = "Supervisor"
body.data.name = "Supervisor"
body.parent = rig
mod = body.modifiers.new("Armature", 'ARMATURE')
mod.object = rig

# Which way he faces, for the game (an empty a metre in front of him at eye height).
front = bpy.data.objects.new("Front", None)
sc.collection.objects.link(front)
front.location = (0, -1, 1.65)
front.parent = rig

# ---------------------------------------------------------------- posing helpers
bpy.context.view_layer.objects.active = rig
bpy.ops.object.mode_set(mode='POSE')
pbs = rig.pose.bones
order = list(B.keys())   # parents always come before children
for pb in pbs:
    pb.rotation_mode = 'QUATERNION'

def rest_dir(name):
    bone = arm_data.bones[name]
    return (bone.tail_local - bone.head_local).normalized()

def pose(dirs, root_loc=(0, 0, 0)):
    """dirs: bone -> where it points (armature space). Bones not given keep their rest direction."""
    for pb in pbs:
        pb.rotation_quaternion = Quaternion()
        pb.location = Vector()
    pbs["root"].location = Vector()  # set below in armature space
    bpy.context.view_layer.update()
    # root: move in armature space (its local Y is up, so convert)
    m = pbs["root"].matrix.copy()
    m.translation = m.translation + Vector(root_loc)
    pbs["root"].matrix = m
    bpy.context.view_layer.update()
    for name in order:
        if name == "root" or name not in dirs: continue
        pb = pbs[name]
        want = Vector(dirs[name]).normalized()
        cur = (pb.tail - pb.head).normalized()
        r = cur.rotation_difference(want)
        m = pb.matrix.copy()
        head_pos = m.translation.copy()
        rot = r.to_matrix().to_4x4() @ Matrix(m.to_3x3()).to_4x4()
        rot.translation = head_pos
        pb.matrix = rot
        bpy.context.view_layer.update()

def key(frame):
    for pb in pbs:
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        pb.keyframe_insert("location", frame=frame)

def new_action(name):
    act = bpy.data.actions.new(name)
    rig.animation_data_create()
    rig.animation_data.action = act
    return act

def mix(a, b, t):
    return tuple(a[i] + (b[i] - a[i]) * t for i in range(3))

actions = []

# ---------------------------------------------------------------- Sit: in his chair, waiting. Breathing, fingers tapping.
SEAT_DROP = -0.40
def sit_pose(breath, tap):
    lean = 0.12 + 0.03 * breath
    return {
        "hips": (0, 0.02, 1),
        "spine": (0, 0.06 + 0.02 * breath, 1),
        "chest": (0, lean, 1),
        "neck": (0, -0.05, 1),
        "head": (0, -0.12, 1),
        "thigh.L": (0.18, -1, 0.02), "thigh.R": (-0.18, -1, 0.02),
        "shin.L": (0.05, 0.08, -1), "shin.R": (-0.05, 0.08, -1),
        "foot.L": (0.05, -1, -0.25), "foot.R": (-0.05, -1, -0.25),
        # Arms on the armrests, hands hanging over the ends; his right hand taps.
        "upper_arm.L": (0.18, 0.15, -1), "upper_arm.R": (-0.18, 0.15, -1),
        "forearm.L": (0.08, -1, 0.02), "forearm.R": (-0.08, -1, 0.02),
        "hand.L": (0.05, -0.6, -1), "hand.R": (-0.05, -0.6 + 0.35 * tap, -1 + 0.5 * tap),
    }
act = new_action("Sit"); actions.append(act)
for f in range(0, 121, 10):
    t = f / 120.0
    breath = math.sin(t * 2 * math.pi)
    tap = max(0.0, math.sin(t * 6 * math.pi)) if 0.25 < t < 0.75 else 0.0
    pose(sit_pose(breath, tap), (0, 0, SEAT_DROP))
    key(f)

# ---------------------------------------------------------------- Idle: standing, still, breathing. Arms hang, hands twitch.
def stand_pose(breath, twitch):
    return {
        "spine": (0, 0.0, 1), "chest": (0, -0.02 - 0.02 * breath, 1),
        "head": (0, -0.1, 1),
        "upper_arm.L": (0.1, 0.0, -1), "upper_arm.R": (-0.1, 0.0, -1),
        "forearm.L": (0.04, -0.1, -1), "forearm.R": (-0.04, -0.1, -1),
        "hand.L": (0.02 + 0.1 * twitch, -0.15, -1), "hand.R": (-0.02 - 0.1 * twitch, -0.15, -1),
    }
act = new_action("Idle"); actions.append(act)
for f in range(0, 91, 10):
    t = f / 90.0
    pose(stand_pose(math.sin(t * 2 * math.pi), math.sin(t * 4 * math.pi)), (0, 0, 0.005 * math.sin(t * 2 * math.pi)))
    key(f)

# ---------------------------------------------------------------- WalkReach: a slow, stiff walk, his right arm reaching out in front.
def walk_pose(t):
    a = math.sin(t * 2 * math.pi)            # +1: left leg forward
    def leg(phase, side, x):
        swing = 0.42 * phase                 # forward/back (radians-ish, as a slope)
        back = max(0.0, -phase)              # the trailing leg's knee bends
        fwd = max(0.0, math.sin((t + (0 if side == "L" else 0.5)) * 2 * math.pi + 1.2))
        return {
            "thigh." + side: (0.03 * x, -swing, -1),
            "shin." + side: (0.03 * x, -swing + 0.55 * back + 0.25 * fwd, -1),
            "foot." + side: (0.03 * x, -1, -0.2 + 0.5 * back),
        }
    d = {
        "hips": (0, 0, 1),
        "spine": (0, -0.12, 1), "chest": (0, -0.18, 1), "neck": (0, -0.25, 1), "head": (0, -0.3, 1),
        # Reaching: his right arm straight out in front, fingers spread; the left hangs and swings a little.
        "upper_arm.R": (-0.05, -1, 0.12), "forearm.R": (0.02, -1, 0.06), "hand.R": (0.0, -1, 0.02 + 0.08 * a),
        "upper_arm.L": (0.1, 0.25 * a, -1), "forearm.L": (0.05, -0.15 + 0.2 * a, -1), "hand.L": (0.03, -0.2, -1),
    }
    d.update(leg(a, "L", 1))
    d.update(leg(-a, "R", -1))
    bob = 0.03 * abs(math.cos(t * 2 * math.pi)) - 0.03
    return d, (0, 0, bob)
act = new_action("WalkReach"); actions.append(act)
for f in range(0, 49, 4):
    d, loc = walk_pose(f / 48.0)
    pose(d, loc)
    key(f)

# ---------------------------------------------------------------- Reach: standing over you, leaning in, arm out.
def reach_pose(t):
    s = math.sin(t * 2 * math.pi)
    return {
        "spine": (0, -0.3, 1), "chest": (0, -0.45 - 0.05 * s, 1), "neck": (0, -0.6, 1), "head": (0, -0.75 - 0.05 * s, 1),
        "upper_arm.R": (-0.08, -1, -0.15 + 0.05 * s), "forearm.R": (0.0, -1, -0.2), "hand.R": (0.0, -1, -0.3 + 0.1 * s),
        "upper_arm.L": (0.15, -0.3, -1), "forearm.L": (0.08, -0.6, -1), "hand.L": (0.05, -0.6, -1),
        "thigh.L": (0.05, 0.1, -1), "thigh.R": (-0.05, -0.2, -1),
        "shin.L": (0.05, 0.15, -1), "shin.R": (-0.05, -0.05, -1),
        "foot.L": (0.03, -1, -0.2), "foot.R": (-0.03, -1, -0.2),
    }
act = new_action("Reach"); actions.append(act)
for f in range(0, 61, 10):
    pose(reach_pose(f / 60.0), (0, 0, -0.03))
    key(f)

bpy.ops.object.mode_set(mode='OBJECT')
for a in actions:
    a.use_fake_user = True

# ---------------------------------------------------------------- check renders / export
if not EXPORT:
    sc.render.engine = 'BLENDER_WORKBENCH'
    sc.render.resolution_x = 420; sc.render.resolution_y = 560
    sc.display.shading.color_type = 'MATERIAL'
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.type = 'ORTHO'; cam.data.ortho_scale = 2.5
    views = {"front": ((0, -6, 1.0), (math.radians(90), 0, 0)),
             "side": ((6, 0, 1.0), (math.radians(90), 0, math.radians(90)))}
    shots = [("Sit", 0), ("Sit", 45), ("Idle", 0), ("WalkReach", 12), ("WalkReach", 36), ("Reach", 15)]
    for name, frame in shots:
        rig.animation_data.action = bpy.data.actions[name]
        sc.frame_set(frame)
        for vn, (loc, rot) in views.items():
            cam.location = loc; cam.rotation_euler = rot
            sc.render.filepath = SP + "pose_%s_%d_%s.png" % (name, frame, vn)
            bpy.ops.render.render(write_still=True)
else:
    import os
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    rig.animation_data.action = bpy.data.actions["Idle"]
    sc.frame_set(0)
    bpy.ops.object.select_all(action='DESELECT')
    for o in (rig, body, front):
        o.select_set(True)
    bpy.ops.export_scene.fbx(
        filepath=OUT, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
        apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
        add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X',
        bake_anim=True, bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
        bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        mesh_smooth_type='FACE', use_armature_deform_only=False)
    print("EXPORTED", OUT)
