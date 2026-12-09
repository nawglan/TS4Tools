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
import re
import sys

import bpy
from mathutils import Matrix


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
        return data.action if data is not None else None
    action = bpy.data.actions.get(name)
    if action is None:
        names = sorted(a.name for a in bpy.data.actions)
        fail("the file has no action '" + name + "'; actions: " + (", ".join(names) if names else "none"))
    data = armature.animation_data or armature.animation_data_create()
    data.action = action
    # Blender 4.4 and later: an action holds the curves of one or more slots, and the object uses one of them.
    slots = getattr(action, "slots", None)
    if slots is not None and len(slots) > 0:
        data.action_slot = slots[0]
    return action


def to_game(matrix, parent_matrix, root_inverse):
    """t, r (x, y, z, w) and s of a bone relative to its parent, in game coordinates. A bone with no parent is relative
    to the root of the rig. A parent can have a zero scale (game clips do that), so its inverse is the safe one."""
    base = parent_matrix.inverted_safe() if parent_matrix is not None else root_inverse
    t, q, s = (base @ matrix).decompose()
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
        first = int(action.frame_range[0])
        last = int(action.frame_range[1])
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
        data = armature.animation_data
        counts = curve_key_counts(action, getattr(data, "action_slot", None) if data is not None else None)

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


MODES = {
    "version": mode_version,
    "echo": mode_echo,
    "read": mode_read,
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
