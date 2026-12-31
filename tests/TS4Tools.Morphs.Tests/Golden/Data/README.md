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

## The expected files

- `bgeo_*.bgeo`: the output of the BGEO builder, with the name `testmorph`. The cases are `plain` (base and
  `head_morph`), `mirror` (`head_morph_right`, mirror on), `nomirror_right` (`head_morph_right`), `ignorenormals`
  (`head_morph`, normals ignored), `reordered` (`head_morph_reordered`) and `zero` (`head_zero_morph`).
- `bondwrite_*.bond`: the output of the BOND writer for four small lists of adjustments (`none`, `one`, `two`,
  `negq`). The inputs are in the test.
- `to-adjustment.tsv`: 24 runs of the offset, scale and Euler angles to an adjustment (radians and degrees, local and
  global, six value sets). Each line has the inputs and the 10 float results as hex bits.
- `to-edit.tsv`: 36 runs of an adjustment back to the values of a user. Each line has the inputs and the 9 double
  results as hex bits. It holds only the cases where the port and MorphMaker must agree to the last bit. See the
  comment in `BoneDeltaGoldenTests.cs` for the cases that are left out and why.

In the TSV files, a line that starts with `#` is a comment. The rotation columns are the rotation of the parent bone
(the field `currentRotation` of MorphMaker), which only the global space uses.
