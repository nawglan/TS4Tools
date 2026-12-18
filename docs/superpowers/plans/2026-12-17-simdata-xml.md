# SimData XML Conversion Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `ts4tools` converts SimData between the game's binary form and the XML form of Sims 4 Studio, with no change to a resource that the user did not edit.

**Architecture:** A static facade `SimDataXml` in `TS4Tools.Wrappers` sits on an encoder (XML to binary) and a decoder (binary to XML) that share one type table. The CLI calls the facade in `pack`, `replace`, `unpack` and `extract`. `unpack` writes XML only when the encoder gives back the same bytes.

**Tech Stack:** .NET 10, System.Xml.Linq, xUnit v3, AwesomeAssertions.

**Spec:** `docs/superpowers/specs/2026-12-17-simdata-xml-design.md`. It holds the layout rules and the type table that tasks 1 and 2 implement.

## Global Constraints

- Branch `feat/simdata-xml`. Run `dotnet` from `~/.dotnet-ms` (`export DOTNET_ROOT=$HOME/.dotnet-ms PATH=$HOME/.dotnet-ms:$PATH`).
- No `using System.*` in `.cs` files. Add a `<Using>` to the `.csproj` when one is missing.
- Every new file in `src/TS4Tools.Wrappers` starts with a `// Source:` comment: legacy `DataResource.cs` lines 48-72, 211-236, 416-427 and 572-593 for the structures, and game data of December 2026 for the rest.
- Parse and format numbers with `CultureInfo.InvariantCulture`.
- Limits: 4,000,000 values, 64 nested levels.
- The build has 0 warnings, and `scripts/check-format.sh` passes before each commit.
- Never write to the game install, `/mnt/ai/sims` or a Mods folder. Commit no game data.
- Commit messages are conventional, with a body that gives the reason.

## Review Focus

1. A computer with a comma as the decimal sign: `0.1` still reads and writes as `0.1` (Task 1 and Task 2).
2. A user edits a value to text that does not fit the type (`abc`, or 300 for a UInt8): an error with the line, no package (Task 1 and Task 3).
3. A file that an editor saved as UTF-16 or with a BOM: it converts like UTF-8 (Task 1).
4. A binary file whose offsets point back to a parent row: the decoder stops at the depth limit, and `unpack` keeps the file binary (Task 2).
5. A text with leading spaces, a line break or a character that XML cannot hold: it comes back exactly, or the file stays binary (Task 2).

---

### Task 1: XML to binary

**Files:**
- Create: `src/TS4Tools.Wrappers/SimDataResource/SimDataType.cs`, `SimDataEncoder.cs`, `SimDataXml.cs` (same folder)
- Test: `tests/TS4Tools.Wrappers.Tests/SimDataXmlTests.cs`

**Interfaces:**
- Produces: `public static class SimDataXml` with `public static byte[] FromXml(ReadOnlyMemory<byte> xml)`, which throws `ResourceFormatException`.
- Produces: `internal enum SimDataType : ushort` with the 22 names and codes of the spec, and `internal static class SimDataTypes` with `int Size(SimDataType)`, `int Alignment(SimDataType)` and `bool TryParse(string name, out SimDataType type)`.
- Produces: `internal static class SimDataEncoder` with `byte[] Encode(XDocument document)`, and the constants `MaxValues = 4_000_000` and `MaxDepth = 64`.

- [ ] **Step 1: Write the golden test.** `FromXml_Sample_GivesTheGameLayout` compares `SimDataXml.FromXml(Encoding.UTF8.GetBytes(SampleXml))` with `Convert.FromHexString(SampleHex)`. The scripts that rebuilt the game files made these bytes.

