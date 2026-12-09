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

import sys

import bpy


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


MODES = {
    "version": mode_version,
    "echo": mode_echo,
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
