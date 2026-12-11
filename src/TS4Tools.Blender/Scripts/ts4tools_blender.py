# The script that TS4Tools runs inside Blender.
#
# TS4Tools embeds this file in TS4Tools.Blender.dll (BlenderRunner.cs). For each run it writes the file to a new
# temporary folder and starts Blender with:
#   blender --background --factory-startup --disable-autoexec --python-exit-code 1 [file.blend]
#           --python ts4tools_blender.py -- <mode> <arguments...>
# Blender passes the text after "--" to the script unchanged.
#
# Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
# legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
# exchange carries).
#
# Output rules: an expected failure prints one line "TS4TOOLS-ERROR: <text>" on stderr and exits with code 1. Lines
# that TS4Tools reads start with "TS4TOOLS-". The script must run on Blender 4.5 and later.

import json
import math
import re
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector


def script_arguments(argv):
    """The arguments after the first "--" of Blender's command line, or none."""
    if "--" not in argv:
        return []
    return argv[argv.index("--") + 1:]


def fail(message):
    print("TS4TOOLS-ERROR: " + message, file=sys.stderr, flush=True)
    sys.exit(1)


def mode_version(args):
    """Prints the version of Blender's Python API."""
    if args:
        fail("mode 'version' takes no arguments")
    print("TS4TOOLS-VERSION: " + bpy.app.version_string, flush=True)


def mode_echo(args):
    """For the tests of TS4Tools only: prints the path of this script and each argument, one per line, so that a test
    can see that the arguments arrive whole and that the temporary folder is removed after the run."""
    print("TS4TOOLS-SCRIPT: " + __file__, flush=True)
    for arg in args:
        print("TS4TOOLS-ECHO: " + arg, flush=True)


# The axis change from game coordinates to Blender: game (x, y, z) is Blender (x, -z, y). Rows of the matrix.
AXIS_CHANGE = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))

# Sims 4 Studio moves the armature 0.001 down (a bone is 0.001 long). The Blender matrix of a bone in armature space is
# ROOT_OFFSET @ AXIS_CHANGE @ W, where W is the game matrix of the bone from the root of the rig.
ROOT_OFFSET = Matrix.Translation((0.0, 0.0, -0.001))

# The pose curves that a clip channel fills, and their place in the curve key counts.
CURVE_PROPERTIES = {"location": 0, "rotation_quaternion": 1, "scale": 2}

POSE_BONE_PATH = re.compile(r'^pose\.bones\["((?:[^"\\]|\\.)*)"\]\.(\w+)$')


def parse_options(args, names):
    """Splits args into positional arguments and the values of the options in names ("--name value")."""
    positional = []
    options = {}
    i = 0
    while i < len(args):
        arg = args[i]
        if arg in names:
            if i + 1 >= len(args):
                fail("option " + arg + " needs a value")
            options[arg] = args[i + 1]
            i += 2
        elif arg.startswith("--"):
            fail("unknown option '" + arg + "'")
        else:
            positional.append(arg)
            i += 1
    return positional, options


def find_armature(name):
    """The armature object named name, or the only armature object of the file."""
    armatures = sorted(o.name for o in bpy.data.objects if o.type == "ARMATURE")
    listed = ", ".join(armatures) if armatures else "none"
    if name is not None:
        obj = bpy.data.objects.get(name)
        if obj is None or obj.type != "ARMATURE":
            fail("the file has no armature object '" + name + "'; armature objects: " + listed)
        return obj
    if len(armatures) != 1:
        fail("the file has " + str(len(armatures)) + " armature objects, use --armature to choose one: " + listed)
    return bpy.data.objects[armatures[0]]


def find_action(armature, name):
    """The action named name, assigned to the armature, or the action of the armature, or None."""
    if name is None:
        data = armature.animation_data
        action = data.action if data is not None else None
        if action is not None:
            assign_slot(armature, data, action, warn=True)
        return action
    action = bpy.data.actions.get(name)
    if action is None:
        names = sorted(a.name for a in bpy.data.actions)
        fail("the file has no action '" + name + "'; actions: " + (", ".join(names) if names else "none"))
    data = armature.animation_data or armature.animation_data_create()
    data.action = action
    assign_slot(armature, data, action, warn=False)
    return action


