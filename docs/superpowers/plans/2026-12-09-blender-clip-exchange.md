# Blender Clip Exchange Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `ts4tools blender export|export-rig|import|check` turn an animation clip and its rig into a `.blend` file and back, with Blender as an optional external tool.

**Architecture:** The wrappers decode clip channels to real bone values and encode them back (`ClipValueCodec`, `ClipAnimation`). A new library `TS4Tools.Blender` writes that model to a JSON exchange file and starts Blender in the background with one embedded Python script, which builds or reads the `.blend`. The CLI adds one command, `blender`, on top of the library.

**Tech Stack:** .NET 10, C# 14, xUnit v3, AwesomeAssertions, `System.Text.Json` (`Utf8JsonWriter` and `JsonDocument` only), Blender 4.5 or later with its bundled Python (`bpy`, `mathutils`).

**Spec:** `docs/superpowers/specs/2026-12-09-blender-clip-exchange-design.md`. Read its sections "Proven before the plan" and "The design" before any task.

**Status: built.** The final review changed four rules after the tasks ran, and the task steps below still show the old text. The game search reads packages in the game's priority order (`*DeltaBuild*` before `*FullBuild*`), not `ClientFullBuild0.package` first. Sims 4 Studio does not change eyelid bones, so no test skips them. The keys of the action give the length of the clip, with no fixed frame range. The rig of a mixed-age clip comes from the actor that the `_x` or `_y` suffix names. A later review changed a fifth rule: a clip name stands for the instance `FnvHash.Fnv64Lower(name)`, as in the game, and not for `FNV64CLIP.GetHash(name)`, which the tasks below still name. The spec, `AGENTS.md` and `docs/agent-guide.md` have the current rules.

## Global Constraints

- Follow `AGENTS.md`. The rules that bite here: no `using System.*` in a `.cs` file (add `<Using Include="..."/>` to the `.csproj`), 0 build warnings, validate each count and number that comes from a file, a `// Source:` comment in every file under `src/TS4Tools.Wrappers`.
- Legacy has no counterpart for Blender. Each new file says so and names the nearest legacy code: `legacy_references/Sims4Tools/s4pi Wrappers/AnimationResources/S3CLIP.cs` (the channel container) and `S3CLIP/Frame.cs` lines 173-180 (the Sims 3 `Unpack`/`Pack`).
- Write "planned difference from legacy" in the comment at each place that differs from legacy.
- No new package dependency. No reflection-based JSON (`JsonSerializer`) in `TS4Tools.Blender`.
- No existing command may need Blender. Only `ts4tools blender` does.
- The CLI stays publishable as a self-contained single file. The Python script is an embedded resource.
- No tool or test writes to the game install, to a Mods folder or to `artifacts/s4s-dumps/`. Tests write to temporary folders.
- No name of a mod, of a mod author or of the user enters the repository. Tests name the Sims 4 Studio clips by instance id.
- Minimum Blender version: 4.5. Blender arguments, in this order: `--background --factory-startup --disable-autoexec --python-exit-code 1`.
- Work on the branch `feat/blender-clip-exchange`. Before Task 1, create it and commit the spec and this plan (`docs: design and plan for the Blender clip exchange`). Commits are conventional, with a body that says why. Run `scripts/check-format.sh` before each commit.
- Each message of the `blender` command, and each line of Blender output that it shows, goes to `context.Err` (the `RedactingTextWriter` that hides the user profile folder). Blender output never goes to stdout.
- No test uses the mod pose pack sample that the spec names (`/mnt/ai/code/0ggF.blend`). The two game clip samples prove the same things with no third-party name.
- Use Microsoft's .NET: `export DOTNET_ROOT=$HOME/.dotnet-ms PATH=$HOME/.dotnet-ms:$PATH`.
- Environment for the tests that need outside files (each such test skips when its file is absent):
  - `TS4TOOLS_BLENDER=/mnt/ai/blender/blender-5.3.1-linux-x64/blender`
  - `TS4TOOLS_GAME_DIR="/mnt/ai/SteamLibrary/steamapps/common/The Sims 4"`
  - `TS4TOOLS_S4S_SAMPLES` (default: `artifacts/s4s-dumps` under the repository root), with `a_motive_bladder_idle_dance.blend`, `a_loco_walk_avoidance_male_x.blend`, `tmp3.package` and, after Task 5 step 1, `child_rig.blend`.

Fixed data that several tasks use:

| Thing | Value |
|---|---|
| Dance clip | `a_motive_bladder_idle_dance_x`, key `6B20C4F3:00000000:2200D68D84C323C0`, 166 ticks. The game uses the copy in `Data/Client/ClientDeltaBuild0.package` (152 channels, 21 IK); `ClientFullBuild0.package` holds an old copy (176 channels, 45 IK). Correction after the final review. |
| Walk clip | `a_loco_default_walk_avoidance_LFoot_x`, key `6B20C4F3:00000000:09FD43436D5E0B95`, 13 ticks, in both packages; the game uses the delta copy |
| Adult rig | `auRig`, key `8EAF13DE:00000000:D057FCC534C1BCBB`, 165 bones, in both packages |
| Child rig | `cuRig`, key `8EAF13DE:00000000:2183C4B327C38FC9`, in both packages |
| Sims 4 Studio copy of the dance clip | instance `6CE1BB6113D60924` in `tmp3.package` |
| Sims 4 Studio copy of the walk clip | instance `6CE1BB6113D60927` in `tmp3.package` |
| Eyelid bones | `b__L_LoLid__`, `b__R_LoLid__`, `b__L_UpLid__`, `b__R_UpLid__`. Correction after the final review: Sims 4 Studio does not change them. They differ only between the old full-build copy and the delta copy that the game and Sims 4 Studio use, so no test skips them. |

## Review Focus

1. A `.blend` with two armatures and several actions (the tutorial leaves an adult rig and a child rig in one file). Import must stop and list the candidates, unless `--armature` and `--action` select one. Test in Task 8.
2. Blender is absent, or older than 4.5. Each `blender` action stops with exit code 1 and one clear line, and all other commands still run. Tests in Task 4.
3. A clip with a value format that the decoder does not know (a mod clip). Export must stop and name the format, not write wrong values. Tests in Tasks 1 and 6.
4. A scene that does not run at 30 frames per second, or an action that does not start at frame 0. Import refuses the first and shifts the second so that its first frame is tick 0. Tests in Task 8.
5. A path with a space or a non-ASCII letter for the `.blend` file or for Blender itself. The runner passes arguments as a list, with no shell. Test in Task 4.

---

### Task 1: Decode clip channel values

**Files:**
- Create: `src/TS4Tools.Wrappers/ClipResource/ClipValueCodec.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/ClipValueCodecTests.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/RealData/ClipValueRealDataTests.cs`

**Interfaces:**
- Consumes: `ClipChannel` (`Target`, `Offset`, `Scale`, `ChannelType`, `SubTarget`, `Frames`), `ClipFrame` (`StartTick`, `Flags`, `Indices`), `ClipCodecData.F1Palette`.
- Produces:

```csharp
namespace TS4Tools.Wrappers;

/// One decoded key. W is 0 for a value with three components.
public readonly record struct ClipKey(ushort Tick, float X, float Y, float Z, float W);

public static class ClipValueCodec
{
    public static bool CanDecode(ClipChannelType type);
    /// Throws NotSupportedException (message names the type) when CanDecode is false,
    /// InvalidDataException when the channel data is not valid.
    public static ClipKey[] Decode(ClipChannel channel, IReadOnlyList<float> f1Palette);
}
```

Decoding rules (spec, "Proven before the plan"):

