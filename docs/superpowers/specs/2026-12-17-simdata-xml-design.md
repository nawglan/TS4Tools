# Design: SimData converts between the game's binary form and the XML form of Sims 4 Studio

Status: approved by the user on 2026-12-17. Built on the branch `feat/simdata-xml`.

The game stores SimData (type `0x545AC67A`) in a binary form. Sims 4 Studio (S4S) exports it as XML text. `ts4tools`
gets a converter for both directions, so that a user can edit SimData as text and can pack a folder that S4S exported.

## Why

`--use-s4s-filenames` (branch `s4s_filename_support`) lets a user copy S4S files into an unpack folder. `pack` refuses
the SimData files of such a folder, because the game cannot read the XML. The user asked why the tool does not convert
them, and approved this design.

## What the game data shows

Throwaway scripts checked the rules below on 2026-12-17.

| Check | Files | Result |
|---|---|---|
| S4S XML to binary, compared with the game file (`Data/Simulation/SimulationDeltaBuild0.package`) | 21,871 | 21,604 identical. 267 differ only in decimals that S4S rounds, by 6 units in the last place at most (the test accepts 8) |
| Binary to XML to binary, the same package | 21,945 | All identical |
| Binary to XML to binary, the other packages of the game install | 95,678 | All identical except 2, which keep their values and get another byte layout: `009BC58E:000000000002DF45` in `EP06/SimulationFullBuild0.package` and `00224F51:00000000000528AD` in `EP14/SimulationFullBuild0.package` (group and instance) |
| Binary to XML to binary, 185 mod packages | 7,079 | All identical |