def assign_slot(armature, data, action, warn):
    """Blender 4.4 and later: an action holds the curves of one or more slots, and the object uses one of them. With no
    slot assigned, the action does not move the armature, and every frame would give the rest pose. Then this assigns
    the slot that the object used last (Blender keeps its identifier), or else the first slot for an object, and with
    warn says so; with no slot for an object, it stops."""
    slots = getattr(action, "slots", None)
    if slots is None or len(slots) == 0 or data.action_slot is not None:
        return
    fitting = [s for s in slots if s.target_id_type in ("OBJECT", "UNSPECIFIED")]
    if not fitting:
        fail("the action '" + action.name + "' has no slot for an object, so it cannot move the armature '"
             + armature.name + "'")
    last = getattr(data, "last_slot_identifier", "")
    slot = next((s for s in fitting if s.identifier == last), fitting[0])
    data.action_slot = slot
    if warn:
        print("TS4TOOLS-WARNING: the armature '" + armature.name + "' has no slot of the action '" + action.name
              + "' assigned; the slot '" + slot.identifier + "' is used", flush=True)


def to_game_matrix(matrix, parent_matrix, root_inverse):
    """The matrix of a bone relative to its parent, in game coordinates. A bone with no parent is relative to the root
    of the rig. A parent can have a zero scale (game clips do that), so its inverse is the safe one."""
    base = parent_matrix.inverted_safe() if parent_matrix is not None else root_inverse
    return base @ matrix


def to_game(matrix, parent_matrix, root_inverse):
    """t, r (x, y, z, w) and s of a bone relative to its parent, in game coordinates (see to_game_matrix)."""
    t, q, s = to_game_matrix(matrix, parent_matrix, root_inverse).decompose()
    return [t.x, t.y, t.z], [q.x, q.y, q.z, q.w], [s.x, s.y, s.z]


def action_fcurves(action, slot):
    """The curves of the action for the slot (all slots when slot is None)."""
    if not hasattr(action, "layers"):
        return list(action.fcurves)
    curves = []
    for layer in action.layers:
        for strip in layer.strips:
            for bag in getattr(strip, "channelbags", []):
                if slot is None or bag.slot_handle == slot.handle:
                    curves.extend(bag.fcurves)
    return curves


def curve_key_counts(action, slot):
    """For each bone with pose curves: the largest key count of its location, rotation_quaternion and scale curves."""
    counts = {}
    for curve in action_fcurves(action, slot):
        match = POSE_BONE_PATH.match(curve.data_path)
        if match is None or match.group(2) not in CURVE_PROPERTIES:
            continue
        bone = bpy.utils.unescape_identifier(match.group(1))
        entry = counts.setdefault(bone, [0, 0, 0])
        index = CURVE_PROPERTIES[match.group(2)]
        entry[index] = max(entry[index], len(curve.keyframe_points))
    return counts


def make_visible(armature):
    """Blender evaluates only the objects that the view layer shows: the pose of a hidden armature is the rest pose or
    an old pose. In this session, which is never saved, the armature is made visible where one property of the object
    hides it (disabled in viewports, or hidden with the eye icon). An armature that is still not visible (its
    collection is excluded from the view layer or hidden) stops the read."""
    armature.hide_viewport = False
    try:
        armature.hide_set(False)
    except RuntimeError:
        pass  # The object is not in the view layer; visible_get below says so.
    bpy.context.view_layer.update()
    if not armature.visible_get():
        fail("the armature '" + armature.name + "' is not visible in the view layer, so Blender does not move it;"
             " include its collection in the view layer and make the collection visible, then save the file")