| Type | Components | Rule |
|---|---|---|
| `F3HighPrecisionNormalized` | 3 | `Offset + sign[i] * Scale * index[i] / 1023` |
| `F4SuperHighPrecisionQuaternion` | 4 | `Offset + sign[i] * Scale * index[i] / 4095` |
| `F3` | 3 | `Offset + sign[i] * Scale * palette[index[i]]`. An index outside the palette is `InvalidDataException` |
| `F3Zero`, `F4Zero` | 3, 4 | no frames. One key at tick 0, each component equal to `Offset` |
| `F4QuaternionIdentity` | 4 | no frames. One key at tick 0: (0, 0, 0, 1) |
| all other types | | `CanDecode` is false |

`sign[i]` is -1 if bit `i` of `Flags` is set, else +1. Ignore flag bits 4 to 7, and say in a comment that their meaning is not known. A type of the first three rows with no frames is `InvalidDataException`. Do not normalize a quaternion here.

- [ ] **Step 1: Write the failing unit tests**

```csharp
[Fact]
public void Decode_F3HighPrecisionNormalized_UsesOffsetScaleAndSignBits()
{
    // b__ROOT_bind__ translation, first frame of the dance clip (game data).
    var ch = new ClipChannel { Offset = 0.451817f, Scale = 0.595153f, ChannelType = ClipChannelType.F3HighPrecisionNormalized, SubTarget = ClipSubTargetType.Translation };
    ch.Frames.Add(new ClipFrame { StartTick = 0, Flags = 0x0005, Indices = [777, 955, 777] });
    var key = ClipValueCodec.Decode(ch, []).Should().ContainSingle().Subject;
    key.X.Should().BeApproximately(-0.000220f, 1e-5f);
    key.Y.Should().BeApproximately(1.007409f, 1e-5f);
    key.Z.Should().BeApproximately(-0.000220f, 1e-5f);
}

[Fact]
public void Decode_F4SuperHighPrecisionQuaternion_NegativeScaleWithAllSignBits()
{
    // The same bone as Sims 4 Studio wrote it: other numbers, the same rotation (0.5, 0.5, 0.5, 0.5).
    var ch = new ClipChannel { Offset = 0.3010683f, Scale = -0.3010683f, ChannelType = ClipChannelType.F4SuperHighPrecisionQuaternion, SubTarget = ClipSubTargetType.Orientation };
    ch.Frames.Add(new ClipFrame { StartTick = 0, Flags = 0x000F, Indices = [2705, 2705, 2705, 2705] });
    var key = ClipValueCodec.Decode(ch, [])[0];
    new[] { key.X, key.Y, key.Z, key.W }.Should().AllSatisfy(v => v.Should().BeApproximately(0.5f, 2e-4f));
}

[Fact] public void Decode_F4Zero_GivesOffsetInEachComponent()      // Offset 0.5 -> (0.5, 0.5, 0.5, 0.5) at tick 0
[Fact] public void Decode_F4QuaternionIdentity_GivesIdentity()     // (0, 0, 0, 1)
[Fact] public void Decode_F3_ReadsThePalette()                     // Offset 0, Scale 1, palette [0, 0.25, 0.5], indices [1, 0, 2], flags 0x4 -> (0.25, 0, -0.5)
[Fact] public void Decode_F3_IndexOutsidePalette_Throws()          // InvalidDataException
[Fact] public void Decode_FramedTypeWithNoFrames_Throws()          // InvalidDataException
[Fact] public void Decode_UnknownType_ThrowsAndNamesTheType()      // F4HighPrecisionNormalizedQuaternion -> NotSupportedException, message contains the type name
[Fact] public void Decode_IgnoresFlagBits4To7()                    // flags 0x0025 decodes as flags 0x0005
```

- [ ] **Step 2: Run them and make sure that they fail**

Run: `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~ClipValueCodecTests"`
Expected: build error, `ClipValueCodec` does not exist.

- [ ] **Step 3: Implement `ClipKey` and `ClipValueCodec.CanDecode`/`Decode`** in `ClipValueCodec.cs`, by the table above.

- [ ] **Step 4: Run the unit tests.** Expected: PASS.

- [ ] **Step 5: Write the real-data test** `ClipValueRealDataTests.AllBoneChannels_Decode` (`[Trait("Category", "RealData")]`, skip with `Assert.SkipUnless(File.Exists(path), ...)` as `ClipHeaderRealDataTests` does). For each clip of `RealDataCorpus.GamePath("Data/Client/ClientFullBuild0.package")` and each channel whose `SubTarget` is `Translation`, `Orientation` or `Scale`: `CanDecode` is true, each value is finite, keys are in ascending tick order with the first at tick 0, and each rotation key has a length within 1e-3 of 1.

- [ ] **Step 6: Run it.** Run: `TS4TOOLS_GAME_DIR="/mnt/ai/SteamLibrary/steamapps/common/The Sims 4" dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~ClipValueRealDataTests"`. Expected: PASS over 9,917 clips. If a bone channel has a type that `CanDecode` refuses, stop and report the type and its count.

- [ ] **Step 7: Commit** (`feat(wrappers): decode clip channel values`).

### Task 2: The clip animation model

**Files:**
- Create: `src/TS4Tools.Wrappers/ClipResource/ClipAnimation.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/ClipAnimationTests.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/RealData/ClipAnimationRealDataTests.cs`
- Create: `tests/TS4Tools.Wrappers.Tests/RealData/S4sSamples.cs`

**Interfaces:**
- Consumes: Task 1, `RigResource.Bones` (`RigBone.Name`, `Hash`, `ParentBoneIndex`, `Position`, `Orientation`, `Scaling`), `FnvHash.Fnv32Lower`.
- Produces:

```csharp
namespace TS4Tools.Wrappers;

/// A bone at rest, in game coordinates, relative to its parent. Parent is an index into Bones, or -1.
public sealed record ClipRestBone(string Name, int Parent,
    float Tx, float Ty, float Tz, float Rx, float Ry, float Rz, float Rw, float Sx, float Sy, float Sz)
{
    public uint Hash => FnvHash.Fnv32Lower(Name);
}

/// The keys of one bone. A null list means that the bone has no such channel.
public sealed record ClipBoneTrack(int Bone, IReadOnlyList<ClipKey>? Translation, IReadOnlyList<ClipKey>? Rotation, IReadOnlyList<ClipKey>? Scale);

public sealed class ClipAnimation
{
    public string? ClipName { get; init; }                       // null for a rig with no animation
    public int TickCount { get; init; }                          // 0 for a rig with no animation
    public float TickLength { get; init; } = 1f / 30f;
    public required IReadOnlyList<ClipRestBone> Bones { get; init; }
    public IReadOnlyList<ClipBoneTrack> Tracks { get; init; } = [];

    public static ClipAnimation FromRig(RigResource rig);
    /// Throws NotSupportedException when a bone channel has a type that ClipValueCodec cannot decode,
    /// InvalidDataException when the clip codec data is not structured.
    public static ClipAnimation FromClip(ClipResource clip, RigResource rig);
    /// The value that holds at the tick: the last key at or before it. Null list -> the rest value of the bone.
    public (float X, float Y, float Z) TranslationAt(int bone, int tick);
    public (float X, float Y, float Z, float W) RotationAt(int bone, int tick);   // normalized
    public (float X, float Y, float Z) ScaleAt(int bone, int tick);
}
```

`FromClip` matches a channel to the bone whose `ClipRestBone.Hash` equals `ClipChannel.Target`. It ignores IK channels and channels whose target is no bone of the rig. Task 7 adds `ApplyTo` to this class.

