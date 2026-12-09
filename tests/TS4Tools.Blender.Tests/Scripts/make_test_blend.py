# For the tests of TS4Tools only: makes a changed copy of a .blend, for the cases that need a change inside Blender.
#
# TestBlendMaker.cs starts Blender with the arguments of the plan:
#   blender --background --factory-startup --disable-autoexec --python-exit-code 1 <source.blend>
#           --python make_test_blend.py -- <output.blend> <change> [<change>...]
# The script applies the changes in order and saves a copy to <output.blend>. It never saves the source file.
#
# Source: no legacy counterpart (s4pe has no Blender support). Nearest legacy code:
# legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs (the channel container that the Blender
# exchange carries).
#
# Changes:
#   second-armature  a copy of the object 'rig' named 'rig_child', with a copy of its action named 'second'
#   fps24            the scene runs at 24 frames per second
#   shift10          every key of the action of 'rig' is 10 frames later, as a user moves them in Blender (the frame
#                    range of the action, if one is set, stays)
#   extend40         one key 40 frames after the last key of the action of 'rig', on the location x curve of the
#                    first bone that has one (the frame range of the action, if one is set, stays)
#   manual-range     the action of 'rig' gets a manual frame range of 0 to 99
#   move-object      the object 'rig' is moved by 1 along x
#   unassign-slot    the object 'rig' keeps its action but has no slot of it assigned

import os
import sys

import bpy


def fail(message):
    print("MAKE-TEST-BLEND-ERROR: " + message, file=sys.stderr, flush=True)
    sys.exit(1)


def rig():
    obj = bpy.data.objects.get("rig")
    if obj is None or obj.type != "ARMATURE":
        fail("the file has no armature object 'rig'")
    return obj


def fcurves(action):
    curves = []
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                curves.extend(bag.fcurves)
    return curves


def second_armature():
    source = rig()
    child = source.copy()
    child.data = source.data.copy()
    child.name = "rig_child"
    bpy.context.scene.collection.objects.link(child)
    second = source.animation_data.action.copy()
    second.name = "second"
    child.animation_data.action = second
    child.animation_data.action_slot = second.slots[0]


def fps24():
    bpy.context.scene.render.fps = 24
    bpy.context.scene.render.fps_base = 1


def shift10():
    action = rig().animation_data.action
    for curve in fcurves(action):
        for point in curve.keyframe_points:
            point.co.x += 10
            point.handle_left.x += 10
            point.handle_right.x += 10
        curve.update()


def extend40():
    action = rig().animation_data.action
    curves = fcurves(action)
    last = max(point.co.x for curve in curves for point in curve.keyframe_points)
    curve = next(c for c in curves if c.data_path.endswith(".location") and c.array_index == 0)
    curve.keyframe_points.insert(last + 40, curve.keyframe_points[-1].co.y + 0.1)
    curve.update()


def manual_range():
    action = rig().animation_data.action
    action.use_frame_range = True
    action.frame_start = 0
    action.frame_end = 99


def move_object():
    rig().location.x += 1.0


def unassign_slot():
    rig().animation_data.action_slot = None


CHANGES = {
    "second-armature": second_armature,
    "fps24": fps24,
    "shift10": shift10,
    "extend40": extend40,
    "manual-range": manual_range,
    "move-object": move_object,
    "unassign-slot": unassign_slot,
}


def main():
    argv = sys.argv
    args = argv[argv.index("--") + 1:] if "--" in argv else []
    if len(args) < 2:
        fail("usage: -- <output.blend> <change> [<change>...]")
    output = os.path.abspath(args[0])
    if bpy.data.filepath and os.path.abspath(bpy.data.filepath) == output:
        fail("the output is the source file")
    for change in args[1:]:
        if change not in CHANGES:
            fail("unknown change '" + change + "'; changes: " + ", ".join(sorted(CHANGES)))
        CHANGES[change]()
    # copy=True: the open file stays the source, and only the copy is written.
    bpy.ops.wm.save_as_mainfile(filepath=output, copy=True, check_existing=False)


main()
