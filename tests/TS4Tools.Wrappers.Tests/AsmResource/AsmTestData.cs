namespace TS4Tools.Wrappers.Tests.AsmResource;

/// <summary>
/// Hand-written state machines in the layout of the game's XML form (CRLF line ends, <c>&lt;X /&gt;</c>, each state
/// declared before the connections and given its content after them). No game or mod content.
/// </summary>
internal static class AsmTestData
{
    public const string Valid = """
        <?xml version="1.0" encoding="utf-8"?>
        <ASM name="Test_Wave" dcc="sage">
          <Actor name="x" type="Sim" master="true" virtual="false" />
          <Actor name="chair" type="Object" virtual="false" />
          <Parameter name="x:age" type="enum" labels="child,teen,adult" default="adult" />
          <Parameter name="x:happy" type="bool" default="false" />
          <PostureManifest actors="x,chair">
            <Support family="stand" compatibility="FullBody" carry_left="*" carry_right="*" surface="*" />
          </PostureManifest>
          <State name="Wave" type="public" skippable="false" />
          <State name="Sit" type="public" skippable="false" />
          <Connection from="entry" to="Wave" />
          <Connection from="Wave"  to='Sit'/>
          <Connection from="Sit" to="exit" />
          <State name="Wave" type="public" skippable="false">
            <description></description>
            <PostureSelector parameter="x:posture" unique_id="1">
              <Choice value="-stand-FullBody">
                <ParameterSelector parameter="x:age" unique_id="2">
                  <Choice value="child,teen">
                    <Controller target="x" controller="@ClipController(clip=a_wave_small_x, loop_count=#1)" mask="" unique_id="3" />
                  </Choice>
                  <Choice value="adult">
                    <Controller target="x" controller="@ClipController(clip=a_wave_big_x, loop_count=#1)" mask="" unique_id="4" />
                  </Choice>
                </ParameterSelector>
              </Choice>
            </PostureSelector>
          </State>
          <State name="Sit" type="public" skippable="false">
            <MakeController unique_id="5">
              <Controller target="x" controller="@ClipController(clip=a_wave_big_x, loop_count=#1)" mask="" unique_id="6" />
              <Controller target="chair" controller="@ClipController(clip={chair_clip}, loop_count=#1)" mask="" unique_id="7" />
            </MakeController>
          </State>
        </ASM>
        """;

    /// <summary>The bytes of <paramref name="xml"/> with CRLF line ends, as the game stores a state machine.</summary>
    public static byte[] Bytes(string xml) =>
        Encoding.UTF8.GetBytes(xml.ReplaceLineEndings("\r\n"));

    public static AsmDocument Parse(string xml) => AsmDocument.Parse(Bytes(xml));

    public static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);
}
