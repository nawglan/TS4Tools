using AwesomeAssertions;
using TS4Tools.Extensions;
using TS4Tools.FileTable;
using TS4Tools.Package;
using TS4Tools.Resources;
using TS4Tools.Wrappers;
using TS4Tools.Wrappers.CasPartResource;
using TS4Tools.Wrappers.CatalogResource;
using TS4Tools.Wrappers.Hashing;
using Xunit;

namespace TS4Tools.Core.Tests;

/// <summary>
/// Every code sample in docs/agent-guide.md lives here, so the guide cannot drift from the API.
/// Keep the two in sync: when a sample changes, change both. Samples are marked "Sample N" in the guide.
/// The samples of the morph builders (24 to 26) are in tests/TS4Tools.Morphs.Tests/DocSamplesTests.cs, because this
/// project does not reference TS4Tools.Morphs.
/// </summary>
public class DocSamplesTests
{
    private const uint StblType = 0x220557DA;
    private const uint NameMapType = 0x0166038C;
    private const uint TuningType = 0x03B33DDF; // combined tuning (XML text)
    private const uint DdsType = 0x00B2D882;

    private static ResourceHandlerRegistry WrapperRegistry()
    {
        var registry = new ResourceHandlerRegistry();
        registry.DiscoverHandlers(typeof(StblResourceFactory).Assembly);
        return registry;
    }

    private static async Task<MemoryStream> SaveToMemoryAsync(DbpfPackage package)
    {
        var ms = new MemoryStream();
        await package.SaveToStreamAsync(ms);
        ms.Position = 0;
        return ms;
    }

    private static async Task<MemoryStream> SamplePackageAsync()
    {
        using var package = DbpfPackage.CreateNew();
        var stbl = new StblResource(new ResourceKey(StblType, 0, 0x1), ReadOnlyMemory<byte>.Empty);
        stbl.Add(FnvHash.Fnv32("Hello"), "Hello World");
        package.AddResource(new ResourceKey(StblType, 0, 0x1), stbl);
        package.AddResource(new ResourceKey(TuningType, 0, 0x2), "<I n=\"x\"/>"u8.ToArray());
        return await SaveToMemoryAsync(package);
    }

    [Fact]
    public async Task Sample_OpenFindAndReadRaw()
    {
        using var stream = await SamplePackageAsync();

        // Sample 1: open (stream), header, find, read raw bytes
        await using var package = await DbpfPackage.OpenAsync(stream, leaveOpen: true);
        Console.WriteLine($"v{package.MajorVersion}.{package.MinorVersion} resources={package.ResourceCount}");

        var key = new ResourceKey(StblType, 0, 0x1);
        IResourceIndexEntry? entry = package.Find(key);                 // by key
        entry = package.Find(StblType, 0, 0x1);                          // by t/g/i
        var allStbl = package.FindAll(e => e.Key.ResourceType == StblType).ToList();
        ReadOnlyMemory<byte> bytes = await package.GetResourceDataAsync(entry!); // decompressed
        // end sample

        package.MajorVersion.Should().Be(2);
        package.ResourceCount.Should().Be(2);
        allStbl.Should().HaveCount(1);
        bytes.Length.Should().BeGreaterThan(0);
        package.IsReadOnly.Should().BeFalse(); // a writable MemoryStream opens read-write
    }