def use_pose_position(armature):
    """Makes the action move the armature, where a switch of the file stops that. The session is never saved.

    An armature in 'Rest Position' (a switch of the armature data, used to look at the bind pose) shows its rest pose
    at every frame, so every tick of the clip would be the rest pose. The armature is set to 'Pose Position', with a
    warning.

    A solo NLA track (the star of a track) makes Blender play that track alone: the action of the armature and the
    other tracks are off. With an empty solo track every frame is the rest pose. Solo is turned off, with a warning.

    NLA strips change the pose too: Blender blends them with the action, and only then does the influence of the
    action count (with no strip, Blender plays the action in full, whatever its influence is). The read takes the pose
    as Blender shows it, as for a constraint, and a warning says that strips are part of it."""
    if armature.data.pose_position != "POSE":
        armature.data.pose_position = "POSE"
        print("TS4TOOLS-WARNING: the armature '" + armature.name + "' is in rest position; the read uses pose"
              " position, so that the action moves the armature", flush=True)
    data = armature.animation_data
    if data is None or not data.use_nla:
        return
    solo = [track for track in data.nla_tracks if track.is_solo]
    if solo:
        for track in solo:
            track.is_solo = False
        if any(track.is_solo for track in data.nla_tracks):
            fail("the armature '" + armature.name + "' has the solo NLA track '" + solo[0].name + "', so Blender"
                 " does not play its action; turn solo off (the star of the track) and save the file")
        print("TS4TOOLS-WARNING: the armature '%s' has the solo NLA track '%s', so Blender plays that track alone and"
              " not the action; the read turns solo off, so that the action moves the armature"
              % (armature.name, solo[0].name), flush=True)
    # Blender plays the strips that are not muted, of the tracks that are not muted.
    strips = sum(1 for track in data.nla_tracks if not track.mute for strip in track.strips if not strip.mute)
    if strips == 0:
        return
    influence = getattr(data, "action_influence", 1.0)
    text = ("TS4TOOLS-WARNING: the armature '%s' has %d NLA strip(s); Blender blends them with the action, and the"
            " result holds that blended movement" % (armature.name, strips))
    if influence < 1.0 - 1e-6:
        text += " (the action has the influence %g)" % influence
    print(text, flush=True)


def key_frame_range(action, slot):
    """The first and the last frame that hold a key in the curves of the action for the slot, or None when the curves
    have no key. The keys give the length of a clip, as in a Sims 4 Studio file; a manual frame range of the action is
    not used, because a user who adds or moves keys in Blender does not change it."""
    frames = [point.co.x for curve in action_fcurves(action, slot) for point in curve.keyframe_points]
    if not frames:
        return None
    return int(round(min(frames))), int(round(max(frames)))