```csharp
internal const string SampleXml = """
    <?xml version="1.0" encoding="utf-8"?>
    <SimData version="0x00000101" u="0x00000000">
      <Instances>
        <I name="sample" schema="Sample" type="Object">
          <T name="label">Hi</T>
          <L name="numbers">
            <T type="Int64">5</T>
            <T type="Int64">-1</T>
          </L>
          <V name="pick" variant="0x00000010" schema="Flags">
            <T name="a">1</T>
            <T name="b">0</T>
            <T name="c">1</T>
          </V>
          <T name="size">0.1</T>
        </I>
      </Instances>
      <Schemas>
        <Schema name="Sample" schema_hash="0x11111111">
          <Columns>
            <Column name="label" type="String" flags="0x00000000"/>
            <Column name="numbers" type="Vector" flags="0x00000000"/>
            <Column name="pick" type="Variant" flags="0x00000000"/>
            <Column name="size" type="Single" flags="0x00000000"/>
          </Columns>
        </Schema>
        <Schema name="Flags" schema_hash="0x22222222">
          <Columns>
            <Column name="a" type="Boolean" flags="0x00000000"/>
            <Column name="b" type="Boolean" flags="0x00000000"/>
            <Column name="c" type="Boolean" flags="0x00000000"/>
          </Columns>
        </Schema>
      </Schemas>
    </SimData>
    """;

internal const string SampleHex =
    "44415441010100001800000004000000E0000000020000000000000000000000" +
    "B7010000FF98DA23C80000000D000000180000006C0000000100000000000080" +
    "C59D1C81C40000000D00000003000000700000000100000000000080C59D1C81" +
    "000000800100000001000000640000000300000000000080C59D1C8100000080" +
    "0800000008000000580000000200000000000000000000000000000000000000" +
    "300000003C000000020000001400000010000000CDCCCC3D0000000000000000" +
    "0100010000000000000000000000000048690000000000000000000000000000" +
    "0500000000000000FFFFFFFFFFFFFFFFD4000000FF98DA231111111118000000" +
    "2000000004000000C900000032F6CD6822222222030000005800000003000000" +
    "9F000000729FFE230A00000014000000000000807E0000006D0864660E000000" +
    "0400000000000080720000006633E780150000000C0000000000008050000000" +
    "7D7A86E10B00000000000000000000805F0000007C5D0C050000000002000000" +
    "00000080490000007D5D0C05000000000100000000000080330000007E5D0C05" +
    "0000000000000000000000806C6162656C006E756D62657273007069636B0073" +
    "697A650053616D706C6500610062006300466C6167730073616D706C6500";
```

- [ ] **Step 2: Write a test for each type.** `FromXml_EachType_StoresTheValue` is a theory over `(string type, string text, string rowHex)`. It uses a schema with the one column `x` of that type and compares the first bytes of the first row. Cases: `Boolean 1 01`, `Int8 -1 FF`, `UInt8 200 C8`, `Int16 -2 FEFF`, `UInt16 65535 FFFF`, `Int32 -3 FDFFFFFF`, `UInt32 4 04000000`, `Int64 -1 FFFFFFFFFFFFFFFF`, `UInt64 1 0100000000000000`, `TableSetReference 258 0201000000000000`, `LocalizationKey 0x4CAF0020 2000AF4C`, `Single 0.5 0000003F`, `Float2 1,2 0000803F00000040`, `Float3 1,2,0.5 0000803F000000400000003F`, `Float4 1,2,0.5,0 0000803F000000400000003F00000000`, and `ResourceKey 00B2D882-00000001-0000000000000002 020000000000000082D8B20001000000`.