- [ ] **Step 1: Write the failing unit tests** in `ClipAnimationTests.cs`: `FromRig_CopiesBonesAndParents`, `FromClip_MatchesChannelsByLowerCaseNameHash` (a two-bone rig built in the test, one clip built with `new ClipResource(key, ReadOnlyMemory<byte>.Empty)` if that gives an editable clip, else a clip from the bytes of an existing test fixture in `ClipResourceTests`), `ValueAt_HoldsTheLastKey` (keys at ticks 0 and 5: tick 4 gives the first, tick 5 the second), `ValueAt_WithoutChannel_GivesRest`, `FromClip_UnknownChannelType_Throws`.
- [ ] **Step 2: Run them and make sure that they fail.** Run: `dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~ClipAnimationTests"`.
- [ ] **Step 3: Implement `ClipAnimation.cs`.**
- [ ] **Step 4: Run the unit tests.** Expected: PASS.
- [ ] **Step 5: Write `S4sSamples`**: `public static string? Path(string fileName)` returns the file in `TS4TOOLS_S4S_SAMPLES`, or in `artifacts/s4s-dumps` under the folder that holds `TS4Tools.sln` (walk up from `AppContext.BaseDirectory`), or null.
- [ ] **Step 6: Write the real-data test** `ClipAnimationRealDataTests.GameClipAndStudioCopy_DecodeToTheSameValues` as a theory over (`2200D68D84C323C0`, `6CE1BB6113D60924`) and (`09FD43436D5E0B95`, `6CE1BB6113D60927`). Decode both clips with `auRig`. For each bone and each tick where both clips have the channel: each translation component differs by at most 0.002, and each rotation component by at most 0.002 after the sign of one quaternion is flipped if their dot product is negative. Skip the four eyelid bones for rotation. Assert that at least 120 channels were compared. The two sides store different numbers for the same movement, so this test fails for a decoder that is wrong in offset, scale or bit layout.
- [ ] **Step 7: Run it.** Run: `TS4TOOLS_GAME_DIR=... dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~ClipAnimationRealDataTests"`. Expected: PASS. The walk clip has the one `F3` (palette) channel. If only that channel fails, the palette rule of Task 1 is wrong: stop and report.
- [ ] **Step 8: Commit** (`feat(wrappers): clip animation model with real bone values`).

### Task 3: The `TS4Tools.Blender` project and the exchange file

**Files:**
- Create: `src/TS4Tools.Blender/TS4Tools.Blender.csproj` (model: `src/TS4Tools.Core/TS4Tools.Core.csproj`; references Interfaces, Core and Wrappers; `<Using>` for `System.Text`, `System.Text.Json`, `System.Diagnostics`, `System.Globalization`, `System.Reflection`; `InternalsVisibleTo` for `TS4Tools.Blender.Tests` and `ts4tools`)
- Create: `src/TS4Tools.Blender/BlenderExchange.cs`
- Create: `tests/TS4Tools.Blender.Tests/TS4Tools.Blender.Tests.csproj` (model: `tests/TS4Tools.Cli.Tests/TS4Tools.Cli.Tests.csproj`)
- Test: `tests/TS4Tools.Blender.Tests/BlenderExchangeTests.cs`
- Modify: `TS4Tools.sln` (`dotnet sln add` both projects, in the `src` and `tests` solution folders)

**Interfaces:**
- Consumes: `ClipAnimation`, `ClipRestBone`, `ClipBoneTrack`, `ClipKey` (Task 2).
- Produces:

```csharp
namespace TS4Tools.Blender;

public static class BlenderExchange
{
    public const string FormatName = "ts4tools-blender-exchange";
    public const int FormatVersion = 1;
    public const int MaxBones = 4096;
    public const int MaxTicks = 65535;
    public static void Write(Stream stream, ClipAnimation animation);
    /// Throws InvalidDataException with the reason for any value that is missing or out of range.
    public static ClipAnimation Read(Stream stream);
}
```

The file, which the Python script of Tasks 5 and 6 reads and writes too. All values are in game coordinates, relative to the parent bone. A quaternion is x, y, z, w.

```json
{
  "format": "ts4tools-blender-exchange",
  "version": 1,
  "clipName": "a_motive_bladder_idle_dance_x",
  "tickCount": 166,
  "tickLength": 0.033333335,
  "bones": [ { "name": "b__ROOT__", "parent": -1, "t": [0, 0, 0], "r": [0, 0, 0, 1], "s": [1, 1, 1] } ],
  "tracks": [ { "bone": 1, "t": [[0, 0.0, 1.0074, 0.0]], "r": [[0, 0.5, 0.5, 0.5, 0.5]] } ]
}
```

`clipName` is null and `tickCount` is 0 for a rig alone. A track leaves out `t`, `r` or `s` when the bone has no such channel. The first number of a key is its tick.

`Read` refuses: another `format` or `version`, more than `MaxBones` bones, an empty or repeated bone name, a `parent` that is not -1 or a valid index of another bone, a parent chain with a cycle, `tickCount` outside 0 to `MaxTicks`, a `tickLength` that is not finite and positive, a track `bone` outside the bone list or given twice, a key with the wrong number of values, a tick that is not an integer in 0 to `tickCount - 1` or is not above the tick before it, and any number that is not finite.

- [ ] **Step 1: Create both projects and add them to the solution.** Run `dotnet build`. Expected: 0 warnings.
- [ ] **Step 2: Write the failing tests**: `WriteThenRead_GivesTheSameAnimation` (two bones, one track with all three lists, compared field by field), `WriteThenRead_RigAlone`, and one `[Theory]` `Read_RefusesBadInput` with one inline JSON case for each refusal in the list above, each expecting `InvalidDataException`.
- [ ] **Step 3: Run them and make sure that they fail.** Run: `dotnet test tests/TS4Tools.Blender.Tests`.
- [ ] **Step 4: Implement `BlenderExchange`** with `Utf8JsonWriter` and `JsonDocument`. Write floats with `WriteNumberValue(float)` so that a value round-trips exactly.
- [ ] **Step 5: Run the tests.** Expected: PASS.
- [ ] **Step 6: Commit** (`feat(blender): exchange file for rigs and animations`).

### Task 4: Find and run Blender, `ts4tools blender check`

**Files:**
- Create: `src/TS4Tools.Blender/BlenderLocator.cs`, `src/TS4Tools.Blender/BlenderRunner.cs`, `src/TS4Tools.Blender/BlenderExceptions.cs`
- Create: `src/TS4Tools.Blender/Scripts/ts4tools_blender.py` (embedded, `LogicalName="TS4Tools.Blender.Scripts.ts4tools_blender.py"`), in this task with the mode `version` only
- Create: `src/TS4Tools.Cli/Commands/BlenderCommand.cs`
- Modify: `src/TS4Tools.Cli/CliApp.cs` (add `(BlenderCommand.Spec, BlenderCommand.RunAsync)` to `Commands`), `src/TS4Tools.Cli/TS4Tools.Cli.csproj` (reference `TS4Tools.Blender`)
- Modify: `AGENTS.md` (the single-file rule)
- Create: `tests/TS4Tools.Blender.Tests/BlenderTestEnv.cs`
- Test: `tests/TS4Tools.Blender.Tests/BlenderLocatorTests.cs`, `tests/TS4Tools.Blender.Tests/BlenderRunnerTests.cs`, `tests/TS4Tools.Cli.Tests/BlenderCommandTests.cs`

**Interfaces:**
- Produces:

```csharp
namespace TS4Tools.Blender;

public sealed record BlenderInstall(string Path, Version Version);

public sealed class BlenderNotFoundException(string message) : Exception(message);      // no Blender, or too old
public sealed class BlenderScriptException(string message) : Exception(message);        // the script failed or timed out

public static class BlenderLocator
{
    public const string EnvironmentVariable = "TS4TOOLS_BLENDER";
    public static readonly Version MinimumVersion = new(4, 5);
    /// Order: explicitPath, the environment variable, "blender" on PATH. Runs "<path> --version" (10 s limit)
    /// and reads "Blender <major>.<minor>.<patch>" from its first line.
    public static Task<BlenderInstall> FindAsync(string? explicitPath, CancellationToken cancellationToken);
    internal static Version? ParseVersion(string versionOutput);
}

public sealed class BlenderRunner(BlenderInstall install)
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(10);
    /// Runs: <blender> --background --factory-startup --disable-autoexec --python-exit-code 1 [blendFile]
    ///       --python <temp>/ts4tools_blender.py -- <mode> <scriptArgs...>
    /// Returns the combined output. Throws BlenderScriptException on a non-zero exit code or on a timeout.
    public Task<string> RunAsync(string mode, string? blendFile, IReadOnlyList<string> scriptArgs,
        TimeSpan timeout, CancellationToken cancellationToken);
}
```