    [Fact]
    public async Task Sample_OpenFileReadOnlyThenReadWrite()
    {
        var path = Path.Combine(Path.GetTempPath(), "ts4tools-doc-" + Guid.NewGuid().ToString("N") + ".package");
        try
        {
            using (var stream = await SamplePackageAsync())
                await File.WriteAllBytesAsync(path, stream.ToArray());

            // Sample 2: open from disk
            await using (var ro = await DbpfPackage.OpenAsync(path))                 // read-only (default)
            {
                // ro.AddResource(...) would throw InvalidOperationException
                ro.IsReadOnly.Should().BeTrue();
            }
            await using (var rw = await DbpfPackage.OpenAsync(path, readWrite: true))
            {
                rw.IsReadOnly.Should().BeFalse();
            }
            // end sample
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Sample_ResourceKeyFormats()
    {
        // Sample 3: ResourceKey formatting and parsing
        var key = new ResourceKey(0x220557DA, 0x00000000, 0x00000000DEADBEEF);
        string modern = key.ToString();                // "T:0x220557DA G:0x00000000 I:0x00000000DEADBEEF"
        ResourceKey a = ResourceKey.Parse(modern);
        ResourceKey b = ResourceKey.Parse("0x220557DA-0x00000000-0x00000000DEADBEEF");  // legacy s4pe form
        ResourceKey c = ResourceKey.Parse("220557DA:00000000:DEADBEEF");                // legacy, no 0x
        ResourceKey d = ResourceKey.Parse("key:220557DA:00000000:DEADBEEF");
        bool ok = ResourceKey.TryParse("garbage", out _);                               // false, never throws
        // end sample

        new[] { a, b, c, d }.Should().AllBeEquivalentTo(key);
        ok.Should().BeFalse();
        FluentActions.Invoking(() => ResourceKey.Parse("garbage")).Should().Throw<FormatException>();
    }

    [Fact]
    public async Task Sample_TypedReadEditStbl()
    {
        using var stream = await SamplePackageAsync();
        await using var package = await DbpfPackage.OpenAsync(stream, leaveOpen: true);

        // Sample 4: typed access with an explicit registry, edit STBL, write back
        package.ResourceHandlers = WrapperRegistry();   // or leave unset to use ResourceHandlerRegistry.Shared
        var entry = package.Find(new ResourceKey(StblType, 0, 0x1))!;

        var stbl = (StblResource)await package.GetResourceAsync(entry);
        stbl[FnvHash.Fnv32("Hello")] = "Hello, edited";             // modify (indexer adds when missing)
        stbl.Add(FnvHash.Fnv32("Goodbye"), "Goodbye");              // add (does NOT check duplicates)
        stbl.Remove(FnvHash.Fnv32("Nope"));                         // false when absent
        package.ReplaceResource(entry, stbl);                       // marks the package dirty
        // end sample

        package.IsDirty.Should().BeTrue();
        var again = (StblResource)await package.GetResourceAsync(entry);
        again[FnvHash.Fnv32("Hello")].Should().Be("Hello, edited");
        again.Count.Should().Be(2);
    }

    [Fact]
    public async Task Sample_AlwaysDefaultGivesRawWrapper()
    {
        using var stream = await SamplePackageAsync();
        await using var package = await DbpfPackage.OpenAsync(stream, leaveOpen: true);
        package.ResourceHandlers = WrapperRegistry();
        var entry = package.Find(new ResourceKey(StblType, 0, 0x1))!;

        // Sample 5: bypass wrappers
        IResource raw = await package.GetResourceAsync(entry, alwaysDefault: true);   // DefaultResource, bytes only
        var registry = ResourceHandlerRegistry.CreateDefault();                         // Wrappers found automatically
        Type wrapper = registry.GetWrapperType(StblType);                               // StblResourceFactory
        IResource fresh = registry.CreateNewResource(new ResourceKey(StblType, 0, 0x42)); // empty STBL
        // end sample

        raw.Should().BeOfType<DefaultResource>();
        wrapper.Should().Be<StblResourceFactory>();
        fresh.Should().BeOfType<StblResource>();
    }

    [Fact]
    public async Task Sample_NameMapAndText()
    {
        using var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = WrapperRegistry();

        // Sample 6: create NameMap and text resources from scratch
        var nmapKey = new ResourceKey(NameMapType, 0, 0x1);
        var nmap = new NameMapResource(nmapKey, ReadOnlyMemory<byte>.Empty);
        nmap.Add(FnvHash.Fnv64("my_object"), "my_object");          // instance hash -> readable name
        package.AddResource(nmapKey, nmap);

        var textKey = new ResourceKey(TuningType, 0, FnvHash.Fnv64("my_object"));
        var text = new TextResource(textKey, ReadOnlyMemory<byte>.Empty) { Text = "<I c=\"x\" i=\"y\" m=\"z\" n=\"my_object\" s=\"1\"/>" };
        var entry = package.AddResource(textKey, text)!;
        text.Text = text.Text.Replace("\"1\"", "\"2\"", StringComparison.Ordinal);
        package.ReplaceResource(entry, text);
        // end sample

        var back = (TextResource)await package.GetResourceAsync(entry);
        back.Text.Should().Contain("s=\"2\"");
        back.IsXml.Should().BeTrue();
    }

    [Fact]
    public async Task Sample_AddCompressDeleteDuplicates()
    {
        using var package = DbpfPackage.CreateNew();
        var key = new ResourceKey(TuningType, 0, 0x10);
        var data = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("<I n=\"repeat\"/>\n", 200)));

        // Sample 7: add (raw by default), compress, duplicates, delete
        IResourceIndexEntry entry = package.AddResource(key, data)!;                   // stored RAW
        package.SetCompression(entry, 0x5A42);                                          // zlib; compressed on save if smaller
        IResourceIndexEntry? dup = package.AddResource(key, data);                      // null: duplicate rejected
        IResourceIndexEntry dup2 = package.AddResource(key, data, rejectDuplicates: false)!; // allowed
        int n = package.FindAll(e => e.Key == key).Count();                             // 2 (Find returns the first)
        package.DeleteResource(dup2);                                                   // reversible until saved
        bool deleted = dup2.IsDeleted;                                                  // true; Find() now skips it
        ((IMutableResourceIndexEntry)dup2).IsDeleted = false;                           // undelete
        package.DeleteResource(dup2);
        // end sample

        dup.Should().BeNull();
        n.Should().Be(2);
        deleted.Should().BeTrue();

        using var ms = await SaveToMemoryAsync(package);
        await using var reloaded = await DbpfPackage.OpenAsync(ms, leaveOpen: true);
        reloaded.ResourceCount.Should().Be(1);                       // deleted entry dropped
        var e = reloaded.Find(key)!;
        e.IsCompressed.Should().BeTrue();
        e.CompressionType.Should().Be(0x5A42);
        (await reloaded.GetResourceDataAsync(e)).ToArray().Should().Equal(data);
    }