def mode_read(args):
    """read <out.json> [--armature <name>] [--action <name>]: writes the armature and its action as an exchange file.

    Each bone becomes its transform relative to its parent in game coordinates: inverse(parent) @ bone, and for a bone
    with no parent inverse(ROOT_OFFSET @ AXIS_CHANGE) @ bone. The rest pose uses Bone.matrix_local; each frame of the
    action uses PoseBone.matrix, the final matrix with constraints. The file is opened and never saved."""
    positional, options = parse_options(args, ("--armature", "--action"))
    if len(positional) != 1:
        fail("mode 'read' takes one output path")
    out_path = positional[0]

    armature = find_armature(options.get("--armature"))
    action = find_action(armature, options.get("--action"))
    make_visible(armature)
    use_pose_position(armature)

    scene = bpy.context.scene
    fps = scene.render.fps / scene.render.fps_base
    if abs(fps - 30.0) > 1e-6:
        fail("the scene runs at %g frames per second, a clip needs 30" % fps)

    bpy.context.view_layer.update()
    world = armature.matrix_world
    if any(abs(world[row][col] - (1.0 if row == col else 0.0)) > 1e-6 for row in range(4) for col in range(4)):
        print("TS4TOOLS-WARNING: the armature object '" + armature.name + "' is moved, rotated or scaled in the scene;"
              " the values are read relative to the armature, so that change is not in the result", flush=True)

    root_inverse = (ROOT_OFFSET @ AXIS_CHANGE).inverted()
    bones = list(armature.data.bones)
    index = {bone.name: i for i, bone in enumerate(bones)}
    parents = [index[bone.parent.name] if bone.parent is not None else -1 for bone in bones]

    rest = []
    for i, bone in enumerate(bones):
        parent = bones[parents[i]].matrix_local if parents[i] >= 0 else None
        t, r, s = to_game(bone.matrix_local, parent, root_inverse)
        rest.append({"name": bone.name, "parent": parents[i], "t": t, "r": r, "s": s})

    tick_count = 0
    tracks = []
    counts = {}
    if action is not None:
        data = armature.animation_data
        slot = getattr(data, "action_slot", None) if data is not None else None
        keys_range = key_frame_range(action, slot)
        if keys_range is None:
            # No key: the frame range of the action is all there is.
            first, last = int(action.frame_range[0]), int(action.frame_range[1])
        else:
            first, last = keys_range
            if action.use_frame_range and (first < round(action.frame_start) or last > round(action.frame_end)):
                print("TS4TOOLS-WARNING: the action '%s' has the manual frame range %d to %d, but its keys lie from"
                      " frame %d to %d; the keys give the length of the clip"
                      % (action.name, round(action.frame_start), round(action.frame_end), first, last), flush=True)
        tick_count = last - first + 1
        if tick_count < 1 or tick_count > 65535:
            fail("the action '" + action.name + "' has %d frames, a clip has 1 to 65535" % tick_count)
        pose_bones = [armature.pose.bones[bone.name] for bone in bones]
        keys = [([], [], []) for _ in bones]
        for frame in range(first, last + 1):
            scene.frame_set(frame)
            tick = frame - first
            matrices = [pose_bone.matrix.copy() for pose_bone in pose_bones]
            for i, matrix in enumerate(matrices):
                parent = matrices[parents[i]] if parents[i] >= 0 else None
                t, r, s = to_game(matrix, parent, root_inverse)
                keys[i][0].append([tick] + t)
                keys[i][1].append([tick] + r)
                keys[i][2].append([tick] + s)
        tracks = [{"bone": i, "t": t, "r": r, "s": s} for i, (t, r, s) in enumerate(keys)]
        counts = curve_key_counts(action, slot)

    if bpy.app.autoexec_fail:
        print("TS4TOOLS-WARNING: the file has scripts or drivers that did not run (Blender runs with"
              " --disable-autoexec), so the values can differ from what Blender shows", flush=True)

    document = {
        "format": "ts4tools-blender-exchange",
        "version": 1,
        "clipName": action.name if action is not None else None,
        "tickCount": tick_count,
        "tickLength": 1.0 / 30.0,
        "bones": rest,
        "tracks": tracks,
        "armature": armature.name,
        "action": action.name if action is not None else None,
        "curveKeyCounts": counts,
    }
    try:
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(document, f, separators=(",", ":"), allow_nan=False)
    except ValueError:
        fail("a bone value of the armature is not a finite number")
    except OSError as e:
        fail("cannot write " + out_path + ": " + e.strerror)


def game_local(t, r, s):
    """The game matrix of a bone relative to its parent: translation t, rotation r (x, y, z, w), scale s. A rotation
    of length zero is the identity, as in ClipAnimation.RotationAt."""
    q = Quaternion((r[3], r[0], r[1], r[2]))
    q = q.normalized() if q.magnitude > 1e-12 else Quaternion()
    return Matrix.LocRotScale(Vector(t), q, Vector(s))


def new_curves(action, armature):
    """The curve collection of the action for the armature: Blender 4.4 and later keep the curves of an action in a
    channelbag of the strip of a layer, one for each slot. The minimum version (4.5) has this interface, so there is no
    code path for the older action.fcurves."""
    slot = action.slots.new(id_type="OBJECT", name=armature.name)
    armature.animation_data.action_slot = slot
    strip = action.layers.new(action.name).strips.new(type="KEYFRAME")
    return strip.channelbag(slot, ensure=True).fcurves


def add_curve(curves, bone, prop, index, keys):
    """One curve of the pose bone with one constant keyframe for each (frame, value)."""
    curve = curves.new('pose.bones["%s"].%s' % (bpy.utils.escape_identifier(bone), prop), index=index,
                       group_name=bone)
    points = curve.keyframe_points
    points.add(len(keys))
    points.foreach_set("co", [c for key in keys for c in key])
    for point in points:
        point.interpolation = "CONSTANT"
    curve.update()
    return curve


