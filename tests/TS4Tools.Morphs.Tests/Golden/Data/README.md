# Golden test data

These files are the expected values of the golden tests in the folder above.

The golden tests compare this repository with the original TS4 MorphMaker code. The expected values do not come from
the Windows program. They come from the original source files of TS4 MorphMaker (commit
`a229c8a01bcd5fea2dae54a9b8cfca2b41a948d3`), compiled into a small console program and run on .NET 10 on Linux. The
console program is not in this repository, and no file of MorphMaker is copied here. Only its output is here.

## The meshes

`head_*.obj.gz` are OBJ files, compressed with `gzip -9 -n`. The meshes are synthetic and made for the tests (by a
small script, no game data). The head has 4 groups with vertex IDs. The files:

- `head_base`: the base head.
- `head_morph`: the base head with a moved patch and tilted normals.
- `head_morph_right`: only the vertices with x above 0 are moved (for the mirror option).
- `head_morph_reordered`: the same shape as `head_morph`, with the vertices of each group in another order.
- `head_zero_morph`: equal to the base, so every delta is 0.

`skin_*.obj.gz` and `robe_*.obj.gz` are the meshes of the deformer map tests: a skin of 864 vertices and a robe of 864
vertices, each as a base and a morph (a smooth moved patch with tilted normals). They are synthetic too.

## The expected files

- `bgeo_*.bgeo`: the output of the BGEO builder, with the name `testmorph`. The cases are `plain` (base and
  `head_morph`), `mirror` (`head_morph_right`, mirror on), `nomirror_right` (`head_morph_right`), `ignorenormals`
  (`head_morph`, normals ignored), `reordered` (`head_morph_reordered`) and `zero` (`head_zero_morph`).
- `bondwrite_*.bond`: the output of the BOND writer for four small lists of adjustments (`none`, `one`, `two`,
  `negq`). The inputs are in the test.
- `to-adjustment.tsv`: 24 runs of the offset, scale and Euler angles to an adjustment (radians and degrees, local and
  global, six value sets). Each line has the inputs and the 10 float results as hex bits.
  A result below 1e-15 is the rounding noise of a value that is 0 in theory. It differs between platforms, so the
  test accepts each value below that limit there.
- `to-edit.tsv`: 36 runs of an adjustment back to the values of a user. Each line has the inputs and the 9 double
  results as hex bits. It holds only the cases where the port and MorphMaker must agree to the last bit. See the
  comment in `BoneDeltaGoldenTests.cs` for the cases that are left out and why.

- `dmap-expected.tsv`: the deformer maps (DMAP) of 9 builds, 18 maps in all. The maps are up to 1.4 MB, so they are not
  stored. Each line has the case, `shape` or `normals`, the length, the SHA-256 and the first 64 bytes as hex. The
  options of each case, as the oracle got them (all with the skin pair, size Small unless said, Human, age and gender
  `0x3020`, physique 100 unless said):
  `dmap_small_human`; `dmap_small_human_robe` (with the robe pair); `dmap_small_dog` (Dog, `0x1020`);
  `dmap_small_cat_robe` (Cat, `0x2004`, physique 0, robe pair); `dmap_small_human_compress` (compress);
  `dmap_small_human_robe_compress` (age and gender `0x2020`, physique 1, robe pair, compress);
  `dmap_small_human_ignorenormals`; `dmap_small_human_robeiscopy` (the robe is a copy of the skin);
  `dmap_medium_human` (size Medium). A test with a morph that equals the base needs no file: it uses the base mesh.
  The original code writes a map of 51 bytes for it. The port refuses it (see the test). The builder writes other
  pixel bytes than MorphMaker (the nearest byte, see `DeformerMapEncoder.Quantize`), so the golden tests build with the
  internal rule `DeformerMapRules.MorphMaker`, which keeps the byte of MorphMaker and nothing else. The other fixes of
  the builder give the same bytes for these samples.

In the TSV files, a line that starts with `#` is a comment. The rotation columns are the rotation of the parent bone
(the field `currentRotation` of MorphMaker), which only the global space uses.