`RunAsync` writes the embedded script to `Directory.CreateTempSubdirectory("ts4tools-blender-")` and deletes that folder in a `finally`. It starts the process with `ProcessStartInfo.ArgumentList` (no shell), redirects stdout and stderr, and kills the process tree on a timeout or a cancel. The message of `BlenderScriptException` is each output line that starts with `TS4TOOLS-ERROR: ` (without that prefix), or the last 20 output lines if there is none. The Python script reports an expected failure with `print("TS4TOOLS-ERROR: ...", file=sys.stderr)` followed by `sys.exit(1)`.

`BlenderTestEnv` (test helper): `string? BlenderPath` (the environment variable, if the file exists), `Task<BlenderRunner> RunnerAsync()`, `string? Sample(string fileName)` (same rule as `S4sSamples.Path` of Task 2), `string? GamePackage(string relative)` (under `TS4TOOLS_GAME_DIR`, null if absent).

CLI, following the action pattern of `AsmCommand` (one `CommandSpec` named `blender`, the action is the first positional):

```
ts4tools blender check [--blender <path>]
```

It prints `Blender <version> at <path>` and returns 0. On `BlenderNotFoundException` it prints `error: <message>` on stderr and returns 1. The message names the three places that were tried and `MinimumVersion`. An unknown action is a usage error (exit code 2).

- [ ] **Step 1: Write the failing tests.**
  - `BlenderLocatorTests`: `ParseVersion_ReadsTheFirstLine` (`"Blender 5.3.1\n\tbuild date: ..."` gives 5.3.1), `ParseVersion_OtherText_GivesNull`, `FindAsync_PathThatDoesNotExist_Throws`, `FindAsync_TooOld_Throws` (a temporary shell script that prints `Blender 4.4.3`. Skip on Windows), `FindAsync_ExplicitPathWins` (needs Blender).
  - `BlenderRunnerTests` (need Blender): `RunAsync_VersionMode_PrintsThePythonApiVersion`, `RunAsync_UnknownMode_ThrowsWithTheScriptMessage`, `RunAsync_Timeout_Throws` (mode `version`, timeout 1 ms), `RunAsync_RemovesItsTempFolder`, `RunAsync_ArgumentWithSpaceAndNonAscii_ArrivesWhole` (add a script mode `echo` that prints its arguments, one per line).
  - `BlenderCommandTests`: `Check_WithoutBlender_ExitsOneAndNamesThePlaces` (pass `--blender /no/such/file`), `Check_WithBlender_PrintsVersion` (needs Blender), `UnknownAction_IsUsageError`, `OtherCommands_DoNotNeedBlender` (`ts4tools --help` lists `blender`, and `info` on a test package returns 0 with `TS4TOOLS_BLENDER` unset).
- [ ] **Step 2: Run them and make sure that they fail.**
- [ ] **Step 3: Implement** the script (modes `version` and `echo`, with an argument parser for the text after `--`), the locator, the runner and the `check` action.
- [ ] **Step 4: Run the tests.** Run: `TS4TOOLS_BLENDER=/mnt/ai/blender/blender-5.3.1-linux-x64/blender dotnet test tests/TS4Tools.Blender.Tests tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Blender"`. Expected: PASS. Run once more with the variable unset. Expected: the Blender tests skip, the others pass.
- [ ] **Step 5: Change the rule in `AGENTS.md`.** After the sentence that ends "or files outside the executable at run time." add: "The one exception is the `blender` command, which needs a Blender install (4.5 or later). No other command may depend on Blender."
- [ ] **Step 6: Make sure that the single file still publishes.** Run: `dotnet publish src/TS4Tools.Cli -c Release -p:PublishProfile=linux-x64 -o /tmp/ts4tools-publish-check`, then `/tmp/ts4tools-publish-check/ts4tools blender check --blender /mnt/ai/blender/blender-5.3.1-linux-x64/blender`. Expected: one executable file, and the line `Blender 5.3.1 at ...`.
- [ ] **Step 7: Commit** (`feat(cli): find and run Blender, add 'blender check'`).

### Task 5: Read a `.blend` (script mode `read`) and prove the conversion

**Files:**
- Modify: `src/TS4Tools.Blender/Scripts/ts4tools_blender.py` (mode `read`)
- Create: `src/TS4Tools.Blender/BlenderClipExchange.cs`
- Test: `tests/TS4Tools.Blender.Tests/BlendReadTests.cs`

**Interfaces:**
- Consumes: `BlenderRunner.RunAsync`, `BlenderExchange.Read`, `ClipAnimation`.
- Produces:

```csharp
namespace TS4Tools.Blender;

/// What a .blend holds. CurveKeyCounts: for each bone that has curves, the number of keys of its
/// location, rotation_quaternion and scale curves (the largest count over the components).
public sealed record BlendContent(ClipAnimation Animation, string Armature, string? Action,
    IReadOnlyDictionary<string, (int Location, int Rotation, int Scale)> CurveKeyCounts);

public static partial class BlenderClipExchange
{
    public static Task<BlendContent> ReadAsync(BlenderRunner runner, string blendPath, string? armature, string? action,
        TimeSpan timeout, CancellationToken cancellationToken);
}
```

Script mode `read <out.json> [--armature <name>] [--action <name>]`, run with the `.blend` as the file that Blender opens:

1. Armature: the object named by `--armature`, else the only armature object. With none or several: `TS4TOOLS-ERROR: ` and the names of all armature objects.
2. Action: the action named by `--action`, else the action of the armature's animation data. With `--action`, assign that action to the armature (and its first slot, on a Blender that has slots) before sampling. With no action, write the rig alone (`tickCount` 0).
3. Refuse a scene whose `render.fps / render.fps_base` is not 30 (`TS4TOOLS-ERROR: the scene runs at <n> frames per second, a clip needs 30`).
4. Rest bones: for each bone, `P = inverse(parent.matrix_local) @ bone.matrix_local`. For a bone with no parent, `P = inverse(S @ C) @ bone.matrix_local`. `C` is the 4x4 matrix with rows (1,0,0,0), (0,0,-1,0), (0,1,0,0), (0,0,0,1). `S` is `Matrix.Translation((0, 0, -0.001))`. Decompose `P` into `t`, `r` (written x, y, z, w) and `s`.
5. Frames: `first = int(action.frame_range[0])`, `last = int(action.frame_range[1])`, `tickCount = last - first + 1`. For each frame, `scene.frame_set(frame)`, then for each pose bone the same formula as step 4 with `pose_bone.matrix` in place of `bone.matrix_local`. Write one key for each tick, with `tick = frame - first`, for `t`, `r` and `s` of each bone.
6. Write `curveKeyCounts` as an extra object in the JSON (`{"b__ROOT_bind__": [160, 166, 0]}`), read from the curves of the action. Reach the curves through `action.layers[].strips[].channelbags[].fcurves`, and fall back to `action.fcurves` where `layers` does not exist.
7. Print a `TS4TOOLS-WARNING: ` line if the armature object's `matrix_world` is not the identity.

`ReadAsync` passes a JSON path in a temporary folder, reads it with `BlenderExchange.Read` (which ignores `curveKeyCounts`), and reads `curveKeyCounts`, the armature name and the action name from the same document.

