// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the seed corpora of T36.06.08: sources (files, extracted parts, builder output), de-duplication, minimizing for size, and the seed folders (FR-TST-216).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SeedBuilderTests
{
    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static string[] Names(SeedSet set)
    {
        return [.. set.Seeds.Select(static seed => seed.Name)];
    }

    private static string[] Texts(SeedSet set)
    {
        return [.. set.Seeds.Select(static seed => Encoding.UTF8.GetString(seed.Content.Span))];
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_WithoutTarget_DeduplicatesAndOrdersSmallestFirst()
    {
        var builder = new SeedBuilder();
        _ = builder.AddBytes("long", Utf8("a longer seed"))
            .AddBytes("b-copy", Utf8("same"))
            .AddBytes("a-copy", Utf8("same"))
            .AddBytes("short", Utf8("ab"))
            .AddBytes("empty", []);

        SeedSet set = builder.Build();

        CollectionAssert.AreEqual(new[] { "short", "a-copy", "long" }, Names(set));
        Assert.AreEqual(5, set.Candidates);
        Assert.AreEqual(2 + 4 + 13, set.TotalBytes);
        Assert.IsNull(set.Target);
        CollectionAssert.AreEqual(
            new[] { ("empty", SeedRejectionReason.Empty), ("b-copy", SeedRejectionReason.Duplicate) },
            set.Rejected.Select(static rejection => (rejection.Name, rejection.Reason)).ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_SameSourcesInAnotherOrder_GiveTheSameSet()
    {
        (string, byte[])[] sources = [("c", Utf8("ccc")), ("a", Utf8("aa")), ("b", Utf8("aa")), ("d", Utf8("dd d")), ("e", Utf8("x"))];

        var keepAll = new SeedBuilderOptions { Distill = false, Minimize = false };
        SeedSet forward = Make(sources, keepAll);
        SeedSet backward = Make([.. sources.Reverse()], keepAll);
        SeedSet distilledForward = Make(sources, new SeedBuilderOptions());
        SeedSet distilledBackward = Make([.. sources.Reverse()], new SeedBuilderOptions());

        CollectionAssert.AreEqual(new[] { "e", "a", "c", "d" }, Names(forward));
        CollectionAssert.AreEqual(Names(forward), Names(backward));
        CollectionAssert.AreEqual(new[] { "e" }, Names(distilledForward), "Every source has the behaviour 'none', and the smallest one is the seed.");
        CollectionAssert.AreEqual(Names(distilledForward), Names(distilledBackward));

        static SeedSet Make((string Name, byte[] Content)[] items, SeedBuilderOptions options)
        {
            var builder = new SeedBuilder(options);
            foreach ((string name, byte[] content) in items)
            {
                _ = builder.AddBytes(name, content);
            }

            return builder.Build(new ContainsTarget("contains-q", (byte)'q'));
        }
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void AddFile_AddDirectory_ReadCorpusFilesInOrder_AndLeaveLargeOnesUnread()
    {
        using var temp = new TestTempDirectory();
        _ = temp.WriteAllText("corpus/b.txt", "bb");
        _ = temp.WriteAllText("corpus/a.txt", "a");
        _ = temp.WriteAllText("corpus/sub/c.txt", "ccc");
        _ = temp.WriteAllText("corpus/skip.dat", "nono");
        _ = temp.WriteAllBytes("corpus/big.txt", new byte[100]);
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxSourceBytes = 50 });

        _ = builder.AddDirectory(temp.GetPath("corpus"), "*.txt", recurse: true);
        _ = builder.AddFile(temp.GetPath("corpus", "skip.dat"));
        _ = builder.AddFile(temp.GetPath("corpus", "missing.txt"));
        SeedSet set = builder.Build();

        CollectionAssert.AreEqual(new[] { "a.txt", "b.txt", "c.txt", "skip.dat" }, Names(set));
        Assert.IsTrue(set.Seeds.All(static seed => seed.Kind == SeedSourceKind.CorpusFile));
        CollectionAssert.AreEquivalent(
            new[] { ("big.txt", SeedRejectionReason.SourceTooLarge), ("missing.txt", SeedRejectionReason.Unreadable) },
            set.Rejected.Select(static rejection => (rejection.Name, rejection.Reason)).ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void AddZipParts_TakesTheXmlPartsOfAPackageBuiltByTheTestBuilder()
    {
        byte[] package = MinimalPptx.Transitional();
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxSeedBytes = 1 << 20 });

        _ = builder.AddZipParts("deck.pptx", package, static name => name.StartsWith("ppt/", StringComparison.Ordinal) && name.EndsWith(".xml", StringComparison.Ordinal));
        SeedSet set = builder.Build();

        string[] expected =
        [
            "deck.pptx!ppt/presProps.xml",
            "deck.pptx!ppt/presentation.xml",
            "deck.pptx!ppt/slideLayouts/slideLayout1.xml",
            "deck.pptx!ppt/slideMasters/slideMaster1.xml",
            "deck.pptx!ppt/slides/slide1.xml",
            "deck.pptx!ppt/tableStyles.xml",
            "deck.pptx!ppt/theme/theme1.xml",
            "deck.pptx!ppt/viewProps.xml",
        ];
        CollectionAssert.AreEqual(expected, Names(set).Order(StringComparer.Ordinal).ToArray());
        Assert.IsTrue(set.Seeds.All(static seed => seed.Kind == SeedSourceKind.ExtractedPart));
        string slide = MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, MinimalPptx.SlidePartName);
        Assert.IsTrue(set.Seeds.Single(static seed => seed.Name.EndsWith("slide1.xml", StringComparison.Ordinal)).Content.Span.SequenceEqual(Utf8(slide)));
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void AddZipParts_BoundsEveryEntryByTheSourceLimit_WhatEverTheEntryClaims()
    {
        byte[] zeros = new byte[300_000];
        byte[] archive = new ZipBuilder()
            .Add(new ZipEntrySpec("small.xml", Utf8("<a/>")))
            .Add(new ZipEntrySpec("honest-big.bin", zeros) { Method = ZipEntrySpec.MethodDeflate })
            .Add(new ZipEntrySpec("lying.bin", zeros) { Method = ZipEntrySpec.MethodDeflate, UncompressedSize = 10 })
            .Add(new ZipEntrySpec("dir/", []))
            .Build();
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxSourceBytes = 1024, MaxSeedBytes = 1024 });

        _ = builder.AddZipParts("bomb.zip", archive);
        SeedSet set = builder.Build();

        Assert.IsTrue(set.Seeds.All(static seed => seed.Content.Length <= 1024), "A seed is larger than the source limit.");
        Assert.AreEqual("bomb.zip!small.xml", set.Seeds[0].Name);
        Assert.IsTrue(set.Rejected.Any(static rejection => rejection.Name == "bomb.zip!honest-big.bin" && rejection.Reason == SeedRejectionReason.SourceTooLarge));
        Assert.IsFalse(Names(set).Concat(set.Rejected.Select(static rejection => rejection.Name)).Any(static name => name.EndsWith("dir/", StringComparison.Ordinal)), "A folder entry is not a part.");
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void AddZipParts_DamagedArchive_IsRejectedAsUnreadable()
    {
        var builder = new SeedBuilder();

        _ = builder.AddZipParts("junk.zip", "this is not a zip file"u8);
        _ = builder.AddZipParts("empty.zip", []);
        SeedSet set = builder.Build();

        Assert.IsEmpty(set.Seeds);
        CollectionAssert.AreEqual(
            new[] { ("junk.zip", SeedRejectionReason.Unreadable), ("empty.zip", SeedRejectionReason.Unreadable) },
            set.Rejected.Select(static rejection => (rejection.Name, rejection.Reason)).ToArray());
    }

    [TestMethod]
    public void AddZipParts_TooManyEntries_IsRejectedAsUnreadable()
    {
        byte[] archive = new ZipBuilder().Add("a.txt", [1]).Add("b.txt", [2]).Add("c.txt", [3]).Build();
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxZipEntries = 2 });

        SeedSet set = builder.AddZipParts("many.zip", archive).Build();

        Assert.IsEmpty(set.Seeds);
        Assert.AreEqual(SeedRejectionReason.Unreadable, set.Rejected.Single().Reason);
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void AddZipFile_ReadsAPackageFromDisk()
    {
        using var temp = new TestTempDirectory();
        string path = temp.WriteAllBytes("pkg/two.zip", new ZipBuilder().Add("one.xml", Utf8("<one/>")).Add("two.txt", Utf8("two")).Build());

        SeedSet set = new SeedBuilder().AddZipFile(path, static name => name.EndsWith(".xml", StringComparison.Ordinal)).Build();

        CollectionAssert.AreEqual(new[] { "two.zip!one.xml" }, Names(set));
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_WithTarget_SetsFailingInputsAsideAsFindings()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { Minimize = false, Distill = false });
        _ = builder.AddBytes("fine", Utf8("hello")).AddBytes("bug", Utf8("a BUG here"));

        SeedSet set = builder.Build(new PlantedBugTarget());

        CollectionAssert.AreEqual(new[] { "fine" }, Names(set));
        Assert.AreEqual("planted-bug", set.Target);
        Assert.AreEqual(new SeedRejection("bug", SeedRejectionReason.Failing), set.Rejected.Single());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_WithTarget_KeepsTheSmallestInputOfEachBehaviour()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { Minimize = false });
        _ = builder.AddBytes("has-long", Utf8("xxqxx")).AddBytes("has-short", Utf8("q")).AddBytes("none-long", Utf8("xxxx")).AddBytes("none-short", Utf8("xx"));

        SeedSet set = builder.Build(new ContainsTarget("contains-q", (byte)'q'));

        CollectionAssert.AreEqual(new[] { "has-short", "none-short" }, Names(set));
        CollectionAssert.AreEquivalent(
            new[] { ("has-long", SeedRejectionReason.SameBehaviour), ("none-long", SeedRejectionReason.SameBehaviour) },
            set.Rejected.Select(static rejection => (rejection.Name, rejection.Reason)).ToArray());
    }

    [TestMethod]
    public void Build_DistillOff_KeepsEveryPassingInput()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { Minimize = false, Distill = false });
        _ = builder.AddBytes("a", Utf8("q")).AddBytes("b", Utf8("qq")).AddBytes("c", Utf8("qqq"));

        SeedSet set = builder.Build(new ContainsTarget("contains-q", (byte)'q'));

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, Names(set));
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_WithTarget_ShrinksASeedWhileItsBehaviourStaysTheSame()
    {
        byte[] padded = Utf8("some padding before q and after it, which the target never looks at");
        var builder = new SeedBuilder();
        _ = builder.AddBytes("padded", padded);

        SeedSet set = builder.Build(new ContainsTarget("contains-q", (byte)'q'));

        CollectionAssert.AreEqual(new[] { "q" }, Texts(set));
        Assert.AreEqual(padded.Length, set.Seeds[0].OriginalLength);
        Assert.AreEqual(1, set.TotalBytes);
    }

    [TestMethod]
    public void Build_MinimizeOff_KeepsTheSourceAsItIs()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { Minimize = false });
        _ = builder.AddBytes("padded", Utf8("padding q padding"));

        SeedSet set = builder.Build(new ContainsTarget("contains-q", (byte)'q'));

        CollectionAssert.AreEqual(new[] { "padding q padding" }, Texts(set));
    }

    [TestMethod]
    public void Build_SeedsThatShrinkToTheSameBytes_AreOneSeed()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { Distill = false });
        _ = builder.AddBytes("one", Utf8("xxqxx")).AddBytes("two", Utf8("yyqyy"));

        SeedSet set = builder.Build(new ContainsTarget("contains-q", (byte)'q'));

        CollectionAssert.AreEqual(new[] { "one" }, Names(set));
        Assert.AreEqual(new SeedRejection("two", SeedRejectionReason.Duplicate), set.Rejected.Single());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Build_SeedLongerThanTheLimit_IsRejected_UnlessMinimizingBringsItUnderTheLimit()
    {
        byte[] padded = Utf8(new string('x', 40) + "q" + new string('x', 40));

        SeedSet kept = new SeedBuilder(new SeedBuilderOptions { MaxSeedBytes = 8 }).AddBytes("padded", padded).Build(new ContainsTarget("contains-q", (byte)'q'));
        SeedSet notMinimized = new SeedBuilder(new SeedBuilderOptions { MaxSeedBytes = 8, Minimize = false }).AddBytes("padded", padded).Build(new ContainsTarget("contains-q", (byte)'q'));
        SeedSet withoutTarget = new SeedBuilder(new SeedBuilderOptions { MaxSeedBytes = 8 }).AddBytes("padded", padded).Build();

        CollectionAssert.AreEqual(new[] { "q" }, Texts(kept));
        Assert.AreEqual(new SeedRejection("padded", SeedRejectionReason.TooLarge), notMinimized.Rejected.Single());
        Assert.AreEqual(new SeedRejection("padded", SeedRejectionReason.TooLarge), withoutTarget.Rejected.Single());
    }

    [TestMethod]
    public void Build_MoreSeedsThanTheLimit_KeepsTheSmallest()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxSeeds = 2 });
        _ = builder.AddBytes("c", Utf8("ccc")).AddBytes("a", Utf8("a")).AddBytes("b", Utf8("bb")).AddBytes("d", Utf8("dddd"));

        SeedSet set = builder.Build();

        CollectionAssert.AreEqual(new[] { "a", "b" }, Names(set));
        CollectionAssert.AreEqual(
            new[] { ("c", SeedRejectionReason.TooMany), ("d", SeedRejectionReason.TooMany) },
            set.Rejected.Select(static rejection => (rejection.Name, rejection.Reason)).ToArray());
    }

    [TestMethod]
    public void Build_TotalSourceLimit_RejectsWhatDoesNotFit()
    {
        var builder = new SeedBuilder(new SeedBuilderOptions { MaxTotalSourceBytes = 10 });

        SeedSet set = builder.AddBytes("first", Utf8("123456")).AddBytes("second", Utf8("123456")).AddBytes("third", Utf8("12")).Build();

        CollectionAssert.AreEqual(new[] { "third", "first" }, Names(set));
        Assert.AreEqual(new SeedRejection("second", SeedRejectionReason.SourceTooLarge), set.Rejected.Single());
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void WriteTo_WritesOneFileNamedByHashPerSeed_AndRemovesStaleSeedFiles()
    {
        using var temp = new TestTempDirectory();
        string folder = temp.GetPath("seeds", "contains-q");
        _ = temp.WriteAllBytes("seeds/contains-q/stale.bin", [9, 9, 9]);
        _ = temp.WriteAllText("seeds/contains-q/README.md", "how the seeds were made");
        SeedSet set = new SeedBuilder().AddBytes("one", Utf8("q")).AddBytes("two", Utf8("zzzzqzz")).Build();

        IReadOnlyList<string> written = set.WriteTo(folder);

        string[] expected = [.. set.Seeds.Select(static seed => Convert.ToHexStringLower(SHA256.HashData(seed.Content.Span))[..16] + ".bin").Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, written.ToArray());
        string[] present = [.. Directory.GetFiles(folder).Select(static path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(((string[])[.. expected, "README.md"]).Order(StringComparer.Ordinal).ToArray(), present);
        Assert.IsFalse(File.Exists(Path.Combine(folder, "stale.bin")));
        Assert.AreEqual("q", File.ReadAllText(Path.Combine(folder, expected.Single(name => new FileInfo(Path.Combine(folder, name)).Length == 1))));

        DateTime stamp = File.GetLastWriteTimeUtc(Path.Combine(folder, expected[0]));
        _ = set.WriteTo(folder);
        Assert.AreEqual(stamp, File.GetLastWriteTimeUtc(Path.Combine(folder, expected[0])), "A seed that is there already is not written again.");
    }

    [TestMethod]
    [Requirement("FR-TST-216")]
    public void Load_ReadsTheSeedFilesInNameOrder_AndTheEngineRunsThemAfterTheBuiltInSeeds()
    {
        using var temp = new TestTempDirectory();
        string folder = SeedCorpus.GetDirectory(temp.Path, "recording");
        _ = new SeedBuilder().AddBytes("one", Utf8("111")).AddBytes("two", Utf8("22")).AddBytes("builtin", Utf8("abc")).Build().WriteTo(folder);
        string[] fromFiles = [.. Directory.GetFiles(folder).Order(StringComparer.Ordinal).Select(static path => File.ReadAllText(path))];
        var recording = new RecordingTarget("recording", "abc");

        TargetRegistry registry = new TargetRegistry().Register(recording).WithSeeds(temp.Path);
        Assert.IsTrue(registry.TryGet("recording", out IFuzzTarget? seeded));
        _ = new Engine().Run(seeded, new FuzzCampaignOptions { MaxInputs = 3 });

        CollectionAssert.AreEqual(fromFiles, SeedCorpus.Load(folder).Select(static seed => Encoding.UTF8.GetString(seed.Span)).ToArray());
        string[] expected = ["abc", .. fromFiles.Where(static text => text != "abc")];
        CollectionAssert.AreEqual(expected, recording.Inputs.Select(static input => Encoding.UTF8.GetString(input)).ToArray());
        Assert.AreEqual("recording", seeded.Name);
        Assert.AreEqual(FuzzInputFormat.Text, seeded.InputFormat);
        Assert.HasCount(3, seeded.Seeds, "The built-in seed and the seed file with the same bytes are one seed.");
    }
    [TestMethod]
    public void WithSeeds_TargetWithoutAFolder_IsTheSameInstance_AndOtherRegistriesAreUntouched()
    {
        using var temp = new TestTempDirectory();
        var target = new RecordingTarget("recording", "abc");
        TargetRegistry original = new TargetRegistry().Register(target);

        TargetRegistry seeded = original.WithSeeds(temp.Path);

        Assert.IsTrue(seeded.TryGet("recording", out IFuzzTarget? found));
        Assert.AreSame(target, found);
        Assert.AreNotSame(original, seeded);
    }

    [TestMethod]
    public void Load_MissingFolder_IsEmpty_AndALargeFileIsAnError()
    {
        using var temp = new TestTempDirectory();

        Assert.IsEmpty(SeedCorpus.Load(temp.GetPath("none")));

        _ = temp.WriteAllBytes("big/huge.bin", new byte[SeedCorpus.MaxFileBytes + 1]);
        _ = Assert.ThrowsExactly<InvalidDataException>(() => SeedCorpus.Load(temp.GetPath("big")));
    }

    [TestMethod]
    public void HashOf_IsTheStartOfTheSha256()
    {
        // SHA-256 of "abc" is ba7816bf 8f01cfea 414140de 5dae2223 b00361a3 96177a9c b410ff61 f20015ad (FIPS 180-4 example).
        Assert.AreEqual("ba7816bf8f01cfea", SeedCorpus.HashOf("abc"u8));
        Assert.AreEqual("ba7816bf8f01cfea.bin", SeedCorpus.FileNameOf("abc"u8));
        Assert.AreEqual("ba7816bf8f01cfea", new SeedEntry("x", SeedSourceKind.BuilderOutput, Utf8("abc"), 3).Hash);
    }
}
