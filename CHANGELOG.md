# Changelog

This file lists the changes that can break code or scripts that use TS4Tools. The GitHub Releases page lists every
pull request of a release.

## Unreleased

### Changes in behavior

- `ts4tools blender export`, `export-rig` and `import` refuse, with a usage error (exit 2) and also with `--force`,
  an output that is any package that a search of the run can read: each package file of `--rigs` and `--base`, each
  `*.package` below a folder of them, and each `*.package` of the game folder when the run searched it. Before, they
  refused only the package where a search found the clip, the rig or the clip header, and the packages of `--rigs`
  or `--base`. For example, `blender export-rig auRig <game>/Data/Client/Other.package --force` replaced that game
  package when the rig came from the game folder. `morph` uses the same check. A `--rigs` or `--base` value that
  names no path (`--rigs ,`) is now a usage error: before, it searched no path of the option, skipped the game
  folder, and ended in a "not found" error. An empty or white-space output (`--output` of `import`, the
  `<out.blend>` of `export` and `export-rig`) is now a usage error: before, an empty one gave
  `error: ArgumentException: ...` and exit 1, and a white-space one was taken as a file name.
- `ts4tools blender export` and `export-rig` with `--rigs`: the error for a rig that no `--rigs` path holds now ends in
  `; give a --rigs path that holds the rig`. Before (0.7.0), it ended in `; give --rigs <path> or set
  TS4TOOLS_GAME_DIR`, but with `--rigs` the game folder is not searched, so the variable does not help. Without
  `--rigs` the text does not change.
- `ts4tools blender export` checks `--rig` with the other arguments, before the output and before it reads the
  package of the clip. An empty `--rig` or a key of another type is now a usage error (exit 2) also when the output
  exists or the clip cannot be read. Before, such a run ended with the error of the output or of the clip (exit 1).
- `ts4tools replace --output`, `blender import` and `simdata update <package> --output` check for a cancel (Ctrl+C)
  one more time after the edited copy is complete and before it replaces the output. A cancel in that moment now ends
  the run with no new output. `replace --output` and `blender import` write `error: cancelled` and exit 1.
  `simdata update` writes its summary, then `error: the write failed: cancelled`, and exits 1. Before, the run wrote
  the output. `simdata update` on an unpack folder or on files does not write a copy and does not make this check.
- No line that a command of `ts4tools` writes on stderr holds a raw control character (category Cc, for example CR,
  LF, TAB or ESC), a format character (category Cf, for example U+202E or U+200B) other than U+200C and U+200D,
  U+2028, U+2029 or a lone surrogate. A name, a path or a value from a file or the command line shows such a character
  as an escape (`\r`, `\n`, `\t`, `\uXXXX`, or `\UXXXXXXXX` above U+FFFF), so that it cannot start a false line or
  drive a terminal. The lines that can hold such a text are the `error:`, `warning:` and `note:` lines, the `added:`
  and `replaced:` lines of `pack`, the tuning line of a refused `asm` edit, the lines of Blender's output that
  `blender` shows after an error, the `Extracted` line that `extract` writes to stderr when its file is standard
  output, and the `Wrote` line that `simdata update` writes to stderr. Before, these lines wrote such a character as
  it is, except in the texts that `hash` and `simdata` escaped already. Text with no such character is written as
  before. A backslash, U+200C and U+200D in a name stay as they are in most lines. A message that quotes or checks a
  value can show them in escaped form (`\\`, `\u200C`, `\u200D`). For example, `morph dmap ... --size 'a\b'` writes
  `error: --size must be draft or final: 'a\\b'`. The form is not part of the contract, so a script must not take a
  name from a line of stderr: it reads stdout, the `--json` output or the file system.

- `ts4tools pack` gives the place of a JSON syntax error in `manifest.json` as a user counts it:
  `error: <dir>/manifest.json: invalid manifest JSON (line 5, byte 4): ...`. Before, the line ended with the place of
  the JSON reader, `Path: $.header | LineNumber: 4 | BytePositionInLine: 3.`, which counts from 0, so an editor showed
  the fault one line later. A message of the reader of more than 200 characters is cut after 200 characters
  and ends with `...`.

- `ts4tools blender` reads an empty entry as the record with which a delta build of the game removes a resource
  (compression label 0xFFE0). The search for a clip, a rig or a clip header in a folder (the game, `--rigs`, `--base`)
  stops at such an entry, writes a `note:` line with the package and the key, and gives "not found". Before, it took
  the empty entry as the data: `export-rig` wrote a `.blend` with no bone for such a rig. An empty entry in a package
  file that you give (`<package>`, or a file of `--rigs` or `--base`) counts as "this package does not hold it", and
  the search goes on. A file that you give and that also lies below a folder of the search is read again there, as a
  package of that folder. The game data of version 1.130.87.1020 has such entries for rigs. `export` and `export-rig`
  also refuse data under the key of the rig that is no rig with bones, with an error that names the rig, the package
  and the size of the data. Before, a rig with no bone gave a `.blend` with no bone, and the error for other such
  data named no package (for `export`, it named the clip and not the rig).