- [ ] **Step 1: Copy the child rig sample.** `cp /mnt/ai/code/testing.blend artifacts/s4s-dumps/child_rig.blend` (the folder is not tracked by git).
- [ ] **Step 2: Write the failing tests** (each needs Blender, the sample and the game package, and skips without them):
  - `Read_StudioRig_RestBonesEqualTheGameRig` as a theory over (`a_motive_bladder_idle_dance.blend`, `auRig`) and (`child_rig.blend`, `cuRig`): for each bone of the game rig, the bone with the same name in the file has the same parent name, a translation within 1e-4, and a rotation within 1e-4 after sign alignment.
  - `Read_StudioExport_PosesEqualTheDecodedGameClip` as a theory over the dance and the walk sample: `TickCount` equals the clip's. For each bone of the rig and each tick, `TranslationAt` and `RotationAt` of the file equal those of `ClipAnimation.FromClip(gameClip, auRig)` within 1e-3. Skip the four eyelid bones.
  - `Read_StudioExport_ReportsCurveKeyCounts`: the dance sample has curves for 97 bones, and `b__ROOT_bind__` has 160 location keys and 166 rotation keys.
  - `Read_FileWithCopiedBones_KeepsThem`: the dance sample gives 330 bones, and each bone whose name ends in `.001` has parent -1.
- [ ] **Step 3: Run them and make sure that they fail.**
- [ ] **Step 4: Implement mode `read` and `ReadAsync`.**
- [ ] **Step 5: Run the tests.** Run: `TS4TOOLS_BLENDER=... TS4TOOLS_GAME_DIR=... dotnet test tests/TS4Tools.Blender.Tests --filter "FullyQualifiedName~BlendReadTests"`. Expected: PASS. These are proofs A and B of the spec. If a value test fails, stop and report the bone, the tick and both values. Do not widen a tolerance to pass.
- [ ] **Step 6: Commit** (`feat(blender): read rigs and animations from a .blend`).

### Task 6: Build a `.blend` (script mode `build`), `blender export` and `export-rig`

**Files:**
- Modify: `src/TS4Tools.Blender/Scripts/ts4tools_blender.py` (mode `build`), `src/TS4Tools.Blender/BlenderClipExchange.cs`, `src/TS4Tools.Cli/Commands/BlenderCommand.cs`
- Test: `tests/TS4Tools.Blender.Tests/BlendBuildTests.cs`, `tests/TS4Tools.Cli.Tests/BlenderCommandTests.cs`

**Interfaces:**
- Consumes: Tasks 2 to 5.
- Produces:

```csharp
public static partial class BlenderClipExchange
{
    /// Writes blendPath (replaces an existing file).
    public static Task BuildAsync(BlenderRunner runner, ClipAnimation animation, string blendPath,
        TimeSpan timeout, CancellationToken cancellationToken);
}
```

Script mode `build <in.json> <out.blend>`:

1. Start from an empty file: `bpy.ops.wm.read_factory_settings(use_empty=True)`.
2. Make one armature object named `rig` (data name `rig`) at the identity, linked to the scene collection.
3. In edit mode, for each bone in file order: compute the game matrix `W` from the root (`W = W_parent @ L`, `L = Matrix.LocRotScale(t, Quaternion((w, x, y, z)), s)`). Set `head = (0, 0, 0)`, `tail = (0, 0.001, 0)`, then `edit_bone.matrix = S @ C @ W`, the parent, and `use_connect = False`. `S` and `C` are those of Task 5.
4. Each pose bone gets `rotation_mode = 'QUATERNION'`.
5. With an animation: scene `render.fps = 30`, `fps_base = 1`, `frame_start = 0`, `frame_end = tickCount`. Make one action that has the name of the clip and assign it to the armature. For each track, with `M(key) = inverse(L_rest) @ L_key`:
   - `t` keys: `location` curves. `L_key` uses the key translation and the rest rotation, and the value is the translation of `M`.
   - `r` keys: `rotation_quaternion` curves. The value is the rotation of `M`, as w, x, y, z. Flip the sign of a key if its dot product with the key before it is negative.
   - `s` keys: `scale` curves, key scale divided by rest scale, for each component. Planned difference from Sims 4 Studio, which writes no scale curves: with them, a scale channel survives a round trip.
   - One keyframe point for each key, at frame = tick, with `interpolation = 'CONSTANT'`. Put the curves of a bone in a group that has the bone name.
   - Create curves through the action's layer, strip and channelbag on a Blender that has them (`action.slots.new`, `layers.new`, `strips.new(type='KEYFRAME')`, `channelbag(slot, ensure=True)`), else through `action.fcurves.new`. Read the Blender Python API documentation of the installed version for the exact calls before you write this.
6. Save with `bpy.ops.wm.save_as_mainfile(filepath=out, compress=True)`.

CLI:

```
ts4tools blender export [<package>] <clip> <out.blend> [--rig <name|key>] [--rigs <path>[,..]] [--blender <path>] [--timeout <seconds>] [--force]
ts4tools blender export-rig <rig> <out.blend> [--rigs <path>[,..]] [--blender <path>] [--timeout <seconds>] [--force]
```

- With three positionals, the first is the package that holds the clip. With two, the clip is looked for in the game install of `GameInstallLocator.Find()` (Task 10): first in `Data/Client/ClientFullBuild0.package`, then in each other package of `GameInstall.Roots`. Print `note: clip <key> from <package path>` on stderr. With no game install, the error says `give the package of the clip, or set TS4TOOLS_GAME_DIR`.
- `<clip>` is a key in any form that `KeyFormat` accepts, or a clip name. A name gives type `0x6B20C4F3` and instance `FNV64CLIP.GetHash(name)`.
- `<rig>` and `--rig` are a key, or a rig name. A name gives type `0x8EAF13DE` and instance `FnvHash.Fnv64Lower(name)`.
- Without `--rig`, the rig comes from the letters of the clip name before its first `_`: `a` gives `auRig`, `c` gives `cuRig`. Any other start is a usage error that asks for `--rig`.
- The rig is looked for in `<package>` first, then in each `--rigs` path, in order. A path is a package or a folder that is searched for `*.package`, as `asm --clips` does. Reuse the code that `AsmCommand` uses for `--clips`.
- Without `--rigs`, the search goes on in the game install that `GameInstallLocator.Find()` gives (Task 10), if there is one: first `Data/Client/ClientFullBuild0.package` of the game folder, then each other package of `GameInstall.Roots`. When the rig comes from there, print `note: rig <name> from the game folder <path> (<source>)` on stderr. `export-rig` takes `--rigs` as optional by the same rule. When no rig is found, the error names the places that were searched and says `give --rigs <path> or set TS4TOOLS_GAME_DIR`.
- An existing `<out.blend>` is refused without `--force`. `--timeout` is a whole number of seconds from 1 to 86400, default 600.
- Failures (exit code 1, one `error:` line): clip not found, rig not found (name the places that were searched), a channel type that cannot be decoded (name the type), Blender not found, script failure.
- On success, print to stdout `Wrote <out.blend>: <n> bones, <m> bones with curves, <ticks> ticks`.

- [ ] **Step 1: Write the failing library tests** in `BlendBuildTests` (need Blender, and the game package where a clip is used):
  - `Build_ThenRead_GivesTheSamePoses` as a theory over the dance and the walk clip: build from `ClipAnimation.FromClip`, read back, and compare `TranslationAt`, `RotationAt` and `ScaleAt` for each bone and tick within 1e-4.
  - `Build_HasTheStudioLayout`: the armature is named `rig`, the action has the clip name, and `CurveKeyCounts` has an entry for a bone exactly if the clip has a channel for it, with the number of keys of that channel.
  - `Build_EqualsTheStudioExport` (needs the dance sample): the rest bones and the poses of the built file equal those that `ReadAsync` gives for the Sims 4 Studio file, within 1e-3, eyelid bones skipped, bones ending in `.001` ignored.
  - `Build_RigAlone_HasNoAction`.