Later fact (2026-12-26, issue #343, `DECISIONS.md` D-0018): the 2 SimData of the third row do not keep their values.
In both, an offset of the game data points one row too early. The XML holds the values that the offsets give, and
it does not hold the rows that no value points at. The `ClientFullBuild0` package of each of the two packs holds one
more copy of the SimData of its pack, and `SimulationPreload` of EP14 holds one more. So 5 resources of the game
have no exact XML form.

## Behavior

- `pack` and `replace` convert SimData XML to binary. Before this design they refused it.
- `unpack --use-s4s-filenames` writes SimData as `<T>!<G>!<I>[.<n>][.<name>].SimData.xml`. If the XML would not give back
  the same bytes, or if it would be larger than the limit of "Decided by the builder", the file keeps the binary data and the name `.SimData.data`. So an unpack and a pack change no
  resource that the user did not edit. `unpack` lists each SimData that stayed binary with the reason in
  `<dir>/binary-simdata.txt`, and one `note:` line on stderr gives the count and names the list. `extract` gives the
  reason in its `note:` line.
- `extract --use-s4s-filenames` without `<file>` follows the same rule. `unpack` without the option, and `extract` with
  `<file>`, give the raw bytes.
- XML that cannot be converted stops the command before it writes a package. The message names the file, the line and
  the reason.
- A decimal is written with the shortest text that gives back the same value. A file from S4S keeps the rounding of S4S.
- A manifest that lists a converted file has `formatVersion` 2, and each such entry has `"form": "simdata-xml"`. A version
  of the tool that does not know the form refuses the folder. Without converted files the manifest stays version 1.
- A package can hold XML text as SimData already. An unpacked file of that kind has no `form`, and `pack` stores it
  unchanged when the user did not edit it.

## Not included

- An XML editor for SimData in the application.
- The names in `SimDataFieldType`. Some are wrong (`Integer16` is a 32-bit integer), but they are public API.
- Conversion without S4S names, and separate conversion commands.

## The binary form

All numbers are little-endian. Each offset is relative to its own position, and `0x80000000` is the null offset. The
hash of a name is `FnvHash.Fnv32Lower`, and a null name has the hash `0x811C9DC5`.

1. The header has 32 bytes: `DATA`, version (`0x100` or `0x101`), offset and count of the table list, offset and count
   of the schema list, `u`, and a zero. For version `0x100`, `u` is zero.
2. The table list starts at 32. An entry has 28 bytes: name offset, name hash, schema offset, type, row size, row offset
   and row count. The schema offset is null for a table that does not hold objects.
3. The rows of the tables follow in the order of the table list. A table starts at `o = alignUp(o, 16)`, and then
   `o += -o & (rowSize - 1)`. The second step is not a normal alignment when the row size is not a power of two, and the
   game files need exactly this formula.
4. The schema list starts at the next multiple of 16. An entry has 24 bytes: name offset, name hash, schema hash, row
   size, column offset and column count.
5. The columns of each schema follow, in schema order. An entry has 20 bytes: name offset, name hash, type (16 bits),
   flags (16 bits), position in the row, and a null offset. The columns are sorted by name hash.
6. The names follow, each ended by a zero byte, with no padding: for each schema the column names in row order and then
   the schema name, then the table names. An equal name is stored once.

| Type | Code | Size | Alignment | | Type | Code | Size | Alignment |
|---|---|---|---|---|---|---|---|---|
| Boolean | 0 | 1 | 1 | | String | 11 | 4 | 4 |
| Char8 | 1 | 1 | 1 | | HashedString | 12 | 8 | 4 |
| Int8 | 2 | 1 | 1 | | Object | 13 | 4 | 4 |
| UInt8 | 3 | 1 | 1 | | Vector | 14 | 8 | 4 |
| Int16 | 4 | 2 | 2 | | Float2 | 15 | 8 | 4 |
| UInt16 | 5 | 2 | 2 | | Float3 | 16 | 12 | 4 |
| Int32 | 6 | 4 | 4 | | Float4 | 17 | 16 | 4 |
| UInt32 | 7 | 4 | 4 | | TableSetReference | 18 | 8 | 8 |
| Int64 | 8 | 8 | 8 | | ResourceKey | 19 | 16 | 8 |
| UInt64 | 9 | 8 | 8 | | LocalizationKey | 20 | 4 | 4 |
| Single | 10 | 4 | 4 | | Variant | 21 | 8 | 4 |

A row holds its columns in the order of the XML, each at its alignment. The row size is rounded up to the largest
alignment of its columns, so three Boolean columns give a row of 3 bytes. A ResourceKey is instance, type, group. A
String is an offset to text in the `Char8` table. A HashedString is that offset and the hash of the text. An Object is
an offset to a row. A Vector is an offset to its first item and a count, or the null offset and 0. A Variant is an
offset to its value and the variant hash, and the offset is null when there is no value.

The converter fills the tables in this order. It adds the row of an instance, and then goes through its columns in row
order. For a vector it adds the rows of all items first, and then fills them one by one. For an object or a variant it
adds the row and fills it at once. Each text is added to the `Char8` table as it is met, with a zero byte, and equal
texts are stored again. The table list has the object tables first (one for each schema) and then the other tables (one
for each type), each group in the order of first use. Only the table of an instance has a name.

## The XML form

The root is `<SimData version="0x00000101" u="0x00000000">` with `<Instances>` and `<Schemas>`. `<I name schema type="Object">`
is an instance. Its children have the column name in `name`: `<T>` for a value, `<L>` for a Vector, `<V variant="0x…">`
for a Variant and `<U schema>` for an Object. An item of a vector has `type` in place of `name`, and an object also has
`schema`. A variant with an object has `schema` and the columns as children. A variant with another value has one child.
The text of a value is decimal, `0x%08X` for a LocalizationKey, `TTTTTTTT-GGGGGGGG-IIIIIIIIIIIIIIII` for a ResourceKey,
`0` or `1` for a Boolean, and numbers with commas for Float2 to Float4.

## Approaches

1. Conversion inside `pack`, `replace`, `unpack` and `extract`. The user approved this one.
2. Separate `simdata to-xml` and `to-binary` commands. They add a manual step for each file.
3. Leave the conversion to S4S. S4S has no Linux version.

## Decided by the builder

- The converter reads at most 4,000,000 values and 64 nested levels, so that a damaged or hostile file cannot use all
  memory or loop. `unpack` keeps such a file binary.
- Two instances with the same schema must have the same name, because a table has one name.
- An object inside a value (a column, a vector item or a variant) cannot have the schema of an instance, because every
  row of the table of an instance comes back as an instance. No SimData of the game or of the checked mods has one.
- `TryToExactXml` keeps SimData binary when its XML would have more than 32 bytes for each byte of binary data plus
  64 KiB, or more than 8 MiB. Of the game and mod SimData, the largest XML has 3,219,556 bytes and the largest ratio is
  15.5 bytes of XML for each byte of binary, so each keeps at least a factor of 2. It also keeps SimData binary when
  two values share a row or a text, because the XML would hold them two times and give other bytes.
- `unpack` converts a SimData larger than 16 KiB only one at a time, so that its conversions hold about 410 MiB at one
  time. The process can use more, because the garbage collector does not free that memory at once (3,000 SimData
  just below 16 KiB peaked at 3.26 GB).
- `FromXml` checks the structure before it builds the tree. The root is `<SimData>` with one `<Instances>` and one
  `<Schemas>` and nothing else. `<Schemas>` holds only `<Schema>`, each with one `<Columns>` of `<Column>` elements.
  No element is nested more than 64 levels below its instance or has more than 3 attributes. Only `<T>` holds text
  that is not white space (CDATA included), and a `<T>` holds no elements: the text of `<L>`, `<V>` or another element
  would be lost with no message. All elements, comments and other nodes (not white space or text) together are at
  most 4,000,000. The message of each refusal names the line.
- Each element has only the attributes that S4S writes for it at its place: `SimData` version and u; `I` name, schema
  and type; `Schema` name and schema_hash; `Column` name, type and flags; a column value name (plus schema on `U`,
  variant and schema on `V`); an item of a vector or the value of a variant type (plus the same on `U` and `V`); none
  on `Instances`, `Schemas` and `Columns`. Another attribute is an error, so a misspelled one does not change the
  result with no message. Namespace declarations (`xmlns`) and `xml:` attributes are errors too, because S4S writes
  none and SimData XML needs none. The 83,399 files of the S4S export use exactly these attributes.
- A decimal that does not fit in a float (`1e39`, or `1e-50`, which is not zero) is an error. A text with no digit
  that .NET reads as infinity or NaN (`Infinity`, `-Infinity` and `NaN`, which the decoder writes, and also
  `infinity`, `+Infinity` or `-NaN`) is valid, because it gives the value that it names.
- A name of a schema, a column or an instance has at most 4,096 UTF-8 bytes in the XML too, so that `ToXml` can read
  the result.
- A message repeats at most 64 characters of a name or a value from the file, and at most 512 characters of the text
  of an XML error, followed by its line and position. A control character, a format character (category Cf, for
  example the bidirectional controls U+202A to U+202E and U+2066 to U+2069), U+2028, U+2029 or half a surrogate pair
  in that text shows as an escape (`\r`, `\n`, `\t`, `\u001B`, and `\U000E0001` for a code point above U+FFFF, such
  as the tag characters), and a backslash shows as `\\`. So a hostile file
  cannot change what a terminal shows, turn the text around or start a second line of a message or of
  `binary-simdata.txt`, and a name with the two characters `\n` differs from a name with a line break.
- In the binary form a name of a schema, a column or a table has at most 4 KiB (the longest name of the game and the
  mods has 104 bytes), and all names together have no more bytes than the data. The decoder builds no message text
  before a check fails, so its time and memory grow in proportion to the data.
- A schema with no columns is an error in the XML, and a table whose rows have no bytes is an error in the binary
  form. Such rows cannot be told apart. No SimData of the game, of the checked mods or of the S4S export has one.
- For a manifest entry with `"form": "simdata-xml"`, `pack` refuses a file that is neither SimData XML nor binary
  SimData (it starts with `DATA`), for example an empty file.
- A missing column, an unknown column, a value out of range, and a vector with items of two types are errors. The tool
  does not guess a value.
- The real-data tests find the S4S export through the new variable `TS4TOOLS_S4S_TUNING` and skip without it.