    [Fact]
    public async Task Sample_NewResourcesAreRawUnlessCompressed()
    {
        using var package = DbpfPackage.CreateNew();
        var data = new byte[4096];
        var entry = package.AddResource(new ResourceKey(1, 0, 1), data)!;
        using var ms = await SaveToMemoryAsync(package);
        await using var reloaded = await DbpfPackage.OpenAsync(ms, leaveOpen: true);
        reloaded.Find(new ResourceKey(1, 0, 1))!.IsCompressed.Should().BeFalse();
        entry.CompressionType.Should().Be(0);
    }

    [Fact]
    public async Task Sample_SaveInPlaceAndSaveAs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ts4tools-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "a.package");
            var copy = Path.Combine(dir, "b.package");
            using (var s = await SamplePackageAsync())
                await File.WriteAllBytesAsync(path, s.ToArray());

            // Sample 8: save in place / save as / save to stream
            await using (var package = await DbpfPackage.OpenAsync(path, readWrite: true))
            {
                var entry = package.Find(new ResourceKey(TuningType, 0, 0x2))!;
                package.ReplaceResource(entry, "<I n=\"changed\"/>"u8.ToArray());
                package.IsDirty.Should().BeTrue();

                await package.SaveAsAsync(copy);        // writes a new file; package stays dirty, original untouched
                package.IsDirty.Should().BeTrue();

                await package.SaveAsync();              // temp-file save back to `path`; IsDirty -> false
                package.IsDirty.Should().BeFalse();

                using var ms = new MemoryStream();
                await package.SaveToStreamAsync(ms);    // never changes IsDirty
            }
            // end sample

            await using var check = await DbpfPackage.OpenAsync(copy);
            System.Text.Encoding.UTF8.GetString((await check.GetResourceDataAsync(check.Find(new ResourceKey(TuningType, 0, 0x2))!)).Span)
                .Should().Contain("changed");
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public async Task Sample_UntouchedResourcesCopiedVerbatim()
    {
        using var package = DbpfPackage.CreateNew();
        var big = System.Text.Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("abcabcabc", 500)));
        var e1 = package.AddResource(new ResourceKey(1, 0, 1), big)!;
        package.SetCompression(e1, 0x5A42);
        package.AddResource(new ResourceKey(2, 0, 2), new byte[] { 1, 2, 3 });
        using var first = await SaveToMemoryAsync(package);

        await using var reopened = await DbpfPackage.OpenAsync(first, leaveOpen: true);
        reopened.ReplaceResource(reopened.Find(new ResourceKey(2, 0, 2))!, new byte[] { 9 });
        using var second = await SaveToMemoryAsync(reopened);

        await using var final = await DbpfPackage.OpenAsync(second, leaveOpen: true);
        var f1 = final.Find(new ResourceKey(1, 0, 1))!;
        f1.IsCompressed.Should().BeTrue();                       // still compressed
        f1.FileSize.Should().Be(reopened.Find(new ResourceKey(1, 0, 1))!.FileSize); // same stored bytes
    }

    [Fact]
    public void Sample_Hashing()
    {
        // Sample 9: hashing (FNV-1, input lower-cased)
        uint stringKey = FnvHash.Fnv32("Mod:My_String");          // STBL key hash
        ulong instance = FnvHash.Fnv64("my_object_tuning");       // tuning/CAS instance (64-bit)
        uint viaClass = FNV32.GetHash("MY_OBJECT");               // same as FNV32 of "my_object"
        ulong clip = FnvHash.Fnv64Lower("c_idle_x");              // CLIP instance, as the game stores a clip
        ulong legacyClip = FNV64CLIP.GetHash("c_idle_x");         // the s4pe scheme; another value, not the game's
        uint h24 = FnvHash.Fnv24("abc");
        // STBL instance convention: top byte = locale (0x00 = English), low 56 bits = hash of a name
        ulong stblInstance = (0x00UL << 56) | (FnvHash.Fnv64("my_stbl") & 0x00FFFFFFFFFFFFFF);
        // end sample

        FnvHash.Fnv32("ABC").Should().Be(FnvHash.Fnv32("abc"));
        viaClass.Should().Be(FnvHash.Fnv32("my_object"));
        FnvHash.Fnv64("ABC").Should().Be(FNV64.GetHash("abc"));
        FnvHash.Fnv32("").Should().Be(0x811C9DC5);
        (stringKey ^ (uint)instance ^ (uint)clip ^ (uint)legacyClip ^ h24 ^ (uint)stblInstance).Should().NotBe(0);
        stblInstance.Should().BeLessThan(1UL << 56);
        clip.Should().Be(AsmDocument.ClipInstancesOf("c_idle_x").Hash, "the sample must give the rule of the game");
        legacyClip.Should().NotBe(clip, "the sample must show that the s4pe scheme gives another value");
    }

    [Fact]
    public void Sample_ExtList()
    {
        // Sample 10: tags and extensions
        string tag = ExtList.GetTag(0x220557DA);          // "STBL"
        string ext = ExtList.GetExtension(0x220557DA);    // ".stbl"
        string unknown = ExtList.GetExtension(0xDEADBEEF);// ".bnry"
        bool known = ExtList.IsKnown(0xDEADBEEF);        // false
        string lrle = ExtList.GetTag(0x2BC04EDF);         // "LRLE" (a TS4Tools addition; legacy has no entry)
        string wmrf = ExtList.GetTag(0x78C8BCE4);         // "WMRF" (a TS4Tools correction; legacy has "WRMF")
        // end sample

        tag.Should().Be("STBL");
        ext.Should().Be(".stbl");
        unknown.Should().Be(".bnry");
        known.Should().BeFalse();
        lrle.Should().Be("LRLE");
        wmrf.Should().Be("WMRF");
    }

    [Fact]
    public void Sample_LibrarySettings()
    {
        bool before = LibrarySettings.Checking;
        try
        {
            // Sample 11: library-wide switch; defaults (true) match legacy
            LibrarySettings.Checking = true;
            // end sample
        }
        finally { LibrarySettings.Checking = before; }
    }

    [Fact]
    public async Task Sample_VersionNewerThanLegacyFallsBackToRawBytes()
    {
        // Sample 12: wrappers may refuse data they cannot round-trip; fall back to raw bytes
        static async Task<ReadOnlyMemory<byte>> SafeBytesAsync(DbpfPackage package, IResourceIndexEntry entry)
        {
            try
            {
                var resource = await package.GetResourceAsync(entry);
                return resource.Data;
            }
            catch (UnsupportedResourceVersionException)   // newer than the legacy layout (e.g. CASP)
            {
                return await package.GetResourceDataAsync(entry);   // untouched raw bytes
            }
            catch (ResourceFormatException)               // malformed or unsupported content
            {
                return await package.GetResourceDataAsync(entry);
            }
        }
        // end sample

        using var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = WrapperRegistry();
        var entry = package.AddResource(new ResourceKey(StblType, 0, 1), new byte[40])!; // bad STBL magic
        (await SafeBytesAsync(package, entry)).Length.Should().Be(40);
        new UnsupportedResourceVersionException("CASP", 99, 40).Should().BeAssignableTo<ResourceFormatException>();
    }

    [Fact]
    public async Task Sample_CopyBetweenPackagesAndMergeStbl()
    {
        using var src = DbpfPackage.CreateNew();
        src.AddResource(new ResourceKey(TuningType, 0, 5), "<I/>"u8.ToArray());
        var s1 = new StblResource(new ResourceKey(StblType, 0, 1), ReadOnlyMemory<byte>.Empty);
        s1.Add(1, "one");
        var s2 = new StblResource(new ResourceKey(StblType, 0, 2), ReadOnlyMemory<byte>.Empty);
        s2.Add(1, "uno (loses)");
        s2.Add(2, "two");
        src.AddResource(s1.Key, s1);
        src.AddResource(s2.Key, s2);
        using var dst = DbpfPackage.CreateNew();

        // Sample 13: copy resources between packages (decompressed bytes in, compressed again on request)
        foreach (var entry in src.FindAll(e => e.Key.ResourceType == TuningType).ToList())
        {
            var data = await src.GetResourceDataAsync(entry);
            var added = dst.AddResource(entry.Key, data, rejectDuplicates: true);
            if (added is not null) dst.SetCompression(added, 0x5A42);
        }

        // Sample 14: merge STBLs (first definition of a key hash wins)
        var merged = new StblResource(new ResourceKey(StblType, 0, 0x99), ReadOnlyMemory<byte>.Empty);
        foreach (var entry in src.FindAll(e => e.Key.ResourceType == StblType).ToList())
        {
            var stbl = new StblResource(entry.Key, await src.GetResourceDataAsync(entry));
            foreach (var s in stbl.Entries)
                if (!merged.ContainsKey(s.KeyHash))
                    merged.Add(s.KeyHash, s.Value, s.Flags);
        }
        dst.AddResource(merged.Key, merged);
        // end sample

        dst.ResourceCount.Should().Be(2);
        merged.Count.Should().Be(2);
        merged[1].Should().Be("one");
    }

    [Fact]
    public async Task Sample_BulkRenameInstances()
    {
        using var package = DbpfPackage.CreateNew();
        package.AddResource(new ResourceKey(1, 0, 0x100), new byte[] { 1 });
        package.AddResource(new ResourceKey(1, 0, 0x101), new byte[] { 2 });

        // Sample 15: bulk-rename (re-key) resources: IMutableResourceIndexEntry.Key is settable
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == 1).ToList())
        {
            var mutable = (IMutableResourceIndexEntry)entry;
            mutable.Key = entry.Key with { Instance = entry.Key.Instance + 0x1000 };
        }
        // end sample

        package.Find(new ResourceKey(1, 0, 0x1100)).Should().NotBeNull();
        package.IsDirty.Should().BeTrue();
        using var ms = await SaveToMemoryAsync(package);
        await using var reloaded = await DbpfPackage.OpenAsync(ms, leaveOpen: true);
        (await reloaded.GetResourceDataAsync(reloaded.Find(new ResourceKey(1, 0, 0x1101))!)).ToArray().Should().Equal(2);
    }

    [Fact]
    public async Task Sample_ExtractImagesAsDds()
    {
        using var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = WrapperRegistry();
        package.AddResource(new ResourceKey(DdsType, 0, 1), DdsImage.CreateSolid(0xFFFF0000, 8, 8).SaveToDds());
        var outDir = Path.Combine(Path.GetTempPath(), "ts4tools-doc-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Sample 16: extract every DDS/DST image as a standard .dds file
            Directory.CreateDirectory(outDir);
            foreach (var entry in package.FindAll(e => e.Key.ResourceType == 0x00B2D882).ToList())
            {
                var image = (ImageResource)await package.GetResourceAsync(entry);
                byte[]? dds = image.ToDds();                 // DST is un-shuffled into plain DDS
                if (dds is null) continue;
                await File.WriteAllBytesAsync(Path.Combine(outDir, $"{entry.Key.Instance:X16}.dds"), dds);
                // For pixels: DdsImage.Load(dds).ToRgba32() gives R,G,B,A bytes to hand to any PNG encoder.
            }
            // end sample
            Directory.GetFiles(outDir, "*.dds").Should().HaveCount(1);
            DdsImage.Load(File.ReadAllBytes(Directory.GetFiles(outDir)[0])).Width.Should().Be(8);
        }
        finally { if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true); }
    }

    [Fact]
    public async Task Sample_DecodeLrleToRgba()
    {
        using var package = DbpfPackage.CreateNew();
        package.ResourceHandlers = WrapperRegistry();
        // A 4x4 version 0 LRLE: header, one mip offset (0), then op 2 count 16 of one pixel stored B,G,R,A = 10 20 30 FF.
        byte[] lrleBytes = [.. "LRLE"u8, 0, 0, 0, 0, 4, 0, 4, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0x42, 0x10, 0x20, 0x30, 0xFF];
        package.AddResource(new ResourceKey(LrleResource.TypeId, 0, 1), lrleBytes);

        // Sample 21: decode every LRLE texture's largest mip to RGBA
        foreach (var entry in package.FindAll(e => e.Key.ResourceType == LrleResource.TypeId).ToList())
        {
            if (await package.GetResourceAsync(entry) is not LrleResource lrle || lrle.Mips.Count == 0)
                continue;                                // DXT5/RLE2 data under this type comes back as RleResource
            byte[] rgba = lrle.DecodeMipRgba(0);         // Width x Height x 4 bytes: R,G,B,A, rows top to bottom
            Console.WriteLine($"{entry.Key} {lrle.Width}x{lrle.Height}, {lrle.Mips.Count} mips, {rgba.Length} bytes");
        }
        // end sample

        var texture = (LrleResource)await package.GetResourceAsync(package.Resources[0]);
        texture.DecodeMipRgba(0).Chunk(4).Should().HaveCount(16)
            .And.AllSatisfy(p => p.Should().Equal(0x30, 0x20, 0x10, 0xFF));
    }

    [Fact]
    public void Sample_ImportRgbaIntoLrle()
    {
        using var package = DbpfPackage.CreateNew();

        // Sample 22: encode RGBA pixels as an LRLE texture (always V002, full mip chain)
        var texture = new LrleResource(new ResourceKey(LrleResource.TypeId, 0, 2), ReadOnlyMemory<byte>.Empty);
        byte[] pixels = new byte[8 * 8 * 4];             // R,G,B,A, rows top to bottom
        for (int i = 0; i < pixels.Length; i += 4) { pixels[i] = 0x10; pixels[i + 1] = 0x20; pixels[i + 2] = 0x30; pixels[i + 3] = 0xFF; }
        texture.ImportRgba(pixels, 8, 8);                // sides must give mips that are multiples of 4
        package.AddResource(texture.Key, texture);
        // end sample

        texture.Version.Should().Be(LrleResource.VersionV002);
        texture.Mips.Should().HaveCount(2);
        texture.DecodeMipRgba(0).Should().Equal(pixels);
    }

    [Fact]
    public async Task Sample_FindKeyInFolderViaFileTable()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ts4tools-doc-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using (var p = DbpfPackage.CreateNew())
            {
                p.AddResource(new ResourceKey(TuningType, 0, 0x77), new byte[] { 1 });
                await p.SaveAsAsync(Path.Combine(dir, "x.package"));
            }

            // Sample 17: which package contains a key? (point CustomContentPath at any folder, e.g. a Mods dir)
            await using var table = new GameFileTable(new GameFolders())
            {
                CustomContentPath = dir,
                CustomContentEnabled = true,
            };
            SpecificResource? hit = await table.FindAsync(new ResourceKey(TuningType, 0, 0x77), FileTableKind.GameContent);
            Console.WriteLine(hit?.PathPackage.Path);       // the .package that holds it
            ReadOnlyMemory<byte>? data = hit is null ? null : await hit.GetDataAsync();
            // end sample

            hit.Should().NotBeNull();
            data!.Value.ToArray().Should().Equal(1);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Sample_CatalogObjectAndTags()
    {
        // Sample 18: catalog objects and tag names
        var cobj = new CobjResource(new ResourceKey(CobjResource.TypeId, 0, 1), ReadOnlyMemory<byte>.Empty);
        cobj.CommonBlock.Price = 250;
        cobj.CommonBlock.NameHash = FnvHash.Fnv32("my_object_name");
        ReadOnlyMemory<byte> bytes = cobj.Data;
        var reparsed = new CobjResource(cobj.Key, bytes);
        CatalogTag tag = CatalogTagRegistry.FetchTag(0x0001);   // unknown ids give Value == "unknown"
        // end sample

        reparsed.CommonBlock.Price.Should().Be(250u);
        tag.Index.Should().Be(1u);
    }

    // Samples 19-20 are compile-checked only: they need real game data to run.
    private static void CompileOnly(SimDataResource simData, CasPartResource casp, RcolResource rcol)
    {
        // Sample 19: SimData field edit (call ReplaceResource afterwards)
        var table = simData.Tables[0];
        var field = table.Schema!.Fields.First(f => f.Name == "Price");
        uint price = table.GetUInt32(0, field);
        table.SetUInt32(0, field, price + 1);

        // Sample 20: CASP is read through plain properties
        string name = casp.Name;
        _ = (name, casp.BodyType, casp.AgeGender, rcol);
    }

    /// <summary>The SimData of a small hand-made resource, the bytes of <c>SimDataXmlTests.SampleHex</c>.</summary>
    private const string SimDataSampleHex =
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

    [Fact]
    public void Sample_SimDataXmlRoundTrip()
    {
        byte[] simDataBytes = Convert.FromHexString(SimDataSampleHex);
        // Sample 23: SimData binary <-> the XML of Sims 4 Studio
        bool exact = false;
        byte[] binary = simDataBytes;                        // the data of a SimData resource
        if (SimDataXml.TryToExactXml(binary, out byte[]? xml))
        {
            // The XML gives back exactly these bytes, so it is safe to hand out for editing.
            byte[] again = SimDataXml.FromXml(xml);          // throws ResourceFormatException for XML that cannot be converted
            exact = again.AsSpan().SequenceEqual(binary);    // true
        }
        else
        {
            // No exact XML form, XML too large (see "unpack"), or not SimData: keep the binary data.
        }
        // end sample

        exact.Should().BeTrue();
    }

    [Fact]
    public void CompileOnlySamplesExist() => ((Delegate)CompileOnly).Should().NotBeNull();
}