- [ ] **Step 2: Run them and make sure that they fail.**
- [ ] **Step 3: Implement mode `build` and `BuildAsync`.**
- [ ] **Step 4: Run the library tests.** Expected: PASS.
- [ ] **Step 5: Write the failing CLI tests**: `Export_GameClip_WritesBlend` (dance clip by key, `--rigs` unused because the rig is in the same package, output in a temporary folder named `my files é`. Assert the stdout line and that `ReadAsync` of the result has 166 ticks), `Export_ByClipName`, `Export_WithoutPackage_FindsTheClipInTheGameInstall` (needs the game: two positionals, the dance clip by name, stderr has the `note: clip` line), `Export_ExistingOutput_NeedsForce`, `Export_UnknownPrefix_AsksForRig` (a package built in the test with a clip named `zz_x`), `Export_RigNotFound_NamesThePlaces`, `Export_UndecodableChannel_NamesTheType` (a clip built in the test with a channel of type `F4HighPrecisionNormalizedQuaternion` and a two-bone rig), `ExportRig_WritesRig` (`cuRig` with `--rigs` set to the game package), `ExportRig_WithoutRigs_FindsTheGameInstall` (needs the game: no `--rigs`, `TS4TOOLS_GAME_DIR` set in the environment of the test run, stderr has the `note:` line), `Export_NoRigAnywhere_NamesTheOptionAndTheVariable` (use the internal overload of the command that takes a `Func<GameInstall?>`, so that the test does not depend on the machine).
- [ ] **Step 6: Run them and make sure that they fail. Implement the two actions. Run all Blender tests.** Run: `TS4TOOLS_BLENDER=... TS4TOOLS_GAME_DIR=... dotnet test tests/TS4Tools.Blender.Tests tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~Blend"`. Expected: PASS.
- [ ] **Step 7: Commit** (`feat(cli): export a clip or a rig to a .blend`).

### Task 7: Encode values and apply an animation to a clip

**Files:**
- Modify: `src/TS4Tools.Wrappers/ClipResource/ClipValueCodec.cs`, `src/TS4Tools.Wrappers/ClipResource/ClipAnimation.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/ClipValueCodecTests.cs`, `tests/TS4Tools.Wrappers.Tests/ClipAnimationApplyTests.cs`, `tests/TS4Tools.Wrappers.Tests/RealData/ClipAnimationRealDataTests.cs`

**Interfaces:**
- Produces:

```csharp
public static class ClipValueCodec
{
    /// F3HighPrecisionNormalized. keys: at least one, ascending ticks, the first at tick 0.
    public static ClipChannel EncodeVector(uint target, ClipSubTargetType subTarget, IReadOnlyList<ClipKey> keys);
    /// F4SuperHighPrecisionQuaternion, SubTarget Orientation. Normalizes each key first.
    public static ClipChannel EncodeQuaternion(uint target, IReadOnlyList<ClipKey> keys);
}

public sealed record ClipApplyOptions(bool KeepIk = false, float Tolerance = 1e-4f);
public sealed record ClipApplyResult(int BoneChannelsWritten, int IkChannelsRemoved, int IkChannelsKept, int ChannelsKeptWithoutBone);

public sealed class ClipAnimation
{
    /// Replaces the bone movement of clip with this animation. Requires TickCount >= 1.
    public ClipApplyResult ApplyTo(ClipResource clip, ClipApplyOptions options);
    /// Makes a clip header agree with its changed clip.
    public static void ApplyToHeader(ClipHeaderResource header, ClipResource clip);
}
```

Encoding, the same for both functions with `max` 1023 or 4095: over all components of all keys, `lo` is the smallest value and `hi` the largest. `Offset = (lo + hi) / 2`. `Scale = (hi - lo) / 2`, or 1 if that is 0. `index = round(abs(v - Offset) / Scale * max)`. Set flag bit `i` if `v < Offset`. Write a frame for the first key, and for each later key whose indices or flags differ from the frame written before it. Write no flag bit above the sign bits.

`ApplyTo`:

1. Refuse (`InvalidDataException`) a clip whose `CodecData.HasStructuredData` is false, a `TickLength` that differs from the clip's by more than 1e-6, and a clip that has a channel with a single-axis sub-target (`TranslationX` to `ScaleZ`).
2. For each bone of the animation and each of translation, rotation and scale: the channel is written if the clip has a channel with that target (`ClipRestBone.Hash`) and sub-target, or if the value at some tick differs from the rest value of the bone by more than `Tolerance` in a component (for a rotation, after sign alignment). The keys are the values at each tick from `TranslationAt`, `RotationAt` and `ScaleAt`.
3. New channel list: go through the old channels in order. Replace a bone channel that step 2 writes. Keep a bone channel whose target is no bone of the animation (count it in `ChannelsKeptWithoutBone`). Remove an IK channel (a sub-target whose name starts with `IK`) unless `KeepIk`. Then append the channels of step 2 that the clip did not have, in bone order, translation before rotation before scale.
4. `CodecData.NumTicks = TickCount`. `clip.Duration = (TickCount - 1) * TickLength`. Leave the palette, the events, the slot assignments, the namespaces and the flags as they are.

`ApplyToHeader`: copy `Duration` and `CodecData.NumTicks` from the clip. Replace each channel of the header by the clip's channel with the same target and sub-target, and remove a header channel that the clip does not have. If the header keeps a channel, copy the clip's palette.

- [ ] **Step 1: Write the failing encode tests**: `EncodeVector_ThenDecode_IsWithinOneStep` (random keys from a fixed seed in the range -2 to 2: each decoded value is within `Scale / 1023` of the input), `EncodeQuaternion_ThenDecode_IsWithinOneStep` (within `Scale / 4095`), `Encode_DropsRepeatedKeys` (keys at ticks 0 to 9 with the same value give one frame), `Encode_ConstantChannel_HasScaleOne`, `Encode_WritesOnlySignBits` (each `Flags` is below 0x10), `Encode_EmptyKeys_Throws`.
- [ ] **Step 2: Run them and make sure that they fail. Implement the two functions. Run them.** Expected: PASS.
- [ ] **Step 3: Write the failing apply tests** in `ClipAnimationApplyTests`, on a small clip and a three-bone rig built in the test:
  - `ApplyTo_ReplacesExistingBoneChannels`
  - `ApplyTo_BoneAtRestWithoutBaseChannel_GetsNoChannel`
  - `ApplyTo_BoneThatMovedWithoutBaseChannel_GetsAChannel`
  - `ApplyTo_RemovesIkChannelsByDefault` and `ApplyTo_KeepIk_KeepsThemUnchanged` (the kept channel is the same object data: target, type, offset, scale, frames)
  - `ApplyTo_SetsTicksAndDuration` (13 ticks give `Duration` 0.4 within 1e-6)
  - `ApplyTo_KeepsEventsSlotsAndNamespaces`
  - `ApplyTo_ChannelOfUnknownBone_IsKeptAndCounted`
  - `ApplyTo_UnstructuredClip_Throws`, `ApplyTo_OtherTickLength_Throws`
  - `ApplyTo_ResultSerializesAndParsesAgain` (the bytes of the changed clip parse into a clip with `HasStructuredData` true and the same channel list)
  - `ApplyToHeader_CopiesTicksDurationAndSharedChannels`
