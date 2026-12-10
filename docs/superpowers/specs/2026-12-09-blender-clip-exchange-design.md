# Design: TS4Tools exports a clip to a `.blend` and imports it back, with Blender as an optional tool

Status: draft for approval, 2026-12-09. Nothing is built.

TS4Tools gets two new operations. Export turns an animation clip and its rig into a `.blend` file. Import reads an
animation out of a `.blend` file and writes it into a clip in a package. TS4Tools does the `.blend` part by starting
Blender in the background, so the feature works only where Blender is installed. The first version covers clips and
rigs, in the library and the `ts4tools` command-line tool.

The main risk is in TS4Tools, not in Blender. No code today turns the numbers that a clip stores into bone positions
and rotations. The first step of the build proves that conversion against files that Sims 4 Studio made.

## Why

The request: TS4Tools must be able to "extract blender files and put them back", as in the tutorial
[Transferring animations between rigs](https://simplyanjuta.tumblr.com/post/762229347387162624/transferring-animations-between-rigs-eg-adult),
and "maybe a tool like" [blender-transfer-animation](https://github.com/nawglan/blender-transfer-animation) to work
with the files.

The user did not state the reason. My reading is that this route needs Sims 4 Studio today, and that TS4Tools is to
replace it for this job.

## What the user decided

- A dependency on Blender is acceptable. The feature is optional and is available when Blender is available.
- Blender 5.3.1 is installed for this work at `/mnt/ai/blender/blender-5.3.1-linux-x64/blender`.
- TS4Tools runs Blender (approach 1 below). The user answered the choice of approach by installing Blender, not in
  words. I took that as the choice.

All other decisions in this document are my calls. Each one is marked "My call".

## Goals

1. Export a clip and a rig from packages to a `.blend` file that has the layout of a Sims 4 Studio export.
2. Export a rig alone to a `.blend` file. The transfer script needs such a file as its target.
3. Import the animation of one armature in a `.blend` file into a clip, and save the result to a new package.
4. Import accepts a `.blend` file that Sims 4 Studio made.
5. On a machine without Blender, the new commands stop with a clear error. All other commands work as they do today.
6. The file that TS4Tools and Blender exchange is a documented format, so that a Blender add-on can use it later.

## Not in the first version

- Body meshes. A Sims 4 Studio export also holds the sim body. Without it, the `.blend` shows bones only. That is
  enough for the transfer script, but it is poor for animation work by hand. My call: meshes are the second version.
- The application (`TS4Tools.UI`). My call: the library and the CLI come first, and a menu item follows.
- A Blender add-on.
- The transfer between rigs itself. Import records the final pose of each frame, with constraints applied. That
  replaces step 3 of the tutorial ("Bake Action"). Steps 1 and 2 stay with the user or with the transfer script. My
  call: a `retarget` command that does those steps in the same Blender run is a later feature.
- Animals, objects and other rigs are not excluded, but only the adult and the child human rigs are tested.

## What must not happen

- TS4Tools writes the bytes of a `.blend` file itself. The format has no stable specification.
- An existing command needs Blender.
- The released single-file `ts4tools` executable stops being a single file.
- A tool or a test writes to the game install or to a Mods folder.
- Blender runs a script that is stored inside a `.blend` file from another person.
- The name of a third-party mod or of its author enters the repository.

## Facts that the design rests on

I found these in the repository and on this machine on 2026-12-09.

- `ClipResource` (type `0x6B20C4F3`) parses a clip into channels and frames. Each channel has a target hash, an
  offset, a scale, a value format and a list of frames. All 9,917 clips in `ClientFullBuild0.package` parse into this
  structure.
- A frame holds quantized indices (`ClipFrame.Indices`) and flags. No code in TS4Tools turns them into real values.
  The legacy Sims 4 code does not either. The nearest code is the legacy Sims 3 clip reader, which computes
  `value = packed * scale + offset` (`s4pi Wrappers/AnimationResources/S3CLIP/Frame.cs` lines 173-180).
- The formats that matter are few. In `ClientFullBuild0.package`, bone rotations use
  `F4SuperHighPrecisionQuaternion` (817,198 channels) and bone translations use `F3HighPrecisionNormalized`
  (292,592 channels). Constant channels use the `Zero`, `One` and `QuaternionIdentity` formats.
- Game clips hold IK channels (data that pins a hand or a foot to a target). The copy of the clip
  `a_motive_bladder_idle_dance_x` that the game uses (in a `ClientDeltaBuild` package) has 152 channels, and 21 of
  them are IK channels. The old copy in `ClientFullBuild0.package` has 176 and 45. Correction after the final review:
  the game reads `ClientDeltaBuild*.package` (priority -20 in `Data/Client/Resource.cfg`) before
  `ClientFullBuild*.package` (-30), and every clip of `ClientFullBuild0.package` has a newer copy in a delta build.
- `RigResource` (type `0x8EAF13DE`) parses a rig into bones with a name, a hash, a parent, a position, a rotation
  and a scale. The game finds a rig by the FNV-64 hash of its lower-case name. `auRig` (adult) is instance
  `D057FCC534C1BCBB` and `cuRig` (child) is instance `2183C4B327C38FC9`. Both are in `ClientFullBuild0.package` and
  in `ClientDeltaBuild0.package`.
- A clip header (CLHD, type `0xBC4A5044`) copies the start of its clip. Some headers also copy two channels of the
  target `0x2AF0A8AE` (`ClipHeaderResource.cs` remarks).
- The clip tick is 1/30 second in the clips that I read.
- A Sims 4 Studio export (two samples, saved by Blender 4.5) has this layout:
  - one armature object named `rig`, with 165 bones that have the game names (`b__ROOT_bind__`)
  - each bone is 0.001 long, is not connected to its parent and uses quaternion rotation
  - Z is up. `b__ROOT_bind__` is at height 1.0112 on the adult rig and 0.6920 on the child rig. These are the two
    numbers of the tutorial and of the transfer script.
  - one action that has the name of the clip, with one slot, and with `location` and `rotation_quaternion` curves
    only (no scale curves)
  - the scene runs at 30 frames per second, and frame 0 is the first tick
  - body meshes that are children of `rig`, and an empty object named `bone_bone_shape`
  - no custom properties that Blender 5.3 shows. Clip events and IK data are not in the file.
- Two newer Sims 4 Studio exports of game clips (saved by Blender 5.3) add these facts:
  - Only the bones that have channels in the clip have curves (97 bones for the dance clip). The IK channels of
    the clip have no curves.
  - A curve has keys at the frames of its channel, not at each tick (160 keys for 166 ticks on one curve). The keys
    use constant interpolation.
  - The armature has 330 bones: the 165 bones of the older samples, at the same positions, and a copy of each with
    the suffix `.001`, no parent and no curves. I take the copies as a fault of that export. TS4Tools does not
    make them. Import writes no channel for them, because they stay at rest (see the channel rule of import).
- Blender 5.0 removed `Action.fcurves`. Blender 5.3.1 reads the curves of the samples through
  `action.layers[].strips[].channelbags[].fcurves`.
- The Blender add-on "S4AnimTools" that the tutorial names is not public on GitHub today. No public code for the
  Sims 4 value formats is at hand.

## Proven before the plan

Scratch scripts on 2026-12-09 settled the two unknowns. The scripts are not in the repository. The tests of the
plan repeat each proof.

- Decoding. `value[i] = Offset + sign[i] * Scale * index[i] / max`. `sign[i]` is -1 if bit `i` of the frame flags
  is set, else +1. `max` is 1023 for `F3HighPrecisionNormalized` and 4095 for `F4SuperHighPrecisionQuaternion`. A
  channel with no frames (`F3Zero`, `F4Zero`) has each component equal to `Offset`. `F4QuaternionIdentity` is
  (0, 0, 0, 1). `F3` reads `palette[index]` in place of `index / max` (342 channels in the base game, tested only
  by the walk clip).
- A value holds until the next frame. Blender keys with constant interpolation show the same.
- Flag bits 4 to 7 occur in game frames. Their meaning is not known. The proofs pass without them, and
  Sims 4 Studio does not write them.
- The decoded game clip and the decoded Sims 4 Studio clip agree within 0.002 for each translation and each rotation
  value. Correction after the final review: this proof first compared the Sims 4 Studio clip with the old copy in
  `ClientFullBuild0.package`, found differences of up to 0.088 in four eyelid bones (`b__L_LoLid__`, `b__R_LoLid__`,
  `b__L_UpLid__`, `b__R_UpLid__`), and concluded that Sims 4 Studio changes those bones. That was a wrong reading.
  Sims 4 Studio read the copy that the game uses, in a `ClientDeltaBuild` package, and its clip equals that copy in
  every bone (largest difference 0.0002). The eyelid bones differ only between the old full-build copy and the
  current delta-build copy. The tests compare with the delta copy and skip no bone.
- Bone conversion. Game (x, y, z) is Blender (x, -z, y). The Blender matrix of a bone, in armature space, is
  `Translation(0, 0, -0.001) * C * W`, where `C` is that axis change and `W` is the game matrix of the bone from
  the root. A bone is 0.001 long. This gives the rest matrices of the Sims 4 Studio file within 0.00007, and the
  pose matrices of all 166 frames of the dance clip within 0.0008. (The first measurement excluded the eyelid bones
  for the wrong reason above; the tests now compare every bone of the delta copy within 0.001.)
- Curve values. The pose value of a bone is `inverse(L_rest) * L_pose`, with both matrices in game coordinates and
  relative to the parent. Its translation is the `location` curve and its rotation is the `rotation_quaternion`
  curve. No axis change applies to them.
- The channel target of a bone is `FnvHash.Fnv32Lower(name)`.
- `Duration = (ticks - 1) * tick length` holds for all 9,917 clips of `ClientFullBuild0.package`, and the tick
  length is 1/30 second in all of them. Each bone channel has its first frame at tick 0.

## Approaches

1. TS4Tools runs Blender (chosen). TS4Tools converts the clip to an exchange file and starts
   `blender --background` with a Python script that the executable carries. Import runs the same route backward. The
   result is a real `.blend` file from one command. The costs are one Blender start for each call, and a Python
   script that must follow changes in Blender's Python interface.
2. A Blender add-on. The user installs an add-on that reads and writes the exchange file from Blender's File menu.
   TS4Tools never starts Blender. The costs are a manual step in each direction and an install for each user.
3. glTF, an open 3D format that Blender imports without an add-on. TS4Tools writes it in C#, with no Blender and no
   Python. But Blender's importer changes bone axes and rest poses, the file does not have the Sims 4 Studio layout,
   and the transfer script does not accept it.

Dropped: TS4Tools writes `.blend` bytes in C#. See "What must not happen".

Approach 1 was chosen because it gives the files that the tutorial and the script expect. Its script and its exchange
file are also the parts that approach 2 needs.

## The design

### Parts

| Part | Where | What it does |
|---|---|---|
| Clip value codec | `src/TS4Tools.Wrappers/ClipResource/` | Turns the frames of a channel into real values, and real values into frames |
| Clip animation model | `src/TS4Tools.Wrappers/ClipResource/` | For each bone, the translation, rotation and scale at each tick, in game coordinates |
| Exchange file | new project `src/TS4Tools.Blender` | Reads and writes one JSON file that holds a rig and, optionally, one animation |
| Blender scripts | embedded in `TS4Tools.Blender` | `build_blend.py` makes a `.blend` from an exchange file. `read_blend.py` makes an exchange file from a `.blend` |
| Blender runner | `TS4Tools.Blender` | Finds Blender, reads its version, starts it, enforces a time limit and returns its output |
| CLI command | `src/TS4Tools.Cli/Commands/` | `ts4tools blender <action>` |

My call: a new project `TS4Tools.Blender`, because process start and Python scripts do not belong in the wrappers.
The CLI refers to it. The scripts are embedded resources, and the runner writes them to a private temporary folder
for each run. The released executable stays a single file.

JSON comes from `System.Text.Json`, which is part of .NET. The design adds no package dependency.

### Export

`ts4tools blender export <package> <clip> <out.blend> [--rig <name|key>] [--rigs <path>[,..]] [--blender <path>] [--force]`

1. Read the clip. Find the rig: by `--rig`, or else by the age letter at the start of the clip name. Look for the rig
   in `<package>` first, then in `--rigs` (packages or folders, as `asm --clips` takes them). Without `--rigs`,
   look in the game install. TS4Tools finds it through `TS4TOOLS_GAME_DIR`, the Steam library list, the EA app
   entry in the Windows registry, or the default folders (the user asked for this on 2026-12-09). Import does the
   same for `--base`. The tool prints which game folder it used.
2. Decode each bone channel to real values. A channel belongs to the bone whose `RigBone.Hash` is the channel target.
3. Write the exchange file: the bones of the rig in game coordinates, and the keys of each bone. As in a
   Sims 4 Studio export, only a bone that has a channel gets curves, with one key for each frame of the channel
   and constant interpolation.
4. Start Blender with `build_blend.py`. The script builds the armature, the action and the curves, and saves the file.

`ts4tools blender export-rig <rig> <out.blend> [--rigs <path>[,..]]` does steps 1, 3 and 4 with no clip.

The armature must match a Sims 4 Studio export: the same bone rest matrices, the same names, quaternion rotation,
30 frames per second. Then the curves of a Sims 4 Studio file fit a TS4Tools rig and the reverse, and the transfer
script, which copies curve values from bone to bone, works across both. The two sample files are the reference for
the rest matrices.

A clip stores, for each bone, its transform relative to the parent bone. A Blender pose curve stores the difference
from the rest pose. The script does that conversion with Blender's own matrix functions.

### Import

`ts4tools blender import <in.blend> <package> <clip> --output <new.package> [--base <path>[,..]] [--name <clip name>] [--action <name>] [--armature <object>] [--keep-ik] [--blender <path>] [--force]`

1. Start Blender with `read_blend.py`. The script selects the armature (`--armature`, or the only one in the file)
   and the action (`--action`, or the one that the armature uses). If the choice is not unique, the command stops
   and lists the candidates.
2. For each frame, the script reads the final matrix of each pose bone, with constraints applied. It converts the
   matrix to a transform relative to the parent bone, in game coordinates, and writes the exchange file.
3. TS4Tools reads `<clip>` as the base clip, from `<package>` or, if it is not there, from a `--base` path (a
   package or the game folder). `<package>` is the package that receives the result. With `--base`, a mod package
   gets a changed copy of a game clip, and the output does not become a copy of the game package (the user asked
   about this case on 2026-12-09). It replaces the translation, rotation and scale channels of the bones, and
   the tick count and the duration. It keeps all other data of the base clip: events,
   slot assignments, namespaces and flags. The duration is `(ticks - 1) * tick length`, as in the two game clips
   (13 ticks give 0.4000 seconds). Sims 4 Studio writes `ticks * tick length`. The builder makes sure that the game
   rule holds for all game clips before it is used.
4. TS4Tools encodes rotations as `F4SuperHighPrecisionQuaternion` and translations as `F3HighPrecisionNormalized`.
   The game uses these formats most, and Sims 4 Studio writes only these. TS4Tools drops a key that repeats the
   value before it, as Sims 4 Studio does.
5. With `--name`, the clip gets the new name and the instance `FnvHash.Fnv64Lower(name)`, the instance that the game
   gives a clip of that name. Without it, the clip keeps its key. (The first text of this design named the legacy
   routine `FNV64CLIP.GetHash`. A review found that the game does not use it: 51,587 of the 51,722 clips of a game
   install have the plain hash of their name.)
6. If the package has a clip header for the clip, TS4Tools updates it by the rule in the `ClipHeaderResource`
   remarks: the same start, and the two root channels if the header had them.
7. The result goes to `--output`. My call: `--output` is required, so that import never changes its input package.

Because step 2 reads final matrices from the armature that is in the file, import does not depend on how the
armature was built. A Sims 4 Studio file, a TS4Tools file and the output of the transfer script all import in the
same way. A child armature gives child bone lengths, which a plain copy of adult clip values does not.

### What Sims 4 Studio writes from a `.blend`

`artifacts/s4s-dumps/tmp3.package` holds the two game clip exports, imported by Sims 4 Studio into a new package
with no change. Compared with the game clips, each new clip has:

- a translation channel and a rotation channel for each of the 97 bones that have curves, 194 channels in total.
  The game clips have a translation channel for only 32 of those bones.
- no scale channels. The game clips have 2.
- no IK channels. The game copy of the dance clip has 21 (the old full-build copy has 45).
- other quantized numbers than the game clip for the same movement, in the same two formats
- a clip header with no channels

Sims 4 Studio builds pose packs and custom animations in this way, and they are in wide use. From that I conclude
that the game accepts a clip that has more bone channels than the original, and a clip that has no IK channels. I
did not play these two clips in the game.

### Which bones get channels on import

Step 2 reads all bones, but a game clip has channels for only some of them. What the game does with a bone that has
no channel is not known. It can be that another animation, for example of the face, moves that bone.

My call: import stays close to the base clip.

- A bone keeps its channels if the base clip had channels for it.
- A bone that the base clip did not animate gets a channel only if its imported value differs from the rest pose of
  the armature by more than the test tolerance.
- The same rule applies to scale, so most clips get no new scale channel.

This writes fewer channels than Sims 4 Studio does. The sample above shows that extra channels do no harm, so the
rule has low risk in both directions.

### IK channels on import

The base clip can hold IK channels, and neither Blender nor a Sims 4 Studio export has a place for them.

My call: import removes the IK channels of the base clip, as Sims 4 Studio does, and prints their count. It keeps
the slot assignments, which Sims 4 Studio also writes without IK channels. The reason is the transfer between rigs:
the IK offsets of an adult clip are wrong on a child rig, and a wrong offset pulls a hand or a foot to the wrong
place. A missing IK channel costs only the pinning, as in each clip from Sims 4 Studio.

The option `--keep-ik` keeps the channels unchanged. It is for an edit that stays on the same rig.

### Blender: how it is found and started

- Order: `--blender <path>`, then the environment variable `TS4TOOLS_BLENDER`, then `blender` on `PATH`.
- `ts4tools blender check` prints the path and the version that the tool found, or the reason that it found none.
  Exit code 1 if none.
- My call: the minimum version is Blender 4.5, the version that saved the older Sims 4 Studio samples. The newer
  samples were saved by Blender 5.3. Only 5.3.1 is installed here, so 4.5 is not tested until a 4.5 install is at
  hand. The scripts use the layered action interface only.
- TS4Tools starts Blender with `--background --factory-startup --disable-autoexec --python-exit-code 1`. The first
  two keep the user's Blender configuration and add-ons out of the run. The third stops scripts that a `.blend`
  file carries.
- A time limit ends a run that hangs (default 10 minutes, option `--timeout`).
- TS4Tools treats the exchange file that comes back from Blender as untrusted input. It makes sure that each count,
  bone name and number is in range and finite before it uses it, as the project rules require for package data.
- Blender's output goes to stderr through the same path filter that hides the user profile folder.
- A `.blend` opens in the Blender version that saved it and in later versions. The documentation says so.

### Rule change in `AGENTS.md`

The rule says: "Do not add anything to `TS4Tools.Cli` that needs an installed .NET runtime or SDK, a display, or
files outside the executable at run time." Add one sentence: the `blender` command is the exception, it needs a
Blender install, and no other command can depend on it.

## Build order and tests

Each step ends with its tests green. Tests that need Blender skip when `TS4TOOLS_BLENDER` is not set, as the
real-data tests skip when the game is absent.

1. Decode, with its proof. Build the clip value codec for reading. Tests: every bone channel of every game clip
   decodes to finite values, and each rotation has length 1 within a tolerance. The proof needs two things from
   step 2 early: the conversion from game coordinates to the Sims 4 Studio rest pose, and a small Blender script
   that prints the rest matrices and the curve values of a `.blend`. Proof A: the rest matrices computed from
   `auRig` and `cuRig` equal those of the Sims 4 Studio samples. Proof B: a decoded clip gives the curve values of
   the Sims 4 Studio export of that clip. Proof C: the clips in `tmp3.package` decode to the same bone values as
   the game clips that they came from, in the 129 channels that both have. The two sides store other numbers for
   the same movement, so this proof catches a decoder that is wrong in the offset, the scale or the bit layout.
2. Export. Exchange file, `build_blend.py`, runner, `blender check`, `blender export`, `blender export-rig`.
   Test: a file that TS4Tools exports has the same rest matrices and curve values as the Sims 4 Studio export of
   the same clip.
3. Import. `read_blend.py`, the encoder, `blender import`. Tests: export then import of a game clip gives bone
   values that equal the original within the precision of the format. The resulting package passes
   `ts4tools scan --roundtrip`.
4. Documentation and agent instructions (the user asked for the second): `AGENTS.md` gets the commands in its
   command table, a section that tells an agent how to use the feature, and rows in "Common tasks".
   `docs/agent-guide.md` gets the same in more detail. `docs/licensing.md` gets a note on Blender. No
   `CHANGELOG.md` entry, because nothing breaks.

Reference files:

- `/mnt/ai/code/0ggF.blend` (adult rig, one pose pack clip) and `/mnt/ai/code/testing.blend` (child rig, no action).
  Sims 4 Studio made both. The clip of the first file is in a mod package on this machine. The clip name contains
  the name of a mod author, so these files and that name stay out of the repository. A test reads their paths from
  environment variables and skips without them.
- Two Sims 4 Studio exports of game clips are in `artifacts/s4s-dumps/` (not tracked by git):
  `a_motive_bladder_idle_dance.blend` holds `a_motive_bladder_idle_dance_x` (instance `2200D68D84C323C0`,
  166 ticks), and `a_loco_walk_avoidance_male_x.blend` holds `a_loco_default_walk_avoidance_LFoot_x` (instance
  `09FD43436D5E0B95`, 13 ticks).
- `artifacts/s4s-dumps/tmp3.package`: the two exports above, imported by Sims 4 Studio into a new package with no
  change. Its clip names contain the name of the user, so they stay out of the repository too.
- Game clips are read from the game install through `TS4TOOLS_GAME_DIR`, as the other real-data tests do.

If step 1 cannot match the Sims 4 Studio values, stop and report. The rest of the design depends on it.

Proof B runs on the two game clip exports first, because the game wrote those clips. The pose pack clip is a
third case, written by Sims 4 Studio.

All reference files exist. The build waits for nothing from the user.

## Left to the builder

- The field names and the layout of the exchange file, and its version field.
- The table from the first letters of a clip name to a rig name. Only `a` to `auRig` and `c` to `cuRig` are known.
- Which hash gives a channel target from a bone name, if the match through `RigBone.Hash` leaves channels without a
  bone.
- The tolerance values in the tests.
- The structure of the Python scripts, and how they handle Blender versions from 4.5 to 5.3.
- The `// Source:` comments. Legacy has no counterpart for Blender. The nearest legacy code is `S3CLIP.cs` and
  `S3CLIP/Frame.cs`, and each new file says so.
- The spelling of options, by the conventions of the existing commands.

## Open points for the user

1. Import removes IK channels unless `--keep-ik` is given.
2. Blender 4.5 as the minimum version, with no 4.5 install to test on.
3. Body meshes as the second version, and a `retarget` command after that.