- Every command of `ts4tools`, the application and `PathRedactor.Default` (`PathRedactor.ForCurrentUser`) also hide
  the path that the profile folder or the Documents folder leads to through a symbolic link or a junction, with the
  same token (#189). For example, with `/home` a link to `/var/home` (Fedora Silverblue), an error line of `info`
  shows `/var/home/<name>/x.package` as `~/x.package`. Before, only `scan` hid that form, for its roots and the paths below them. A Documents folder below
  that form of the profile gets no `{Documents}` token. A combining mark after a hidden folder is now part of the
  name, on every system: `/home/jose` followed by U+0301 (the folder `josé` of another account, in decomposed form)
  stays as it is, where before the text became `~` with the accent after it. The redactor reads the file system
  for the two folders at its first use. It does not read a folder whose path text is a network or device path (one
  that starts with two separators, or a separator and `?`). It does read a folder on a mounted share with a plain
  path, and a link that leads to a share, so a share that does not answer can delay the start of a command. When a
  target of the Documents folder is outside the profile, that target shows as `{Documents}`.
- `ts4tools simdata check`, `simdata update` and the SimData check of the application read a plain tuning in UTF-16,
  and one whose first element (`<I>` or `<M>`) starts after the first 4 KiB, for example after a long comment (#372).
  0.7.0 left such a tuning out with no message, and its SimData counted as a SimData with no tuning. The scripts of
  the game read a tuning with `ElementTree.parse`, which takes UTF-16 and has no such limit, and a test in the game
  showed that the game loads a tuning in UTF-16. The game data and 708 mod packages of December 2026 hold no tuning
  of those two forms, so no result for them changes. What changes for other data:
  - The SimData is compared with such a tuning. `simdata check` can write `differ` lines and give exit code 1 where
    0.7.0 gave exit code 0, and `simdata update` can write values that 0.7.0 did not write.
    `TuningXml.LooksLikeTuning` and `SimDataCheckInput.CanBeTuning` give true for such data.
  - A tuning in UTF-16 whose XML declaration names another encoding gives an error to its SimData, and exit code 1.
    An editor that saves a tuning as UTF-16 ("Unicode") makes such a file, because it keeps `encoding="utf-8"` in
    the declaration. The game does not read such a file: in a test, the object of such a tuning lost all its
    interactions, not only the one of that tuning, and the game wrote no exception file. The error is `The tuning is in UTF-16, and its XML declaration names the encoding utf-8. The game does
    not read such a file. Change the declaration to encoding="utf-16", or save the file as UTF-8.` The declaration
    can name `utf-16`, or `utf-16le` or `utf-16be` when that is the byte order of the data.
  - `TuningXml.Read` gives that error for every caller, so a module tuning file (type `0x03B33DDF`) gets it too.
    For most names 0.7.0 gave another error for such a file, for example `The tuning is not valid XML. Name cannot
    begin with the '.' character, hexadecimal value 0x00.` For a few names that the XML reader of .NET takes for
    UTF-16 data (`ucs-2`, `ISO-10646-UCS-2` and `ucs-4` for either byte order, `unicode` for little-endian data,
    `unicodeFFFE` for big-endian data) 0.7.0 read the file and compared the SimData of a module tuning file. Now that is an error, because the game
    does not read such a file.
  - A plain tuning in UTF-32 is still left out: the parser of the game does not read UTF-32. A module tuning file
    is tuning by its type in any encoding, as before.
  - UTF-16 with no byte order mark is found by a zero byte in the first two bytes, as the parser of the game finds
    it. `TuningXml.Read` reads such data also when it starts with white space, for every caller (0.7.0: an error
    of the XML reader).
  - In `LooksLikeTuning`, a comment or a declaration no longer ends inside its own start: `<!--><I n="x" />` and
    `<?><I n="x" />` give false now (0.7.0: true), and `<!--> --><I n="x" />` gives true (0.7.0: false).
  - In the application, a commit that saves a tuning as UTF-16 no longer removes the notice of its SimData as that
    of a SimData with no tuning. When the declaration names UTF-16 or the file has none, the check compares the
    SimData with the new tuning: the notice gets the new count, or goes when the two agree. When the declaration
    names another encoding, nothing is compared: the notice keeps its count, and the status line gives the error
    above. The status line for data that the check does not read as tuning has a new second sentence:
    `It reads tuning only as XML of at most 32 MiB, in UTF-8 or UTF-16, whose first element is <I> or <M>.`
- A SimData with rows that no value points at gets its own reason (#343). `SimDataXml.TryToExactXml` gave false for
  such data before too, so no result changes: `unpack --use-s4s-filenames` keeps it binary and `simdata update`
  refuses it with `not-exact`. The reason was `the XML does not give back the same bytes`. Now it is, for example,
  `The SimData holds 264 bytes of rows that no value points at, the first at 0x360. The XML would not hold them and
  would not give back the same data.` Characters that no value points at (a text, or Char8 values of a list) get the
  same sentence with `of characters (texts or Char8 values)` in the place of `of rows`. The text is in
  `binary-simdata.txt`, in the `note:` line of `extract` and in the `refused` line of `simdata update`. A script
  that looks for the old text must look for the new one too.
- `ts4tools simdata check` and `simdata update` write the reason of a module tuning file (type `0x03B33DDF`) that
  cannot be read one time (#365). 0.7.0 wrote the same long `error:` line for each SimData whose class can be in the
  file. Now the file gets one line, before the first of those SimData:
  `error: <file>: the module tuning cannot be read, so its classes are not known: <reason>`. The line of each SimData
  names the file only: `error: <SimData>: the module tuning <file> cannot be read`. The exit code and the count of
  errors in the summary do not change: the summary counts the SimData, not the line of the file. A script that looks
  for the old text in the line of a SimData must look for the new one.
- When several module tuning files of one input cannot be read, the error of a SimData is about them all: its class
  can be in each of them. 0.7.0 named only the first file, so the next run showed the second one. The text of the
  error gives their number and the first file, and the list of the result has each file. Each file gets its
  `error:` line, and the line of a SimData is
  `error: <SimData>: 2 module tuning files cannot be read (the first is <file>)`. The `text` of a `--json` finding
  and `Error` of the library are then
  `2 module tuning files cannot be read, so their classes are not known. The first is <file>: <reason>`. With one
  file, both keep the text of 0.7.0.
- The review dialog of the application (Tools > Update SimData from Tuning, and "Review and Update..." of the notice)
  does the same: one line "Module tuning <file> was not read, so its classes are not known: <reason>" for each file
  above the SimData, and a short error under each SimData. The list of the SimData whose update failed gives the
  reason of each file with the first SimData, and the short error with the others.
- In the application, a review ("Review and Update..." of the notice, or Tools > Update SimData from Tuning) that
  starts before the check of a write of data that the check does not read as tuning ends now says why the notice of a
  SimData went, as that check does (#373). 0.7.0 removed the notice with no word. When the review has nothing to
  show (no SimData differs or failed), the sentence comes after the status of the review, for example `No SimData
  was compared: no tuning of the package pairs with it (1 SimData resource checked). The SimData of buff_b is no
  longer compared with a tuning: 6017E896:00000000:0000000000000002 is empty.`
  When the dialog opens, the sentence is a line of the dialog above the SimData, and Copy takes it.

Tags of the types that the wrappers parse (#327):

- `ExtList` (`TS4Tools.Core`) gives a tag to 56 types that a TS4Tools wrapper parses and that 0.7.0 showed as
  `UNKN`, and it corrects the tag of `0x78C8BCE4` from `WRMF` to `WMRF`, the magic of its data. The legacy list
  `Extensions.txt` does not change. A new file, `TS4ToolsExtensionCorrections.txt`, replaces 13 of its entries, and
  `TS4ToolsExtensions.txt` adds 44 types.
- The 13 corrected legacy entries (0.7.0 gave `UNKN`, except for `0x78C8BCE4`): `0x010FAF71` `AGMP`, `0x033B2B66`
  `KDTR`, `0x105205BA` `SPRE`, `0x6DFF1A66` `MTXC`, `0x729F6C4F` `HDES`, `0x78C8BCE4` `WMRF` (was `WRMF`),
  `0x8B18FF6E` `HOTC`, `0xB91E18DB` `MAGA`, `0xB93A9915` `THIX`, `0xC71CA490` `TXPT`, `0xD65DAFF9` `RDES`,
  `0xE2249422` `ACCH`, `0xEAA32ADD` `CPRE`.
- The 44 added types (0.7.0 gave `UNKN` and `.bnry`, and `ExtList.IsKnown` was false): `0x0119B36D` `QWMK`,
  `0x1709627D` `H2OM`, `0x3EAAA87C` `LDNB`, `0x47FDDFBC` `WMSK`, `0x4E71B4E6` `QWMM`, `0x656322B7` `CMRF`,
  `0xAEE860E4` `CBTR`, `0x8E71065D` `THUM`, `0xAB19BCBA` `THUM`, `0xB67673A2` `THUM`, `0xBD491726` `THUM`,
  `0x13CF0ED2` `CDTR`, `0x1427C109` `CTTL`, `0x5003333C` `CPND`, `0x99C07284` `CPTR`, `0xCC09004D` `CLDR`,
  `0xFE33068E` `CWTR`, `0xFF56010C` `COCS`, `0x01942E2C` `LDES`, `0xA680EA4B` `WDES`, `0x06AC244F` `TLEV`,
  `0x07576A17` `CUTP`, `0x26AF8338` `PLTL`, `0x9D7E7558` `PLTB`, `0xC4DFAE6D` `PLTP`, `0x2D277213` `SPSC`,
  `0x346CB93E` `TDCH`, `0x3A1E944E` `PATH`, `0x9D1AB874` `SCLP`, `0xA7815676` `CPAL`, `0xFD57A8D7` `CTLD`,
  `0x1B192049` `SWB2`, `0x1B19204A` `SWH2`, and with the tag of a legacy wrapper list `0x0580A2CD`, `0x0580A2CE`,
  `0x0580A2CF`, `0x6B6D837D`, `0x6B6D837E` and `0x6B6D837F` `SNAP`, `0x0668F635` `TWNI`, `0x2F7D0002` `IMAG`,
  `0x021D7E8C` `TREE`, `0x63A33EA7` `ANIM` and `0x736884F1` `VPXY`. No resource of these last 11 types is in the
  game install. `ExtList.IsKnown` is true for all 44 types, and `ExtList.KnownTypes` lists them.
- Some extensions change. The four added thumbnail types get `.png`, as the legacy `THUM` types of the same wrapper.
  The `SNAP` and `TWNI` types get `.png` and `0x2F7D0002` gets `.jpg`, the extensions of the legacy
  `ImageResources.txt`. 0.7.0 gave `.bnry` to all of them. `0x6DFF1A66` gets `.bnry`, because its data is never XML.
  0.7.0 gave the legacy `.xml`. The other types keep `.bnry`.
- `ts4tools unpack` writes `.png` files for the four thumbnail types and the seven `SNAP` and `TWNI` types, a `.jpg`
  file for `0x2F7D0002`, and `.bnry` files for `0x6DFF1A66`, in place of `.bnry` and `.xml`. `ts4tools pack` still packs a directory that an older build unpacked with the old names,
  because it takes the file names from `manifest.json`. A script that looks for the old extension or for `UNKN` to
  find one of these types must look for the new one.
- `ts4tools list` shows the new tag, also in the `tag` field of `list --json`. The reports of `ts4tools scan` show
  the new tag. The counts do not change. `SpecificResource.LongName` starts with the new tag, for example `WMRF-`.
- The application shows the new tag and extension in each place that shows the tag or the extension of a type. The
  type name in the resource list is for example `AGMP (0x010FAF71)` and `QWMK (0x0119B36D)`. 0.7.0 showed
  `UNKN (0x010FAF71)` and `Unknown (0x0119B36D)`. The type lists of the Resource Details dialog and of Manage
  Wrappers show the tag. The extension filter of the Replace Resource file dialog and the file of an external helper
  use the new extension.
- The type list of the Package Statistics window takes its names from the same table as the resource list. A type
  with no friendly name shows its tag, for example `WMRF`. 0.7.0 showed `Unknown` for each type outside a list of 11,
  and four names of that list were wrong: `0x545AC67A` (SimData) was `Audio (SNR)`, `0x02D5DF13` (`JAZZ`) was
  `SimData`, `0x01D10F34` (`MLOD`) was `Rig (BSRF)` and `0x0418FE2A` (`CFEN`) was `Catalog Object`. `0x00B2D882`
  is `Image (DDS/DST)` in the window now, as in the resource list. 0.7.0 showed `Image (DST)`.
- "Total Resources" of the Package Statistics window counts the resources that are not marked deleted, as the list
  by type does. When some are marked deleted, the line names them apart, for example `2 (and 1 marked deleted)`.
  0.7.0 counted them in the total and not in the list.
- The resource list and the Package Statistics window name the type `0x73E93EEB` `Manifest (XML)`. 0.7.0 named it
  `Tuning Instance`. The type holds the manifest of a Sims3Pack (legacy extension `.manifest`), not tuning.
- The resource list and the Package Statistics window name the type `0x6017E896` `Buff Tuning (XML)`. 0.7.0 named
  it `Tuning Instance (XML)` in the resource list and `Tuning (XML)` in the window. The type holds the tuning of
  buffs, one of many types of instance tuning.
- The export file name of the application ends in the new tag and extension, for example `%%+WMRF.bnry`,
  `%%+THUM.png` and `%%+MTXC.bnry`. 0.7.0 wrote `%%+WRMF.bnry`, `%%+UNKN.bnry` and `%%+UNKN.xml`. The import reads
  the key from the first part of the name, so it still takes a file that 0.7.0 exported.
- The s4pi layer (`s4pi.Extensions.ExtList`) reads the legacy list only and does not change. A recompiled plugin
  still sees `WRMF` for `0x78C8BCE4` and `UNKN` `.xml` for `0x6DFF1A66`.

The folders of a Batch Import in the application (#335):

- Add Folder of the Import Batch dialog shows the walk of the folder: a line with the folder and the count of files
  found so far, and a Stop button. Stop ends the walk at once, also when a network share does not answer, and adds no
  file. While the walk runs, OK, Add Files, Add Folder, Remove Selected, Clear All and a drop on the dialog are
  refused. Cancel and each other close of the dialog stop the walk. 0.7.0 showed nothing during the walk, and the
  dialog took OK and other changes meanwhile.
- After the walk, a line in the dialog says how many files were added, and how many were not because they were in
  the list already. A folder that cannot be read (no permission, a share that went away) adds no file, and the line
  gives the reason. 0.7.0 added nothing in that case and said nothing.
- A dropped folder and a folder of `-import` on the command line use the same walk. Stop of the status bar ends it at
  once, and nothing is imported (status `Stopped while the folders were read. Nothing was imported.`). A folder that
  cannot be read stops the import with nothing imported, and a message gives the reason. In 0.7.0 the walk had no
  Stop, and the status bar showed only `Import error: <reason>` for a dropped folder and `Start up error: <reason>`
  for a folder of the command line (the check for updates at the start then did not run).
- The files of a folder come in a fixed order on each system: for each folder, first the files of its folders, then
  its own files, and each in the ordinal order of their names. For a dropped folder and a folder of `-import`, 0.7.0
  had the same order of folders and files, but took the names in the order of the system, which on Linux is no fixed
  order. Add Folder of the dialog in 0.7.0 gave the own files of a folder before the files of its folders, also in the
  order of the system.
- A link to a folder is followed, and each real folder is read one time. A link back to a parent folder no longer
  lists the files again and again (0.7.0 went on until the path was too long, or did not end). A link that leads
  nowhere is left out, on each system. A link whose target cannot be read (a folder on the way to it gives no
  access) is not left out: it counts as a folder that cannot be read, so no file is added and the reason names the
  link. Hidden files are listed, as before.

The files of external edits and the commands that open a folder or a page (#377):

- A status or a notice that names a kept file ends with a new sentence: `Find it later with Tools > Open Kept Edits
  Folder`. For example: `Text editor error: the file is in use. The edited data was kept: <file>. Find it later with
  Tools > Open Kept Edits Folder`. The texts with `The file of the editor was kept, because it can hold changes:
  <file>` and `The file of the helper was kept, ...` get the same sentence, and so does the notice of a row of the
  property grid with its dialog. 0.7.0 ended these texts with the path. A script or a user that reads the path from
  the end of the text must take the new sentence off. Two more texts about a file that stays in the folder get the
  sentence: the notice `Hex edit of <row>: the hex editor started no program to wait for, ...` ends with `The file
  stays where it is. Find it later with Tools > Open Kept Edits Folder`, and the question of a close of the window
  while a program is open says it after `you can import it later.` (for two or more files: `Find them later with
  ...`).
- Tools > Open Kept Edits Folder says how many files of external edits the folder holds, also when it holds none:
  `Opened the folder of kept edits: <folder>. It holds 2 files of external edits`. The application offers no cleanup
  of the folder (DECISIONS.md, D-0021), so the count shows every file that stays there: the kept edits, the files
  that a crash or a run that did not end left, and the files that the application could not delete. When the folder
  exists and its files cannot be listed, the status says `The application could not list its files`. When the files
  of the temporary folder cannot be listed (the list fails, or the system does not let the application look at the
  folder), the status says `The application could not list the temporary folder <folder>`. 0.7.0 counted such a
  temporary folder as one with no file.
- When no folder is opened, the status gives the exact reason. 0.7.0 said `(it does not exist)` in each case. Now a
  file with the path of the folder gives `<folder> is a file, not a folder`, and a folder that the system does not
  let the application look at gives `The application could not look at <folder>`.
- An open of a folder or a page that fails after its start now gives a status. On Linux and macOS, the system opens
  a folder or a page through a program (`xdg-open`, `open`). The application waits up to 2 seconds for the end of
  that program, and an exit code that is not 0 is a failure: `Could not open the folder <folder>: The program that
  opens it ended with code 3. Open it in the file manager`. 0.7.0 said `Opened the folder ...` then. The status line
  of the command comes when the program ended, at most 2 seconds later. The exit codes of these programs were not
  tested on a real failure, and Windows is not changed: there the system reports a failure at the start.
- Help > Contents, the link of the licence (Help > Licence, and the licence button of the settings), the download
  link of an update at the start and the "Visit Download Page" button of Help > Check for Updates say when the open
  failed. 0.7.0 ignored the failure, and Help > Contents said `Opened help`. The texts are `Could not open the help
  <file or URL>: <cause>. Open it in a web browser`, `Could not open the licence <URL>: ...` and `Could not open the
  download site <URL>: ...`. The settings window shows the text of the licence as a message, because it has no status
  bar. An open that works gives the status of 0.7.0.
- Some files that hold no edit no longer stay in `<Documents>/TS4Tools/Edits`. The application deletes them again
  when the window closes, as 0.7.0 did only for the files of the text editor and the hex editor of a resource:
  - the file of a helper, or of the hex editor of a row of the property grid, whose delete after the run failed,
    for example because a sync client held the file;
  - the file of a helper, or of the hex editor of a row of the property grid, whose delete still waited for a slow
    or network Documents folder when the window closed (0.7.0 could leave it, #374);
  - the part of a file that a failed write left in the folder.

  After a delete that failed, a file that the program wrote to since, or whose write time cannot be read, stays: it
  can hold an edit. A delete that still waited when the window closed is done again with no look at the write time.
  The one exception is the file of a helper that returned changed data: it is deleted, also then, only while it
  has the write time that it had when its data was read.
  A file that can hold an edit that was not applied is never deleted, as before. For example, the file of a helper
  whose changed data was neither applied nor declined and could not be written to a copy stays when its delete
  failed.
- The catalog tag names (`CatalogTagRegistry`) come from the tag tuning of the game, version 1.130.87.1020. The
  table holds 5,630 tags and 74 categories: 5,611 tags and 73 categories of the game, and 19 tags and 1 category of
  the legacy list that the game no longer has. 0.7.0 had the legacy list of 1,758 tags and 47 categories, so a tag such as `Occult_Fairy`
  (`0xCE9`) showed as a number in the application. 29 values have another name now, the name of the game: for
  example `0x4F` was `OutfitCategory_Unused` and is `OutfitCategory_SmallBusiness`. Code that compares
  `CatalogTag.Value` with one of those 29 legacy names must use the new name. The 20 legacy entries keep their legacy
  names, for example `0x301F` `Occult_Alien`. 462 CAS presets of the game hold it in their older copies (the
  `FullBuild` packages of EP01), and their newer copies in `Delta/EP01` hold `0xBBD`. `scripts/catalog_tag_table.py`
  makes the table again after a game patch.
- The wrappers of the formats of TS4 MorphMaker (the second reference, see AGENTS.md) read more data, write more types
  and refuse more damaged data (#140). Each item below says what changed, what it was before, and who is affected.
  `DECISIONS.md` D-0023 to D-0026 give the reasons of the contract changes. D-0026 makes a form that neither the game
  nor TS4 MorphMaker makes (a version, a layout, the width of a field) kept only: a resource that was loaded with it
  opens, saves and can be edited, but no setter or writer puts another resource into it. The items below name each
  such form. A resource that a reader now refuses stays
  in its package as raw bytes: `ts4tools extract`, `unpack` and `pack`, and a save of the package, keep its bytes,
  because they do not read it through the wrapper. Only the typed view refuses it. The application shows "Error reading
  resource" and the reason in place of the editor, and the `HexOnly` box shows the bytes. `ts4tools scan` counts it as
  `unsupported-version` for a version with no known layout, else as `parse-error`.
  - Sculpt (`0x9D1AB874`, `SCLP`): `TS4Tools.Wrappers.CasPartResource.SculptResource` and `SculptResourceFactory` read
    the type as typed fields. Before, `RcolResourceFactory` gave an `RcolResource` with one raw chunk. Code that casts a
    sculpt to `RcolResource` now fails. `RcolConstants.Untagged9D1AB874` is removed, and `RcolConstants.StandaloneTypes`
    no longer lists the type. The reader refuses a body version other than 96 or 176, a ContexData version other than 3,
    and an object entry that does not cover the body. 0.7.0 opened any sculpt as one raw RCOL chunk, so it opened such
    a sculpt too. Now `ts4tools scan` reports a sculpt with another body or ContexData version as
    `unsupported-version`, and one with a bad object entry as `parse-error`. No game resource is affected: all 3,542
    sculpts of the game parse and write back the same bytes.
  - `SimHotspotControlResource` and `SimHotspotControlItem` can be edited. Before, the wrapper was read-only and wrote
    back the bytes that it read. Seven members have new names: `Unknown1` is `Level` (`HotspotLevel`), `Unknown2` is
    `ColorId`, `Unknown3` is `Cursor` (`HotspotCursor`), `Unknown4` is `SubRegion` (`SimSubRegion?`) and `Unknown5` is
    `RestrictToGender` (`HotspotGenderRestriction?`). In the item, `Unknown1` is `ViewAngles` (`HotspotViewAngles`) and
    `Unknown2` is `Flip`. Five of them also have the new type in brackets. `ColorId` and `Flip` keep the type `byte`. The
    constructor of `SimHotspotControlItem` takes these types in the same places. Each property now has a setter. A setter refuses an empty resource (`Version` 0). A property that
    only some versions hold refuses null in a version that has it (`ArgumentNullException`) and refuses a value in a
    version that lacks it (`InvalidOperationException`), and the message names the `Version` to set first. `Version`
    takes 11, 14 or 15. It gives a field that a higher version adds a default: `Species` `Human` (every version 14 and 15
    hotspot of the game holds a species), the other fields 0. It refuses a lower version (`InvalidOperationException`)
    while a field that it lacks is not at that default. `SetItem` compares the floats of an item by their bits, so a set
    of -0 over 0, or of another NaN, is saved. The list of `Items` changes through `AddItem`, `SetItem`, `RemoveItem`, `ClearItems` and
    `ReplaceModifierInstance`, and `MaxItemCount` is 255. Every game and mod hotspot gives back its bytes.
  - `CasPresetResource` can be edited. Before, the wrapper was read-only. `BodySubType` (`uint?`) is now `SubRegion`
    (`SimSubRegion?`). `Archetype` was a `uint` and is now the flags enum `Archetypes`. Versions 8 to 11 are read,
    and a preset that was loaded with one of them is written with it. Before, they gave
    `UnsupportedResourceVersionException`. Their layout comes from the reader of TS4 MorphMaker alone: no game or mod
    resource of these versions was found to confirm it. A property that only some versions hold refuses null in a version that
    has it (`ArgumentNullException`) and a value in a version that lacks it (`InvalidOperationException`). `AddSculpt`,
    `SetSculpt`, `AddModifier` and `SetModifier` refuse a region in version 9 or later and a missing region in version 7
    or 8, and `AddTag` and `SetTag` refuse a tag value above 16 bits below version 10, all with
    `InvalidOperationException`. A bad index gives `ArgumentOutOfRangeException`. Each message of such a refusal names
    the step that works. `Version` takes 7 and 12, and a version from 8 to 11 only for a preset that was loaded with
    exactly that version: for any other preset, a new one too, it throws `ArgumentOutOfRangeException`. The game has
    versions 7 and 12, and TS4 MorphMaker makes 12 (`DECISIONS.md` D-0026). A higher version gives a field that it adds
    a default (`BodyFrameGender` 0, `Species` `Human`, `SubRegion` `None`, `IsPartSet` false). A lower version refuses
    (`InvalidOperationException`) while a field that it lacks is not at that default, or while a tag value does not fit
    in 16 bits (below version 10). A change from version
    9 or later to 7 or 8 gives each sculpt and modifier the preset's `Region`, as TS4 MorphMaker does for a new entry. A
    change from 7 or 8 to 9 or later drops those regions, and refuses while an entry has a region other than the
    preset's `Region` (an entry with no region does not stop it). A list item that a property grid
    changed in place and that the version cannot hold makes `Data` throw `InvalidOperationException`. `IsEmpty` is now
    true when `Version` is 0. The lists change through `AddSculpt`, `SetSculpt`, `RemoveSculpt`, `ClearSculpts`,
    `ReplaceSculptInstance`, `AddModifier`, `SetModifier`, `RemoveModifier`, `ClearModifiers`,
    `ReplaceModifierInstance`, `AddTag`, `SetTag`, `RemoveTag` and `ClearTags`. All 7,115 game presets give back their
    bytes.
  - `SimPresetResource` can be edited. Before, the wrapper was read-only. `Unknown1` is now `CasPresetFlag`. Each
    property has a setter that refuses an edit of an empty resource and a value that the version cannot hold
    (`InvalidOperationException`, and the message names the `Version` to set first). `AddTag` and `SetTag` refuse a tag in
    version 1, and a tag value above 16 bits in version 2, with the same exception. A bad index gives
    `ArgumentOutOfRangeException`. `Version` takes 1, 2 or 5. A change to version 5 gives `CasPresetFlag`, `Unknown2`, `PrototypeId` and
    `VariantThumbnailInstance` the value 0. A change to 1 or 2 refuses (`InvalidOperationException`) while one of them is
    not 0. The color and tag lists change through `AddSwatchColor`, `SetSwatchColor`, `RemoveSwatchColorAt`,
    `ClearSwatchColors`, `AddTag`, `SetTag`, `RemoveTag` and `ClearTags`, and `MaxSwatchColors` is 255. All 2,964 game
    presets with data give back their bytes, and 44 more are empty (a scan of December 2026).
  - `SimModifierResource` (SMOD): `SubRegion` has the type `SimSubRegion` and was a `uint`. Its setter refuses a value
    other than `None` while `Version` is below 144 (`InvalidOperationException`): set `Version` first. A new SMOD has
    version 144 (see below). A change of `Version` to below 144 refuses while `SubRegion` is not `None`. Before, the value was
    dropped on save. `SetBoneEntry` compares the multiplier by its bits. The reader refuses a ContexData with two or more
    object entries, or with an entry that does not cover the body, and it refuses bytes after the bone list. Before, it
    kept any entries and dropped such bytes on save. All 2,032 distinct SMODs of the game and the 57 SMODs of the sample
    mods have one such entry and no such bytes. An SMOD with no object entry (legacy s4pi and TS4Tools 0.7.0 write one
    for an SMOD made from an empty resource) is read with the body after the header, and the writer gives it the entry.
    So its saved data differs from the file in the object count and the added entry, and `ts4tools scan --roundtrip`
    reports such a file as `roundtrip-mismatch`. The writer computes the object entry again, so an edit of
    `ContextData.ObjectData` does not survive. Before, an added bone entry or a `Version` change across 144 left a wrong
    body length.

    `Version` takes 112 and 144, and another version only for an SMOD that was loaded with exactly that version: for
    any other SMOD, a new one too, it throws `ArgumentOutOfRangeException`. The writer throws
    `InvalidOperationException`, when `Data` is read, for a `ContextData.Version` other than 3 that the SMOD was not
    loaded with. 0.7.0 took and wrote any version. The game has SMODs of version 112 and 144, all with the ContexData
    version 3, and TS4 MorphMaker makes 144 and 3 (`DECISIONS.md` D-0026). Code that set another version sets 112 or
    144, and code that set another ContexData version sets 3. The reader still takes any version.
  - `SimModifierResource` (SMOD): a new SMOD (from an empty resource or `CreateEmpty`) is the one that TS4 MorphMaker
    makes: ContexData version 3 with the resource's own key as the one public key and one object entry, `Version` 144
    (0x90), the region `Eyes`. Before, every field was 0, the ContexData had no key and no object entry, and code had to
    set `Version` to 144 before `SubRegion`. `Version` no longer takes 0 for a new SMOD (see above), so code that
    relied on version 0 uses 112 or 144. The public key is the
    resource's own key where MorphMaker writes 0:0:0, because every game and sample mod SMOD holds its own key.
  - `SimModifierResource.LinkTag` is derived from `ContextData.DelayLoadKeys`, as TS4 MorphMaker writes it: 0x30000001
    (`BlendGeometryLinkTag`) when the list holds a key, else 0. Before, the writer wrote the stored value, so a change of
    the delay-load keys needed a change of `LinkTag` too. The setter now takes only the current or the derived value and
    throws `InvalidOperationException` for any other: code that sets the link tag adds or removes the BGEO key instead.
    A file whose stored link tag is not the derived value keeps it while the delay-load keys are present or absent as
    in the file, so that the unedited resource gives back its bytes. Every SMOD of the game (2,032 distinct) and of the
    sample mods (57) stores the derived value, so none of them changes.
  - `DeformerMapResource` (DMAP): `ScanLine.ScanLineDataSize` is read-only, computed from the content, and has the type
    `int`. It was a settable `ushort`, so a compressed line whose data changed wrote the old size, and the file read
    back with lost or shifted bytes. The writer throws `InvalidOperationException` for a line whose `NumIndexes`
    differs from its index arrays, and for a line above 65,535 bytes. The new `ScanLine.ValidateForWrite()` makes the
    same checks. Before, the writer checked neither: a `NumIndexes` above the length of the index arrays gave
    `IndexOutOfRangeException`, a lower one wrote only that many indexes, and the size of a line was written as it was
    set.

    The reader refuses (`InvalidDataException`) an uncompressed line whose stored size is not its real size (4 header
    bytes and the pixels). Before, the stored size was read and written back, and the pixels were read from the real
    size. No game map has such a line. One damaged map of the sample mods has one: its size field of the scan lines is
    4 bytes larger than the data that follows, and the header of its first line is zero. 0.7.0 refused that map too,
    with another message ("Invalid scan line compression value"). The lead of this list says what happens to such a
    resource. A message about one scan line, of the reader or of the writer, now starts with `DMAP scan line N: `, with
    the 0-based index of the line, and the message about a null array names the array.

    The reader also refuses (`InvalidDataException`) bytes after the last scan line, and bytes after the header of a
    map with no scan lines. Before, it read past them, and a save dropped them without notice. No game map has such
    bytes, and none of the 41 other maps of the sample mods has them.

    The reader refuses (`InvalidDataException`) a map with scan lines whose `MaxRow` is below `MinRow` or whose `MaxCol`
    is below `MinCol`. 0.7.0 computed the row count and the width in 32 bits, so such a range wrapped around. When the
    wrapped row count and the wrapped width were each 1 to 8,192 (for example, `MinRow` 0xFFFFFFFF and `MaxRow` 0 gives
    2 rows), 0.7.0 read the map, and `Data` gave back the same bytes. `Data` threw only for a reversed column range
    with an uncompressed line. So a map that 0.7.0 read and saved unchanged can now be refused when it is read. A
    wrapped row count of 0 (`MaxRow` one below `MinRow`) made 0.7.0 read no scan line, and a save then dropped all the
    lines without notice. 0.7.0 refused the other reversed ranges, as now. No game or sample mod map has a reversed
    range.

    The writer throws `InvalidOperationException` for a map with scan lines whose count differs from
    `MaxRow - MinRow + 1`, with `MaxRow` below `MinRow`, with `MaxCol` below `MinCol`, or with a width above 8,192 or
    more than 8,192 rows. A map with no scan lines ignores the ranges. Before, the writer saved each such map, except a
    reversed column range with an uncompressed line, which threw `InvalidOperationException`. The reader then refused
    most of them. It read a map with more scan lines than its row range and dropped the extra lines without notice, and
    it read a reversed range that wrapped around as described above. The writer also throws
    `InvalidOperationException` for `ScanLines` that is null or holds a null line. Before, a null list gave
    `ArgumentNullException` before version 7 and `NullReferenceException` in versions 7 and 9, and a null line gave
    `NullReferenceException`. The writer also refuses a line with a null array (`InvalidOperationException`). Before, a
    null array gave `NullReferenceException` when the writer used it, and the writer ignored it when it did not.

    The writer throws `InvalidOperationException` for a value that the version does not store and that is not the
    value that the reader gives for that version: below version 6 a `Species` other than `Invalid` (0), below version
    7 a `SkintightMinVal` or `SkintightDelta` other than 0 (also -0), and below version 9 a `B1` other than 3 and a `B2` or
    `B3` other than 0. The message names the field, the value, the version to set and the value that the version
    keeps. The setters still take any value, so the error comes when `Data` is read. Before, the writer dropped such a
    value without notice, also in 0.7.0. So a map of version 6 to 9 whose `Version` is set lower now needs these fields
    at those values before a save. A map that was read from a file
    saves with no edit. A robe range (`RobeMinVal`, `RobeDelta`) that the file does not hold, below version 7 or when
    `HasRobeChannel` is not `Present`, is still dropped without notice, because an image import with no robe data
    switches the robe channel off.

    In a map of version 7 or later with no stored robe range, `RobeMinVal` and `RobeDelta` give the skin-tight range
    until a value is set. They gave 0 before, so a robe channel that an image import switched on wrote the range 0.
    `DeformerMapImageConverter.ToImage` fills an empty scan line with 0x80, the value for "no delta". It filled it with
    0 before.

    `DeformerMapImageConverter.ToImage` also gives 0x80 for the robe pixels of a line whose robe channel is `Dropped`,
    as TS4 MorphMaker does. It gave 0 before, as s4pi does, and 0 decodes to the largest negative delta. So the robe
    image of such a map changes (`ToImage`, `ToBitmap` and the robe export of the application). An import of that robe
    image with `ImportFromImage` gives the robe layer 0x80 in place of 0.

    Before version 7, a scan line with the flag 2 and the stored size 3 is read as an empty line (`ScanLine.IsEmpty`),
    as TS4 MorphMaker reads and writes it, and such a map gives back its bytes. The writer stores an empty line below
    version 7 only for a map that was loaded below version 7 with an empty line, and refuses it for any other map
    (`InvalidOperationException`): the game has empty lines only in maps of version 7 and 9, and MorphMaker makes them
    only in maps of version 7 (`DECISIONS.md` D-0026). Before, also in 0.7.0, the reader refused such a line, and the
    writer refused every empty line below version 7 (`InvalidOperationException`). s4pi and TS4Tools 0.7.0 cannot read a
    map that holds such a line. A flag 2 line with the size of a compressed line (5 bytes or more) is still a compressed
    line, as s4pi reads it, and a save stores its flag as 1. The reader refuses a flag 2 line with a stored size of 0 to
    2 or 4 (`InvalidDataException`), and the message names the size. No game map has a flag 2 line before version 7.

    Versions 6 and 8 are read, and a map that was loaded with one of them is written with it. Before, also in 0.7.0,
    they gave `UnsupportedResourceVersionException`, and `ts4tools scan` counted them as `unsupported-version`. Their
    layout comes from the reader of TS4 MorphMaker alone: no game or mod map of these versions was found to confirm
    it. Version 6 stores `Species` but no ranges, and version 8 has the layout of version 7, so the refusal of a
    `Species` above starts below version 6. The message for a version with no layout names the versions that the
    writer takes for the map: `Set Version to 5, 7 or 9`, with the kept-only version that the map was loaded with. A version above 9 is still refused.

    The writer throws `InvalidOperationException`, when `Data` is read, for a `Version` of 0 to 4, 6 or 8, a
    `HasRobeChannel` of 3 or more, and a `ScanLine.RobeChannel` of 3 or more in a line that is not empty, unless the
    map was loaded with that value. The game has maps of version 5, 7 and 9 with the robe channels 0, 1 and 2 only,
    TS4 MorphMaker makes version 7 with the same robe channels, and in a test the game crashed on maps of version 8
    (`DECISIONS.md` D-0026). The setters still take any value. The message is for example `DMAP: Version is 8. The
    game has maps of version 5, 7 and 9, and TS4 MorphMaker makes version 7. Version 8 is written only for a map that
    was loaded with it (the game crashed on such maps in a test). Set Version to 5, 7 or 9.` 0.7.0 wrote the versions
    0 to 5, 7 and 9 and any robe-channel byte, and a new map had version 1. Code that sets such a version or robe
    channel on a map that was not loaded with it sets 5, 7 or 9, and `Present`, `Dropped` or `IsCopy`. The messages of
    the other version checks name only the versions that the writer takes for the map.

    A new map (made from empty data, also by `CreateEmpty`) has `Version` 7, `SkintightMinVal` -0.75 and
    `SkintightDelta` 1.5, the values that TS4 MorphMaker gives a map that it makes. It had `Version` 1 and the range 0.
    Code that makes a new map and sets version 5 now also sets `SkintightMinVal` and `SkintightDelta` to 0, or the
    writer throws `InvalidOperationException` when `Data` is read. A new map cannot be written with a version of 0 to
    4, 6 or 8 (see above).

    Before version 7, a scan line with a flag of 3 or more and the stored size 4 is read as a line with no data, as
    TS4 MorphMaker reads and writes it. The new `ScanLine.OtherFlag` keeps the flag, the line keeps its robe-channel
    byte, and a save gives back its bytes. Before, also in 0.7.0, the reader took it for a compressed line and refused
    it, because a compressed line has at least 5 bytes. The reader refuses such a flag with a stored size of 0 to 3
    (`InvalidDataException`), and a flag of 3 or more with the size of a compressed line is still a compressed line.
    A map of version 8 reads such a line of 4 bytes in the same way, and refuses the flag with another stored size.
    Versions 7 and 9 refuse a flag of 3 or more, as in 0.7.0.
    The writer refuses an `OtherFlag` of 1 or 2, an `OtherFlag` on an empty or compressed line, an `OtherFlag`
    in version 7 or 9, and an `OtherFlag` of 3 or more that no line of the loaded map had (`InvalidOperationException`).
    A map that was loaded with lines of the flags 3 and 200 can hold lines of those two flags in any place and number.
    A new map can hold none, because no game map has such a line and TS4 MorphMaker only copies one (`DECISIONS.md`
    D-0026). `DeformerMapImageConverter.ToImage` gives such a line 0x80 (no
    delta). No game map has such a line.
  - `BondBlock` (BOND): a new block has `Version` 1. It was 4. All 2,036 BOND resources of the game have version 1.
    A new `SlotAdjustment` has every value 0, as a new `BoneAdjust` of TS4 MorphMaker: scale (0, 0, 0) and quaternion
    (0, 0, 0, 0). It had scale (1, 1, 1) and quaternion (0, 0, 0, 1). A new adjustment of s4pi is all zeros too. MorphMaker reads a scale of 0
    as no change and an empty quaternion as the identity. Game data holds both forms, so code that needs the old form
    must set `Scale` and `Quaternion`. The writer throws `InvalidOperationException` for more than 10,000 adjustments
    (the most that the reader takes) and for a null item. Before, it wrote a block that the reader refused, or threw
    `NullReferenceException`.

    A BOND resource (type `0x0355E0A6`, still an `RcolResource`) is read in the header layout of TS4 MorphMaker first
    (a ContexData header: version, public, external, delay-load and object counts), and in the RCOL layout of s4pi
    only when that layout does not read the data to the end. The new property `RcolResource.HeaderLayout`
    (`RcolHeaderLayout.ContextData` or `RcolHeaderLayout.Rcol`) keeps the layout that was read, so the resource gives
    back its bytes. All BOND resources of the game and of the sample mods hold the counts 3, 1, 0, 0, 1, which both
    layouts read in the same way, so for them only `HeaderLayout` is new. What changes for other data: a BOND with an
    external key count (the third field, `Unused` in s4pi) other than 0 is read with those external keys at the start
    of `ExternalResources`, and `Unused` is their number. `InsertExternalResource` and `RemoveExternalResourceAt` keep
    that number right in this layout: a key inserted before the last external key is an external key, a key inserted at
    or after index `Unused` (also with `AddExternalResource`) is a delay-load key, and the removal of an external key
    makes `Unused` one smaller. 0.7.0 read such data in the s4pi layout, with other values or an error. In the ContexData layout the chunk is always a `BondBlock`, also when its key has type 0. 0.7.0 gave an
    `UnknownRcolBlock` then. A new BOND (`RcolResourceFactory.CreateEmpty` or an `RcolResource` with no data) holds
    the ContexData layout, version 3, the resource's own key as its one public key, and one `BondBlock` with no
    adjustment, as MorphMaker makes it (with the key that MorphMaker sets when it saves). Before, it had no chunk and
    wrote no data. Each other RCOL type is read and written as before.
    The writer throws `InvalidOperationException` for `ContextData` on a type other than BOND, and for a BOND in that
    layout with another number of chunks than 1 (a new BOND already has its `BondBlock`: change it or use
    `ReplaceChunk(0, ...)`, because `AddChunk` gives a second chunk), a `PublicChunksCount` other than 1, an `Unused` above the number of
    `ExternalResources`, or a chunk that is not a `BondBlock`. For a BOND in the `Rcol` layout it throws for data that
    the ContexData layout reads with other values, because the reader takes that layout first: set `HeaderLayout` to
    `ContextData`. s4pi and TS4Tools 0.7.0 read a BOND that holds external keys in the ContexData layout with other
    values.

    The writer also throws `InvalidOperationException`, when `Data` is read, for three forms of a BOND that the
    resource was not loaded with: the `Rcol` layout, an RCOL `Version` other than 3, and a `BondBlock.Version` other
    than 1. All BOND resources of the game have the ContexData layout, RCOL version 3 and body version 1, and TS4
    MorphMaker makes the same (`DECISIONS.md` D-0026). In a test the game read a BOND with one external key in the
    ContexData layout. A BOND that was loaded with such a form keeps it, saves with it after an edit, and can be
    changed to the allowed value and back. The body version counts for the resource: a BOND takes a `BondBlock` of
    a version that one of its chunks had at load, also a new block, and a block that is moved from another BOND does
    not carry its version. `BondBlock.Serialize` alone writes any version. 0.7.0 wrote any version, wrote every BOND
    in the `Rcol` layout, and gave a new block version 4. Code that sets the block version 4 or another RCOL version on a BOND that was not loaded with
    it sets 1 and 3, and code that sets `HeaderLayout` to `Rcol` leaves it at `ContextData`.
  - `RigResource`: a new rig has version 3.1, the only version of the game data. It was 4.2. Version 3.1 has no
    skeleton name, and its IK chains are short: they have no `InfoNodeIndices` and no `SlotInfoIndex`. The writer
    throws `InvalidOperationException` for a rig below major 4 with a `SkeletonName` that is not null or empty, or with
    an IK chain that holds an info node or a slot info index other than 0, because the version cannot store the value.
    The message names the chain, the field and the value. The setters still take any value, so the error comes when
    `Data` is read. Before, the writer dropped such a value without notice, and
    0.7.0 kept it because a new rig was 4.2. Code that builds a rig with a skeleton name or long IK chains can no
    longer write it: the writer takes a version other than 3.1 and `Layout` `RigLayout.Extended` only for a rig that
    was loaded with them (see below). Such code leaves out the skeleton name and the long IK chain fields, or starts
    from a rig that was loaded with the extended layout. A damaged rig gives
    `ResourceFormatException`: truncated data, a count or a name length outside the limits of the reader or larger
    than the data can hold, and bytes after the last IK chain. Before, truncated data gave
    `ArgumentOutOfRangeException` (`ResourceFormatException` when the data ended inside a name), a count or a name
    length outside the limits gave `InvalidDataException`, a count inside the limits that the data cannot hold gave
    `ArgumentOutOfRangeException`, and the reader dropped the trailing bytes without notice. `RigBone.Read` and
    `IkChain.Read` throw the same exception. A `catch` of `InvalidDataException` no
    longer catches a damaged rig. The game data (19,206 non-empty rigs) and the sample mods hold no rig with trailing
    bytes. The writer throws `InvalidOperationException` for a state that the reader refuses or reads as another
    format: a bone or skeleton name longer than 1,024 chars, more than 10,000 bones, more than 1,000 IK chains, an IK
    chain with more than 1,000 bones, a null bone or IK chain, and `Layout` `RigLayout.Extended` for major 4 with a
    minor other than 1 or 2 and for a major above 4 (below major 4 the layout changes nothing). Before, it saved such a rig, and the reader then refused it or read it with other values. Only a null bone
    or IK chain was not saved: it gave `NullReferenceException`. The writer also throws `InvalidOperationException` for a bone
    or skeleton name that holds half of a surrogate pair (a lone surrogate), which UTF-8 cannot store. The message names
    the bone or the skeleton name, the position and the code of the char. Before, also in 0.7.0, the writer saved U+FFFD (the bytes EF BF BD)
    in its place without notice.

    A rig of version 4.1 or 4.2 is read in the layout of TS4 MorphMaker when that layout reads its data. s4pi and TS4
    MorphMaker give two layouts for major 4, and no rig of that version is known: all game rigs are 3.1, where the two
    agree. MorphMaker is the first reference for the formats that it reads. So the reader tries the layout of TS4
    MorphMaker first (no skeleton name, short IK chains), then the s4pi layout (a skeleton name, and 11 info nodes and
    a slot info index in each IK chain), so that a rig that s4pi wrote still opens. Data of a 4.1 or 4.2 rig that fits neither is
    refused (`ResourceFormatException`) with both reasons. Data that both layouts read to the end is read as
    MorphMaker. 0.7.0 read every 4.1 and 4.2 rig with the s4pi layout, so it gives other values for such data. The new property
    `RigResource.Layout` (`RigLayout.Compact` for MorphMaker, `RigLayout.Extended` for s4pi) holds the layout, so the
    rig gives back its bytes. The default is `Compact`. At major 4 or above the writer takes `Extended` only for a rig
    that the reader gave that layout (see the next paragraph). With `Compact` the writer refuses a skeleton name and
    the long IK chain fields, as below major 4. The message names `Layout` for a rig that was loaded with `Extended`,
    and says for any other rig that only a rig that was loaded with `Layout` `Extended` stores them. The writer also
    refuses `Extended` data that the reader would read as the MorphMaker layout, and a `Layout` value that the enum
    does not define.
    s4pi and TS4Tools 0.7.0 read every major 4 rig with the s4pi layout, and they do not check for bytes after the last
    IK chain. So they read a rig that is saved with `Compact` wrong: some such rigs give a read error, and others give
    wrong values with no error (a skeleton name made from the bytes of the IK chains, and lost IK chains), which a save
    in those tools then writes. For example, 0.7.0 reads a `Compact` rig with no bones and one empty IK chain (32 bytes)
    as a rig with a skeleton name of one NUL char and no IK chain, and saves it with 21 bytes. TS4 MorphMaker reads a
    `Compact` rig. Only a rig that was loaded at major 4 can be saved at major 4 (see the next paragraph).

    The writer throws `InvalidOperationException`, when `Data` is read, for a version other than 3.1 and, at major 4
    or above, for `Layout` `RigLayout.Extended`, unless the rig was loaded with exactly that `Major` and `Minor` or
    with that layout. `SetRawGrannyData` throws `InvalidOperationException` for a rig that the reader did not give as
    raw or wrapped Granny data, a new rig too. Every game rig is 3.1 with the compact layout and the Clear format, and
    TS4 MorphMaker writes no rig (`DECISIONS.md` D-0026). The setters of `Major`, `Minor` and `Layout` still take any
    value. 0.7.0 wrote any version, gave a new rig 4.2, and let `SetRawGrannyData` turn any rig into raw Granny data.
    Code that sets another version on a rig that was not loaded with it keeps 3.1 (`Major` 3, `Minor` 1). Code that
    turns a Clear rig into raw data makes a new `RigResource` from the raw bytes.

    A rig of any version is read as the Clear format (`RigFormat.Clear`) when the layout of TS4 MorphMaker reads its
    data to the end, as MorphMaker reads every rig. Before, only version 3 or 4 with minor version 1 or 2 was Clear, as
    in s4pi, and data of any other version was raw Granny data (`RigFormat.RawGranny`, or `RigFormat.WrappedGranny` for
    the first values 0x8EAF13DE and 0). Such data now has bones and IK chains, and `ClipAnimation.FromRig` and
    `FromClip` read it. Data of another version that the Clear reading does not read stays raw Granny data with its bytes, as before.
    Data with the version 3 or 4 and the minor version 1 or 2 that it does not read is a `ResourceFormatException`,
    also as before. All
    rigs of the game (19,206) and of the sample mods (639) are 3.1, so no known rig changes. The extended layout of
    s4pi is read only for 4.1 and 4.2, the versions that s4pi reads it for. A rig of another version than 3.1 is
    written only when it was loaded with that version, and it then reads back as the Clear format. In 0.7.0 a rig of
    a version other than 3 or 4 with minor 1 or 2 read back as raw Granny data. On a rig that was loaded as raw
    Granny data, the writer refuses raw Granny data (`SetRawGrannyData`) that would read back as a Clear rig or not at
    all: empty data, data that the Clear reading reads, and data with the version 3 or 4 and 1 or 2
    (`InvalidOperationException` when `Data` is read). Before, it saved such data, and the reader then gave a Clear rig
    or refused it.
  - `SimOutfitResource` (SIMO): a new resource (made from empty data) has `Version` 0x14, the newest version of the
    legacy layout. It had 1. The writer throws `InvalidOperationException`, when `Data` is read, for a version of
    the legacy layout that no game file has (0x00 to 0x11 and 0x13), unless the resource was loaded with exactly that
    version. The game has the versions 0x12, 0x14, 0x15 to 0x18, 0x1B, 0x1C, 0x20, 0x21, 0x25 and 0x26, and TS4
    MorphMaker makes no sim outfit (`DECISIONS.md` D-0026). The setter still takes any value. 0.7.0 wrote each of
    those versions. So a new sim outfit that code writes with no change of `Version` now has 0x14 in place of 1, and
    code that sets one of those versions on a resource that was not loaded with it sets 0x14 (the same layout) or
    0x12. A resource that was loaded with such a version keeps it, saves with it after an edit, and can be changed to
    a version of the game and back.
  - `NameMapResource`: the reader refuses bytes after the last entry. Before, it dropped them on save. The writer
    throws `InvalidOperationException` for a null name. Before, it threw `ArgumentNullException`. The writer also throws
    `InvalidOperationException` for a name that holds half of a surrogate pair (a lone surrogate), which UTF-8 cannot
    store, and the message names the hash. Before, also in 0.7.0, the writer saved U+FFFD (the bytes EF BF BD) in its
    place without notice. The reader takes any version with the layout of version 1, as TS4 MorphMaker does, and the
    writer writes it back. Before, a version other than 1 gave a `ResourceFormatException`, as in s4pi. All name maps
    of the game and of the sample mods are version 1. The reader also takes a hash that the data holds more than once,
    as MorphMaker does. Before, it gave `ResourceFormatException`, as in s4pi. No game or sample mod name map holds
    one. The new property `Entries` lists every entry in file order, and the writer writes them all, so such a map
    gives back its bytes. The dictionary view shows the first entry of each hash: `Count` is the number of hashes, and
    `Keys`, `Values` and the enumerator leave out a later entry with the same hash. A set through the indexer changes
    the first entry, and `Remove` removes every entry with the hash. `Keys` and `Values` are read-only views that
    throw `NotSupportedException` for an edit, as those of a `Dictionary` do, and `Add` of a hash that the map holds
    throws `ArgumentException`, as before. The entries keep the order of the edits: an entry added after a `Remove`
    goes to the end, where the `Dictionary` of 0.7.0 could write it in the place of the removed entry. A loop over
    the map behaves as with the `Dictionary` of 0.7.0: a new name for a hash of the map, `Remove` and `Clear` inside
    the loop are allowed, and an entry with a new hash stops the loop with `InvalidOperationException`.
  - `LrleResource.ImportRgba` stores a pixel with alpha 0 as `00000000`, in mip 0 and in each lower mip. Before, the
    pixel kept its color. A lower-mip pixel whose filtered alpha is 0 is cleared too. A texture that has transparent
    pixels with a color gets other bytes than with 0.7.0. TS4 MorphMaker does the same, and no game palette holds a
    color with alpha 0 and a color other than 0.
  - GEOM: version 5 with weights of 16 bytes (usage 5, data type 1, element size 16) now reads and writes. Before, the
    reader refused it. Data type 2 for the weights of a version 5 GEOM is now refused. A damaged GEOM (a negative count,
    a count larger than the data, data that ends early, a face index count that is not a multiple of 3, or bytes after
    the TGI list) makes `GeomBlock` throw `InvalidDataException`. Before, the reader ignored bytes after the TGI list,
    and a save dropped them without notice. No game GEOM (192,006) and no GEOM of the sample mods has such bytes. The
    writer throws `InvalidOperationException` for a slot ray (`GeomUnknownThing2`) with a value in the trailing field
    that the version does not store: `Unknown18` from version 0x0E, `Unknown18Wide` before it. The properties still take
    any value, so the error comes when the GEOM is written. Before, it dropped that value without notice. `GeomUnknownThing2.Write(BinaryWriter)` and `GeomUnknownThing2List.Write(BinaryWriter)` use
    the version 0x0C layout, so they refuse an `Unknown18Wide` other than 0. Before, the exception depended on the place of the damage:
    `ArgumentOutOfRangeException`, `IndexOutOfRangeException`, `ResourceFormatException` (for example for a bad vertex
    count) or `InvalidDataException` (for example for a bad vertex stitch or geometry state count). Some such damage
    was read: a face index count of 3n + 1 was read as n faces. A caller of the resource (`RcolResource`, or the GEOM factory) gets a
    `ResourceFormatException` that holds the message of the block, as before, because `RcolResource` wraps each
    exception of a block. The game data holds no version 5 GEOM, and the sample mods hold none.

    A GEOM of version 0x0E or 0x0F that TS4 MorphMaker saved now opens. MorphMaker writes a TGI offset that is too
    small: by 3 bytes for each slot ray, and in version 0x0F also by 4 bytes and by 20 bytes for each geometry state.
    The reader accepts exactly that value, reads the TGI list where the fields before it end, and sets the new
    property `GeomBlock.StoredTgiOffsetIsMorphMakerValue`. MorphMaker computes the chunk length in the RCOL index from the
    same offset, so that length is too small by the same amount. A save writes the real offset and the real chunk
    length, and the saved GEOM differs from the file in those two fields only. `ts4tools scan --roundtrip` counts such
    a resource as `legacy-normalized` with the field `RCOL chunk index, GEOM TGI offset` (`GEOM TGI offset` alone when
    the index of the file is right). Before, also in 0.7.0, the reader refused such a GEOM. Every other wrong offset is
    still refused. The message now starts with `GEOM TGI offset` (it started with `GEOM TGI list position`), and it
    gives the offset that the reader expects and, for a chunk with a TGI list, the offset that MorphMaker writes. A
    chunk with no TGI list (TGI size 0) must store the offset that the reader expects, because MorphMaker always
    writes the list. All 192,006 GEOM of the game and
    the 1,007 of the sample mods store the real offset.

    For a GEOM (type `0x015A1849`) the writer throws `InvalidOperationException`, when `Data` is read, for an RCOL
    `Version` other than 3 that the resource was not loaded with, for another number of chunks than 1, for a chunk
    that is not a `GeomBlock` unless the resource was loaded with such a chunk, and for a chunk key of the type of
    another registered block when the reader does not open the chunk under that type, because the reader of a GEOM
    reads its chunk by the type of the key and then as a `GeomBlock`. All GEOM resources of the game have version 3
    and one chunk, TS4 MorphMaker makes the same, and `GeomResourceFactory`
    refuses to read another number of chunks (`DECISIONS.md` D-0026). 0.7.0 wrote any version and any number of
    chunks, and its `CreateEmpty` gave version 0. Code that sets another RCOL version on a GEOM that was not loaded
    with it sets 3. Every RCOL type other than GEOM and BOND writes any version and any number of chunks, as before (for a BOND, see
    its item).

    GEOM follows TS4 MorphMaker where it and s4pi disagree and no game data decides. For the face index size a test
    in the game decided what is written (the first item):
    - A GEOM with 1-byte or 4-byte face indices now reads, and it saves with the same size. Before, also in 0.7.0,
      the reader refused every size but 2, as s4pi does. The new property `GeomBlock.FaceIndexSize` holds the size.
      Its setter takes 2, and 1 or 4 only for a block that was loaded with that size: for any other block, a new one
      too, it throws `ArgumentOutOfRangeException`. The writer of the GEOM throws `InvalidOperationException`, when
      `Data` is read, for a block with 1 or 4 in a GEOM that was not loaded with that size, for example a block that
      `ReplaceChunk` moved from another GEOM. All game GEOM have 2, TS4 MorphMaker makes 2, and in tests the
      game tore a mesh with 4-byte indices, because it read them as 2 bytes, and stopped responding on a mesh with
      1-byte indices (`DECISIONS.md` D-0026). Another size is
      still refused by the reader, and so is a face point size count other than 1. `GeomFace.VertexIndex0`,
      `VertexIndex1` and `VertexIndex2` are now `uint` (they were `ushort`), so that a 4-byte index keeps its value,
      and the constructor takes `uint`. Code that puts an index into a `ushort` or an `int` needs a cast now.
      `GeomFace.Read` and `GeomFaceList.Read` and `Write` have an overload with the index size; the overloads without
      it use 2 bytes, as before. The writer throws `InvalidOperationException` for a face with an index that the size
      does not store (above 255 for 1 byte, above 65,535 for 2 bytes). For 1-byte indices, set `FaceIndexSize` to
      2. For 2-byte indices, only a block that was loaded with 4-byte indices, in a GEOM that was loaded with them,
      stores a larger index: set `FaceIndexSize` back to 4 there. Do not add such a face to another block, and do not
      put a block that holds one into a GEOM that was not loaded with 4-byte indices, because a face cannot be
      removed. Before, an index could not be above 65,535, and now it can be only in a block that was loaded with
      4-byte indices.
      Every GEOM of the game and of the sample mods has 2-byte indices.
    - A GEOM of version 0x05 or 0x0C with TGI size 0 and no TGI list saves without the list. Before, the save added the
      count of the list (4 bytes), as s4pi does. Versions 0x0D to 0x0F already kept the absent list. No game GEOM of
      those versions has this form.
    - A GEOM of version 0x0F that ends right after the bone hashes, with TGI size 0, now reads: it has no geometry
      state and no TGI entry. Before, the reader refused it. Its TGI offset must point at its end, and it saves with
      the same bytes. When a TGI entry is added,
      the save writes the state count 0 before the list. No game or sample mod GEOM has this form.
    - `GeomResourceFactory.CreateEmpty` makes an RCOL of version 3 whose chunk key is stored as 0:0:0, as every game
      GEOM and TS4 MorphMaker have it. Before, it made version 0 with the key 0x015A1849:0:0, as s4pi does. In memory
      the chunk key still has the type 0x015A1849, as for a game GEOM.

### Additions

- New API for #140. `SculptResource` has `Version` (`ShortVersion` 96 or `FullVersion` 176), `AgeGender`, `Region`,
  `SubRegion`, `LinkTag`, `TextureKey`, `SpecularKey`, `BumpMapKey`, `Unknown`, `DeformerMapShapeKey`,
  `DeformerMapNormalKey`, `BoneDeltaKey`, `BoneEntries` and `ContextData`. `LinkTag` is read-only and derived from
  `ContextData.DelayLoadKeys` (0x30000001 with a BGEO key, else 0), as TS4 MorphMaker writes it; a file with another
  stored value keeps it while the delay-load keys are present or absent as in the file. `BoneEntries` is read-only and changes
  through `AddBoneEntry`, `SetBoneEntry`, `RemoveBoneEntry` and `ClearBoneEntries`. `Version` takes 96 or 176 only.
  Version 96 has no sub-region, specular, bump map or bone delta key and no bone entries: their setters refuse another
  value than the absent value on version 96, and a change to 96 refuses while one of them has another value or a bone
  entry exists. A change to 176 gives them those values. The absent values are `SimSubRegion.None`, the key 0:0:0 for
  `BoneDeltaKey`, and the constants `SculptResource.NoSpecularKey` (type 0xBA856C78, instance 0) and
  `SculptResource.NoBumpMapKey` (type 0x00B2D882, instance 0) for the two texture keys: all 931 distinct version 176
  sculpts of the game hold their typed keys, 888 of them with instance 0, and none holds 0:0:0. A new sculpt holds
  these values too, so it needs no other step before a set to 96. `docs/agent-guide.md` states the
  rules that the five wrappers with version-dependent fields share. The new enums are `SimSubRegion` (the ear or
  tail variant of a pet region), `Archetypes`, `HotspotLevel`, `HotspotViewAngles`, `HotspotGenderRestriction` and
  `HotspotCursor`. `CasPresetResource` has the constants `Version8` to `Version11`. `SimModifierResource` has the constant
  `BlendGeometryLinkTag` (0x30000001). `DeformerMapResource` has the read-only `EffectiveSkintightMinVal`,
  `EffectiveSkintightDelta`, `EffectiveRobeMinVal` and `EffectiveRobeDelta`: the ranges that TS4 MorphMaker decodes a
  pixel with. From version 7 they are the ranges of the file. Before version 7, where the file holds no ranges and the
  stored properties are 0, they are -0.2 and 0.4 for a shape map and -0.75 and 1.5 for a normals map. The list
  methods, `MaxItemCount`, `MaxSwatchColors`, `ScanLine.OtherFlag` and `ScanLine.ValidateForWrite()` are in the
  entries above. `RcolResource.HeaderLayout` and the enum `RcolHeaderLayout` are in the BOND entry above.

- With `--json`, `simdata check` and `simdata update` write one finding with the new status `unread-module-tuning`
  for each module tuning file that cannot be read and that gives its error to a SimData (#365). It has `source` (the
  path of the file, for a package the package path), `key` and `text` (the reason), and it comes before the first of
  those SimData. The error finding of each such SimData has the number of the files in `unreadModuleTuning`.
  `errors` of the summary counts the findings with the status `error`, as before. In the library,
  `SimDataPairResult.UnreadModuleTuning` and `SimDataUpdateResult.UnreadModuleTuning` hold the files
  (`SimDataUnreadModuleTuning`), `SimDataUnreadModuleTuning.ErrorOf` and `ShortErrorOf` give the full and the short
  text, and `SimDataUnreadModuleTuningSet` gives each file one time to a caller that shows many results.

- New command `ts4tools morph` for #143, with the actions `export-mesh`, `add-ids`, `bgeo`, `dmap` and `bonedelta`. It
  makes CAS morphs with `TS4Tools.Morphs`: it writes GEOMs to an OBJ or MS3D file, numbers the vertices of a base mesh,
  and builds a blend geometry, the two deformer maps and a bone delta into a new package. It never changes its input
  package, and it refuses an output that is a file that the run reads or that its rig search can read. It does not
  refuse another path in the game folder or a Mods folder. `--rig` finds the rig by the search of
  `ts4tools blender` (`--rigs <path>[,..]`, else the game install). `bgeo --key` and `bonedelta --key` take the key of
  the result in place of `--name`, to replace a resource of the game for a test. `docs/agent-guide.md`, "morph", has
  the options, the JSON bone file and the differences from MorphMaker.

- New API for #141. The new library `TS4Tools.Morphs` (namespace `TS4Tools.Morphs.Meshes`)
  ports the mesh file code of TS4 MorphMaker. `ObjReader` and `ObjWriter` read and write OBJ (`ObjMesh`). `Ms3dReader`
  and `Ms3dWriter` read and write MS3D (`Ms3dModel`). `GeomMeshExporter.ToObj` and `ToMs3d` make them from the
  `GeomBlock` meshes of a `GeomMeshGroup`. `MorphMeshImporter.FromObj` and `FromMs3d` make a `MorphMesh` from them for
  the morph builders (#142). `GeomVertexIds.AddIdNumbers` is the vertex-ID tool. A file that cannot be read gives a
  `MeshFileException` with `Line` (OBJ) or `Offset` (MS3D). A mesh or model that cannot be written or imported gives a
  `MeshFileException` with neither. `ts4tools morph` uses it (#143).
  `docs/agent-guide.md`, "Mesh files (OBJ and MS3D)", has a sample and the rules.

- New API for #141. `GeomBlock.GetVertexIdState()` gives what the vertex-ID tool can do with a GEOM, as the new enum
  `GeomVertexIdState`. It refuses a GEOM with no vertex format list (`NoVertexFormats`, a new `GeomBlock`), a GEOM
  with 3 vertex formats or fewer (`NotBaseMesh`), and a GEOM with no vertex ID entry and more than one weights entry
  (`SeveralWeightsEntries`). It takes a base mesh with the entry (`HasVertexIdEntry`: the tool renumbers it) and one
  without it (`CanAddVertexIdEntry`). `GeomVertexIdStates.Code` gives a stable code for each state and
  `GeomVertexIdStates.CanNumber` says if the tool takes it; `GeomBlock.DescribeVertexIdState()` gives a sentence for
  a person, which for a refused state also says what to give instead. `GeomBlock.AddVertexIds()` adds a vertex ID
  entry to the vertex formats of a GEOM in the state `CanAddVertexIdEntry`, after the weights entry or, with no
  weights entry, at the end, and a vertex ID of 0 to every vertex. It throws `InvalidOperationException` for every
  other state, with the sentence of `DescribeVertexIdState()`. Set the IDs with `VertexIDElement.Id`, or call
  `GeomVertexIds.AddIdNumbers`.

- New API for #142. The NuGet package `TS4Tools.Morphs` is new: the release workflow packs it with the other library
  packages, with the same version. It depends on the `TS4Tools.Core`, `TS4Tools.Interfaces` and `TS4Tools.Wrappers`
  packages of that version, so install the packages of one release together. It ports the three morph builders of
  TS4 MorphMaker, and gives a resource, not a file. `DeformerMapBuilder.BuildAsync` (namespace
  `TS4Tools.Morphs.Deformers`) makes the shape map and the normals map (`DeformerMapResource`) from a base mesh and a
  morph mesh (`ObjMesh`). `BlendGeometryBuilder.BuildAsync` (`TS4Tools.Morphs.BlendGeometry`) makes a
  `BlendGeometryResource` from two `MorphMesh` objects. `BoneDeltaBuilder` (`TS4Tools.Morphs.BoneDeltas`) changes the
  values of a `BoneEdit` to a `SlotAdjustment` (`ToAdjustment`) and back (`ToEdit`), and `Build` makes the BOND.
  `MorphRigs` (`TS4Tools.Morphs.Rigs`) names the game rig of a species and an age, and `FindAsync` loads it from the
  game install. The two asynchronous builders report a `MorphBuildProgress` and take a `CancellationToken`. Input that
  gives no morph gives a `MorphBuildException`. A morph name with a char outside printable ASCII gives an
  `ArgumentException` (MorphMaker takes it, and two names with a char above U+007F can give one instance). `DeformerMapBuildOptions.ShapeKey`
  and `NormalsKey` are required and must differ. `BlendGeometryBuildOptions` takes a morph name or a key
  (`new BlendGeometryBuildOptions(key)`, with `MorphName` and `Key` properties), and `BoneDeltaBuilder.Build(key,
  adjustments)` takes a whole key: both take any group and instance of their type and refuse another type with an
  `ArgumentException`. `ts4tools morph` uses it (#143).
  `docs/agent-guide.md`, "Morph builders (deformer map, blend geometry, bone delta)", has samples and the rules,
  including the planned differences from MorphMaker. The builders do not keep the defects of MorphMaker that the
  port found, so a result can differ from a file of MorphMaker for the same input: a deformer map has the nearest
  byte for each pixel (MorphMaker stores a byte 1 to 2 steps too high), it keeps the faces at the center line of a
  mesh (MorphMaker issue #4, #410 here), and it pairs the normals by face corner. A bone delta stores a rotation in
  the form of the game, (x, y, z, w - 1) of the unit quaternion, where MorphMaker stores the unit quaternion (with W 0 when none of X, Y and Z is above 0): the
  game showed a smaller tilt for the same rotation as a unit quaternion, as that form predicts (`DECISIONS.md` D-0024). `DECISIONS.md` D-0028 lists each
  difference with its reason.

- New API for #142. `DeformerMapResource` is now a `partial` class and has `Compress()` and `Uncompress()`, which
  compress and decompress the scan lines of a map as TS4 MorphMaker does (`DeformerMapBuildOptions.Compress` calls
  `Compress()`). `Compress()` keeps a compressed line only when it is smaller than the plain line. `BlendVector` has `ToDelta()`, `TryFromDelta` and the static property `DeltaScale`, which give the delta of a
  vector of a blend geometry and make a vector from a delta, as MorphMaker does. `TryFromDelta` gives false for a delta
  that the vector cannot hold.

## 0.7.0

### Changes in behavior

The file of a helper program that works on a file (#179):

- A helper that exits with a code that is not zero no longer loses a change that it saved in its file. 0.6.2
  deleted the file in that case, also when the helper had changed it, and the status said only that the helper
  failed. s4pe did the same.
- Now the file is kept when it can hold changes, and the status names it. The file can hold changes when its write
  time changed, when the helper ignores the write time, or when the write time cannot be read. In the last two cases
  the application compares the content of the file with the data that the helper received. A file with the same
  content is deleted, as before.
- The status gives one of two texts. When the write time changed, or the content is known to differ, it is "Helper
  error: Helper process exited with code N. The edited data was kept: <file>". When the content could not be read,
  it is "Helper error: Helper process exited with code N. The file of the helper was kept, because it can hold
  changes: <file>".
- The status of every helper that exits with a code that is not zero now gives the code: "Helper process exited
  with code N". A negative code, such as a Windows crash code, also gets its hex form, for example "code
  -1073741819 (0xC0000005)". 0.6.2 said "Helper process exited with non-zero code" for each code, for a helper
  that works on a file and for one that uses the clipboard. A script or a user that looks for the old text must
  look for the new one.
- The data of a helper that exits with an error code is not applied to the package, and no commit prompt comes: the
  helper did not finish. Import the kept file to use its data. The application does not delete a kept file.
- After a normal exit, when the write time of the file cannot be read, the file is read as one that can hold
  changes, and a change goes to the commit prompt. 0.6.2 stopped with an error and deleted the file.

The folder of the files of external edits (#179):

- The text editor, the hex editor and the helpers now work on a file in `<Documents>/TS4Tools/Edits`. 0.6.2 put
  these files in the temporary folder of the system. The file of the hex editor of a row of the property grid moves
  too, and so does the copy of data of a helper that was not applied.
- Each run of an external edit creates the folder when it is missing. A file that holds no edit is deleted after
  the run, as before. The folder holds the kept files: files with changes that the application could not apply. It
  also holds the file of a run that did not end (the window closed while the program was open, or the application
  or the computer stopped), and the file of the hex editor of a row of the property grid when the hex editor gave
  the file to a program that the application could not wait for. The application never deletes these files. You can
  delete them. A file that holds no edit can stay too, when the window closes while the delete of the file waits for
  a slow or network Documents folder (#374). You can delete it.
- When the system gives no Documents folder, or the folder cannot be created or written, the file goes to the
  temporary folder of the system, as in 0.6.2.
- The files that 0.6.2 and earlier kept stay in the temporary folder. The application does not move them.
- A helper program or a script that looks for these files in the temporary folder must look in the new folder. The
  `{}` of a helper command now gives a path in the new folder. The names of the files do not change.
- The text editor and the hex editor get the path of the file in quotes when the path has white space, also with
  the "wants quotes" setting off. The path of a Documents folder often has a space on Windows, and without quotes
  the editor opens no file. A path with no white space follows the setting, as before.
- The file of Edit > Open in Text Editor (the preview text) stays in the temporary folder. It never holds an edit.

Blend geometry (BGEO, type `0x067CAA11`, issue #104):

- `BlendMapEntry.ToString()` and `BlendVector.ToString()` return the raw values in hex, for example
  `0x0E49 (position, offset +914)` and `(0x8000, 0x8001, 0x7FFF)`. 0.6.2 returned the text that C# makes for a
  record, with decimal numbers (`BlendMapEntry { Value = 3657, HasPositionDelta = True, ... }`). The value view of
  the application shows the new text. Code that parses the old text must read `Value`, `X`, `Y` and `Z` instead.
- `HasPositionDelta`, `HasNormalDelta` and `IndexOffset` keep their meaning. Game data and TS4 MorphMaker now confirm
  it, so their documentation no longer calls them unverified. The documentation now states the index rule: at the
  start of each LOD after the first, the running index also gets the vector count of the LOD before it. The remarks
  of 0.6.2 described one running index over all LODs with no such step. That rule gives an index outside its LOD in
  4,704 of the 4,776 BGEO resources of the game.

`ts4tools unpack --type` and the `pack` of its directory (#154):

- The manifest of `unpack --type` has `formatVersion` 3. It has a `filter` object (the types, and the path, size and
  SHA-256 of the source package), and each resource that was not written has `"unpacked": false`, a `sourceIndex` and
  no `file`. 0.6.2 and older refuse a manifest of version 3 with "unsupported manifest formatVersion 3". A script that
  reads the manifest must expect resources with no `file`. An unpack without `--type` writes the manifest as before
  (version 1, or 2 with a converted SimData file).
- `pack` of such a directory stops with an error, and writes nothing, when the source package is missing or is not the
  same file (another size or SHA-256), when it changes or cannot be read during the pack, when its length and write
  time cannot be read, or when the manifest names it
  by a network or device path (a path that starts with two separators, or a separator and `?`) or by a path that is
  not absolute on this system. In the last two cases give the package with `--source`. No other program may
  have the package open for writing while `unpack --type` or such a `pack` runs. On Windows the two commands refuse
  such a package. On Linux and macOS they open it, and they stop when its length or its write time changes during
  the run. The output line of `pack` ends with `, N copied from the source package` when it copied resources. Without
  such resources the line is as before.
- A file in `resources/` with the name that a full unpack gives a resource that `unpack --type` did not write takes
  the place of that resource. The `.n` suffix picks the resource: no suffix is the first with the key in index order,
  `.1` the second, and so on. A suffix beyond the resources with the key adds a duplicate, as before.
- The save of a package (`DbpfPackage.SaveAsync`, `SaveAsAsync`, `SaveToStreamAsync`, and so `pack`) no longer keeps the
  stored bytes of each resource until it ends. The peak memory of `pack` on the 750 MB `ClientFullBuild0.package` fell
  by about 4 % (it is about 3 GB). The output does not change.
- `pack` refuses a manifest of version 1 or 2 that has a `filter`, or a resource with `unpacked` or `sourceIndex`.
  These fields need version 3, the number that makes 0.6.2 and older refuse the manifest.

`ts4tools asm` on a folder (#320):

- A folder that no `asm` action can read is now an error with exit code 1: it has no `resources/` folder, no file name
  in it holds a key (the `_` form or the S4S form), and no file in it is a state machine, or tuning that names one (it has an `asm_key`), by its content.
  This is the rule of `simdata check`. 0.6.2 read nothing from such a folder and ended with exit code 0, so `asm check`
  on a folder of packages (a Mods folder) printed "Checked 0 state machine(s)" and `asm list` printed nothing. A script
  that gives such a folder must give each package as a path. The error gives the number of package files in the folder
  and its subfolders. When the subfolders hold files whose names are keys (the root of a Sims 4 Studio export), the
  error says to give each subfolder. The edit actions give the same error in place of "no state machine in '<path>'".
- A folder with no `resources/` folder that is read and also holds package files (also in its subfolders) gets a
  `warning:` line with their number, because the packages are not read. The exit code does not change.
- A `--clips` folder that holds no package file and no clip file gets a `warning:` line. The exit code does not change.
- A file of a folder gives its key in the S4S name form too (`<T>!<G>!<I>...`), for the path and for `--clips`. 0.6.2
  read the key from the `_` form only. It did not read a binary state machine or a clip with an S4S name. It read an
  XML state machine or a tuning file with an S4S name by its content, with no key. Such a file now has its key, as a
  file in the `_` form has, and that changes these results:
  - `asm check` checks the tuning that names the state machine (ASM071, ASM072), so a folder that gave exit code 0
    can give 1. It also writes the note ASM060 when the instance of the state machine is not the hash of its name.
  - An edit counts the ASM071 and ASM072 errors that it adds, so for example `remove-state` is refused for a state
    that tuning names. `rename-state` and `rename-actor` also change the tuning files.
  - `asm to-xml` and `asm graph --output` do not change for such an XML file: the output file keeps the name of the
    file, as in 0.6.2 (with the extension `.mmd` for `graph`). A binary state machine with an S4S name, which 0.6.2
    did not read, keeps the name of its file too.
- For a file in the `_` form, `asm to-xml` and `asm graph --output` keep the number of a second or later file of one
  key (`.1`, `.2`) in the name of the output file: `<T>_<G>_<I>.<n>.jazz`. 0.6.2 gave such a file the name of the key
  without the number (`<T>_<G>_<I>.jazz`). In a folder, the file with the number comes first in the order of the
  names, so 0.6.2 wrote its content under that name, wrote a warning and did not write the file without a number. A
  script that reads the output of a file with a number must take the new name.

Style looks (STLK, type `0x71BDB8A2`, issue #325):

- `StyleLookResource` reads and writes the flags of a version `0x0B` look with 6 bytes for each flag (a 32-bit
  value), as the game stores them and as legacy (s4pi) reads them. 0.6.2 read 4 bytes for each flag. `FlagList` of
  such a look then held wrong flags after the first one, and `TrailingData` held 2 bytes for each flag plus the one
  byte that follows the list.
- Now `FlagList` holds the flags of the game and `TrailingData` holds that one byte. Code that read the flags of a
  version `0x0B` look from `TrailingData` must read `FlagList` instead.
- A version `0x0B` look that is not edited is written with the same bytes as before. An edit of `FlagList` now
  writes 6-byte flags. 0.6.2 wrote 4-byte flags in front of the old `TrailingData`, which damaged the look.
- Versions `0x0A` (4 bytes for each flag) and `0x0C` do not change.

The close of the main window while an external program is open (#324):

- 0.6.2 and older closed the window with no message when the external text editor, the external hex editor, the
  hex editor of a binary row in the property grid, or a helper program was still open on a resource. A change that
  the program saved later stayed in a temporary file that nothing named, and the package did not get it. s4pe
  disabled its window while the program ran, so it could not be closed then.
- Now the close of the window asks first. The dialog has the title "Close TS4Tools". Its question starts with "An
  external program is still open:" (or "External programs are still open:") and names each program with its resource
  and its file, for example "Text editor for <resource>: <file>". For the hex editor of a binary row, the line is
  "Hex editor for the property <row> of <resource>: <file>". A helper that uses the clipboard has no file, and its
  line says "(it uses the clipboard)". The question lists at most five programs and counts the others.
- The answers are "Close anyway" and "Keep open". "Keep open" is the default and the answer of Escape. After it, the
  window stays open and the status is "The window stays open. Still open: <program> for <resource>", with ", and <n>
  more" when more programs are open. A program that exits while the question is open is not named. The status that
  its edit set while the question was open follows the names, or stays alone when no program is left open. With no
  program open and no such status, the status is "The window stays open."
- After the hex editor of a binary row exits, the window does not close until the row has the data. Until then a
  close is refused with the status "Changes from an external program are not applied yet. Answer the commit prompt
  or wait, then try again."
- After "Close anyway" the window closes. The file stays where it is. TS4Tools does not apply changes that the
  program saves later. Import the file later to use them.
- When a program that the question named exits while the question is open, "Close anyway" does not close the
  window. The status is "The window stays open, because <program> for <resource> closed while the question was
  open. Close the window again." The status that the edit of that program set while the question was open follows,
  when there is one (for example the file that keeps its data). When more of them exit, the text says "and 1 more
  program" or "and <n> more programs" after the first one. The next close asks again about the programs that are
  still open. When the edit of that program is not applied yet (for example, its commit prompt is open), the status
  is "Changes from an external program are not applied yet. Answer the commit prompt or wait, then try again."
- A helper that is read-only (it cannot return changes) gets no question.
- A program that starts while the close is in progress stops the close. The status is "The window stays open. An
  external program started while the window was closing: <program> for <resource>. Try again."
- While a program is being started, the close of the window is refused with no question (#358). The start is the
  time from the command (the text editor, the hex editor, a helper, or Edit on a binary row) until the program is
  open: TS4Tools reads the resource and writes the file of the program then. The status is "The window stays open.
  An external program is being started: <program> for <resource>. Try again.", with ", and <n> more" after the first
  program when more programs are being started. Close the window again when the program is open: the close then asks
  the question above. The start of a read-only helper does not stop the close.
- The close of only the package (not the window) asks no question while a program is open. After the hex editor
  of a binary row exits, it is refused in the same way as the close of the window until the row has the data.

### Additions

- `BlendGeometryResource.ResolveVectorIndexes()` returns, for each blend map entry, the index of its first delta
  vector in `Vectors`, or -1 for an entry with no flag. Every other value is a valid index: the one or two vectors
  that the flags of the entry use lie inside `Vectors`. For damaged data, where a flagged entry gives an index
  outside `Vectors`, the method throws `ResourceFormatException` with the number of the entry. It throws
  `InvalidOperationException` when the vertex counts of `Lods` do not add up to the number of `BlendMap` entries,
  or the vector counts do not add up to the number of `Vectors`, as a save does.
- `ts4tools unpack --type 0xT[,0xT]` writes only the files of those types (#154). `ts4tools pack` copies the other
  resources from the package that was unpacked, as they are. `pack --source <package>` gives the new place of that
  package.
- `ts4tools simdata check <path>... [--json] [--all]` lists the SimData values that differ from the tuning of the same
  instance (#295). It only reads. It does not judge enum values and defaults. Exit code 1 means a difference, or a
  path or resource that cannot be read. A folder of packages (a Mods folder) is such a path: give each package. For
  the root of a Sims 4 Studio export, the error says to give each subfolder. When a module tuning file (type
  `0x03B33DDF`) of the input cannot be read (for example an XML error, a root that is not `<I>` or `<M>`, or a file
  over the size limit), a SimData gets an error that names the file when no instance tuning (a tuning that is not a
  module) has its instance and it has a name of the form `module.Class` that no tuning that was read states: its class
  can be in that file (#355). A folder that is read by its file names and also holds package files gets a `warning:`
  line with their number (#320). `--json` gives the path of the file in `source` and `tuningSource` (for a package,
  the package path) and the keys in `key` and `tuningKey`. The library has the same check: `SimDataCheckInput`,
  `SimDataTuningCheck`, `TuningXml` in `TS4Tools.Wrappers`.
- `ts4tools simdata update <path>... [--output <new.package>] [--dry-run] [--partial] [--key <key>[,<key>..]]
  [--force] [--json]` writes the tuning values that `simdata check` finds different into the SimData (#295). It writes
  only scalars of existing columns, and only from one plain text form of the tuning value. A reference that the
  tuning gives as a plain name gets the plain FNV-64 hash of the lower-case name, the one form that the SimData of the
  game holds (no cell of the game data of December 2026 has the high bit added). A test in the game (#341) showed
  that the game reads a written number, localization key and instance name. A written reference was not seen in
  the game. The `updated` line and its JSON finding show the tuning value. It refuses
  the other differences with a reason code and a sentence. It does not write enum values and defaults. A package must
  be the only path, and the output goes to `--output`, never to the package. When no SimData needs an update, the
  output is a plain copy of the package. An unpack folder or files change in place, and SimData XML stays XML. One
  refusal or error writes nothing, unless `--partial`. Exit code 0 means that each difference is written (with
  `--dry-run`: can be written) and nothing failed. A package that cannot be read gives the error of `simdata check`.
  A package that changes or is replaced during the run gives no output. `--json` writes a valid document also when the run stops. The
  library has the same update: `SimDataCheckInput.UpdateAsync`, `SimDataTuningUpdate` and `SimDataRefusalReason` in
  `TS4Tools.Wrappers`, and `SimDataRefusal.Code` gives the code of each refusal reason.
- The application checks the SimData of the same instance after a commit of tuning XML, or of a SimData itself (#295).
  The commit of the built-in editor and each change from outside it that writes your data (the external editor, a
  helper, the hex editor, Replace Resource, the save of the state machine editor) start the check. An import, a paste
  and Duplicate do not, and Add Resource does only in the case of empty data below. A commit of a module tuning file
  also runs the check for every SimData of the module group (group `0x006CA304`), and a commit of combined tuning
  runs it for every SimData of the package (#355).
  Above 32 instances such a commit runs it only for the SimData with a notice, and the notice then says "The SimData
  of 33 instances was not checked against its tuning." "Review and Update..." of the notice reviews the SimData of
  those instances too. An instance leaves that count when a check or a review compared its SimData (a review from the
  notice, or Tools > Update SimData from Tuning for its row or for the package), and the sentence goes with the last
  one, when you dismiss the notice and when the package closes. A restore above its limit of 32 instances adds its
  instances to the same sentence. A SimData outside the module group gets that check only when it has the instance of
  the module tuning file. When a value differs, a notice above the status bar says so, with "Review and Update..." and
  "Dismiss". The notice of a SimData goes when you dismiss it, when the package closes, when a later check or a review
  finds no difference (or finds the SimData empty, or finds no tuning that pairs with it), when you give the SimData a
  new key in Resource Details (the check then runs for the new key, and gives a new notice if the SimData differs from
  the tuning of that key), when the SimData is marked deleted at a later check, review or save, and after Update for
  each SimData of the review, except one whose write failed, whose update failed in the review, or that was not
  written and got its notice from a check after the review. While the SimData is marked deleted, its notice is hidden
  and not counted, and a restore before such a check, review or save shows it again. A restore of a SimData, or of its
  tuning, runs the check for that SimData, with or without a notice, because a commit while one of the two was marked
  deleted compared nothing; a restore that covers more than 32 instances at once runs it only for the SimData with a
  notice, and its status gives the number of instances that it did not check and names Tools > Update SimData from
  Tuning. A delete of the tuning of a SimData with a notice runs the check at once. The check compares the SimData
  with another tuning that still pairs with it (for example a combined tuning that holds the instance): the notice
  then gets the new count, or it goes when they agree. With no other tuning, the notice goes. A change that puts data
  that the check does not read as tuning in the place of the tuning (empty data, data that is no XML, or a plain
  tuning saved as UTF-16) runs the check for the SimData with a notice of that instance in the same way (#369). Empty
  data in the place of a combined tuning or a module tuning file runs it for every SimData with a notice, as a delete
  of such a tuning does. When a notice goes because the SimData has no tuning now, the status line names the resource
  and says why, and it counts the notices when more than one goes. Add Resource writes empty data first, so it runs
  that check too. A delete of a combined
  tuning or of a module tuning file runs the check for every SimData with a notice, because such a tuning pairs with
  SimData of other instances. A restore of such a tuning runs the check for the same SimData as a commit of it, with
  the same limit of 32 instances. Above the limit, its status says to use Tools > Update SimData from Tuning with
  every row selected (Edit > Select All, with the filter off). The check keeps the notice when a combined tuning of
  the package cannot be read. It also keeps the notice of a SimData when a module tuning file cannot be read, no
  instance tuning has the instance of the SimData, and no tuning that was read states its module class. A check or a
  review that cannot compare a SimData (for example, its tuning cannot be read) keeps its notice. The notice stays
  with its SimData when you save, and it goes to the new SimData when an import, a paste or a change from outside the
  editor replaces it. The check never changes a SimData, and a tuning with no SimData gets none. The setting "Check
  the SimData after a commit of tuning" (on by default) turns the check off.
- Tools > Update SimData from Tuning reviews the update of the SimData of the instances of the selected rows (#295).
  With no row selected, or with every row selected, it reviews every SimData of the package. When no selected row has
  a SimData of its instance, the status says so. When no SimData differs, the status says if it checked the package or
  the instances of the selected rows. The dialog lists each value to write, each refused value with its reason code, and the warnings
  and errors, and Copy puts that list on the clipboard. Nothing is written until you click Update. As with `ts4tools
  simdata update`, a SimData with a refused value is not written, unless you choose the option that writes the other
  values. Each SimData is written on its own. Before it writes a SimData, the application compares the data and the
  keys of the resources that the review read for it, and the keys of the resources of its instance, of the combined
  tuning and of the module tuning. When what it compares differs from the review, the SimData is not written. This
  comparison shows its progress and has Stop, and other commands wait or are refused while it runs. After Stop, no
  further SimData is written: each one that still waited gets the reason "stopped before the write", and the SimData
  that were written before stay written. When the update of a SimData failed (it changed since the review, it
  cannot be read or written, or you clicked Stop), the status gives the counts and the first reason, and a dialog
  lists each such SimData with its reason and says what to do next; Copy puts that list on the clipboard. The reason
  of a SimData whose update failed in the review already starts with "failed in the review": a new run gives the same
  error until its cause is gone. A SimData that is not written
  because a value is refused is only counted in the status: the review showed it with its reason. When two
  SimData have one key, these texts give the place of each ("2nd of 2 with this key"). A save after the review does
  not stop the write. A SimData that is not written keeps a notice that a check made after the review. The menu item
  has a tooltip with the rule for what the command covers.
- Tools > Open Kept Edits Folder opens the folder of kept files of external edits in the file manager (#179). It
  also counts the files of external edits in the temporary folder: files of 0.6.2 and earlier, and files that went there because the folder took no file. When
  the temporary folder holds such files, the status says how many. When the folder does not exist and the temporary
  folder holds such files, the command opens the temporary folder. When the folder does not exist and the temporary
  folder holds no such file, the command opens nothing and the status says where it looked. A folder that exists is
  opened also when it is empty. When the start of the file manager fails, the status names the folder
  and the cause. The count leaves out a helper file that 0.6.1 kept for a resource with a name, because the name of
  such a file can be the name of an export.

## 0.6.2

### Changes in behavior

Type `0x6BF15BBE`, JSON text in mods (#185):

- `TextResource` wraps the type. 0.6.1 had no wrapper for it, so code that gets the resource from the registry
  received a `DefaultResource`. A cast to `DefaultResource` now fails. The bytes do not change: `TextResource` returns
  the stored bytes until a caller sets the text.
- `ExtList` (`TS4Tools.Core`) gives the tag `JSON` and the extension `.json`. 0.6.1 gave `UNKN` and `.bnry`.
  `ExtList.IsKnown` is true for the type, and `ExtList.KnownTypes` lists it. `SpecificResource.LongName` starts with
  `JSON-`. 0.6.1 gave `UNKN-`.
- `ts4tools unpack` writes `.json` files for the type. `ts4tools list` shows `JSON`, also in the `tag` field of
  `list --json`. `ts4tools pack` still packs a directory that an older build unpacked with `.bnry` names, because it
  takes the file names from `manifest.json`. A script that looks for `*.bnry` or `UNKN` to find this type must look
  for `*.json` or `JSON`.
- `ts4tools scan` counts a resource of the type as `ok`, and its reports show the tag `JSON`. 0.6.1 counted it as
  `unwrapped` with the tag `UNKN`, so a scan of a package whose only problem was this type exited 1 and now exits 0.
- The application shows the text of the resource in the text editor when the bytes are UTF-8 text. Other bytes stay
  in the hex view. With the default settings, 0.6.1 showed the hex view for each resource of the type. With the
  fallback text preview on and the fallback hex preview off, it showed read-only text for bytes that look like text.
- The application shows `JSON` and `.json` in each place that shows the tag or the extension of a type. The type
  name in the resource list is `JSON (0x6BF15BBE)`. 0.6.1 showed `Unknown (0x6BF15BBE)`. The extension filter of the
  Replace Resource file dialog is `*.json`. 0.6.1 used `*.bnry`.
- The export file name of the application ends in `%%+JSON.json`. 0.6.1 wrote `%%+UNKN.bnry`. The import reads the
  key from the first part of the name, so it still takes a file that 0.6.1 exported.
- The s4pi layer (`TS4Tools.Compatibility`): `s4pi.Extensions.ExtList` reads the legacy list only and does not
  change. `s4pi.WrapperDealer` changes, as for each type that a TS4Tools wrapper claims. Its resource for the type
  now holds a `TextResource` (`TS4ToolsResource.GetNativeResource`), `WrapperDealer.TypeMap` lists the type with
  `TextResourceFactory`, and the `"*"` handler of a legacy plugin no longer receives the type. Code that
  calls `s4pi.WrapperDealer` and has a legacy handler for `0x6BF15BBE` itself still receives the type there.
- Plugins in the `Wrappers` folder of the application: a recompiled s4pi plugin with a handler for `0x6BF15BBE` is
  no longer used, because a built-in wrapper claims the type first. The application reports it as a load error:
  "Legacy wrapper not used for 0x6BF15BBE: already handled by TS4Tools.Wrappers.TextResourceFactory." (the text
  names the wrapper that has the type). A TS4Tools plugin that claims the type now competes with the built-in
  wrapper, which claims it with a `[ResourceHandler]` attribute of priority 0. The plugin wins with a priority
  above 0. At priority 0, a plugin with a `[ResourceHandler]` attribute wins only when the full name of its factory
  type sorts before `TS4Tools.Wrappers.TextResourceFactory` (ordinal comparison), and a plugin that claims the type
  through its type list loses. A TS4Tools plugin that loses is not used, and no load error says so. It is
  used when the user turns off `TextResourceFactory` for the type in Manage Wrappers. That setting does not bring
  back a recompiled s4pi plugin: the type then gets a `DefaultResource`, as in 0.6.1.
- `ResourceHandlerRegistry.Register` for the type returns false on a registry that holds the built-in wrappers,
  because a claim exists. 0.6.1 returned true. Use `RegisterOrReplace`, or a `[ResourceHandler]` attribute with a
  priority above 0.

Release downloads (#136):

- Each release has more assets: the archive `ts4tools-cli-<rid>.zip` (Windows) or `ts4tools-cli-<rid>.tar.gz` for
  each platform, with only the command-line tool, and the file `SHA256SUMS`. The archives `TS4Tools-<rid>` do not
  change.
- A script that selects a download with a pattern such as `*linux-x64.tar.gz` now gets two archives. Select the
  download by its full name, for example `TS4Tools-linux-x64.tar.gz` or `ts4tools-cli-linux-x64.tar.gz`. A pattern
  that starts with `TS4Tools-` is not enough where the comparison ignores the letter case, as in PowerShell.

The files of external edits (#179). These are the file that a helper program, the text editor or the hex editor
works on, and the file that keeps an edit that was not applied:

- The name of each file is `S4_<type>_<group>_<instance>_<time>Z_<random>[_<name>]<extension>`. `<time>` is
  `yyyyMMdd-HHmmss-fff` in UTC, in the Gregorian calendar, and `<random>` is 8 hex digits. For example,
  `S4_220557DA_00000000_0000000000000001_20261220-041011-045Z_0123abcd_My Strings.stbl`. 0.6.1 wrote the local time
  in the calendar of the current culture, with no milliseconds and no `Z`.
- The file of a helper has the extension that the application uses for the type, for example `.stbl` or `.dds`, as
  s4pe gave it. The resource name comes after the time. 0.6.1 wrote
  `S4_<type>_<group>_<instance>[_<name>]_<time>_<random>` with no extension. A helper script that takes the resource
  name or the key from a fixed position of the file name must look again at the name.
- The file that keeps the data of a helper that was not applied has the extension of the type too. 0.6.1 wrote
  `.bin`. The files of the text editor and of the hex editor keep `.txt` and `.bin`.
- The resource name in the file name has at most 100 UTF-8 bytes. A longer name is cut. In 0.6.1 a name of about
  190 bytes or more made the helper fail.
- The file that keeps the data of a helper has the resource name too, as the file of the helper has.
- A program that returns the data as it received it made no edit. The run ends with a "(no changes)" status. 0.6.1
  asked for a commit (or, for the hex editor, wrote the data), and the package then counted as changed. That
  occurred when the program saved the file with no change (a new write time, the same data), when the setting to
  ignore the write time was on, and when the helper used the clipboard. The application reads the file when the
  program that it started ends. Start an editor that hands the file to a window that is already open in the mode
  in which it waits, as before.
- When an editor removed or moved its file, the status says that the file is gone. 0.6.1 said that the edited data
  could not be kept.
- The resource name in such a file name is for a person to read. A character that a file name cannot hold is `_`
  there, as in the helper file of 0.6.1, and a long name is cut, so the file name does not give back the exact name.
- An import from such a file takes the key from the file name and no resource name, so the name that
  the package holds does not change. 0.6.1 took the time and the random part as the name. A helper file that 0.6.1
  kept for a resource with a name still gives its name with the time as the name.

## 0.6.1

### Changes in behavior

Wrappers (`TS4Tools.Wrappers`), the types and the cell setters of SimData (#289):

- `SimDataFieldType` has the 22 column types of the game, with the names of the SimData XML form of Sims 4 Studio
  (`Boolean`, `Int32`, `Single`, `Float3`, `ResourceKey`, ...). 0.6.0 had the 12 types of the legacy table.
- The legacy names of `SimDataFieldType` are gone, so code that uses them does not compile. Use the new name of the
  same code: `Integer16` is `Int32`, `Unknown1` is `UInt32`, `Unknown2` is `Int64`, `FloatValue` is `Single`, `VFX` is
  `String`, `Unknown3` is `Vector`, `RGBColor` is `Float3`, `ARGBColor` is `Float4`, `DataInstance` is
  `TableSetReference`, `ImageInstance` is `ResourceKey` and `StringInstance` is `LocalizationKey`. The codes do not
  change. Look at each use before you rename it: a type has another size than its legacy name said (type 6 is a
  32-bit integer, not 16 bits), and a typed getter or setter for the old size now throws.
- `SimDataFieldTypeExtensions.GetSize` and `SimDataField.DataSize` give the sizes of the game. A `Boolean` has
  1 byte (0.6.0: 4) and a `String` has 4 (0.6.0: 8). The types that 0.6.0 did not have are 1 to 8 bytes
  (0.6.0: 4 for each). A code that the game does not have gives 0 (0.6.0: 4), and `IsKnownType` is true for the
  codes 0 to 21. The new `GetName` gives the name of a type, or `Unknown (0x16)` for such a code.
- `SimDataField.Type` and `SimDataField.TypeValue` are the 16-bit type of the column. The new `SimDataField.Flags`
  holds the 16 bits after it. 0.6.0 read both as one number, so a column with flags had an unknown type.
- A typed getter or setter of `SimDataTable` (`GetBoolean`, `GetInt16`, `GetUInt32`, `GetFloat`, `GetUInt64` and the
  `Set` methods of the same names) reads or writes the whole cell, or throws. It throws `InvalidOperationException`
  when the size of the column is not the size of the value, when the table has no schema, or when the cell does not
  lie inside its row. It throws `ArgumentOutOfRangeException` for a row that the table does not have. In these cases
  a 0.6.0 setter wrote nothing and reported nothing, or it wrote the first bytes of a longer cell. A 0.6.0 getter
  gave 0, or it read the first bytes of a longer cell.
- Examples of calls that now throw: `SetBoolean` and `GetBoolean` need a column of 1 byte. In 0.6.0 `SetBoolean`
  wrote 4 bytes, which changed the next 3 bytes of the row or of the next row. `GetUInt32` on a `Boolean` column
  throws (0.6.0 read the Boolean and the 3 bytes after it). `SetInt16` and `GetInt16` on a column of the type `Int32`
  (the legacy `Integer16`) throw. In 0.6.0 they wrote and read 2 of the 4 bytes, so 70000 read as 4464.
- `GetBoolean` on a `Boolean` column reads its 1 byte. 0.6.0 also read the 3 bytes after it, so it could return true
  for a value that is false.
- The new `SimDataTable.SetFieldBytes` writes a cell of any type. It takes exactly `DataSize` bytes.
  `GetFieldBytes` reads a cell of any type and does not throw: it returns no bytes for a row that the table does not
  have, for a column whose type the game does not have, and for a cell that ends after its row.
- The SimData editor of the application shows and edits each cell as the type of the game. A column of the type
  `Int32` shows the 32-bit number (0.6.0 showed its low 16 bits), and a `Float3` shows three numbers (0.6.0 showed
  the first as a color). A text that is not a value of the type is refused, and the cell gets a red border. In 0.6.0
  such a text set a `Boolean` to false. A `Boolean` takes `true`, `false`, `1` and `0`, and no longer `yes`. A number
  that is too large for a float is refused. The instance of a `TableSetReference` without the prefix `0x` is a
  decimal number, as in the SimData XML form (0.6.0 read it as hexadecimal), and such a number with a zero in front
  is refused. A `LocalizationKey` stays hexadecimal with or without the prefix. A `ResourceKey` shows and takes the
  whole key (`T:0x.. G:0x.. I:0x..` or `TTTTTTTT:GGGGGGGG:IIIIIIIIIIIIIIII`). 0.6.0 showed and took one hexadecimal
  number, the first 8 bytes of the key. A cell of the type `String`, `HashedString`, `Object`, `Vector` or `Variant`
  is read-only.

Application (`TS4Tools.UI`), the property grid:

- After the setter of a property refuses a value, the check box, the text box or the enum box of the row shows the
  value of the property again. 0.6.0 kept the refused value in the cell, so a second click on a check box did nothing
  (#282).
- A text box shows the value in the form of the grid after a write that the row takes. 0.6.0 kept the typed text
  when the value did not change, for example `1` in a uint cell that shows `0x00000001`.
- A text that does not parse as the type of the row sets `PropertyItem.WriteError`, and the status line of the grid
  says "Not changed: <row>: "<text>" is not a value of type <type>." The text is on one line, the profile folder is
  hidden, and the text is cut after 60 characters. 0.6.0 said nothing.
- A right click in a text cell opens its Cut, Copy and Paste menu. The menu takes the focus, so the binding writes
  the text that the user typed so far, as in 0.6.0. If that text does not parse (for example `0x`), the status line
  now shows the message above while the menu is open. The cell keeps the typed text, and the paste lands in it. The
  cell shows the value of the row again when it loses the focus after the menu closed.

Packed XML (`PackedXml`, the binary form of a state machine):

- `PackedXml.Decode` and `PackedXml.DecodeToText` throw `ResourceFormatException` for a crafted document that 0.6.0
  decoded with work or memory that grew with the square of its size. So `AsmDocument.Parse`, every `ts4tools asm`
  command and the state machine viewer of the application refuse such a document, and it gets no name in the
  resource list. The limits:
  - The decoded strings, each with its end byte, hold at most as many characters as the document has bytes.
  - The XML text of the tree (each use of a string counts, with its escapes and indent) has at most 16 Mi characters.
  - The tree has at most 1,000,000 nodes (elements, attributes and texts). `PackedXml.MaxNodes` changed from
    4,000,000 to 1,000,000. It is a constant, so the compiler copies its value into the code that uses it: build such
    code again to get the new value.
  - Each known structure is there once and has at most 64 fields.
  - An element has at most 256 attributes, and no attribute twice.
- A small document can share one subtree at many places. In 0.6.0 such a document of under 1 MB made
  `AsmDocument.Parse` use more than 1.3 GB of memory. At the new limits the worst case found takes about 2 seconds and
  a peak of about 520 MB.
- No state machine of the game comes near these limits. Of the 17,022 copies in the game install, the largest uses
  0.49 characters of strings for each byte, gives 1.4 million characters of XML, has 38,728 nodes and 18 attributes
  on one element, and each structure is there once with at most 4 fields.

Resource list of the application, Name column (issue #268):

- The Name column shows a name for a resource that the name map of the package does not name. The name comes from
  the data of the resource: the `n` attribute of the root of a tuning file, the clip name of a clip or a clip header,
  and the `name` of the `ASM` root of a state machine (XML or binary). A resource with no name of its own (SimData, an
  object definition) shows the name of a resource with the same instance. 0.6.0 showed only the names of the name map,
  so the column was empty for most mod packages. A name from the name map still wins.
- The names are read in the background after the list is filled. A sort or a filter by the Name column uses the names
  that are in at that time, and the list is sorted and filtered again once when the read ends.
- The search mode "Resource Names" and the titles of viewer windows and commit prompts use the same name as the column.
  Export file names, copied resources and the name map keep the names of the name map only, as before.
- Two limits stop a crafted package whose index entries all point at the same bytes. In such a package, a row of an
  entry past a limit has an empty Name cell:
  - A compressed entry that claims more than 2,048 times its stored size plus 4 KiB is not read. No compression of a
    package expands that much (ZLIB at most about 1,032 times, RefPack at most 257 times).
  - One read of the names reads at most 64 times the length of the package file plus 32 MiB. After a save to the
    file, the limit follows the new length. Data that was added or replaced and not saved does not count. A row that
    does not fit in what is left of the limit gets no name, and the status line says once for each read: "Some
    resource names were not read: the package holds more data than the name read takes." A package of the game install and of a folder of
    707 mod packages uses at most 12 percent of this limit.

### Additions

`TS4Tools.Core`:

- `DbpfPackage.HasDataInMemory(entry)` tells if the data of a resource is held in memory (added or replaced, not saved).
  Unlike `IsChangedInMemory`, it is false for an entry whose only change is its key.
- `DbpfPackage.OpenFileStamp()` gives the `FileStamp` (length and write time) of the file that the package has open,
  read through its open handle at each call. It is null for a package with no file, or when the system cannot read
  the stamp. Unlike `TrustedFileStamp()`, it does not check that the index in memory is the index of that file.

`TS4Tools.Wrappers`:

- `ResourceNameReader.ReadName(type, data)` gives the name that a tuning, a clip, a clip header or a state machine holds
  in its data, or null. It never throws for damaged data. `ResourceNameReader.SourceOf(type)` gives the kind of name
  that a type can hold, as a `ResourceNameSource`. A later version can add members to `ResourceNameSource`, so treat a
  value that you do not know like `None`.

## 0.6.0

### Changes in behavior

These changes compile without an edit, but the same input can give a different result than in 0.5.0.

Game tuning types (`TextResource`):

- `TextResource` wraps 54 more resource types. They are the instance tuning types of the game's `Types` enum
  (`sims4/resources.py`) that the legacy s4pi list lacks, for example `0x0904DF10` (relationship bit) and
  `0x3C1D8799` (zone modifier). Only mods hold these types as separate resources. 0.5.0 returned a `DefaultResource`
  for them, so a cast to `DefaultResource` now fails. The bytes of the resource do not change.
- `TextResourceFactory.SupportedTypes` and `TextResourceFactory.ResourceTypes` return the 105 legacy types and
  these 54 types. 0.5.0 returned the 105 legacy types only.
- `ExtList` (`TS4Tools.Core`) gives these types the tag `_XML` and the extension `.xml`. 0.5.0 gave `UNKN` and
  `.bnry`. `ExtList.IsKnown` is true for them, and `ExtList.KnownTypes` lists them. The s4pi layer
  (`s4pi.Extensions.ExtList`) reads the legacy list only and does not change.
- `ts4tools unpack` writes `.xml` files for these types, and `list` shows the tag `_XML`. `pack` takes the file names
  from `manifest.json`, so a directory that 0.5.0 unpacked still packs.
- `ts4tools scan` does not count these types as unwrapped. A scan that exited 1 only because of them now exits 0.
- The application shows `_XML` and `.xml` for these types in each place that shows the tag or the extension of a
  type, and its export file name ends in `%%+_XML.xml`. The next block names the places.

XML types without a legacy tag (`ExtList`):

- Five more types that `TextResource` already wraps get the tag `_XML` and the extension `.xml` from `ExtList`
  (`TS4Tools.Core`): `0x053A3E7B` (locomotion builder), `0x27C01D95` (walkstyle), `0x669499DC` (credits),
  `0x73CB32C2` (effects) and `0x9AFE47F5` (locomotion config). 0.5.0 gave `UNKN` and `.bnry`.
- `ExtList.IsKnown` is true for them, and `ExtList.KnownTypes` lists them. `SpecificResource.LongName` starts with
  `_XML-` for them. 0.5.0 gave `UNKN-`.
- `ts4tools unpack` writes `.xml` files for them, and `ts4tools list` shows `_XML`. `ts4tools pack` still packs a
  directory that an older build unpacked with `.bnry` names, because it takes the file names from `manifest.json`.
- The reports of `ts4tools scan` show the tag `_XML` for them. The counts do not change.
- The application shows `_XML` and `.xml` for them in each place that shows the tag or the extension of a type. The
  type name in the resource list is `_XML (0x053A3E7B)`. 0.5.0 showed `Unknown (0x053A3E7B)`. The type lists of the
  Resource Details dialog and of Manage Wrappers show the tag. The extension filter of the Replace Resource file
  dialog is `*.xml`. 0.5.0 used `*.bnry`.
- The export file name of the application ends in `%%+_XML.xml`. 0.5.0 wrote `%%+UNKN.bnry`. The import reads the
  key from the first part of the name, so it still takes a file that 0.5.0 exported.
- The s4pi layer (`s4pi.Extensions.ExtList`) reads the legacy list only and does not change.
- `TextResource` already wrapped these types, so the resource class and the bytes do not change.

Command-line tool (`ts4tools`), paths in error text:

- The error and warning lines of every `ts4tools` command show the user profile folder as `~` (on Windows
  `%USERPROFILE%`). Explorer, the file dialogs and `cmd` expand `%USERPROFILE%`, so a path in the text still opens.
  A Documents folder that is not below the profile folder shows as `{Documents}`. Users paste this text into issues,
  and it must not show the account name. The normal output of `info`, `list`, `unpack`, `pack`, `compare`,
  `extract` and `replace` does not change.
- On Windows, the short form of the profile folder is hidden too. For an account name with a space, Windows can
  write the temp folder as `C:\Users\JOHNSM~1\AppData\Local\Temp`. A path in that form shows as
  `%USERPROFILE%\AppData\Local\Temp`.
- `scan` does the same in its console output and in its JSON and Markdown reports. A message shows a scanned path
  as the name that `roots` in the report has. A root that is the profile folder shows as `~` (on Windows
  `%USERPROFILE%`) in `roots`. When a root is above the profile folder, a package in the profile folder has a path
  that starts with `~/` (on Windows `%USERPROFILE%/`).
- The `JSON report:` and `Markdown report:` lines of `scan`, and its `path not found:` error, show the profile folder
  in the same way.
- In the Markdown report, a `~` in a message outside a code span is written as `\~`, so that GitHub does not show
  text between two paths as struck through.
- When two `scan` roots have the same name, for example `scan /a/Mods /b/Mods`, the second root is named `Mods#2`.
  A third root is named `Mods#3`, and so on, in command-line order. Before, both roots were named `Mods`, so the
  report did not show which root a package was in. The new name is used in `roots`, in the package paths and in the
  messages.
- `scan` compares root names without letter case on every system. Two roots in folders named `Mods` and `mods`
  show as `Mods` and `mods#2`. This rule is about names only. It does not decide which roots are the same folder.
- A root name that ends in `.package` gets the same rule, and the number goes before the extension. For
  `scan /a/x.package /b/x.package`, the path of the second package in the report is `x#2.package`.
- The token that the report uses for a hidden folder stands only for that folder. The tokens are `~` on Linux and
  macOS, `%USERPROFILE%` on Windows, and `{Documents}` for a Documents folder outside the profile. A root that is a
  hidden folder gets its token in any command-line order. A real folder whose name is the token gets a number, also
  when it is the only root: `scan /tmp/~` names the root `~#2`. So the report never uses one name for two folders.
- The JSON report of `scan` has a new array `rootDetails` right after `roots`, with one object per root in the same
  order: `{ "name": "Mods#2", "pathArguments": [2], "generatedName": true }`. `pathArguments` holds the positions of
  the paths that name the root. A position is 1-based among the path arguments, and options do not count.
  `generatedName` is true when `scan` added a number to the name. `roots` and `formatVersion` do not change.
- When a root has a generated name, the Markdown report of `scan` has one more sentence in its first paragraph. It
  says that the roots are in command-line order and how the numbers are given. Without a generated name, the Markdown
  report does not change.
- When two `scan` paths name the same root, `scan` writes one line on stderr for each path that it does not keep,
  also with `--quiet`: `warning: scan: path 2 is the same folder as path 1 (root 'Mods') and is scanned one time`
  (`the same file` for a package file). The line names positions and the root name, not the typed paths. It comes
  before the scan starts, so it also shows when a later path does not exist.
- The report lists the packages in the ordinal order of their paths, so the packages of `Mods#2` come before the
  packages of `Mods`.
- `scan` decides from the file system if two arguments name one folder or file: letter case on a file system that
  ignores case, a symbolic link, `Mods` and `./Mods`, and a Windows short name of an existing folder. It scans the
  folder one time, lists it one time in `roots`, and writes the warning line. When it is the only root, the package
  paths have no prefix. Before, `roots` listed such a folder two times. A folder that was given as a symbolic link or in another letter case was also scanned two times.
  Two folders that differ only in letter case on a case-sensitive file system are two roots.
- The root keeps the first spelling that is a hidden folder, else the first spelling above a hidden folder, else the
  first spelling. So `scan /tmp/home-link ~` names the root `~`. For `scan /tmp/alias /home`, where `/tmp/alias` is a
  link to `/home`, the root keeps `/home`, and a package in the profile folder has a path that starts with `~/`. A root
  that is a symbolic link keeps its own name, with the exception in the next item.
- A `scan` root that is a hidden folder takes the folder's token, also when the path is a symbolic link to it. With
  `/tmp/p` a link to `/home/al`, `scan /tmp/p` names the root `~`. Before, the root name was `p`. With `/tmp/h` a link
  to `/home`, `scan /tmp/h/al` names the root `~`. Before, the root name was the account name `al`.
- A hidden folder below a `scan` root that is a symbolic link shows as its token too. With `/tmp/alias` a link to
  `/home`, `scan /tmp/alias` gives `~/Mods/x.package`, in the package path and in its messages. Before, the path
  showed the account name: `al/Mods/x.package`.
- Limits: a hard link to a package file counts as another file. When `scan` cannot list the parent folder of a root,
  it does not match another letter case of the root's name.
- When one `scan` root is below another root, a package goes to the deepest root that holds it, in any command-line
  order. For `scan /a /a/Mods`, the path of `/a/Mods/x.package` is now `Mods/x.package`. In 0.5.0, the package went
  to the first root in command-line order, so its path was `a/Mods/x.package`. The package paths of a scan with
  nested roots change, so a script that compares them with an older report sees other paths. `formatVersion` does not
  change.
- The same rule holds for a package file below a folder root: `scan /a /a/x.package` gives the path `x.package`, not
  `a/x.package`. For a root inside the profile folder and a root above it, the package path starts with the inner
  root: `scan /home ~/Mods` gives `Mods/x.package`, not `~/Mods/x.package`.
- On Windows, a `scan` root on a network share, for example `\\nas\mods`, shows as the share name `mods`. Before, it
  showed as the full `\\server\share` path.
- When the tool cannot build its full list of folders to hide, each command writes one more line on stderr at the
  start of the run, also with `scan --quiet`. The line starts with `warning: this run` and says if the run hides only
  the plain form of the profile folder, or no folder. Before, only a trace listener got a sign of this state. No known
  input causes it. stdout does not change. A profile folder that is a file system root (for example `HOME=/`) has
  nothing to hide, and it gives no warning when the tool can build its list.
- No other root name changes. A scan of one root, or of roots with different names, gives the output that the items
  above describe.

Same-file check (`FileIdentity.Compare` in `TS4Tools.Core`):

- `Compare` follows a symbolic link or junction in a parent folder. When `/x/link` is a link to `/x/real`,
  `Compare("/x/link/p.package", "/x/real/p.package")` returns `Same`. 0.5.0 returned `Different`, so a write to the
  first path went over the second file. `Compare` returns `Same` at least when `CanonicalPath` gives the same path
  for both.
- So the guards that use `Compare` refuse or redirect such a write. `DbpfPackage.SaveAsAsync` to the package's own
  file through a linked folder saves in place, or throws `InvalidOperationException` when the package is open
  read-only. `ts4tools replace --output` exits 2 with `--output is the same file as <package>`. In the application,
  Save As saves in place, and Save Copy As refuses with its status message. 0.5.0 wrote a new file over the open
  package in each case.
- Two spellings of a file that does not exist give `Same` when their folders are one folder and the missing names
  are equal, for example `Mods/new.package` and `mods/new.package` on a file system that ignores case. 0.5.0 returned
  `Different` for every pair that differs in letter case where one file does not exist.
- Folders compare the same way as files. `Compare("/x/Mods", "/x/mods")` returns `Same` on a file system that
  ignores case. 0.5.0 returned `Different`, because it compared another letter case only for two existing files.
- `Unknown` keeps its meaning: the paths differ only in letter case, and a folder that holds a name that differs
  could not be listed. It can now also come back when the file under one spelling does not exist, because the
  folder names above it still differ only in case. 0.5.0 returned `Different` then. When the file system shows that
  a folder keeps case apart for a name, `Compare` returns `Different` without a listing, where 0.5.0 could return
  `Unknown`.
- `Unknown` also comes back when the paths differ only in letter case and the listing of the folder does not prove
  the spelling of a name that differs: two listed names fold to it (`Foo.package` and `foo.package` against
  `FOO.package`, for example on a share that keeps case apart, mounted so that it ignores case), or no listed name
  folds to it by the .NET rule. 0.5.0 returned `Same` then.
- `Compare` returns `Unknown` when the links that it follows on one path add up to more than its limit, and the two
  paths do not resolve to the same text. The limit is 40 links, or 32 on macOS. On Linux and macOS this needs links
  in several names of the path that each open on their own. On Windows `Compare` counts each link of a chain, so one
  chain of more than 40 links that Windows opens also gives `Unknown`. Microsoft documents a limit of 63 reparse
  points on a path, or 31 when the targets are fully qualified paths. For links in parent folders 0.5.0 returned
  `Different`, because it did not follow them.
- A link whose own chain the system cannot open is a broken link. It stays as given, and the result against its
  final target is `Different`. On Linux and macOS that is a chain longer than the limit above. On Windows it is a
  chain for which `ResolveLinkTarget(returnFinalTarget: true)` fails or gives a final target that does not exist.
- For a chain of links in the last name of a path, 0.5.0 let .NET follow the chain with
  `ResolveLinkTarget(returnFinalTarget: true)`. .NET follows up to 40 links on Linux and macOS, and as far as Windows
  opens the chain on Windows. Two results change. On Windows, a chain of more than 40 links that Windows opens gave
  `Same` against the path of its final target and now gives `Unknown`. So `SaveAsAsync` to such a path throws
  `IOException` where 0.5.0 saved in place, or threw `InvalidOperationException` for a package open read-only. On
  macOS, a chain of 33 to 40 links gave `Same` and now gives `Different`, because macOS cannot open such a chain and
  a write replaces the link. On Linux the result does not change.
- For `Unknown`, `DbpfPackage.SaveAsAsync` throws `IOException` with the text `Cannot tell whether <path> is this
  package's own file; not saving.` 0.5.0 added `(a folder could not be listed)` before `; not saving`.
- A broken link is compared as the link itself. `Compare("dir/dangling.package", "dir/missing.package")`, where
  `dangling.package` is a link to the missing `missing.package`, returns `Different`. 0.5.0 compared the missing
  target and returned `Same`. A write to the broken link replaces the link and does not create the target.
- A link as the last name whose target holds `x/..`, where `x` is itself a link, now names the file that Linux and
  macOS open: they follow `x` first and then take the parent. 0.5.0 removed `x/..` from the target as text, so it
  could return `Same` for the file that the text names and `Different` for the file that the system opens. On Windows
  `Compare` still removes `x\..` as text, as Windows does.
- Hard links are still not detected.
- For `Unknown`, the two guards that refuse a write now say so. `ts4tools replace --output` exits 2 with `cannot tell
  whether --output is the same file as <package>; choose another output file`. In the application, Save Copy As
  shows `Cannot tell whether <name> is the open package; choose another file.` Both used the text for `Same` before,
  which said that the files are the same. The refusal and the exit code do not change.

Application (`TS4Tools.UI`), paths in error text:

- Error text in the status bar, in dialogs and in viewer panes shows the user profile folder as `~` (on Windows
  `%USERPROFILE%`, also for the short form of the profile folder), and a Documents folder that is not below the
  profile folder as `{Documents}`. This includes the plugin load errors in Manage Wrappers, the error text of
  helpers and of the update check, the stack traces in the Value pane, and the entries of the crash log.
- A status line or a dialog that reports a failure and shows a path hides the profile folder in that path too. For
  example: the file where an edit that was not applied was kept, an editor that failed to start, a recent file or a
  bookmark that is not found, and a file named on the command line that is not found. On Windows such a path starts
  with `%USERPROFILE%`, so you can paste it into Explorer. Other text, for example the window title, the recent
  files list and "Saved" or "Exported" messages, does not change.

Application (`TS4Tools.UI`), status bar:

- In a narrow window the status keeps 120 pixels (or less, when the status is shorter) before the path of the package
  keeps its 160 pixels. In 0.5.0 the count, the filter hint and the path could take the whole width, and the status
  was not shown at all (#253).
- In a narrow window the count, the filter hint and the progress keep their width, and they are not drawn over one
  another or over the path. In a window too narrow for them the end of them is cut: the count first, then the
  hint. In a window narrower than the progress, the Stop button can be cut too. Escape still stops the operation
  (#253).
- The status shows one line. A status with line breaks, for example an error text, no longer makes the status bar
  taller and takes no height from the main content. The tooltip and Copy Status Line give all lines. The status bar
  shows no ellipsis for the lines that it does not show (#253).
- Edit > Copy Status Line (Ctrl+Shift+L), and Copy in the context menu of the status, put the full status on the
  clipboard, also when the status bar cuts it. The status does not change. A right-click anywhere on the width of
  the status, also to the right of a short status, opens that context menu (#253).

Application (`TS4Tools.UI`), clipboard:

- A copy to the clipboard that cannot run shows a message with the cause. This is so when there is no clipboard, and
  when the clipboard gives an error (on Windows, for example, when another program holds it). It applies to Copy
  Resource, Copy Resource Key, Copy Preview, Copy Status Line and Copy List after Export to Folder. No status then
  says that the copy worked. In 0.5.0 a copy with no clipboard did nothing and Copy Resource Key still showed
  "Copied: ...". Copy Resource, Copy Resource Key and Copy Preview did not catch a clipboard error (#257).
- After a Copy Resource that failed, Paste Resource does not paste the resources of that copy (#257).
- Ctrl+C with the focus in the resource list runs Edit > Copy Resource, as the menu shows. In 0.5.0 the list took
  the key itself and put the text of the selected rows on the clipboard, so Copy Resource ran only from the menu.
  s4pe has other keys: there Ctrl+C in the list copies the resource key, and Ctrl+Shift+C copies the resource.
- Paste Resource pastes only what the clipboard holds. In 0.5.0, when the clipboard held no resources and no files,
  it pasted the last Copy Resource of the session, also when the clipboard held other data since then (for example
  after Copy Resource Key, or a copy in another program). Now it says "Nothing to paste". `MainWindowViewModel` has
  no `HasClipboardResource` property any more (#261).
- Paste Resource and the paste of a key into the filter (Ctrl+Shift+V) show a message when they cannot read the
  clipboard, and paste nothing. This is so when there is no clipboard, and when the clipboard gives an error (on
  Windows, for example, when another program holds it). In 0.5.0, Paste Resource pasted the last copy of the session
  when there was no clipboard or when the clipboard gave a COM error, and the filter paste did nothing (#257).
- In the Resource Details dialog, Copy RK and Paste RK show the cause in the dialog when the clipboard fails. In the
  Search dialog, Copy Keys says in its status line that the copy failed (#257).
- A helper that takes the resource on the clipboard reports "Helper error: The clipboard is not available" in the
  status when it cannot read the result from the clipboard. In 0.5.0 it reported the run as one with no changes
  (#257).
- The text of the messages and the Yes/No/Cancel questions of the main window can be selected and copied. Examples
  are a clipboard failure, an import or export message, "Commit changes to ...?" and "Save now?". Tab moves to the
  text, Ctrl+A selects it, and Ctrl+C copies it (#257). The messages of the thumbnail helper, the "Update Check
  Failed" message and the helper information in the settings have selectable text too. These three windows now
  have an OK button and take the size of their text. In 0.5.0 they had a fixed size, and the last two had no
  button (#263).

Application (`TS4Tools.UI`), the "CLIP IID" button and the FNV Hash Calculator:

- In the Resource Details dialog, "CLIP IID" sets the instance that the game gives a clip of the name: the FNV-64
  hash of the lower-case name (`FnvHash.Fnv64Lower`), the same value as the "FNV64" button. 0.5.0 set the value of
  the s4pe routine `FNV64CLIP.GetHash`. That routine clears the top bit of the hash. For a name whose prefix has an
  actor other than `a` or `o` (for example `c_` or `a2c_`), it also changes the prefix and puts a code for it into
  the top bits. The game does not use that rule.
- The old value was wrong for most clips. In a game install it is the instance of 13,883 of the 51,722 clips only.
  It is wrong also for a part of the names that start with `a_` or `a2o_`: those whose hash has the top bit set.
- A game install has eight clips that are not under the hash of their name: the
  `_secondaryMotion_additiveClip_*` clips of the base game. "CLIP IID" does not give their instance. The other
  51,714 clips of the install are under the hash of their name.
- A clip that you stored under the old value keeps its key. To give it the instance of the game, open Resource
  Details for it, tick "Use resource name", enter the clip name, press "CLIP IID", press OK and save the package.
  The clip name is the `ClipName` value that the preview of the clip shows. With "Use resource name" ticked, OK
  also stores the name in the name map of the package, and adds a name map if the package has none.
  If the package holds a clip header (type `0xBC4A5044`) for the clip, give it the same instance: the game stores
  the header of a clip under the instance of the clip. A clip whose instance does not change with "CLIP IID"
  needs nothing.
- The FNV Hash Calculator (Tools menu) has a new row "CLIP IID (hex)" with the value of the "CLIP IID" button. The
  row "FNV-24 (CLIP)" is now "FNV-24": FNV-24 is not a clip hash. The check box "Convert to lowercase before
  hashing" is gone. It changed no value, because each row was the hash of the lower-case text with and without it.
- `FNV64CLIP` itself does not change, in `TS4Tools.Wrappers` and in the s4pi layer (`TS4Tools.Compatibility`).

Application (`TS4Tools.UI`), uncommitted edits and a change from outside the editor:

- Replace Resource, the hex editor, and the commit of the text editor or a helper now ask "Commit changes to ...?"
  when the resource that they change has uncommitted edits in the built-in editor. The question comes before the
  new data is written. For Replace Resource and the hex editor, 0.5.0 dropped the edits and did not ask. For the
  text editor and a helper, 0.5.0 asked after the write (see below).
- Commit writes the edits, and the new data then replaces them. Discard drops the edits. Cancel stops the change:
  the resource keeps its data and the edits stay in the editor. Legacy s4pe replaces the resource after Cancel.
  The status bar says that the change was not applied, and the data of the hex editor, the text editor or a helper
  is kept in a file, as for any change that is not applied.
- For the text editor and a helper, the question now comes before the old resource is marked deleted. 0.5.0 asked
  after it, and Commit wrote the edits into the resource that the next save drops.
- The question asks only about the resource that the change writes. The prompt does not block the window, so the
  edits can end while it is open (another prompt commits or discards them). Commit or Discard then does nothing by
  itself: the change goes on, also when a batch started meanwhile (it waits for the batch), or asks again if the same
  resource has new edits. Cancel still stops the change.
- The question about the data of the text editor or a helper has a new text: "An external program changed ....
  Commit its changes?". 0.5.0 asked "Commit changes to ...?", the same text as the question about the edits in the
  built-in editor, which can follow it. The buttons do not change.
- Cancel at the question about the data of the text editor or a helper now keeps that data in a file, and the status
  bar says where. 0.5.0 dropped it, as for No.
- The default button of that question is now Cancel, as for the question about unsaved changes. Enter keeps the data
  in a file. 0.5.0 had No as the default, which dropped the data. The text now ends with "No drops the changes. Cancel
  keeps them in a file." After No, the status bar ends with "The changes were dropped." (for example "Text editor
  changes not committed. The changes were dropped.").
- The status bar can say "Nothing committed: the changes were already committed or dropped while the prompt was
  open" when the edits of a commit prompt ended while it was open: after Commit at the prompt of a selection change,
  a save or a close, and after Cancel at the prompt of a selection change that loads the resource again.
- When an import, Add Resource or Resource Details with a name adds names to the name map while the name map has
  uncommitted edits in the editor, the edits are dropped as before, and a message now says so. This is also true
  when the commit prompt of a selection change away from the name map is open, which is always the case for Add
  Resource.
- Add Resource with "Replace duplicates" now asks "Commit changes to ...?" before it replaces a resource that has
  uncommitted edits in the built-in editor. 0.5.0 asked after the old resource was marked deleted, and Commit wrote
  the edits into the resource that the next save drops. Commit and Discard work as for Replace Resource. Cancel adds
  nothing, keeps the edits, and the status bar says "Resource not added: the commit prompt was cancelled". The
  question does not block the window. If another change replaces the resource, or the package is closed, while the
  question is open, Add Resource now stops after Commit or Discard too, adds nothing, and the status bar says why
  (for example "Resource not added: another change replaced the resource with that key"). 0.5.0 always added the
  resource. Run the command again to add it.
- An import with "Replace duplicates" (Import, Paste, a dropped file, Import DDS as DST, Import Thumbnails, Merge
  Packages, Import from Package, Replace Selected Resources from Package(s), Import DBC) and Clean Up DBC Import now
  drop the uncommitted edits of a resource that they replace, when they replace it. They hold the busy state, so no
  commit is possible. 0.5.0 kept the edits, and a later commit wrote them into the resource that the next save drops.
  When the command ends, also when it is stopped or fails, one message names the resource: "A new resource replaced
  X. The uncommitted changes to it in the editor were dropped. X is marked deleted: edit the new resource." A stop
  report of the command opens after the user closed that message. If the message fails, its text goes to the status
  bar. An import that selects the resource it adds (an import of one resource, Import DDS as DST) shows
  the new resource. After a command that selects nothing (a batch, Clean Up DBC Import), the replaced resource stays
  selected. Its editor is empty while the command runs. Then it shows the data of the replaced resource again, which
  is marked deleted until the next save. If the import saves the package (auto-save), the save removes the replaced
  resource, and nothing is selected.
  Changes in the built-in editor to a resource that a new resource replaced (it is marked deleted, and a new
  resource with its key holds the newer data) can no longer be committed: Commit stays disabled, and the status bar
  says "A new resource replaced this one, and the next save drops it. Changes to it cannot be committed: edit the new
  resource." 0.5.0 committed them into the resource that the next save drops, and the changes were lost with no
  message. A resource that the user marked deleted can still be edited and committed, as before. If the user removes
  the deleted mark of a replaced resource, or gives it a new key, the changes that are in the editor become
  committable at once (#254). That commit writes everything in the editor, also the text that the user typed before
  the mark was removed.
- Closing the window, or the package (Close Package, New, Open), is now refused if the user edited a resource while the
  close was in progress, for example while the save prompt or the save was open. The status bar says "A resource was
  edited while the close was in progress. Try again: the new edits are not committed." The edits stay in the editor,
  and the next close asks about them. 0.5.0 dropped those edits with no question. A close that runs Save As works as
  the next item says.
- Save As (from the menu, from Save of a new package, and from the close of a new package after the answer Save) now
  asks "Commit changes to ...?" after its file picker if the user edited a resource while the picker was open, or,
  in a close, while the save prompt was open. Save As opens the saved file again and clears the editor, and 0.5.0
  dropped those edits with no question. Commit and Discard work as for Save. Cancel saves nothing, keeps the edits in
  the editor, and stops the close. A cancelled file picker asks nothing and keeps the edits (#242).
- An import of packages into a new package, which has no file yet, now asks about uncommitted changes in the
  editor before it imports anything, when its auto-save can run. This applies to Merge Packages, Import from Package,
  Replace Selected from Package(s), Import DBC, and Import Resource, Batch Import, Paste Resource (with files on the
  clipboard) or a dropped file when they import a package. The auto-save of a new package is a Save As, which opens
  the saved file again and clears the editor. 0.5.0 saved, and dropped those changes with no question (#242, #245).
- The questions come after the Import Batch dialog (for Import DBC, after its file picker). First the import asks
  "Auto-save current package after each package imported?". Import DBC asks it only if its setting says so, and
  otherwise always saves. After Yes, or with no question, the import asks "Commit changes to ...?". Commit writes
  the changes into the resource, and Discard drops them. Then the import imports every source package and saves
  after each one. The first save asks for a file name. Cancel imports nothing: the changes stay in the editor, and
  the status bar says "Import not started. The commit prompt was cancelled". Batch Import then imports none of its
  other files either.
- No at the auto-save question asks nothing more: every source package is imported, nothing is saved, and the
  changes stay in the editor. Cancel at the auto-save question imports no source package, and the changes stay.
  Batch Import still imports its other files after that Cancel, as it does after Cancel at the question in 0.5.0.
  Import DBC still runs its clean up after that Cancel, as in 0.5.0. If the clean up replaces a string table that
  has uncommitted changes in the editor, it drops them, and a message says so (see the entry above about "Replace
  duplicates" and Clean Up DBC Import).
- A question blocks the main window. A command that started before the import can still finish while the question
  is open. An example is a file picker that was opened earlier, because on Linux a file picker does not block the
  window. If an answer cannot be carried out after that, the import imports nothing, and the status bar starts with
  "Import not started. " and says why (for example "Import not started. Nothing committed: the changes were already
  committed or dropped while the prompt was open"). If the package is closed, or another one is opened, while a
  question is open, the status bar says "Import stopped: the package is no longer open".
- An import into a package that has a file asks as in 0.5.0: the auto-save question, and no commit prompt. Its
  auto-save is a save, which keeps the changes in the editor.
- The hex editor, and the commit of the text editor or a helper, on a package that is open read-only now say that the
  changes were not applied and keep the edited data in a file: "Hex editor changes not applied. Package is read-only.
  The edited data was kept: <file>". The text editor says "Text editor changes not committed. Package is read-only.
  ...", and a helper "<helper> changes not committed. Package is read-only. ...". The package does not change. 0.5.0
  showed an error, for example "Hex editor error: Package is read-only." (#241).
- Revert in the text editor now ends the uncommitted changes of the resource when the text editor was their only
  source. Commit is then disabled, and a selection change, a save or a close does not ask "Commit changes to ...?".
  Apply does the same when it writes nothing new, for example after a character that was typed and deleted. If a
  change is still in the resource (an Apply that wrote new text, the property grid, an import), the resource stays
  changed, as before. 0.5.0 kept the resource changed after every Revert and every Apply (#252).
- An edit that the user undoes by hand now ends the change. In the text editor, a character that is typed and
  deleted, or the BOM flag set and set back, removes the `*` at once. Commit is then disabled, and the next command
  does not ask "Commit changes to ...?". 0.5.0 kept the resource changed until an Apply, a Revert or a commit (#254).
- The data of a changed resource is compared with the data in the package when the edits of the text editor end and
  before a commit prompt. If they are the same, the resource has no change left, and the prompt does not open. This
  covers a value that is set and set back in the STBL, NameMap or SimData editor or in the property grid, and an
  Apply of "X" followed by an Apply of the stored text. If the data cannot be compared, the resource stays changed
  and the prompt opens, as before. The comparison never writes the text of the editor into the resource (#254).
- In the STBL, NameMap and SimData editors and in the property grid, a value that is set and set back still shows the
  resource as changed (`*`, Commit enabled) until the next commit prompt or Commit. Then no prompt opens, and Commit
  writes nothing. Only the text editor ends the change at once (#254).
- A merge of names into the name map, and a new resource that replaces the loaded one, say that they dropped the
  uncommitted changes in the editor only when the data of those changes differs from the data in the package. Changes
  that were set back to the data in the package end with no message (#254).
- Commit does not write data that is the same as the data in the package. The package does not become changed, and
  the status bar says "No changes to commit: the data is the same as the data in the package". 0.5.0 wrote the same
  data, marked the package changed, and said "Changes committed" (#254).
- A resource that was read from a damaged zlib stream has no data in the package to compare with. After an edit of
  its wrapper (an Apply, the STBL, NameMap or SimData editor, the property grid) it keeps the behavior of 0.5.0: it
  stays changed until a commit, and the commit stores its data with a correct checksum. An edit that is only in the
  text editor, and not applied, ends with a Revert or an undo by hand, as for any resource (#254).
- The text editor now follows a change of its resource in the property grid. If the user did not edit the text or
  the BOM flag in the editor, the editor shows the new value. If the user edited the text, the typed text stays, and
  a warning says that Apply or Commit writes it over the change of the grid, and that Revert shows the changed text.
  The BOM flag never conflicts: an edit of it in the editor either equals the new flag or is not an edit. 0.5.0 kept
  the old text and BOM in the editor, and the next Apply or Commit wrote them over the change of the grid with no
  message (#258).

Application (`TS4Tools.UI`), the property grid, the Helpers folder and the hex view:

- The property grid now follows a change of its resource by another editor: an Apply of the text editor, an edit in
  the STBL or the name map editor, or a change of the object of a legacy plugin. The rows show the new values, the
  expanded rows stay expanded, and the change does not count as an edit of the grid. 0.5.0 kept the old values in
  the grid, and an edit of a row with an old value wrote over the change of the other editor (#262).
- Hiding the property grid releases it, and each show builds it from the loaded resource. If the grid cannot be
  built, no grid is on screen. 0.5.0 then left the grid of the resource before on screen, and an edit in it was
  lost (#231).
- The rows of an object of a legacy plugin are in the order of its `ElementPriority` attributes at every level (also
  the rows of a nested object and of a list element), as in s4pe. 0.5.0 ordered the top-level rows by name, and the
  rows of a nested object or of a list element in the order of the declaration. The grid no longer shows the
  properties of the legacy API itself (`ContentFields`, `RecommendedApiVersion`, `RequestedApiVersion`) or the
  `Value` field (the text of the whole object, which the Value view shows) as rows of such an object, as s4pe does
  not. A field that cannot be written stays as a read-only row, which s4pe does not show.
- An Import or an edit in the external hex editor of a binary row now writes the data of a `byte[]` property. 0.5.0
  gave such a property a value of another type, the property refused it, and nothing was written, with no message.
- An Import or an edit in the external hex editor of a binary row is not applied when the row is gone at its end
  (another resource was selected, or the grid was hidden), or when the property refuses the data. 0.5.0 wrote the
  data of a row that was gone into an object that nothing reads. The file of the hex editor then stays in the temp
  folder. No message says so yet (#280).
- The binary cell (its size and its buttons) and the TGI block cell of a row follow a change of the value. 0.5.0
  showed the value from the time when the row was built.
- The TGI block list of a row shows the tag of each resource type from the extension list, as the rest of the
  application does, and no tag for a type that the list does not know. 0.5.0 showed a wrong tag for many types,
  for example `RSLT` for a clip and `TXTF` for SimData, and the number of the type in place of a tag that it did
  not know. A row whose block list is empty, or becomes null after the grid was built, shows "(empty TGI list)" or
  "(no TGI list)" in its disabled box.
- A Helpers folder that exists and cannot be listed gives no helpers, as a folder that does not exist. 0.5.0 showed
  "Error loading resource: ..." at each selection, although the editor showed the resource, and did not run the
  daily update check (#231).
- The Hex button shows "Error showing hex view: ..." in the status bar when its read fails. 0.5.0 showed nothing.
- The hex view of the Hex button and of the Auto mode is not shown when the selection, the package or the loaded
  editor changed during its read, or when the user chose another view meanwhile (a change of the Auto mode, Hex or
  Value). 0.5.0 could show the hex view of a resource that was no longer selected or loaded (#231). A change of the
  Auto mode to Off or Preview reads no data, so a read that fails cannot stop it.

Application (`TS4Tools.UI`) and wrappers (`TS4Tools.Wrappers`), the property grid of a resource that it cannot save:

- The property grid is read-only for SimData and for each resource type whose wrapper writes back the bytes that it
  read: no row can be edited, no list offers Add, Insert, Copy or Delete, and the binary Import and Edit buttons and
  the TGI block choice are disabled. The status line of the grid says "(read-only: the grid cannot save changes to
  this resource type)". 0.5.0 let the grid change these values, showed the change, and never saved it. For SimData,
  the SimData editor also kept showing the old value, and the next cell edit wrote the grid change with it (#262).
- The wrapper classes of these types carry `[System.ComponentModel.ReadOnly(true)]`: `SimDataResource`,
  `SwarmContainerResource` (so `EffectsResource` and `EffectsLibraryResource`), `ImageResource`, `RleResource`,
  `ThumbnailResource`, and the 33 other wrappers whose `Serialize` returns the stored bytes. On a wrapper class the
  attribute means: no public property setter of the type, at any depth, and no list edit in place changes the data
  that the wrapper writes. It does not say that the data cannot change: methods such as `ImageResource.SetImageData`
  still replace it. The data and the API of these wrappers do not change. A property grid outside TS4Tools that reads
  the attribute also shows them read-only. The attribute is for a type: a wrapper that writes the stored bytes for
  some objects only (`RigResource` for the Granny formats, which the game does not use) does not carry it.

Wrappers (`TS4Tools.Wrappers`), the SimData writer and text resources whose bytes are not text (#264):

- `SimDataResource.Data` of a resource with a cell edit is the loaded data with the new bytes of the edited cells.
  0.5.0 built a new layout after the first cell edit: it wrote the names in another order, it did not keep the
  padding before the row data of the first table, and it wrote the row data in the order of the table entries. The
  result differed from the file in many more bytes than the cell, and the offsets between tables could break. For a
  resource with no edit the bytes do not change.
- `SimDataResource.RawData` and `SimDataTable.RawData` are not copies: they can show a cell edit that is made
  after they were read. Use `Data`, or `ToArray()`, for bytes that must not change. In 0.5.0
  `SimDataResource.RawData` was the loaded data, and each table had its own copy of its row data.
- A SimData table with no row data position (the null offset), or with a position after the end of the data, no
  longer takes the row data of the table before it away. In 0.5.0 that table read as empty too, and its cells could
  not be set.
- The setters of `RcolResource.Version`, `PublicChunksCount` and `Unused` throw `InvalidOperationException` for data
  that did not parse, like the list commands of the resource. 0.5.0 took the value, marked the resource changed and
  wrote the stored bytes. For a parsed resource with no chunk, a new value of these properties is now written. 0.5.0
  marked the resource changed and wrote the stored bytes. No resource of the game has no chunk.
- A cell of a row whose position does not fit in 32 bits (a row size from a damaged file) reads as empty and cannot
  be set. 0.5.0 computed the position in 32 bits, so such a cell could read and write the bytes of another row.
- A `SimDataResource` that is made with no data writes both empty tables directly after the header (offsets `0x10`
  and `0x08`). 0.5.0 wrote them at the end of the data (offsets `0x18` and `0x10`), and `SimDataResource` did not
  read its own result as valid.
- The setters of `TextResource.Text` and `TextResource.HasBom` throw `InvalidOperationException` for a new value
  when the stored bytes are not text. They are not text when they hold a sequence that is not valid in their
  encoding (UTF-8, or UTF-16 or UTF-32 when the data starts with that byte-order mark). The new property
  `TextResource.CanSetText` is false then. 0.5.0 wrote the text with a replacement character for each such sequence,
  which destroyed the resource. A state machine (`0x02D5DF13`) in the binary form is such a resource, and so is
  text in a one-byte encoding such as Windows-1252 with a letter outside ASCII. To give such a resource new content,
  replace the resource: `package.ReplaceResource(entry, new TextResource(entry.Key, bytes))`.
- A `StyleLookResource` whose data did not parse refuses an edit that its writer would write: after such a change
  of a property or of a list, a read of `Data` throws `InvalidOperationException`, as for a BONE, GEOM list or CLIP
  resource of that kind. 0.5.0 took the change and wrote the stored bytes. A change that the writer does not write
  (`Unknown4` below version `0x0C`) is not refused, and it is not written for valid data either.
- The setter of `TextResource.Text` throws `ArgumentNullException` for null. 0.5.0 took null, and the next read of
  `Text` or `Data` failed.
- `ts4tools scan --roundtrip` also runs the writer of a wrapper that returns its stored bytes until an edit
  (`TextResource`, and `RcolResource` for a resource with no chunk), and reports `roundtrip-mismatch` when the
  writer gives other bytes than the file. The detail of such a result says "out of the writer" or "writer threw". A
  text resource in UTF-16 or UTF-32 gives that result, because the writer writes UTF-8. 0.5.0 reported `ok` for it.
  No resource of the game is of this kind. A resource whose edit the wrapper refuses stays `ok`.
- The application shows a resource of a text type whose bytes are not text in the hex view, not in the text editor,
  with a line that says why. 0.5.0 showed the decoded text with a replacement character for each sequence that is
  not valid, and an Apply or a Commit of an edit wrote that text. The state machine editor still opens for a state
  machine in the binary form.
- The property grid shows "Not changed: " with the name of the row and the reason in its status line when the setter
  of a property refuses a value or a list refuses a command, for example the `Text` row of such a resource. 0.5.0
  showed nothing. The next edit that the grid writes, and a change of the resource from outside the grid, show the
  row count again.

Command-line tool (`ts4tools`) and package writer (`DbpfPackage`), output files:

- `pack`, `replace --output` and `DbpfPackage.SaveAsAsync` (Save As in the application) write to a temporary file
  `<output>.tmp-xxxxxxxx` beside the output and rename it, as 0.5.0 did. A save in place (`replace` without
  `--output`, `DbpfPackage.SaveAsync`, Save in the application) writes such a file beside the package and copies it
  back over the package, as 0.5.0 did. When that name would have more than 255 UTF-8 bytes, the part of the output
  name is now cut at a character so that the name fits. 0.5.0 failed with an error for a package name of 243 to 255
  bytes, and `replace --output` from 230 bytes, because it saves its copy under a second temporary name.
- `extract` writes the resource to its own standard output when `<file>` is `/dev/stdout`, `/dev/fd/1`,
  `/proc/self/fd/1` or a symbolic link to one of them, and writes the line "Extracted ..." to stderr. 0.5.0 opened the
  path again and wrote the line to stdout. So with stdout redirected to a file, the line overwrote the start of the
  data, `>>` lost the earlier content of the file, and with `2>&1` the lines of stderr overwrote the data. A pipe or
  a terminal gets every byte, also when it is non-blocking, as in 0.5.0. On Linux, a socket gets the data too, where
  0.5.0 failed with "No such device or address". A closed standard output (`>&-`, also with `<&-`) gives
  `error: the standard output is closed`, and one that is open for reading only (`1</dev/null`) gives
  `error: the standard output is not open for writing`. Both exit 1, also for a resource of 0 bytes.
- On Linux and macOS, every other command with a closed standard output (`>&-`) or one open for reading only
  (`1</dev/null`) now writes `error: writing output: the standard output is closed (the output of the command is
  lost)` (or `... is not open for writing ...`) and exits 1 when it has output. 0.5.0 aborted with an unhandled
  exception at the end (exit 134 and a core dump), and with `<&- >&-` it wrote its output into a pipe of the .NET
  runtime and gave exit 0. When the error output is closed or open for reading only too (`2>&-`), the run writes no
  line and gives the same exit code. A closed error output alone, or one that fails on write (`2>/dev/full`), does
  not change the exit code. 0.5.0 could abort there (exit 134) when the run wrote an error or warning line, or the help
  text of a run with no arguments.
- For scripts and services: with a closed or unwritable standard output, a command that did its work still ends with
  exit code 1, because its output is lost, and with the error output closed too, no message arrives. Start the tool
  with the standard output sent to a file or to `/dev/null`.

### Additions

Command-line tool (`ts4tools`), Sims 4 Studio (S4S) file names:

- `unpack` and `extract` take `--use-s4s-filenames`. `unpack --use-s4s-filenames` names tuning files as the S4S export
  names them: `<T>!<G>!<I>[.<n>][.<name>].<factory>.xml`. `<name>` is the first `n="..."` or `name="..."` attribute of the
  resource, with `%XX` for each character that a file name cannot hold. `<factory>` comes from a fixed table of the
  types that S4S exports. A resource without a name has no `<name>` part, and a long name is cut so that the file name
  has 255 bytes at most. SimData files take the same form with the first table name as `<name>` and the extension of
  their type. `unpack` writes a SimData resource as S4S XML (`.SimData.xml`) when that XML gives back exactly the same
  bytes and has at most 32 bytes of XML for each byte of binary plus 64 KiB, and at most 8 MiB. Other SimData keeps its binary data and the name `.SimData.data`. `unpack` lists each such file
  with the reason in `<dir>/binary-simdata.txt`, and a `note:` line on stderr gives the count and names the list.
  Empty SimData is not in that list. A type that is not in the table keeps the `_` form.
- `extract --use-s4s-filenames` makes `<file>` optional and writes the resource under the same name in the current
  directory. It does not overwrite a file that has that name. It follows the same rule for SimData as `unpack`, and its
  `note:` line gives the reason when the SimData stays binary. A failed write of that name leaves no file.
- `pack` reads S4S names with no flag, and a `<key>` argument accepts them. 0.5.0 skipped such a file in `resources/`
  with a warning, and now `pack` adds it.
- `pack` warns when two files that are not in the manifest give the same key and the same `.<n>`, for example a file
  and its backup copy. It adds both, as 0.5.0 did.
- `pack` and `replace` convert a SimData resource (type `0x545AC67A`) whose new data is XML text, which is the form
  that S4S exports, to the binary form that the game reads. 0.5.0 stored the text. `pack` converts a file that is new
  or edited, and a file that the manifest marks as converted by `unpack`. Both write a `note:` line with the count.
  XML that cannot be converted stops the command before it writes a package, and the error names the file and the line.
  The XML must have the structure that S4S writes (one `<Instances>` and one `<Schemas>` below `<SimData>`, and at
  least one column in each schema). An unknown or second block is an error and is not ignored. So is an attribute
  that S4S does not write for that element (for example a misspelled `schema`), a name of a schema, a column or an
  instance of more than 4,096 UTF-8 bytes, and a decimal that does not fit in a float.
  `pack` stores a file that is not edited and that the package held as XML text already as it is. A file that the
  manifest marks as converted must hold SimData XML or binary SimData (it starts with `DATA`); anything else, an empty
  file included, stops `pack` with an error that names the file.
- The XML that S4S exports has rounded decimals, so a package built from an S4S export can differ from the game in the
  last digits. The XML of `unpack` keeps every digit.
- `manifest.json` has `"form": "simdata-xml"` for each SimData file that `unpack` converted, and `formatVersion` 2 when
  it lists at least one. An older tool refuses such a manifest. A manifest with no such file stays version 1.
- New library members in `TS4Tools.Wrappers`: `SimDataXml.FromXml`, `ToXml` and `TryToExactXml`.

## 0.5.0

Code that uses the members in "Breaking API changes" does not compile against 0.5.0 until you change it. All of
these changes are in `TS4Tools.Wrappers`. `TS4Tools.Interfaces`, `TS4Tools.Core` and `TS4Tools.Compatibility` (the
s4pi layer for plugins) lost no public member.

The list comes from a comparison of the public API of the v0.4.0 libraries with the 0.5.0 libraries. No change in
this release alters the bytes that a wrapper writes for a valid resource.

### Breaking API changes

Number fields that hold a game enum now have the enum type. The stored value is the same, so a cast is the full
migration: `(uint)resource.Species` to read, `resource.Species = (Species)value` to write. The enums are in the
namespace `TS4Tools.Wrappers.CasPartResource`.

| Member | 0.4.0 type | 0.5.0 type |
|---|---|---|
| `SimModifierResource.Region` | `uint` | `SimRegion` |
| `SimModifierResource.Gender` | `uint` | `AgeGenderFlags` |
| `SimOutfitResource.Species` | `uint` | `Species` |
| `SimOutfitResource.U2` | `uint` | `OccultType` |
| `DeformerMapResource.Species` | `uint` | `Species` |
| `SkinToneResource.UIGroup` | `ushort` | `SkinToneType` |
| `GeneticPartReference.BodyType` | `uint` | `BodyType` |

`GeneticPartReference` is a record. Its constructor and its `Deconstruct` method take `BodyType` in place of `uint`
for the second value.

Four members have new names. The names come from the game's `Outfits.proto`.

| 0.4.0 | 0.5.0 |
|---|---|
| `OutfitUnknownReference.OutfitFlags2` | `OutfitUnknownReference.OutfitFlagsHigh` |
| `OutfitUnknownReference.OutfitFlagsList` | `OutfitUnknownReference.OutfitFlagsArray` |
| `OutfitUnknownReference2.ReferenceValue` (`uint`) | `OutfitUnknownReference2.BodyType` (`BodyType`) |
| `PeltLayer.Instance` | `PeltLayer.LayerId` |

`OutfitUnknownReference2` is a record. Its constructor and its `Deconstruct` method take `BodyType` in place of
`uint` for the second value.

### New compiler warnings

The clip event bytes use the game's numbering, which differs from the legacy s4pi `ClipEventType` from value 7 on.
The legacy members from 17 on and `Deprecated6` are marked `[Obsolete]`. Each message names the member of
`GameClipEventType` for the same value. No legacy member is removed or renumbered, so code that uses them compiles
with a warning. A build that treats warnings as errors fails until you change to `GameClipEventType`.

### Changes in behavior

These changes compile without an edit, but the same input can give a different result than in 0.4.0.

Object definitions (OBJD, `ObjectDefinitionResource`):

- The name, tuning and material variant strings are read as a count of UTF-16 chars followed by UTF-8 text. 0.4.0
  read a byte count and ASCII text, as s4pi does. A name with a non-ASCII character was cut short and saved 1 byte
  short. Text that is only ASCII reads and writes the same bytes as before.
- Each property must end before the next property starts. A count that is too high causes a
  `ResourceFormatException`. 0.4.0 read the bytes of the next property without an error.

Package reader (`DbpfPackage`):

- A zlib entry with a wrong checksum, or with less data than the index size, is read. The missing bytes are zeros.
  0.4.0 threw "Corrupt ZLIB data". The game uses such data, so the tools read it.
  `DbpfPackage.GetResourceDataWithRepairAsync` reports that a read was repaired. `GetResourceDataAsync` is unchanged.
- An entry whose file size equals its memory size is inflated when the index labels it zlib and the stored bytes are
  one complete zlib stream. 0.4.0 returned the zlib bytes as the resource data.

Package writer (`DbpfPackage`):

- `SaveAsAsync` throws `UnauthorizedAccessException` and writes nothing when the folder of the target does not allow
  new files. 0.4.0 wrote directly into an existing, writable target in that folder, so a failure or a cancel during
  the write left the target partly written. In the UI, Save As and Save Copy As show the error in the status bar.
  The same applies to each caller of `SaveAsAsync`: `ts4tools pack`, and `Package.SaveAs(string)` of the s4pi
  compatibility layer. s4pi writes directly into the target, so a recompiled plugin that saves into such a folder
  now gets the exception.
- The exception to this rule is a `SaveAsAsync` to the file that the package was opened from. That is an in-place
  save, as before. It uses the system folder for temporary files if the folder of the package allows no new files.

Command-line tool (`ts4tools`):

- `scan --roundtrip` has two new classes, `legacy-normalized` and `repaired-read`. A resource in one of them is not
  counted as `ok` and is not a problem for the exit code. 0.4.0 counted a `legacy-normalized` resource as
  `roundtrip-mismatch`, so a script that compares the mismatch count with an older scan sees a lower number.
- The scan JSON has the new fields `hasProblems` and `problemResources`.
- `unpack` and `extract` print a warning for each repaired read, and `unpack` writes the list to
  `<dir>/repaired-reads.txt`.