- [ ] **Step 3: Write the input tests.**
  - `FromXml_CommaCulture_ReadsThePoint` sets `CultureInfo.CurrentCulture` to `de-DE` inside the test (it is per thread), restores it, and gives `SampleHex`.
  - `FromXml_Utf16OrBom_GivesTheSameBytes` runs `SampleXml` as UTF-8 with a BOM and as UTF-16 with a BOM. Use a declaration with `encoding="utf-16"` for the second.
  - `FromXml_BadInput_NamesTheLine` is a theory over a replacement in `SampleXml` and a part of the message. Every message also matches `line \d+`. Cases: `>5<` to `>abc<` (`'abc'`, `Int64`), `>1</T>` in column `a` to `>2</T>` (`Boolean`), the `size` value element removed (`size`), `name="size">` in the instance to `name="sise">` (`sise`), the second `type="Int64"` item to `type="Int32"` (`one type`), `schema="Flags"` to `schema="None"` (`None`), and `type="Single"` to `type="Double"` (`Double`).
  - `FromXml_NotSimData_Throws` gives `<I/>`, an empty input, cut XML, and a document with a DTD.
  - `FromXml_TooDeep_Throws` builds 65 nested variants.

- [ ] **Step 4: Run the tests and see them fail.** Run `dotnet test tests/TS4Tools.Wrappers.Tests --filter FullyQualifiedName~SimDataXmlTests`. Expected: the build fails, because `SimDataXml` does not exist.

- [ ] **Step 5: Implement the three files.** Load with `XmlReader` (`DtdProcessing.Prohibit`, no resolver) and `LoadOptions.SetLineInfo | LoadOptions.PreserveWhitespace`, and turn `XmlException` into `ResourceFormatException`. Hold each table as a growing byte buffer with a list of `(position, target table, target position)`, and write the offsets when all tables have their place. The spec fixes the order of tables, rows and names.

- [ ] **Step 6: Run the tests.** Run the command of step 4. Expected: all pass.

- [ ] **Step 7: Commit** as `feat(wrappers): convert SimData XML to the binary form`.

### Task 2: Binary to XML, and the checks on game data

**Files:**
- Create: `src/TS4Tools.Wrappers/SimDataResource/SimDataDecoder.cs`
- Modify: `src/TS4Tools.Wrappers/SimDataResource/SimDataXml.cs`
- Test: `tests/TS4Tools.Wrappers.Tests/SimDataXmlTests.cs`, and create `tests/TS4Tools.Wrappers.Tests/RealData/SimDataXmlRealDataTests.cs`
- Modify: `docs/real-data-validation.md`, `AGENTS.md` (the variable `TS4TOOLS_S4S_TUNING`)

**Interfaces:**
- Consumes: `SimDataXml.FromXml`, `SimDataType`, `SimDataTypes`, `SimDataEncoder.MaxValues` and `MaxDepth` from Task 1.
- Produces: `public static byte[] ToXml(ReadOnlyMemory<byte> data)` (UTF-8, no BOM, `\n`, indent of two spaces; throws `ResourceFormatException`).
- Produces: `public static bool TryToExactXml(ReadOnlyMemory<byte> data, [NotNullWhen(true)] out byte[]? xml)`. It is true only when `FromXml` of the result gives exactly `data`, and it never throws for bad data.

- [ ] **Step 1: Write the tests.**
  - `ToXml_Sample_GivesTheS4sForm`: `ToXml(SampleHex)` as text equals `SampleXml` with `\n` line ends and one at the end. It also runs under `de-DE`.
  - `TryToExactXml_Sample_IsTrue`.
  - `TryToExactXml_Text_ComesBackOrIsRefused`: a theory over the text of `label`. `"  a "`, `"a\nb"`, `"a\r\nb"`, `"<&>\""` and `"é"` give true and the same bytes. A sample whose text byte is `0x01` gives false.
  - `TryToExactXml_DamagedData_IsFalse`: an empty input, each cut of the sample from 1 to 477 bytes, a table count of `0x7FFFFFFF`, and a variant offset that points to its own object.
  - `TryToExactXml_RandomDamage_NeverThrows`: 5,000 copies of the sample with 1 to 4 random bytes changed (fixed seed).

- [ ] **Step 2: Run them and see them fail.** Use the command of Task 1, step 4. Expected: the build fails, because `ToXml` does not exist.

