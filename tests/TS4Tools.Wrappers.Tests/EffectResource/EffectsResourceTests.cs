using AwesomeAssertions;
using TS4Tools.Resources;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Wrappers.Tests.EffectResource;

/// <summary>
/// Tests for the Swarm visual effect wrappers: <see cref="EffectsResource"/> (0x1B192049, .swb2),
/// <see cref="EffectsLibraryResource"/> (0xEA5118B0, _SWB) and the container they share.
///
/// LEGACY ANALYSIS:
/// - Legacy s4pi has no wrapper; s4pi Extras/Extensions/Extensions.txt line 256 names only 0xEA5118B0 (_SWB).
/// - The layout comes from a survey of every resource of the three types in the game install: 12,213 resources of
///   type 0x1B192049 and the one 0xEA5118B0 resource parse with it, consume every byte and re-serialize byte for byte.
///   Field names follow the Sims 3 s3pi EffectResource wrapper and Gibbed.Sims4's Swarm reader.
/// - The hex literals are real 0x1B192049 resources of group 0x0051185B from Data/Client/ClientDeltaBuild0.package; the
///   expected values were read from them with an independent reader written from the same survey. The Game and
///   Distribute families and a sound with non-empty lists exist only in larger files (5 KB to 12.5 KB), so their items
///   are built from the layout and placed into the smallest real file.
/// - The wrappers keep the original bytes, so a round trip is byte-identical.
/// </summary>
public class EffectsResourceTests
{
    private static readonly ResourceKey Key = new(EffectsResource.TypeId, 0x0051185B, 0xFD4FBC2771A390B3);
    private static readonly ResourceKey LibraryKey = new(EffectsLibraryResource.TypeId, 0x0051185B, 0x6F6664543F71A573);

    // 1B192049:0051185B:FD4FBC2771A390B3 (239 bytes)
    private const string SmallestHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000000060001000000000007000100" +
        "00000000080001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500" +
        "000000ffff00000000000000000001000000000000ffff001000000001000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000000000fd4fbc2771a390b3ffffffff00000000657030345f6361745f77" +
        "616e645f6e756c6c5f3600ffffffff";

    // 1B192049:0051185B:1D774FEBE660E34A (463 bytes)
    private const string SoundHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000100000012157eb476ad8ef27b3e" +
        "8000000000000000000000000000000000000000000000000000000000000000000000000000000600010000000000070001000000000008" +
        "0001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500000000ffff" +
        "00000000000000000001000000000000ffff0010000000010000000002000040000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000001050000000000003f8000000000803f0000000000000000000000000000803f00000000" +
        "00000000000000000000803f0000000000000000000000000105000000000000000000000000000000003f8000000000000001ff00000000" +
        "0000000000000f043f8000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000003f00000040000000000000001d774febe660e34affffffff00000000657030365f64656e697a656e5f706f6e645f7069" +
        "726174655f6d7573696300ffffffff";

    // 1B192049:0051185B:EC7C4B9BA78B7C01 (1025 bytes)
    private const string ParticleHex =
        "0200020001001b000000010000000000000002000000400000004000000000000080bf000080bf000080bf000080bf000000000000000000" +
        "00803f00000000000000000000803f0000000000000000000000003f800000000000000000000000000000000000000000000000000000bf" +
        "800000000000013f8000003f8000000000000000003f80000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000014348000000000000000000013f8000000000000000000000000000000000000100000000000000" +
        "013f80000000000000000000010000803e3333b33e0000003f0000000000000000000000006e70ca7ef664b8780083000000000000000000" +
        "00000000ffffffffffffffff0000010105000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000ff00ff0000000000000000000000003f800000" +
        "00000000000000000000000000000000ce6e6b280000000000401cc600401c46ffffffffffffffffffffffffffffffffffffffffffffffff" +
        "0000a0400000a04000000000000000003e800000000000000000000000000000020000000000000000000000000000000000000000000000" +
        "00000000003f8000000000000000000000000000000000000000000000000000000100000000000000000000803f00000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000010000803f00" +
        "00803f0000803f0000000000000000000000003f26666600000002000400000000000300020000000000040001000000000005000a000000" +
        "000006000100000000000700010000000000080001000000000009000100000000000b000100000000000c000100000000000d0001000000" +
        "00000e000300000000000f000500000000ffff00000000000000000001000000000000ffff00100000000100000000000000000000000000" +
        "000000000000000000000000000000000000000200000000447a00000000000000000000000000000000000000000001010000000000003f" +
        "8000000000803f0000000000000000000000000000803f0000000000000000000000000000803f0000000000000000000000000102000000" +
        "000000000000000000000000003f8000000000000001ff00000000ffffffffffffffff3f8000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000003f0000004000000000000000ec7c4b9ba78b7c01ff" +
        "ffffff00000000666c6f6f7200ffffffff";

    // 1B192049:0051185B:FDB418721CD408C8 (968 bytes)
    private const string MetaparticleHex =
        "0200020001001b0000000000020004000000010000000000800001000020410000204100000000000080bf000080bf000080bf000080bf00" +
        "000000feff7f3f0000000000000000feff7f3f000000000000003f0000003f000000000000000000000000000000000000000000000000bf" +
        "800000000000013f8000003c23d70a00000001000000013f8000000000000000000001000000000000000100000000000000010000000000" +
        "0000000000000000000000000000000000000000000000000000010000803f0000803f0000803f000000000000000000000000000000013f" +
        "8000000000000053696d5f706c656164666c697274795f626c6f776b6973735f686f6c646572000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000ff00ff00000000000000" +
        "00000000003f80000000000000000000000000000000000000ce6e6b280000000000401cc600401c46ffffffffffffffffffffffffffffff" +
        "ffffffffffffffffff0000a0400000a04000000000000000003e800000000000000000000000000000020000a0400000a040000000000000" +
        "00003e8000000000000000000000000000000200000000000000000000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000013f8000003f8000003dcccccd0000000000000000000000030002000000000004000100000000000500" +
        "0a000000000006000100000000000700010000000000080001000000000009000100000000000b000100000000000c000100000000000d00" +
        "0100000000000e000300000000000f000500000000ffff00000000000000000001000000000000ffff001000000001000000000000000000" +
        "00000000000000000000000000000000000000000000000840a0000041c8000042480000428c000042c8000043160000437a000043fa0000" +
        "0000000000000000000000000000000000000001020000000000003f8000000000803f0000000000000000000000000000803f0000000000" +
        "000000000000000000803f0000000000000000000000000104000000000000000000000000000000003f8000000000000001ff00000000ff" +
        "ffffffffffffff3f800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000003f0000004000000000000000fdb418721cd408c8ffffffff00000000657031355f73696d5f706c656164666c697274795f" +
        "626c6f776b6973735f337800ffffffff";

