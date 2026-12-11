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
#   cut100           the action of 'rig' ends at frame 99: each curve keeps its value at frame 99 and loses its keys
#                    after it
#   manual-range     the action of 'rig' gets a manual frame range of 0 to 99
#   move-object      the object 'rig' is moved by 1 along x
#   disable-viewport the object 'rig' is disabled in viewports and hidden (the monitor and the eye icon)
#   exclude-collection the object 'rig' is only in a new collection 'excluded', which the view layer excludes
#   python-driver    the location x of the first bone of 'rig' has a driver with a Python expression
#   follower         a copy of 'rig' named 'rig_follow' with no action, whose bone b__L_Hand__ has a Copy Rotation
#                    constraint to the bone b__R_Hand__ of 'rig'
#   unassign-slot    the object 'rig' keeps its action but has no slot of it assigned
#   rest-position    the armature of 'rig' is set to 'Rest Position' (Blender then shows the rest pose at every frame)
#   half-influence   the action of 'rig' has the influence 0.5 (with no NLA strip, Blender still plays it in full)
#   nla-strip        the object 'rig' gets an NLA track with one strip, of a copy of its action in which every key
#                    has half its value (the action of 'rig' still plays over it in full)
#   drop-hand-curves the action of 'rig' loses its curves for the bone b__R_Hand__ (a strip that was made before
#                    still has them)
#   tweak-mode       'rig' is in NLA tweak mode on a strip (use after nla-strip): the action of the armature cannot
#                    be changed then
#   time-stretch     the scene has time stretching 100 to 200 (frame 80 then shows the keys of frame 40)
#   stray-solo       a solo NLA track of 'rig' is removed by a script, which leaves the solo state of the armature
#                    set, and an empty track is added: Blender then plays no action, and no track is solo
#   mute-strips      every NLA strip of 'rig' is muted (Blender then does not play it)
#   solo-track       the object 'rig' gets an empty NLA track that is solo (Blender then plays that track alone, and
#                    not the action)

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


def cut100():
    action = rig().animation_data.action
    for curve in fcurves(action):
        value = curve.evaluate(99)
        points = curve.keyframe_points
        for index in reversed(range(len(points))):
            if points[index].co.x > 99.5:
                points.remove(points[index])
        if not any(abs(point.co.x - 99) < 0.5 for point in points):
            points.insert(99, value).interpolation = "CONSTANT"
        curve.update()


def manual_range():
    action = rig().animation_data.action
    action.use_frame_range = True
    action.frame_start = 0
    action.frame_end = 99


def move_object():
    rig().location.x += 1.0


def disable_viewport():
    obj = rig()
    obj.hide_viewport = True
    obj.hide_set(True)


def exclude_collection():
    obj = rig()
    collection = bpy.data.collections.new("excluded")
    bpy.context.scene.collection.children.link(collection)
    collection.objects.link(obj)
    for owner in list(obj.users_collection):
        if owner != collection:
            owner.objects.unlink(obj)
    bpy.context.view_layer.layer_collection.children["excluded"].exclude = True


def python_driver():
    obj = rig()
    bone = obj.pose.bones[0]
    driver = bone.driver_add("location", 0).driver
    driver.type = "SCRIPTED"
    # Not a simple expression: Blender needs Python to evaluate it, and --disable-autoexec blocks that.
    driver.expression = "__import__('math').sqrt(0.25)"


def follower():
    source = rig()
    follow = source.copy()
    follow.data = source.data.copy()
    follow.name = "rig_follow"
    follow.animation_data_clear()
    bpy.context.scene.collection.objects.link(follow)
    constraint = follow.pose.bones["b__L_Hand__"].constraints.new("COPY_ROTATION")
    constraint.target = source
    constraint.subtarget = "b__R_Hand__"


def unassign_slot():
    rig().animation_data.action_slot = None


def rest_position():
    rig().data.pose_position = "REST"


def half_influence():
    rig().animation_data.action_influence = 0.5


def nla_strip():
    data = rig().animation_data
    action = data.action.copy()
    action.name = "strip_action"
    for curve in fcurves(action):
        for point in curve.keyframe_points:
            point.co.y *= 0.5
        curve.update()
    track = data.nla_tracks.new()
    track.strips.new("strip", 0, action)


def drop_hand_curves():
    action = rig().animation_data.action
    for layer in action.layers:
        for strip in layer.strips:
            for bag in strip.channelbags:
                for curve in [c for c in bag.fcurves if '"b__R_Hand__"' in c.data_path]:
                    bag.fcurves.remove(curve)


def tweak_mode():
    data = rig().animation_data
    track = data.nla_tracks[0]
    data.nla_tracks.active = track
    track.select = True
    track.strips[0].select = True
    data.use_tweak_mode = True
    if not data.use_tweak_mode:
        fail("tweak mode could not be turned on")


def time_stretch():
    render = bpy.context.scene.render
    render.frame_map_old = 100
    render.frame_map_new = 200


def stray_solo():
    data = rig().animation_data
    track = data.nla_tracks.new()
    track.is_solo = True
    data.nla_tracks.remove(track)
    data.nla_tracks.new()


def mute_strips():
    for track in rig().animation_data.nla_tracks:
        for strip in track.strips:
            strip.mute = True


def solo_track():
    track = rig().animation_data.nla_tracks.new()
    track.name = "alone"
    track.is_solo = True


CHANGES = {
    "second-armature": second_armature,
    "fps24": fps24,
    "shift10": shift10,
    "extend40": extend40,
    "manual-range": manual_range,
    "cut100": cut100,
    "move-object": move_object,
    "disable-viewport": disable_viewport,
    "exclude-collection": exclude_collection,
    "python-driver": python_driver,
    "follower": follower,
    "unassign-slot": unassign_slot,
    "rest-position": rest_position,
    "half-influence": half_influence,
    "nla-strip": nla_strip,
    "drop-hand-curves": drop_hand_curves,
    "tweak-mode": tweak_mode,
    "time-stretch": time_stretch,
    "stray-solo": stray_solo,
    "mute-strips": mute_strips,
    "solo-track": solo_track,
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