- [ ] **Step 3: Implement the decoder.** Validate each offset and count against the data. Find the target table of an offset by its row range, with a binary search. Count each value and each level against the limits. Write a float with `ToString("R", CultureInfo.InvariantCulture)`. Write the text with a small writer of its own, as `PackedXml.DecodeToText` does: S4S ends an empty element with `/>` and no space, and `XmlWriter` always adds one. Write `\r` as `&#xD;`, and refuse a character that XML cannot hold.

- [ ] **Step 4: Run the tests.** Expected: all pass.

- [ ] **Step 5: Write the real-data tests** in the pattern of `SimDataWriterRealDataTests`, with `[Trait("Category", "RealData")]`.
  - `EveryGameSimData_ComesBackExactly`: every not-empty SimData of `Data/Simulation/SimulationDeltaBuild0.package`, `Data/Simulation/SimulationFullBuild0.package` and `Data/Client/ClientFullBuild0.package` gives `TryToExactXml` true.
  - `TwoKnownFiles_KeepTheirValues`: for the two files of the spec, `TryToExactXml` is false, and `ToXml(FromXml(ToXml(data)))` equals `ToXml(data)`.
  - `S4sExport_GivesTheGameBytes`: for each SimData of `SimulationDeltaBuild0.package` with a file in the folder `TS4TOOLS_S4S_TUNING`, `FromXml` gives the game bytes. A difference is accepted only in a 4-byte float, by 8 units in the last place at most. The test prints the counts and needs at least one exact match.

- [ ] **Step 6: Run the real-data tests.** Run `TS4TOOLS_GAME_DIR="/mnt/ai/SteamLibrary/steamapps/common/The Sims 4" TS4TOOLS_S4S_TUNING=/mnt/ai/sims/base_game/tuning dotnet test tests/TS4Tools.Wrappers.Tests --filter FullyQualifiedName~SimDataXmlRealDataTests`. Expected: all pass, none skipped, and 21,604 exact files with 267 rounded ones.

- [ ] **Step 7: Document the variable** in `docs/real-data-validation.md` and in "Build and test" of `AGENTS.md`.

- [ ] **Step 8: Commit** as `feat(wrappers): write SimData as Sims 4 Studio XML`.

### Task 3: The commands

**Files:**
- Modify: `src/TS4Tools.Cli/Manifest.cs`, `S4sName.cs`, `Commands/PackCommand.cs`, `Commands/UnpackCommand.cs`, `Commands/ResourceCommands.cs`
- Test: `tests/TS4Tools.Cli.Tests/S4sNameTests.cs`, and create `tests/TS4Tools.Cli.Tests/SimDataXmlCliTests.cs`

**Interfaces:**
- Consumes: `SimDataXml.FromXml` and `SimDataXml.TryToExactXml`, and `S4sName.IsSimDataXml(ResourceKey, ReadOnlySpan<byte>)`.
- Produces: `S4sName.ToFile(ResourceKey key, int duplicateIndex, ReadOnlyMemory<byte> data)`, which returns `(string Name, ReadOnlyMemory<byte> Content, bool Converted)` and replaces `S4sName.FileName` in both commands.
- Produces: `PackCommand.ToResourceData(ResourceKey key, byte[] data, string file)`, which returns `byte[]` and replaces `RejectSimDataXml`. It throws `CliException` with the file name in front of the message of the converter.
- Produces: `ManifestResource.Form` (`string?`, left out of the JSON when null), the constant `ManifestResource.SimDataXmlForm = "simdata-xml"`, and `PackageManifest.ConvertedFormatVersion = 2`.