def set_rest_matrix(edit_bone, matrix):
    """Sets the head, tail and roll of an edit bone from a matrix in armature space.

    EditBone.matrix computes the roll in single precision, and for some directions of a 0.001 long bone its result
    turns the bone by up to 1e-3 around its axis (the hand twist bones of auRig). So the roll is computed again: the
    angle around the bone axis from the x axis that Blender gives the bone with roll 0 to the x axis of the matrix.
    Blender makes the rest matrix from head, tail and roll with the same function, so the result is exact to single
    precision."""
    edit_bone.matrix = matrix
    edit_bone.roll = 0.0
    zero = edit_bone.matrix
    x0 = zero.col[0].to_3d()
    axis = zero.col[1].to_3d()
    wanted = matrix.col[0].to_3d().normalized()
    edit_bone.roll = math.atan2(x0.cross(wanted).dot(axis), x0.dot(wanted))


def key_at(curves, frame, held_of):
    """Makes sure that a key lies at the frame: if no curve has one there, adds one to the first curve, with the value
    of the key that held_of picks from its keys (the curves are constant, so a value holds). Returns nothing."""
    if any(abs(point.co.x - frame) < 0.5 for curve in curves for point in curve.keyframe_points):
        return
    curve = curves[0]
    held = held_of(curve.keyframe_points, key=lambda point: point.co.x).co.y
    point = curve.keyframe_points.insert(frame, held)
    point.interpolation = "CONSTANT"
    curve.update()


def keys_give_the_length(action, curves, tick_count):
    """Makes the keys give the length of the clip, because mode 'read' takes the first key as tick 0 and the last key
    as the last tick. If no curve has a key at the last tick, one is added there with the value of the last key. If no
    curve has a key at frame 0, one is added there with the value of the first key (a value holds before the first key
    too). Planned difference from the clip's own frames: a clip whose channels all end before its last tick, or all
    start after tick 0, gets this one key more. Without it such a clip comes back shorter, and in the second case
    earlier. No clip of the game starts late. With no curve at all there is no key to add, so the action gets a manual
    frame range instead."""
    if not curves:
        action.use_frame_range = True
        action.frame_start = 0
        action.frame_end = tick_count - 1
        return
    key_at(curves, 0, min)
    key_at(curves, tick_count - 1, max)