    // 1B192049:0051185B:C9086359CF4F400E (516 bytes)
    private const string DecalHex =
        "0200020001001b000000000002000400000000000300020000000100000002ee586fcdbacc7a000000000000003de147ae00000001000000" +
        "00000000013f866666000000013f800000000000010000803f0000000000000000000000013f8000000000000000000000000000003f8000" +
        "000000000000000000ffffffffffffffff0000040001000000000005000a0000000000060001000000000007000100000000000800010000" +
        "00000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500000000ffff00000000" +
        "000000000001000000000000ffff001000000001000000000000402000000000000000000000000000000000000000000000000003000000" +
        "00437a0000439600000000000000000000000000000000000000000001030000000000003f8000000000803f000000000000000000000000" +
        "0000803f0000000000000000000000000000803f0000000000000000000000000102000000000000000000000000000000003f8000000000" +
        "000001ff00000000ffffffffffffffff3f800000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000003f0000004000000000000000c9086359cf4f400effffffff000000007465727261696e7061696e74" +
        "73716572726f7200ffffffff";

    // 1B192049:0051185B:3315A001FEC9B553 (507 bytes)
    private const string SequenceHex =
        "0200020001001b00000000000200040000000000030002000000000004000100000001000000039a99993f9a99993f657031315f50756464" +
        "6c6553706c61736800b072083fb072083f657031315f507564646c6553706c61736800b072083fb072083f657031315f507564646c655370" +
        "6c61736800000000000005000a000000000006000100000000000700010000000000080001000000000009000100000000000b0001000000" +
        "00000c000100000000000d000100000000000e000300000000000f000500000000ffff00000000000000000001000000000000ffff001000" +
        "0000010000000000000000000000000000000000000000000000000000000000000000034120000042f00000431600000000000000000000" +
        "000000000000000000000001040000000000003f8000000000803f0000000000000000000000000000803f00000000000000000000000000" +
        "00803f0000000000000000000000000102000000000000000000000000000000003f8000000000000001ff00000000ffffffffffffffff3f" +
        "800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000003f" +
        "00000040000000000000003315a001fec9b553ffffffff00000000657031315f706f6e645f707564646c6573706c617368736571303200ff" +
        "ffffff";

    // 1B192049:0051185B:CB7935107A98AA58 (466 bytes)
    private const string ShakeHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000000060001000000013f0ccccd3f" +
        "0ccccd000000033e0000003d23d70a000000000000000141f000004040000000000000000007000100000000000800010000000000090001" +
        "00000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500000000ffff00000000000000000001" +
        "000000000000ffff00100000000100000000000040000000000000000000000000000000000000000000000000000840a0000041c8000042" +
        "480000428c000042c8000043160000437a000043fa00000000000000000000000000000000000000000001060000000000003f8000000000" +
        "803f0000000000000000000000000000803f0000000000000000000000000000803f00000000000000000000000001060000000000000000" +
        "00000000000000003f8000000000000001ff00000000ffffffffffffffff3f80000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000000000000000000000003f0000004000000000000000cb7935107a98aa58ffffffff0000" +
        "00006275696c645f7368616b6500ffffffff";

    // 1B192049:0051185B:18878B6E67F94815 (642 bytes)
    private const string RibbonHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000000060001000000000007000100" +
        "00000000080001000000000009000100000000000b000100000000000c000100000000000d000100000000000e0003000000010000208800" +
        "00403f0000403f0000000100000000000000013f000000000000000000000000000000000000013333333f0000000000000000000000013f" +
        "800000000000010000803f0000803f0000803f000000023e8000003f800000000000010000803f0000803f0000803f000000013f80000000" +
        "0000013f80000000000001000000000000001041200000c3cb308252ca4b06008400000000000100000000000000ffffffffffffffffffff" +
        "ffffc479c000000000003f8000000000000000000000000000000000000000000000ffffffffffffffffffffffffffffffff000000000000" +
        "0000000f000500000000ffff00000000000000000001000000000000ffff0010000000010000000000000080000000000000000000000000" +
        "000000000000000000000000020000000042c8000000000000000000000000000000000000000000010e0000000000003f8000000000803f" +
        "0000000000000000000000000000803f0000000000000000000000000000803f000000000000000000000000010200000000000000000000" +
        "0000000000003f8000000000000001ff00000000ffffffffffffffff3f800000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000003f000000400000000000000018878b6e67f94815ffffffff00000000" +
        "6477656c6c696e675f776f6f686f6f5f6c6173657200ffffffff";

    // 1B192049:0051185B:80625219D53ED5BC (624 bytes)
    private const string SpriteHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000000060001000000000007000100" +
        "00000000080001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500" +
        "000001000000010000000a000000003a83126f000100000000000000015c8f423f3333b33e0ad7233c00000000000000003f800000000000" +
        "00000000000000000000000000000000000000204100000000000000003f490fdb3f490fdb40000000400000003f490fdb3f490fdb400000" +
        "0040000000000000000000000040c90fdb000000000000000040c90fdb0000000040c90fdbbf8000000000000000000000d985ec406e8329" +
        "d2008000000000000000000000000000ffffffffffffffff00000000043f8000003f8000003f8000003f800000000000013d0f5c29ffff00" +
        "000000000000000001000000000000ffff001000000001000000000000008000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000010f0000000000003f8000000000803f0000000000000000000000000000803f0000000000" +
        "000000000000000000803f0000000000000000000000000102000000000000000000000000000000003f8000000000000001ff00000000ff" +
        "ffffffffffffff3f800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000003f000000400000000000000080625219d53ed5bcffffffff000000007961726e737472696e675f30315f6f72616e67655f" +
        "64617900ffffffff";

    // 1B192049:0051185B:EAD5C6F6239D0010 (1152 bytes)
    private const string ParticleBlock37Hex =
        "0200020001001b0000000100000000000000010000803f0000803f00000000000080bf000080bf000080bf000080bf000000000000000000" +
        "00803f00000000000000000000803f0000000000000000000000003f800000000000000000000000000000000000000000000000000000bf" +
        "800000000000013f8000003f8000000000000000003f80000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000013f59999a00000000000000013ecccccd0000000000000000000000000000000100000000000000" +
        "013ee6666600000000000000010000803f0000803f0000803f000000000000000000000000e4c0b38096020dcb0084000000000301000000" +
        "00000000ffffffffffffffff0000010107000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000000000000000ff00ff0000000000000000000000003f800000" +
        "00000000000000000000000000000000ce6e6b280000000000401cc600401c46ffffffffffffffffffffffffffffffffffffffffffffffff" +
        "0000a0400000a04000000000000000003e800000000000000000000000000000020000000000000000000000000000000000000000000000" +
        "00000000003f8000000000000000000000000000000000000000000000000000000100000000000000000000803f00000000000000000000" +
        "0000400000000000000000000000000000000000000000000000000000000000010000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000010000803f0000803f0000803f000000000000000000000000" +
        "3f26666600000002000400000000000300020000000000040001000000000005000a00000000000600010000000000070001000000000008" +
        "0001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f000500000000ffff" +
        "00000000000000000001000000000000ffff00100000000100000000000000e0000000000000000000000000000000000000000000000000" +
        "0840a0000041c8000042480000428c000042c8000043160000437a000043fa00000000000000000000000000000000000000000001010000" +
        "000000063f8000000000803f0000000000000000000000802ebdbbb3000080bf000000000000803f2ebdbbb30000000085eb113f0ad7233c" +
        "0104000000043f8000003f8000003f8000003f8000003f8000003f8000003f8000003f8000003f8000003f8000003f8000003e8000000000" +
        "000000000000000000003f8000000000000001ff00000000ffffffffffffffff3f8000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000000000000000000000003f0000004000000000000000ead5c6f6239d0010ffffffff" +
        "00000000657030365f73776f72645f6c617365725f676c6f775f3300ffffffff";

