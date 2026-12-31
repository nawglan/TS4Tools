using AwesomeAssertions;
using TS4Tools.Morphs.BoneDeltas;
using TS4Tools.Morphs.Building;
using Xunit;

namespace TS4Tools.Morphs.Tests.Building;

/// <summary>
/// The rule of <see cref="MorphNames"/> and the reasons that its messages give, for every char of UTF-16. The
/// expected bytes come from the encoding of .NET, the one that the hash uses (FnvHashAlgorithms: lower case, then
/// ASCII), and not from the check.
/// </summary>
public class MorphNamesTests
{
    private static string? Refusal(string name)
    {
        try
        {
            MorphNames.Check(name, "a BOND", nameof(name));
            return null;
        }
        catch (ArgumentException ex)
        {
            return ex.Message;
        }
    }

    [Fact]
    public void Check_TakesExactlyThePrintableAsciiChars_AndGivesTheTrueReasonForEachOther()
    {
        int taken = 0, control = 0, notKept = 0;
        for (int code = 0; code <= 0xFFFF; code++)
        {
            char c = (char)code;
            string name = "a" + c;
            byte hashed = Encoding.ASCII.GetBytes(name.ToLowerInvariant())[1];
            string? refusal = Refusal(name);

            if (code is >= 0x20 and <= 0x7E)
            {
                refusal.Should().BeNull($"U+{code:X4} is printable ASCII");
                // The hash keeps the char, apart from the letter case.
                hashed.Should().Be((byte)char.ToLowerInvariant(c));
                taken++;
            }
            else if (code <= 0x7F)
            {
                refusal.Should().Contain($"the control char U+{code:X4} at char index 1, which does not show in a name");
                hashed.Should().Be((byte)code, "the hash keeps a control char, so the reason of the other chars does not hold");
                control++;
            }
            else
            {
                refusal.Should().Contain($"the char U+{code:X4} at char index 1. The hash does not keep a char above U+007F (it reads it as '?', and U+212A as 'k')");
                hashed.Should().Be(code == 0x212A ? (byte)'k' : (byte)'?', $"U+{code:X4}");
                notKept++;
            }
        }

        taken.Should().Be(95);
        control.Should().Be(33);
        notKept.Should().Be(0x10000 - 0x80);
    }

    [Fact]
    public void TwoNamesThatTheCheckRefuses_GiveOneHash_SoTheRefusalIsNeeded()
    {
        // FNV-64 of the lower-case ASCII bytes, as MorphMaker computes it (FNV.cs lines 77-88).
        static ulong Hash(string name)
        {
            ulong hash = 0xCBF29CE484222325;
            foreach (byte b in Encoding.ASCII.GetBytes(name.ToLowerInvariant()))
                hash = (hash * 0x100000001B3) ^ b;
            return hash;
        }

        Hash("caf\u00e9").Should().Be(Hash("caf\u00e8"));
        Hash("\u212Aelvin").Should().Be(Hash("kelvin"));
        Hash("a\tb").Should().NotBe(Hash("a?b"));
        // An accepted name gives the hash that the builder uses.
        (BoneDeltaBuilder.InstanceOf("Kelvin") & ~BoneDeltaBuilder.NameInstanceFlag)
            .Should().Be(Hash("kelvin") & ~BoneDeltaBuilder.NameInstanceFlag);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\u00a0")]
    [InlineData(" \t\r\n")]
    public void Check_RefusesANameOfOnlyWhiteSpace(string name) =>
        Refusal(name).Should().StartWith("The name of a BOND is empty or only white space. Give a unique name.");
}