- [ ] **Step 4: Run them and make sure that they fail. Implement `ApplyTo` and `ApplyToHeader`. Run them.** Expected: PASS.
- [ ] **Step 5: Add the real-data test** `GameClip_AppliedToItself_KeepsItsValues` (theory over the dance and the walk clip): `FromClip`, then make an animation with a key at each tick for each bone from the `...At` functions, apply it to a second copy of the clip with `KeepIk` true, decode the result. Each value equals the original within 1e-3. The set of (target, sub-target) pairs of bone channels is the same as before. The IK channels are unchanged.
- [ ] **Step 6: Run all wrapper tests.** Run: `TS4TOOLS_GAME_DIR=... dotnet test tests/TS4Tools.Wrappers.Tests --filter "FullyQualifiedName~Clip"`. Expected: PASS.
- [ ] **Step 7: Commit** (`feat(wrappers): encode clip values and apply an animation to a clip`).

### Task 8: `blender import`

**Files:**
- Modify: `src/TS4Tools.Cli/Commands/BlenderCommand.cs`
- Test: `tests/TS4Tools.Cli.Tests/BlenderCommandTests.cs`

**Interfaces:**
- Consumes: `BlenderClipExchange.ReadAsync` (Task 5), `ClipAnimation.ApplyTo` and `ApplyToHeader` (Task 7), `FNV64CLIP.GetHash`, the save pattern of `ResourceCommands.ReplaceAsync` (copy to `--output`, then change the copy).

```
ts4tools blender import <in.blend> <package> <clip> --output <new.package> [--base <path>[,..]] [--name <clip name>] [--action <name>] [--armature <object>] [--keep-ik] [--blender <path>] [--timeout <seconds>] [--force]
```

`<package>` is the package that receives the clip. `<clip>` is the base clip: the existing clip whose events and other data the result keeps.

1. `--output` is required (usage error without it). It must not be the same file as `<package>`. An existing output is refused without `--force`.
2. Read the `.blend` with `ReadAsync`. A file with no action is an error (`error: the armature '<name>' has no action; use --action`).
3. Read `<clip>` (key or name, as in Task 6) from `<package>`. If it is not there, read it from each `--base` path in order (a package, or a folder that is searched for `*.package`, as `--rigs` in Task 6). This is the case of a mod package that gets a changed copy of a game clip. Without `--base`, the search goes on in the game install of `GameInstallLocator.Find()` (Task 10), with a `note:` line on stderr that names the folder. A clip that is in none of these places is an error that names the places. Apply the animation with `ClipApplyOptions(KeepIk: args.Has("--keep-ik"))`.
4. With `--name`: set `clip.ClipName` and `clip.CodecData.ClipName` to the name, and store the clip under the instance `FNV64CLIP.GetHash(name)`. The output then holds the old clip and the new clip.
5. If the package where the clip was found has a clip header (type `0xBC4A5044`) with the instance of the clip, apply `ApplyToHeader` to it and store it with the clip. For a base path that is a game folder, also look in the `ClipHeader.package` files of that folder. With `--name`, store the header under the new instance too, with the new names.
6. Copy `<package>` to `--output` and store the resources there with `ReplaceResource` or `AddResource`. A new entry gets compression `0x5A42`. The output never holds other resources of a `--base` path.
7. Print to stdout `Wrote <new.package>: <key>, <ticks> ticks, <n> bone channels`. Print to stderr `note: removed <k> IK channels (use --keep-ik to keep them)` when `k > 0`, and `warning: kept <j> channels of bones that the armature does not have` when `j > 0`. Pass each `TS4TOOLS-WARNING: ` line of the script on to stderr as `warning: ...`.

- [ ] **Step 1: Write the failing tests** (each needs Blender and the game package. Each copies the game clip, the header if one exists, and `auRig` into a small package in a temporary folder first, and works on that package):
  - `ExportThenImport_KeepsTheBoneValues` (dance clip): export, import into `--output`, decode the result. Each bone value equals the original within 1e-3, the output has no IK channel, and stderr has the `note:` line with the count 45.
  - `Import_KeepIk_KeepsTheIkChannels`
  - `Import_Name_AddsTheClipUnderTheNewInstance` (`--name c_test_blender_import_x`: the output has a clip with instance `FNV64CLIP.GetHash` of that name and that `ClipName`, and still has the old clip)
  - `Import_Base_AddsTheGameClipToAnotherPackage`: `<package>` is a small package with one string table and no clip, `--base` is the game package, `--name c_test_blender_base_x`. The output holds the string table, the new clip and nothing else from the game package (its resource count is 2, or 3 with a clip header), and the game package is unchanged (same length and write time).
  - `Import_ClipInNeitherPlace_NamesThePlaces`
  - `Import_Output_PassesScanRoundtrip` (`ts4tools scan <output> --roundtrip --json <file>`: `parse-error` and `roundtrip-mismatch` are 0)
  - `Import_StudioFile_Works` (needs the dance sample: import `a_motive_bladder_idle_dance.blend` over the game dance clip. Values equal the game clip within 2e-3, eyelid bones skipped)
  - `Import_WithoutOutput_IsUsageError`, `Import_OutputSameAsPackage_IsUsageError`, `Import_ExistingOutput_NeedsForce`
  - `Import_TwoArmatures_ListsThem` and `Import_ArmatureAndActionOptions_SelectOne`. Make the test file with a small Blender run in the test: open an exported `.blend`, duplicate the object `rig` as `rig_child` with a copy of its action named `second`, and save. Without options, exit code 1 and stderr names `rig` and `rig_child`. With `--armature rig_child --action second`, exit code 0.
  - `Import_SceneNotAt30Fps_IsRefused` (a test file whose scene has `render.fps = 24`)
  - `Import_ActionThatStartsAtFrame10_StartsAtTickZero` (a test file whose keys were moved by 10 frames: the result has the same tick count and values as the unmoved file)

  For the test files that need a change inside Blender, add the test-only script `tests/TS4Tools.Blender.Tests/Scripts/make_test_blend.py`, and run it with `Process` and the Blender arguments of the Global Constraints.
- [ ] **Step 2: Run them and make sure that they fail.**
- [ ] **Step 3: Implement the `import` action.**
- [ ] **Step 4: Run the tests.** Run: `TS4TOOLS_BLENDER=... TS4TOOLS_GAME_DIR=... dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~BlenderCommandTests"`. Expected: PASS.
- [ ] **Step 5: Run the whole suite and the format check.** Run: `dotnet build` (0 warnings), `TS4TOOLS_BLENDER=... TS4TOOLS_GAME_DIR=... dotnet test`, then `dotnet test` with both variables unset (the new tests skip), then `scripts/check-format.sh`.
- [ ] **Step 6: Commit** (`feat(cli): import a .blend animation into a clip`).

### Task 9: Documentation and agent instructions

**Files:**
- Modify: `AGENTS.md`, `docs/agent-guide.md`, `docs/licensing.md`, `docs/real-data-validation.md`
- Test: `tests/TS4Tools.Core.Tests/DocSamplesTests.cs` only if the guide gains a C# block marked "Sample N" (the guide says that each such block is copied from that file)

Write the text by the rules of the `simple-english` skill. Take each command, option and message from `ts4tools blender --help` and from a real run, not from this plan.