    // 1B192049:0051185B:5A67EFFCD03DC770 (1397 bytes)
    private const string ParticleTail7Hex =
        "0200020001001b000000010000000000880000000020400000904000000000000080bf000080bf000080bf000080bf2ef9e4be000000002e" +
        "f964bf2ef9e4be000000002ef964bfcecc4c3d0000803e000000003f800000000000000000000000000000000000000000000000000000bf" +
        "80000000000002404000003f800000404000000001000000003f800000000000000000000000000000000000000000000000000000000000" +
        "0000000000000000000000000000000000000000033e99999a3f2666663f59999a3e99999a000000053e99999a3f0ccccd3f19999a3f2666" +
        "663f2666663e4ccccd3f8000000000000000000002bd4ccccd3d4ccccd00000004000000003e8000003f000000000000003e800000000000" +
        "018b6ce73eba494c3f00000000000000000000000000000000178a69d9397ee9a9008400000000020100000000000000ffffffffffffffff" +
        "01000401000000000000000000000000000000000000003e000000000000000000000000000000000000000000000000402000003e800000" +
        "00000000000000000000000000000000000000000000000000ff00ff0000000000000000000000003f800000000000000000000000000000" +
        "00000000ce6e6b280000000000401cc600401c46ffffffffffffffffffffffffffffffffffffffffffffffffcdcccc3e9a99193f00000000" +
        "cdcc4c3d3ccccccd3ccccccd000000000000000002000000000000000000000000000000000000000000000000000000023dcccccd000000" +
        "003f8000000000000000000000000000000000000000000000000000000100000000000000000000803f0000000000000000009a99193e00" +
        "00000000000000000000000000000000000080be000000000000000001000000009a99193e00000000000000000000000000000000000000" +
        "80be0000000000000000010000000001000300000000000000000000000000000000010000803f0000803f0000803f000000000000000000" +
        "0000003f26666600000002000400000000000300020000000000040001000000000005000a00000000000600010000000000070001000000" +
        "0000080001000000000009000100000000000b000100000000000c000100000000000d000100000000000e000300000000000f0005000000" +
        "00ffff00000000000000000001000000000000ffff0010000000010000000000000000000000000000000000000000000000000000000000" +
        "0000000840a0000041c8000042480000428c000042c8000043160000437a000043fa00000000000000000000000000000000000000000002" +
        "010000000000043f8000000000803f0000000000000000000000000000803f0000000000000000000000000000803f9a9999be00000000cd" +
        "cc4cbd0103000000033f8000003f8000003f8000003f8000003fc000003f0000003f800000400000003e8000000000000000000000000000" +
        "003f8000000000000001ff00000000ffffffffffffffff3f8000000000000000000000000000000000000000000000000000000000000000" +
        "00000000000000000000000000000000000000000000003f00000040000000010000000000043f8000000000803f00000000000000000000" +
        "00000000803f0000000000000000000000000000803f9a9999be00000000cdcc4cbd0103000000033f8000003f8000003f8000003f800000" +
        "3fc000003f0000003f800000400000003e8000000000000000000000000000003f8000000000000001ff00000000ffffffffffffffff3f80" +
        "0000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000003f00" +
        "000040000000000000005a67effcd03dc770ffffffff00000000677030325f6d6173736167657461626c655f6661727400ffffffff";

    // 1B192049:0051185B:AAD6AEAE7A929C17 (513 bytes)
    private const string SoundNameHex =
        "0200020001001b000000000002000400000000000300020000000000040001000000000005000a0000000100000008e6013e8e031ff6f73e" +
        "80000000000000000000000000000000000000006261736b657462616c6c6d6f645f73696e676c65626f756e636500000000000000000000" +
        "00000000000000000006000100000000000700010000000000080001000000000009000100000000000b000100000000000c000100000000" +
        "000d000100000000000e000300000000000f000500000000ffff00000000000000000001000000000000ffff001000000001000000000000" +
        "00000000000000000000000000000000000000000000000000000840a0000041c8000042480000428c000042c8000043160000437a000043" +
        "fa00000000000000000000000000000000000000000001050000000100003f8000000000803f0000000000000000000000000000803f0000" +
        "000000000000000000000000803f0000000000000000000000000106000000000000000000000000000000003f8000000000000001ff0000" +
        "0000ffffffffffffffff3f800000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000003f0000004000000000000000aad6aeae7a929c17ffffffff000000006261736b657462616c6c5f666c6f6f725f73" +
        "6f756e6400ffffffff";

    // Offsets inside SmallestHex: the count of each component section and of the visual effects.
    private const int ParticleCountOffset = 7;
    private const int CameraCountOffset = 55;
    private const int GameCountOffset = 79;
    private const int DistributeCountOffset = 95;
    private const int SoundCountOffset = 39;
    private const int Aux0CountOffset = 121;
    private const int VisualEffectVersionOffset = 135;

    // Offsets inside SoundHex (1 sound, 1 visual effect with 1 block).
    private const int SoundBlockTypeOffset = 245;
    private const int SoundBlockIndexOffset = 326;
    private const int SoundLodDistanceCountOffset = 221;

    private static byte[] Bytes(string hex) => Convert.FromHexString(hex);

    private static EffectsResource Parse(string hex) => new(Key, Bytes(hex));

    private static byte[] Patch(byte[] data, int offset, params byte[] bytes)
    {
        var copy = (byte[])data.Clone();
        bytes.CopyTo(copy, offset);
        return copy;
    }