- [ ] **Step 1: Write the tests.** A helper makes a package with the binary sample of Task 1.
  - `Unpack_S4sNames_WritesSimDataXml_AndPackGivesItBack`: the file is `545AC67A!005FDD0C!000000000003518A.sample.SimData.xml` and holds the sample XML, the manifest has `formatVersion` 2 and the form, and `compare` exits 0 with `0 edited`.
  - `Unpack_WithoutTheOption_KeepsBinary_AndManifestVersion1`: the manifest text has no `form`.
  - `Unpack_SimDataThatDoesNotComeBack_StaysBinary`: a sample with one extra byte at its end gives `.SimData.data`, one `note:` line with `1 SimData`, and `pack` gives the same bytes.
  - `Pack_EditedXml_ChangesTheValue`: `>5<` to `>7<` in the file gives the bytes of `FromXml` for the edited text.
  - `Pack_BrokenXml_NamesFileAndLine_AndWritesNoPackage`: exit code 1.
  - `Pack_S4sFileAdded_IsConverted`, for a folder with no manifest, in UTF-8 and UTF-16.
  - `Pack_ManifestWithAnUnknownForm_IsRefused`, and version 3 is refused as today.
  - `Replace_Xml_IsConverted`.
  - `Extract_S4sName_WritesXml_AndExtractToAFile_WritesBinary`: follow the process pattern of `Extract_S4sNames_WritesTheResourceUnderItsS4sName_AndKeepsAnExistingFile` for the first half.
  - Change the refusal tests of `S4sNameTests`: XML that has no content (`<SimData/>`) is still refused, now with the message of the converter. The test of an unchanged XML resource without a form stays as it is.

- [ ] **Step 2: Run them and see them fail.** Run `dotnet test tests/TS4Tools.Cli.Tests --filter "FullyQualifiedName~SimDataXmlCli|FullyQualifiedName~S4sName"`. Expected: the new tests fail.

- [ ] **Step 3: Implement.** `sha256` covers the bytes of the file that `unpack` wrote, and `memSize` stays the size of the resource. `pack` converts a SimData file with XML text when it has the form, when it changed, when its entry has no hash, or when the manifest does not list it. `pack` writes one line `note: converted <n> SimData file(s) from XML`.

- [ ] **Step 4: Run the tests.** Run `dotnet test tests/TS4Tools.Cli.Tests`. Expected: all pass.

- [ ] **Step 5: Run the real program.** Unpack the game's `SimulationDeltaBuild0.package` to the scratch folder with and without `--use-s4s-filenames`, pack both, and compare both with the original. Expected: the two comparisons report the same differences (42 compression labels). Then pack one `.SimData.xml` of the S4S export and scan the result with `--roundtrip`. Expected: `parse-error 0`.

- [ ] **Step 6: Commit** as `feat(cli): convert SimData XML in pack, replace, unpack and extract`.

### Task 4: The documentation

**Files:**
- Modify: `AGENTS.md`, `docs/agent-guide.md`, `CHANGELOG.md`, the help text of the four commands
- Test: `tests/TS4Tools.Core.Tests/DocSamplesTests.cs`, when the guide gets a new library sample

**Interfaces:**
- Consumes: the behavior of Task 3 and `SimDataXml` of Tasks 1 and 2.

- [ ] **Step 1: Find the old statements.** Run `grep -n "SimData" AGENTS.md CHANGELOG.md docs/agent-guide.md src/TS4Tools.Cli/Commands/*.cs`. Each statement that `pack` or `replace` refuses the XML, or that `unpack` writes `.SimData.data` for all SimData, is wrong now.
- [ ] **Step 2: Correct them** with the text of "Behavior" in the spec. The changelog entry of the refusal becomes an entry of the conversion, because no release had the refusal. Add the manifest version 2 to the guide.
- [ ] **Step 3: Add a library sample** for `SimDataXml.TryToExactXml` and `FromXml` to the guide, in the form that `DocSamplesTests` compiles.
- [ ] **Step 4: Run everything.** Run `dotnet build`, `dotnet test` and `scripts/check-format.sh`. Expected: 0 warnings, all pass, formatting correct.
- [ ] **Step 5: Commit** as `docs: describe the SimData XML conversion`.