- [ ] **Step 1: `AGENTS.md`, "What this is".** Add `src/TS4Tools.Blender` to the project list: the exchange with Blender (exchange file, Blender runner, the embedded script), optional at run time.
- [ ] **Step 2: `AGENTS.md`, the command table.** Add one row for each of `blender check`, `blender export`, `blender export-rig` and `blender import`, with the usage line and a purpose of under 15 words.
- [ ] **Step 3: `AGENTS.md`, a new section "Animations in Blender"** after "Common tasks". It tells an agent how to use the feature:
  - What it needs: Blender 4.5 or later, found by `--blender`, `TS4TOOLS_BLENDER` or `PATH`. `$T blender check` shows what the tool found.
  - Where game data comes from: the tool finds the game install by `TS4TOOLS_GAME_DIR`, Steam's library list, the EA app registry entry or the default folders, and prints which folder it used. `--rigs`, `--base` and the package argument of `export` name other places.
  - The workflow as a command block, run for real before it goes in:

    ```bash
    $T blender check                                             # 1. is Blender there?
    $T blender export a_some_clip_x adult.blend                  # 2. clip and rig -> .blend (the clip and the rig come from the game install)
    $T blender export-rig cuRig child.blend                      # 3. a target rig, if you move to another rig
    #                                                              4. edit in Blender, or run a transfer script on the files
    $T blender import result.blend mymod.package a_some_clip_x --name c_some_clip_x --output out.package
    $T scan out.package --roundtrip                              # 5. the result still parses and round-trips
    ```
  - What the `.blend` holds: one armature named `rig` with the game bone names, one action with the clip name, 30 frames per second, frame 0 is tick 0, no body mesh.
  - How the packages relate: `<package>` receives the clip, `--base` says where the base clip comes from when it is not in `<package>` (for a mod, the game folder), and `--output` is the copy of `<package>` that import writes.
  - What import does: it reads the final pose of each frame (constraints applied, so no "Bake Action" is needed), keeps the events and all other data of `<clip>`, removes IK channels unless `--keep-ik`, and writes only to `--output`.
  - The limits: no body mesh, `--rig` is needed for a clip name that does not start with `a_` or `c_`, a `.blend` opens only in the Blender version that saved it or a later one, and Sims 4 Studio changes four eyelid bones on export where TS4Tools keeps the game values.
- [ ] **Step 4: `AGENTS.md`, "Common tasks".** Add the rows "Edit an animation in Blender" and "Move an animation to another rig (for example adult to child)", each pointing at the new section.
- [ ] **Step 5: `docs/agent-guide.md`.** Add `blender` to the command synopsis (near the `ts4tools asm` line), and a section "Animations in Blender" with the same content as step 3 plus: the layout of the exchange file (Task 3), the decoding formula and the conversion rule (spec, "Proven before the plan"), and the library entry points `ClipAnimation.FromClip`, `ClipAnimation.ApplyTo`, `BlenderLocator.FindAsync`, `BlenderClipExchange.BuildAsync` and `ReadAsync`.
- [ ] **Step 6: `docs/licensing.md`.** In the section on tooling that is not shipped, add Blender: GPL, started as a separate program, not linked and not distributed with TS4Tools. State the licence only after you read it in the Blender install (`/mnt/ai/blender/blender-5.3.1-linux-x64/license/` or the file that the install has).
- [ ] **Step 7: `docs/real-data-validation.md`.** Add the three environment variables of the Global Constraints and the one command that runs the Blender tests.
- [ ] **Step 8: Check.** Run `dotnet test tests/TS4Tools.Core.Tests --filter "FullyQualifiedName~DocSamplesTests"`, `python3 scripts/third_party_notices.py check` and `scripts/check-format.sh`. Expected: all pass.
- [ ] **Step 9: Commit** (`docs: how to use the Blender clip exchange`).

### Task 10: Find the game install (run this task after Task 5 and before Task 6)

The user asked on 2026-12-09 whether the rigs folder can be inferred from the game install. No code finds a Sims 4 install today: the embedded `GameFolders.xml` is the legacy table of The Sims 3 folders. Tasks 6 and 8 use this locator as the default for `--rigs` and `--base`.

**Files:**
- Create: `src/TS4Tools.Core/FileTable/GameInstallLocator.cs`
- Test: `tests/TS4Tools.Core.Tests/GameInstallLocatorTests.cs`

**Interfaces:**
- Produces:

```csharp
namespace TS4Tools.FileTable;

/// Path: the folder that holds Data/Client. Roots: Path and, on macOS, the separate packs folder.
/// Source: "TS4TOOLS_GAME_DIR", "Steam", "EA app" or "default folder".
public sealed record GameInstall(string Path, IReadOnlyList<string> Roots, string Source);

public static class GameInstallLocator
{
    public const string EnvironmentVariable = "TS4TOOLS_GAME_DIR";
    public const string SteamAppId = "1222670";
    public static GameInstall? Find();
    /// For tests: every outside fact comes through the arguments.
    internal static GameInstall? Find(Func<string, string?> environment, IReadOnlyList<string> steamRoots,
        IReadOnlyList<string> defaultFolders, Func<string?> registryInstallDir);
    internal static IReadOnlyList<string> ReadSteamLibraries(string libraryFoldersVdf);
}
```

A folder is a game folder if it holds `Data/Client/ClientFullBuild0.package`. The order of the search, where the first valid folder wins:

1. The environment variable `TS4TOOLS_GAME_DIR`. If it is set and is not a game folder, the result is null: the user named a folder, so do not use another one in silence.
2. Steam: for each Steam root, read `steamapps/libraryfolders.vdf`, take each `"path"` value, and test `<path>/steamapps/common/The Sims 4`. Steam roots: `~/.steam/steam` and `~/.local/share/Steam` on Linux, `~/Library/Application Support/Steam` on macOS, `C:/Program Files (x86)/Steam` on Windows. Read the `.vdf` file as text with a regular expression for `"path"` lines, with a size limit of 1 MB, and undo its `\\` escapes.
3. EA app, Windows only: the registry value `Install Dir` of `HKEY_LOCAL_MACHINE\SOFTWARE\Maxis\The Sims 4` (also under `WOW6432Node`). Follow the registry code that `GameFolders.cs` has.
4. Default folders: `C:/Program Files/EA Games/The Sims 4` and `C:/Program Files (x86)/Origin Games/The Sims 4` on Windows, `/Applications/The Sims 4.app/Contents` and `~/Applications/The Sims 4.app/Contents` on macOS.

On macOS the packs are in a sibling folder `The Sims 4 Packs`. `tests/TS4Tools.Wrappers.Tests/RealData/RealDataCorpus.cs` (`MacPacksDir`) and "Game folders" in `docs/agent-guide.md` have the rule. Put that folder in `Roots` when it exists.

Legacy has no counterpart for The Sims 4 (`legacy_references/Sims4Tools/s4pi Extras/Filetable/` finds Sims 3 folders through `GameFolders.xml`). Say so in the header comment. Only the Steam search on Linux can be tested on the build machine. Say in a comment that the Windows and macOS locations are not tested on a real install.

- [ ] **Step 1: Write the failing tests**, each with temporary folders and the internal `Find` overload: `Find_EnvironmentVariable_Wins`, `Find_EnvironmentVariableThatIsNoGameFolder_GivesNull`, `Find_SteamLibrary_IsFoundThroughTheLibraryList` (a fake Steam root whose `libraryfolders.vdf` names a second library that holds the game), `Find_DefaultFolder_IsLast`, `Find_Nothing_GivesNull`, `Find_MacLayout_AddsThePacksFolder` (a fake `The Sims 4.app/Contents` with a sibling `The Sims 4 Packs`), `ReadSteamLibraries_ReadsEachPathAndUndoesEscapes`, `ReadSteamLibraries_FileTooLargeOrMissing_GivesNone`. One more test needs the real machine and skips when `~/.steam/steam/steamapps/libraryfolders.vdf` is absent: `Find_OnThisMachine_FindsAFolderWithTheBasePackage`.
- [ ] **Step 2: Run them and make sure that they fail.** Run: `dotnet test tests/TS4Tools.Core.Tests --filter "FullyQualifiedName~GameInstallLocatorTests"`.
- [ ] **Step 3: Implement `GameInstallLocator`.**
- [ ] **Step 4: Run the tests.** Expected: PASS. On the build machine the last test finds `/mnt/ai/SteamLibrary/steamapps/common/The Sims 4` with the source `Steam`.
- [ ] **Step 5: Commit** (`feat(core): find the Sims 4 game install`).