def mode_build(args):
    """build <in.json> <out.blend>: makes a new file with the rig and the animation of an exchange file.

    The rest matrix of a bone in armature space is ROOT_OFFSET @ AXIS_CHANGE @ W, where W is the game matrix of the bone
    from the root (the inverse of mode_read). A pose curve holds the difference from the rest pose:
    M = inverse(L_rest) @ L_key, with both matrices in game coordinates relative to the parent."""
    positional, _ = parse_options(args, ())
    if len(positional) != 2:
        fail("mode 'build' takes an input and an output path")
    in_path, out_path = positional
    try:
        with open(in_path, "r", encoding="utf-8") as f:
            document = json.load(f)
    except (OSError, ValueError) as e:
        fail("cannot read " + in_path + ": " + str(e))

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    # A rig alone gets 30 frames per second too, so that mode 'read' accepts the file.
    scene.render.fps = 30
    scene.render.fps_base = 1

    data = bpy.data.armatures.new("rig")
    armature = bpy.data.objects.new("rig", data)
    scene.collection.objects.link(armature)
    bpy.context.view_layer.objects.active = armature
    armature.select_set(True)

    bones = document["bones"]
    names = set()
    for i, bone in enumerate(bones):
        if bone["name"] in names:
            fail("the bone name " + bone["name"] + " is used twice")
        names.add(bone["name"])
        if not -1 <= bone["parent"] < len(bones) or bone["parent"] == i:
            fail("bone " + bone["name"] + " has the parent %d, which is not -1 or another bone" % bone["parent"])
    rest = [game_local(b["t"], b["r"], b["s"]) for b in bones]
    world = [None] * len(bones)

    def world_of(i):
        # Iterative, so that a deep parent chain cannot reach the recursion limit of Python.
        chain = []
        while i >= 0 and world[i] is None:
            if len(chain) > len(bones):
                fail("the parent chain of bone " + bones[chain[0]]["name"] + " has a cycle")
            chain.append(i)
            i = bones[i]["parent"]
        for j in reversed(chain):
            parent = bones[j]["parent"]
            world[j] = world[parent] @ rest[j] if parent >= 0 else rest[j]
        return world[chain[0]] if chain else world[i]

    root = ROOT_OFFSET @ AXIS_CHANGE
    bpy.ops.object.mode_set(mode="EDIT")
    edit_bones = []
    for i, bone in enumerate(bones):
        edit_bone = data.edit_bones.new(bone["name"])
        # The matrix keeps the length of the bone: 0.001, as in a Sims 4 Studio export.
        edit_bone.head = (0.0, 0.0, 0.0)
        edit_bone.tail = (0.0, 0.001, 0.0)
        set_rest_matrix(edit_bone, root @ world_of(i))
        edit_bones.append(edit_bone)
    for i, bone in enumerate(bones):
        edit_bones[i].use_connect = False
        if bone["parent"] >= 0:
            edit_bones[i].parent = edit_bones[bone["parent"]]
    bpy.ops.object.mode_set(mode="OBJECT")

    for pose_bone in armature.pose.bones:
        pose_bone.rotation_mode = "QUATERNION"

    # The curves are relative to the rest pose as Blender stores it (head, tail and roll in single precision, which
    # differs from the game rest by up to 1e-4), so that the pose of each key is the game value.
    root_inverse = root.inverted()
    stored = [data.bones[b["name"]] for b in bones]
    stored_rest = [to_game_matrix(bone.matrix_local, bone.parent.matrix_local if bone.parent else None, root_inverse)
                   for bone in stored]

    tick_count = document["tickCount"]
    if tick_count > 0:
        scene.frame_start = 0
        # One frame more than the keys, as in a Sims 4 Studio file: its export of a clip of 166 ticks has the keys on
        # frames 0 to 165 and the scene range 0 to 166 (13 ticks: keys 0 to 12, scene 0 to 13). The scene range does not
        # give the length of the clip on the way back: the keys do (key_frame_range).
        scene.frame_end = tick_count
        action = bpy.data.actions.new(document["clipName"] or "clip")
        armature.animation_data_create().action = action
        # The keys give the length of the clip, as in a Sims 4 Studio file, so the action has no manual frame range: a
        # user who adds keys after the end or moves the keys in Blender changes the length, and mode 'read' sees it.
        curves = new_curves(action, armature)
        made = []
        for track in document["tracks"]:
            i = track["bone"]
            name = bones[i]["name"]
            b = bones[i]
            inverse_rest = stored_rest[i].inverted_safe()
            if track.get("t"):
                values = [(inverse_rest @ game_local(k[1:4], b["r"], b["s"])).to_translation() for k in track["t"]]
                for axis in range(3):
                    made.append(add_curve(curves, name, "location", axis,
                                          [(k[0], v[axis]) for k, v in zip(track["t"], values)]))
            if track.get("r"):
                values = []
                for k in track["r"]:
                    q = (inverse_rest @ game_local(b["t"], k[1:5], b["s"])).to_quaternion()
                    # Blender blends neighbouring keys component by component: keep each key on the side of the key
                    # before it.
                    if values and values[-1].dot(q) < 0:
                        q.negate()
                    values.append(q)
                for axis in range(4):
                    made.append(add_curve(curves, name, "rotation_quaternion", axis,
                                          [(k[0], v[axis]) for k, v in zip(track["r"], values)]))
            if track.get("s"):
                # Planned difference from Sims 4 Studio, which writes no scale curves: with them, a scale channel
                # survives a round trip.
                rest_scale = b["s"]
                for axis in range(3):
                    made.append(add_curve(curves, name, "scale", axis,
                                          [(k[0], k[1 + axis] / rest_scale[axis] if rest_scale[axis] != 0
                                            else k[1 + axis]) for k in track["s"]]))
        keys_give_the_length(action, made, tick_count)

    try:
        bpy.ops.wm.save_as_mainfile(filepath=out_path, compress=True)
    except RuntimeError as e:
        fail("cannot write " + out_path + ": " + str(e))


MODES = {
    "version": mode_version,
    "echo": mode_echo,
    "read": mode_read,
    "build": mode_build,
}


def main():
    # Arguments and paths can hold any character: write UTF-8 whatever the locale of the system is.
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    args = script_arguments(sys.argv)
    if not args:
        fail("no mode given")
    mode = MODES.get(args[0])
    if mode is None:
        fail("unknown mode '" + args[0] + "'")
    mode(args[1:])


main()