    private static byte[] PatchU32(byte[] data, int offset, uint value)
    {
        var copy = (byte[])data.Clone();
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(offset), value);
        return copy;
    }

    /// <summary>Sets the count at <paramref name="countOffset"/> and inserts the items after it.</summary>
    private static byte[] WithItems(byte[] data, int countOffset, uint count, byte[] items)
    {
        var patched = PatchU32(data, countOffset, count);
        return [.. patched.AsSpan(0, countOffset + 4), .. items, .. patched.AsSpan(countOffset + 4)];
    }

    /// <summary>Writes values in the Swarm encoding (big-endian scalars, little-endian vectors).</summary>
    private sealed class Writer
    {
        private readonly List<byte> _bytes = [];

        public Writer U8(byte v) { _bytes.Add(v); return this; }

        public Writer U16(ushort v) { _bytes.Add((byte)(v >> 8)); _bytes.Add((byte)v); return this; }

        public Writer U32(uint v)
        {
            Span<byte> b = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(b, v);
            _bytes.AddRange(b.ToArray());
            return this;
        }

        public Writer U64(ulong v)
        {
            Span<byte> b = stackalloc byte[8];
            BinaryPrimitives.WriteUInt64BigEndian(b, v);
            _bytes.AddRange(b.ToArray());
            return this;
        }

        public Writer F(float v)
        {
            Span<byte> b = stackalloc byte[4];
            BinaryPrimitives.WriteSingleBigEndian(b, v);
            _bytes.AddRange(b.ToArray());
            return this;
        }

        public Writer FLE(params float[] values)
        {
            Span<byte> b = stackalloc byte[4];
            foreach (var v in values)
            {
                BinaryPrimitives.WriteSingleLittleEndian(b, v);
                _bytes.AddRange(b.ToArray());
            }
            return this;
        }

        public Writer Curve(params float[] values)
        {
            U32((uint)values.Length);
            foreach (var v in values) F(v);
            return this;
        }

        public Writer Str(string s)
        {
            _bytes.AddRange(Encoding.ASCII.GetBytes(s));
            _bytes.Add(0);
            return this;
        }

        public Writer Raw(params byte[] b) { _bytes.AddRange(b); return this; }

        public byte[] ToArray() => [.. _bytes];
    }

    private static Writer DrawInfo(Writer w, ulong id) =>
        w.U64(id).U8(1).U8(0x84).F(0.5f).U16(2).U8(3).U16(4).F(-1f).U64(ulong.MaxValue);

    // ------------------------------------------------------------------ container and tables

    [Fact]
    public void Smallest_ParsesContainerAndTables()
    {
        var r = Parse(SmallestHex);

        r.IsEmpty.Should().BeFalse();
        r.Length.Should().Be(239);
        r.FormatVersion.Should().Be(2);
        r.Version.Should().Be(2);
        r.VisualEffectVersion.Should().Be(16);
        r.Layout.Should().Be(SwarmLayout.Current);
        r.Particles.Version.Should().Be(0, "an empty section has no item list");
        r.Sections.Should().HaveCount(16);
        r.Sections.Where(s => !s.IsAuxiliary).Select(s => ((int)s.Type, (int)s.Version)).Should().Equal(
            (1, 27), (2, 4), (3, 2), (4, 1), (5, 10), (6, 1), (7, 1), (8, 1), (9, 1), (11, 1), (12, 1), (13, 1), (14, 3), (15, 5));
        r.Sections.Where(s => s.IsAuxiliary).Select(s => ((int)s.Type, (int)s.Version, s.Count)).Should().Equal((0, 0, 0), (1, 0, 0));
        r.Sections.Sum(s => s.Count).Should().Be(0);

        r.VisualEffects.Should().HaveCount(1);
        var ve = r.VisualEffects[0];
        ve.Flags.Should().Be(0);
        ve.LodDistances.Should().BeEmpty();
        ve.Blocks.Should().BeEmpty();

        r.Effects.Should().Equal(new SwarmEffectName(0, 0xFD4FBC2771A390B3, "ep04_cat_wand_null_6"));
        r.IdTable.Should().Equal(new SwarmIdEntry(0, 0xFD4FBC2771A390B3));
        r.NameTable.Should().Equal(new SwarmNameEntry(0, "ep04_cat_wand_null_6"));
    }

    [Fact]
    public void EffectIid_IsFnv1Of64TheName_AndTheInstanceOfTheFile()
    {
        foreach (var (hex, instance) in new (string, ulong)[]
                 {
                     (SmallestHex, 0xFD4FBC2771A390B3), (SoundHex, 0x1D774FEBE660E34A), (ParticleHex, 0xEC7C4B9BA78B7C01),
                     (MetaparticleHex, 0xFDB418721CD408C8), (RibbonHex, 0x18878B6E67F94815),
                 })
        {
            var r = Parse(hex);
            var effect = r.Effects[0];
            effect.Iid.Should().Be(instance);
            SwarmContainerResource.ComputeEffectIid(effect.Name).Should().Be(effect.Iid);
            FnvHash.Fnv64(effect.Name).Should().Be(effect.Iid);
            r.TryGetEffect(effect.Iid, out var byIid).Should().BeTrue();
            byIid.Should().Be(effect);
            r.TryGetEffect(effect.Name, out var byName).Should().BeTrue();
            byName.Should().Be(effect);
        }

        // FNV-1a gives another value: the ids are FNV-1 (multiply, then XOR).
        SwarmContainerResource.ComputeEffectIid("floor").Should().Be(0xEC7C4B9BA78B7C01);
        Parse(SmallestHex).TryGetEffect(0x1234UL, out _).Should().BeFalse();
        Parse(SmallestHex).TryGetEffect("nothing", out _).Should().BeFalse();
    }

    [Fact]
    public void RoundTrip_IsByteIdentical()
    {
        foreach (var hex in new[]
                 {
                     SmallestHex, SoundHex, ParticleHex, MetaparticleHex, DecalHex, SequenceHex, ShakeHex, RibbonHex,
                     SpriteHex, ParticleBlock37Hex, ParticleTail7Hex, SoundNameHex,
                 })
        {
            var data = Bytes(hex);
            new EffectsResource(Key, data).Data.ToArray().Should().Equal(data);
        }
    }

    [Fact]
    public void Empty_StaysEmpty()
    {
        var r = new EffectsResource(Key, ReadOnlyMemory<byte>.Empty);
        r.IsEmpty.Should().BeTrue();
        r.Data.Length.Should().Be(0);
        r.FormatVersion.Should().Be(0);
        r.Version.Should().Be(0);
        r.Effects.Should().BeEmpty();
        r.VisualEffects.Should().BeEmpty();
        r.Particles.Should().BeEmpty();
        r.Sections.Should().BeEmpty();

        var lib = new EffectsLibraryResource(LibraryKey, ReadOnlyMemory<byte>.Empty);
        lib.IsEmpty.Should().BeTrue();
        lib.Data.Length.Should().Be(0);
    }

    [Fact]
    public void Library_IsTheContainerWithoutTheLeadingByte()
    {
        var swb2 = Bytes(SoundHex);
        var data = swb2[1..];
        var lib = new EffectsLibraryResource(LibraryKey, data);

        lib.Version.Should().Be(2);
        lib.Sounds.Should().HaveCount(1);
        lib.Effects.Should().Equal(new SwarmEffectName(0, 0x1D774FEBE660E34A, "ep06_denizen_pond_pirate_music"));
        lib.VisualEffects[0].Blocks.Should().ContainSingle();
        lib.Data.ToArray().Should().Equal(data);

        // The split form, with its leading byte, is not a library: the first two bytes give version 0x0200.
        var act = () => new EffectsLibraryResource(LibraryKey, swb2);
        act.Should().Throw<UnsupportedResourceVersionException>();
    }

    [Fact]
    public void Versions_ArePinned()
    {
        SwarmContainerResource.MaxSupportedVersion.Should().Be(2);
        SwarmContainerResource.SupportedVersions.Should().Equal(2u);
        SwarmContainerResource.SupportedVisualEffectVersion.Should().Be(16);
        SwarmContainerResource.SectionVersions[SwarmComponentType.Particle].Should().Be(27);
        SwarmContainerResource.SectionVersions[SwarmComponentType.Sprite].Should().Be(5);
        SwarmContainerResource.SectionVersions.Should().HaveCount(14);
        EffectsResource.SupportedFormatVersion.Should().Be(2);
    }

    // ------------------------------------------------------------------ visual effects and blocks

    [Fact]
    public void Sound_VisualEffectBlock_ReferencesTheSound()
    {
        var r = Parse(SoundHex);

        var ve = r.VisualEffects.Should().ContainSingle().Subject;
        ve.Flags.Should().Be(0);
        ve.ComponentAppFlagsMask.Should().Be(0x02000040);
        ve.Unknown1.Should().Be(0);
        ve.Seed.Should().Be(0);
        var block = ve.Blocks.Should().ContainSingle().Subject;
        block.ComponentType.Should().Be(SwarmComponentType.Sound);
        block.ComponentIndex.Should().Be(0);
        block.Flags.Should().Be(0);
        block.LocalTransform.Flags.Should().Be(0);
        block.LocalTransform.Scale.Should().Be(1f);
        block.LocalTransform.Orientation.Should().Be(new SwarmMatrix3(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)));
        block.LocalTransform.Position.Should().Be(new SwarmVector3(0, 0, 0));
        block.LodBegin.Should().Be(1);
        block.LodEnd.Should().Be(5);
        block.LodScales.Should().BeEmpty();
        block.SelectionGroup.Should().Be(0);
        block.SelectionChance.Should().Be(0);
        block.TimeScale.Should().Be(1f);
        block.Unknown1.Should().Be(1);
        block.Unknown2.Should().Be(0xFF);
        block.Unknown4.Should().Be(0x0F04);
        block.Unknown5.Should().Be(1f);
        block.Unknown19.Should().Be(0.5f);
        block.Unknown20.Should().Be(2f);

        r.GetComponent(block).Should().BeOfType<SwarmSoundEffect>();
        r.GetComponentCount(SwarmComponentType.Sound).Should().Be(1);

        var sound = r.Sounds.Should().ContainSingle().Subject;
        sound.Flags.Should().Be(0x12);
        sound.SoundId.Should().Be(0x157EB476AD8EF27B);
        sound.LocationUpdateDelta.Should().Be(0.25f);
        sound.PlayTime.Should().Be(0);
        sound.Volume.Should().Be(0);
        sound.Unknown1.Should().Be(0);
        sound.Unknown2.Should().BeEmpty();
        sound.Unknown3.Should().BeEmpty();
        sound.Unknown4.Should().BeEmpty();
        sound.Unknown5.Should().Be(0);
    }

    [Fact]
    public void SoundName_ReadsTheNameString()
    {
        var sound = Parse(SoundNameHex).Sounds.Should().ContainSingle().Subject;
        sound.Flags.Should().Be(8);
        sound.SoundId.Should().Be(0xE6013E8E031FF6F7);
        sound.Unknown4.Should().Be("basketballmod_singlebounce");
    }

    [Fact]
    public void Block_ReferencingAnotherVisualEffect_IsValid()
    {
        // Type 0 with index 0: the effect references itself, which is inside the visual effect list.
        var r = new EffectsResource(Key, Patch(Bytes(SoundHex), SoundBlockTypeOffset, 0));
        var block = r.VisualEffects[0].Blocks[0];
        block.ComponentType.Should().Be(SwarmComponentType.VisualEffect);
        r.GetComponent(block).Should().BeOfType<SwarmVisualEffect>();
    }

    // ------------------------------------------------------------------ component families (real files)

    [Fact]
    public void Particle_ParsesFields()
    {
        var r = Parse(ParticleHex);
        r.Particles.Should().HaveCount(1);
        var p = r.Particles[0];

        p.Flags.Should().Be(2);
        p.ParticleLifetime.Should().Be(new SwarmVector2(2, 2));
        p.PrerollTime.Should().Be(0);
        p.EmitDelay.Should().Be(new SwarmVector2(-1, -1));
        p.EmitRetrigger.Should().Be(new SwarmVector2(-1, -1));
        p.EmitDirection.Should().Be(new SwarmBoundingBox(new(0, 0, 1), new(0, 0, 1)));
        p.EmitSpeed.Should().Be(new SwarmVector2(0, 0));
        p.Unknown1.Should().Be(0);
        p.Unknown2.Should().Be(1);
        p.EmitTorusWidth.Should().Be(-1);
        p.RateCurve.Should().Equal(1f);
        p.RateCurveTime.Should().Be(1);
        p.RateCurveCycles.Should().Be(0);
        p.Unknown3.Should().Be(1);
        p.Unknown6.Should().Equal(new byte[12]);
        p.SizeCurve.Should().Equal(200f);
        p.AspectCurve.Should().Equal(1f);
        p.RotationCurve.Should().Equal(0f);
        p.AlphaCurve.Should().Equal(1f);
        p.ColorCurve.Should().Equal(new SwarmColor(0.25f, 0.35f, 0.5f));
        p.DrawInfo.ResourceId.Should().Be(0x6E70CA7EF664B878);
        p.DrawInfo.DrawMode.Should().Be(0x83);
        p.DrawInfo.SecondaryResourceId.Should().Be(ulong.MaxValue);
        p.TileCountU.Should().Be(1);
        p.TileCountV.Should().Be(1);
        p.AlignMode.Should().Be(5);
        p.ScreenBloomAlphaRate.Should().Be(0);
        p.ScreenBloomAlphaBase.Should().Be(0xFF);
        p.ScreenBloomSizeRate.Should().Be(0);
        p.ScreenBloomSizeBase.Should().Be(0xFF);
        p.Surfaces.Should().BeEmpty();
        p.MapBounce.Should().Be(1);
        p.MapRepulseKillHeight.Should().Be(-1e9f);
        p.AltitudeRange.Should().Be(new SwarmVector2(-10000, 10000));
        p.ForceMapId.Should().Be(ulong.MaxValue);
        p.RandomWalk.Time.Should().Be(new SwarmVector2(5, 5));
        p.RandomWalk.TurnRange.Should().Be(0.25f);
        p.RandomWalk.WalkLoopType.Should().Be(2);
        p.AttractorRange.Should().Be(1);
        p.Unknown18.Should().Be(0);
        p.Unknown20.Should().Equal(new SwarmVector3(0, 0, 1));
        p.Unknown29.Should().BeEmpty();
        p.Unknown30.Should().Be(0);
        p.Unknown31.Should().BeNull();
        p.Unknown36.Should().Equal(new SwarmVector3(1, 1, 1));
        p.Unknown38.Should().Be(0.65f);

        var ve = r.VisualEffects[0];
        ve.LodDistances.Should().Equal(0f, 1000f);
        var block = ve.Blocks.Should().ContainSingle().Subject;
        block.ComponentType.Should().Be(SwarmComponentType.Particle);
        block.LodBegin.Should().Be(1);
        block.LodEnd.Should().Be(2);
        block.Unknown4.Should().Be(ulong.MaxValue);
        r.GetComponent(block).Should().BeOfType<SwarmParticleEffect>();
    }

    [Fact]
    public void Particle_WithOptional37ByteStructure()
    {
        var p = Parse(ParticleBlock37Hex).Particles[0];
        p.Unknown29.Should().Equal(new SwarmParticleUnknownBlock(default, 0, default, default, 0, 0));
        p.Unknown30.Should().Be(0);
        p.Unknown31.Should().BeNull();
    }

    [Fact]
    public void Particle_WithOptional7ByteStructure()
    {
        var p = Parse(ParticleTail7Hex).Particles[0];
        p.Unknown29.Should().Equal(new SwarmParticleUnknownBlock(
            new SwarmVector3(0, 0.15f, 0), 0, new SwarmVector2(0, 0), new SwarmVector2(0, -0.25f), 0, 0));
        p.Unknown30.Should().Be(1);
        p.Unknown31.Should().Be(new SwarmParticleUnknownTail(0, 1, 0, 3));
    }

    [Fact]
    public void Metaparticle_ParsesFields()
    {
        var m = Parse(MetaparticleHex).Metaparticles.Should().ContainSingle().Subject;
        m.Flags.Should().Be(0x800001);
        m.ParticleLifetime.Should().Be(new SwarmVector2(10, 10));
        m.EmitDelay.Should().Be(new SwarmVector2(-1, -1));
        m.EmitTorusWidth.Should().Be(-1);
        m.RateCurve.Should().Equal(1f);
        m.RateCurveTime.Should().Be(0.01f);
        m.RateCurveCycles.Should().Be(1);
        m.SizeCurve.Should().Equal(1f);
        m.ComponentName.Should().Be("Sim_pleadflirty_blowkiss_holder");
        m.ComponentType.Should().BeEmpty();
        m.ForceMapId.Should().Be(ulong.MaxValue);
        m.EmitRateMapId.Should().Be(ulong.MaxValue);
        m.EmitColorMapId.Should().Be(ulong.MaxValue);
    }

    [Fact]
    public void Decal_ParsesFields()
    {
        var d = Parse(DecalHex).Decals.Should().ContainSingle().Subject;
        d.Flags.Should().Be(2);
        d.TextureId.Should().Be(0xEE586FCDBACC7A00);
        d.Unknown1.Should().Be(0);
        d.Unknown2.Should().Be(0);
        d.Unknown3.Should().Be(0);
        d.Lifetime.Should().Be(0.11f);
        d.RotationCurve.Should().Equal(0f);
        d.SizeCurve.Should().Equal(1.05f);
        d.AlphaCurve.Should().Equal(1f);
        d.ColorCurve.Should().Equal(new SwarmColor(1, 0, 0));
        d.AspectCurve.Should().Equal(1f);
        d.TextureRepeat.Should().Be(1);
        d.EmitColorMapId.Should().Be(ulong.MaxValue);
        d.Unknown4.Should().Be(0);
    }

    [Fact]
    public void Sequence_ParsesElements()
    {
        var s = Parse(SequenceHex).Sequences.Should().ContainSingle().Subject;
        s.Elements.Should().HaveCount(3);
        s.Elements[0].Should().Be(new SwarmSequenceElement(new SwarmVector2(1.2f, 1.2f), "ep11_PuddleSplash"));
        s.Elements[1].TimeRange.Should().Be(new SwarmVector2(0.533f, 0.533f));
        s.Elements[2].EffectName.Should().Be("ep11_PuddleSplash");
        s.Flags.Should().Be(0);
    }

    [Fact]
    public void Shake_ParsesFields()
    {
        var s = Parse(ShakeHex).Shakes.Should().ContainSingle().Subject;
        s.Lifetime.Should().Be(0.55f);
        s.FadeTime.Should().Be(0.55f);
        s.StrengthCurve.Should().Equal(0.125f, 0.04f, 0f);
        s.FrequencyCurve.Should().Equal(30f);
        s.AspectRatio.Should().Be(3);
        s.BaseTableType.Should().Be(0);
        s.Falloff.Should().Be(0);
    }

    [Fact]
    public void Ribbon_ParsesFields()
    {
        var b = Parse(RibbonHex).Ribbons.Should().ContainSingle().Subject;
        b.Flags.Should().Be(0x2088);
        b.RibbonLifetime.Should().Be(new SwarmVector2(0.75f, 0.75f));
        b.OffsetCurve.Should().Equal(0f);
        b.WidthCurve.Should().Equal(0.5f);
        b.ColorCurve.Should().Equal(new SwarmColor(0.7f, 0, 0));
        b.AlphaCurve.Should().Equal(1f);
        b.LengthColorCurve.Should().Equal(new SwarmColor(1, 1, 1));
        b.LengthAlphaCurve.Should().Equal(0.25f, 1f);
        b.EdgeColorCurve.Should().Equal(new SwarmColor(1, 1, 1));
        b.EdgeAlphaCurve.Should().Equal(1f);
        b.StartEdgeAlphaCurve.Should().Equal(1f);
        b.EndEdgeAlphaCurve.Should().Equal(0f);
    }

    [Fact]
    public void Sprite_ParsesFields()
    {
        var s = Parse(SpriteHex).Sprites.Should().ContainSingle().Subject;
        s.Flags.Should().Be(1);
        s.Unknown1.Should().Be(0x0A);
        s.Unknown2.Should().Be(0);
        s.Unknown3.Should().Be(0.001f);
        s.Unknown4.Should().Be(1);
        s.Unknown5.Should().BeEmpty();
        s.ColorCurve.Should().Equal(new SwarmColor(0.76f, 0.35f, 0.01f));
        s.Unknown6.Should().BeEmpty();
        s.Unknown7.Should().Be(0);
        s.Unknown8.Should().Be(1);
        s.Unknown9.Should().Be(0);
        s.Unknown10.Should().Be(new SwarmVector3(0, 0, 0));
        s.Unknown11.Should().Be(new SwarmVector3(0, 10, 0));
        s.Unknown12.Should().HaveCount(20);
        s.Unknown12[0].Should().Be(0);
        s.Unknown12[1].Should().Be(MathF.PI / 4);
        s.Unknown12[3].Should().Be(2);
    }

    // ------------------------------------------------------------------ component families (built from the layout)

    [Fact]
    public void Game_BuiltFromLayout_ParsesFields()
    {
        var item = new Writer().U32(1).U32(0x1234).U32(1).U32(2).U32(3).U32(4).Str("msg").F(2.5f)
            .Raw(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16).ToArray();
        var data = WithItems(Bytes(SmallestHex), GameCountOffset, 1, item);

        var r = new EffectsResource(Key, data);
        var g = r.Games.Should().ContainSingle().Subject;
        g.Flags.Should().Be(1);
        g.MessageId.Should().Be(0x1234);
        g.MessageData1.Should().Be(1);
        g.MessageData4.Should().Be(4);
        g.MessageString.Should().Be("msg");
        g.Life.Should().Be(2.5f);
        g.Unknown1.Should().Equal(Enumerable.Range(1, 16).Select(i => (byte)i));
        r.Sections.Single(s => s.Type == 11).Count.Should().Be(1);
        r.Data.ToArray().Should().Equal(data);
    }

    [Fact]
    public void Distribute_BuiltFromLayout_ParsesFields()
    {
        var w = new Writer().U32(1).U32(50).Str("child_effect").U32(2).U8(3).F(1.5f)
            .U16(7).F(2f).FLE(1, 0, 0, 0, 1, 0, 0, 0, 1).FLE(4, 5, 6)   // pre-transform
            .Curve(1f, 2f).F(0.1f)                                          // size curve, size vary
            .Curve().Curve(0.5f).Curve()                                    // pitch, roll, heading
            .F(1).F(2).F(3).F(4).F(5).F(6)                                  // vary and offset
            .U32(1).FLE(0.1f, 0.2f, 0.3f).FLE(0, 0, 0)                     // colour curve, colour vary
            .Curve(1f).F(0)                                                 // alpha curve, alpha vary
            .U32(1).U32(9).U64(0xAA).F(0.1f).F(0.2f).F(0.3f).F(0.4f).F(0.5f).Str("s1").Str("").U32(1).FLE(7, 8, 9) // surface
            .U64(0x11).U64(0x22).U64(0x33).FLE(-100, 100);
        var item = DrawInfo(w, 0xDEADBEEF).U8(4).U32(0x99).ToArray();
        var data = WithItems(Bytes(SmallestHex), DistributeCountOffset, 1, item);

        var d = new EffectsResource(Key, data).Distributes.Should().ContainSingle().Subject;
        d.Flags.Should().Be(1);
        d.Density.Should().Be(50);
        d.ComponentName.Should().Be("child_effect");
        d.Start.Should().Be(2);
        d.SourceType.Should().Be(3);
        d.SourceSize.Should().Be(1.5f);
        d.PreTransform.Should().Be(new SwarmTransform(7, 2f, new SwarmMatrix3(new(1, 0, 0), new(0, 1, 0), new(0, 0, 1)), new(4, 5, 6)));
        d.SizeCurve.Should().Equal(1f, 2f);
        d.RollCurve.Should().Equal(0.5f);
        d.HeadingOffset.Should().Be(6);
        d.ColorCurve.Should().Equal(new SwarmColor(0.1f, 0.2f, 0.3f));
        d.AlphaCurve.Should().Equal(1f);
        var surface = d.Surfaces.Should().ContainSingle().Subject;
        surface.Flags.Should().Be(9);
        surface.ResourceId.Should().Be(0xAA);
        surface.PinOffset.Should().Be(0.5f);
        surface.Unknown1.Should().Be("s1");
        surface.Unknown2.Should().BeEmpty();
        surface.Points.Should().Equal(new SwarmVector3(7, 8, 9));
        d.EmitMapId.Should().Be(0x11);
        d.PinMapId.Should().Be(0x33);
        d.AltitudeRange.Should().Be(new SwarmVector2(-100, 100));
        d.DrawInfo.Should().Be(new SwarmDrawInfo(0xDEADBEEF, 1, 0x84, 0.5f, 2, 3, 4, -1f, ulong.MaxValue));
        d.OverrideSet.Should().Be(4);
        d.MessageId.Should().Be(0x99);
    }

    [Fact]
    public void Sound_WithLists_BuiltFromLayout_ParsesFields()
    {
        var item = new Writer().U32(2).U64(0x5555).F(0.25f).F(5).F(0).U8(2)
            .U32(2).U64(0x10).U64(0x20)             // 64-bit list
            .U32(2).Raw(1, 0)                       // byte list
            .Str("name").U64(0x77).U8(0).F(0.5f).F(100f).ToArray();
        var data = WithItems(Bytes(SmallestHex), SoundCountOffset, 1, item);

        var s = new EffectsResource(Key, data).Sounds.Should().ContainSingle().Subject;
        s.Unknown1.Should().Be(2);
        s.Unknown2.Should().Equal(0x10UL, 0x20UL);
        s.Unknown3.Should().Equal((byte)1, (byte)0);
        s.Unknown4.Should().Be("name");
        s.Unknown5.Should().Be(0x77);
        s.Unknown7.Should().Be(0.5f);
        s.Unknown8.Should().Be(100f);
    }

    [Fact]
    public void ItemList_IsLazyAndRangeChecked()
    {
        var r = Parse(ParticleHex);
        r.Particles.Version.Should().Be(27);
        r.Particles.GetOffset(0).Should().Be(11);
        var offsetAfter = () => r.Particles.GetOffset(1);
        offsetAfter.Should().Throw<ArgumentOutOfRangeException>();
        var offsetBefore = () => r.Particles.GetOffset(-1);
        offsetBefore.Should().Throw<ArgumentOutOfRangeException>();
        r.Particles.Should().ContainSingle();
        var act = () => r.Particles[1];
        act.Should().Throw<ArgumentOutOfRangeException>();
        // Each access parses a new copy.
        r.Particles[0].Should().NotBeSameAs(r.Particles[0]);
    }

    // ------------------------------------------------------------------ rejections

    [Fact]
    public void WrongLeadingByte_IsRefused()
    {
        var act = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), 0, 3));
        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*format byte 3*");
    }

    [Fact]
    public void WrongSwarmVersion_IsRefused()
    {
        var act = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), 1, 0, 3));
        act.Should().Throw<UnsupportedResourceVersionException>().Which.Version.Should().Be(3);
    }

    [Fact]
    public void WrongSectionVersion_IsRefused()
    {
        var act = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), 5, 0, 28));
        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*Particle section version 28*");
    }

    [Fact]
    public void OlderLayout_IsRefusedInASplitFile()
    {
        // The first 48 bytes of EA5118B0:0051185B:6F6664543F71A573 in Data/Client/ClientFullBuild0.package, the older
        // library (particle section version 7), behind the format byte of a split file. Only the library type accepts
        // the older layout, because no split file uses it.
        byte[] data = [0x02, .. Bytes("00020001000700001258000000000000803f3433b33f00000000000080bf000080bf000080bf000080bfcaaf25bfcdcc")];
        var act = () => new EffectsResource(Key, data);
        var ex = act.Should().Throw<UnsupportedResourceVersionException>().Which;
        ex.Version.Should().Be(7);
        ex.MaxSupportedVersion.Should().Be(27);
        ex.ResourceName.Should().Be("Visual effects Particle section");
    }

    [Fact]
    public void WrongVisualEffectVersion_IsRefused()
    {
        var act = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), VisualEffectVersionOffset, 0, 15));
        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*visual effect version 15*");
    }

    [Fact]
    public void WrongAuxiliaryVersion_IsRefused()
    {
        var act = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), Aux0CountOffset - 2, 0, 1));
        act.Should().Throw<UnsupportedResourceVersionException>().WithMessage("*auxiliary section 0 version 1*");
    }

    [Theory]
    [InlineData(CameraCountOffset, "Camera")]
    [InlineData(CameraCountOffset + 8, "Model")]
    [InlineData(CameraCountOffset + 16, "Screen")]
    [InlineData(GameCountOffset + 8, "FastParticle")]
    public void ItemsInANeverPopulatedSection_AreRefused(int countOffset, string family)
    {
        var data = WithItems(Bytes(SmallestHex), countOffset, 1, new byte[64]);
        var act = () => new EffectsResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage($"*{family} section has 1 items*empty in all game data*");
    }

    [Theory]
    [InlineData(Aux0CountOffset)]
    [InlineData(Aux0CountOffset + 8)]
    public void ItemsInAnAuxiliarySection_AreRefused(int countOffset)
    {
        var data = WithItems(Bytes(SmallestHex), countOffset, 1, new byte[64]);
        var act = () => new EffectsResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*auxiliary section*empty in all game data*");
    }

    [Fact]
    public void SectionOutOfOrder_OrUnknown_IsRefused()
    {
        // The Metaparticle header (offset 11) claims type 1 again.
        var repeated = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), 11, 0, 1));
        repeated.Should().Throw<ResourceFormatException>().WithMessage("*component section type 1*out of order*");

        // The Game header (offset 75) claims type 10, which the game never writes.
        var unknown = () => new EffectsResource(Key, Patch(Bytes(SmallestHex), 75, 0, 10));
        unknown.Should().Throw<ResourceFormatException>().WithMessage("*component section type 10*");
    }

    [Fact]
    public void CountOverTheLimit_IsRefused()
    {
        var list = () => new EffectsResource(Key, PatchU32(Bytes(SoundHex), SoundLodDistanceCountOffset, 5000));
        list.Should().Throw<ResourceFormatException>().WithMessage("*count 5000*more than the limit of 4096*");

        var section = () => new EffectsResource(Key, PatchU32(Bytes(SmallestHex), ParticleCountOffset, 70000));
        section.Should().Throw<ResourceFormatException>().WithMessage("*count 70000*more than the limit of 65536*");

        // Below the limit but larger than the bytes that remain.
        var fit = () => new EffectsResource(Key, PatchU32(Bytes(SoundHex), SoundLodDistanceCountOffset, 4000));
        fit.Should().Throw<ResourceFormatException>().WithMessage("*count 4000*does not fit*");
    }

    [Fact]
    public void ParticleUnknown29_ThatDoesNotFit_IsRefused()
    {
        // Offset 592 of ParticleHex is the byte count of the optional 37-byte structures (0 in the file).
        var act = () => new EffectsResource(Key, Patch(Bytes(ParticleHex), 592, 0xFF));
        act.Should().Throw<ResourceFormatException>().WithMessage("*particle Unknown29: 255 structures do not fit*");
    }

    [Fact]
    public void SequenceElementCount_IsChecked()
    {
        // Offset 35 of SequenceHex is the element count of the sequence (3 in the file).
        var over = () => new EffectsResource(Key, PatchU32(Bytes(SequenceHex), 35, 5000));
        over.Should().Throw<ResourceFormatException>().WithMessage("*sequence elements: count 5000*more than the limit of 4096*");

        var fit = () => new EffectsResource(Key, PatchU32(Bytes(SequenceHex), 35, 4000));
        fit.Should().Throw<ResourceFormatException>().WithMessage("*sequence elements: count 4000*does not fit*");
    }

    [Fact]
    public void StringWithoutTerminator_IsRefused()
    {
        // The smallest file ends with the name (offset 214), its terminator and 0xFFFFFFFF.
        var data = Bytes(SmallestHex)[..(214 + 20)];
        var act = () => new EffectsResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*no terminator*");
    }

    [Fact]
    public void StringLongerThan512Bytes_IsRefused()
    {
        var head = Bytes(SmallestHex)[..214];
        byte[] data = [.. head, .. Enumerable.Repeat((byte)'a', 513), 0, 0xFF, 0xFF, 0xFF, 0xFF];
        var act = () => new EffectsResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*longer than 512 bytes*");

        byte[] ok = [.. head, .. Enumerable.Repeat((byte)'a', 512), 0, 0xFF, 0xFF, 0xFF, 0xFF];
        new EffectsResource(Key, ok).Effects[0].Name.Should().HaveLength(512);
    }

    [Fact]
    public void BlockReferenceOutsideItsSection_IsRefused()
    {
        var index = () => new EffectsResource(Key, PatchU32(Bytes(SoundHex), SoundBlockIndexOffset, 1));
        index.Should().Throw<ResourceFormatException>().WithMessage("*references Sound 1*section has 1 items*");

        // Shake (type 6) has no items in this file.
        var empty = () => new EffectsResource(Key, Patch(Bytes(SoundHex), SoundBlockTypeOffset, 6));
        empty.Should().Throw<ResourceFormatException>().WithMessage("*references Shake 0*section has 0 items*");

        // Another visual effect: only index 0 exists.
        var effect = () => new EffectsResource(Key, PatchU32(Patch(Bytes(SoundHex), SoundBlockTypeOffset, 0), SoundBlockIndexOffset, 1));
        effect.Should().Throw<ResourceFormatException>().WithMessage("*references VisualEffect 1*");

        var unknown = () => new EffectsResource(Key, Patch(Bytes(SoundHex), SoundBlockTypeOffset, 10));
        unknown.Should().Throw<ResourceFormatException>().WithMessage("*unknown component type 10*");
    }

    [Fact]
    public void BadIdOrNameTable_IsRefused()
    {
        // Id table entry with index 1 for one visual effect.
        var id = () => new EffectsResource(Key, PatchU32(Bytes(SmallestHex), 194, 1));
        id.Should().Throw<ResourceFormatException>().WithMessage("*id table index 1*");

        // Name table entry with index 5.
        var name = () => new EffectsResource(Key, PatchU32(Bytes(SmallestHex), 210, 5));
        name.Should().Throw<ResourceFormatException>().WithMessage("*name table index 5*");

        // Id table with no entry: the end marker comes first.
        var data = Bytes(SmallestHex);
        byte[] noIds = [.. data[..194], .. data[206..]];
        var missing = () => new EffectsResource(Key, noIds);
        missing.Should().Throw<ResourceFormatException>().WithMessage("*id table has 0 entries for 1 visual effects*");
    }

    [Fact]
    public void TruncatedData_IsRefused()
    {
        var data = Bytes(ParticleHex);
        foreach (int length in new[] { 1, 2, 10, 300, 700, data.Length - 1 })
        {
            var act = () => new EffectsResource(Key, data.AsMemory(0, length));
            act.Should().Throw<ResourceFormatException>();
        }
    }

    [Fact]
    public void TrailingBytes_AreRefused()
    {
        byte[] data = [.. Bytes(SmallestHex), 0];
        var act = () => new EffectsResource(Key, data);
        act.Should().Throw<ResourceFormatException>().WithMessage("*1 unexpected bytes*");
    }
}
