// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the ZIP mutator and the generic byte mutators of T36.06.04 (FR-TST-212, TR-TST-004).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ZipMutatorTests
{
    private const int MaxLength = 1 << 16;

    private static readonly byte[] s_slideXml = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld/></p:sld>");

    private static byte[] StoredArchive()
    {
        return new ZipBuilder()
            .Add("[Content_Types].xml", Encoding.UTF8.GetBytes("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"/>"))
            .Add("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>"))
            .Add("ppt/slides/slide1.xml", s_slideXml)
            .Build();
    }

    private static byte[] MixedArchive()
    {
        var builder = new ZipBuilder { Comment = "comment"u8.ToArray() };
        _ = builder.Add("ppt/slides/slide1.xml", s_slideXml);
        _ = builder.Add(new ZipEntrySpec("ppt/media/data.bin", [.. Enumerable.Range(0, 200).Select(static i => (byte)(i % 7))]) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks });
        _ = builder.Add(new ZipEntrySpec("docProps/app.xml", s_slideXml) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks, DataDescriptor = true });
        return builder.Build();
    }

    private static byte[] Zip64EndArchive()
    {
        var builder = new ZipBuilder { Zip64EndOfCentralDirectory = true };
        _ = builder.Add("a.xml", s_slideXml);
        _ = builder.Add("b/c.xml", s_slideXml);
        return builder.Build();
    }

    private static byte[][] Archives()
    {
        return [StoredArchive(), MixedArchive(), Zip64EndArchive()];
    }

    private static byte[] Mutate(ZipMutator mutator, byte[] input, long seed, int steps = 1, int maxLength = MaxLength)
    {
        var context = new MutationContext(new FuzzRandom(seed), maxLength, []);
        byte[] current = input;
        for (int i = 0; i < steps; i++)
        {
            current = mutator.Mutate(current, context);
        }

        return current;
    }

    // ------------------------------------------------------------------ the model

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Model_RewritingAnArchive_ReproducesItByteForByte()
    {
        foreach (byte[] archive in new[] { StoredArchive(), MixedArchive() })
        {
            var model = ZipModel.TryParse(archive);

            Assert.IsNotNull(model);
            CollectionAssert.AreEqual(archive, model.Write());
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Model_ArchiveWithGapsAndSharedRecords_IsKeptAsItIs()
    {
        byte[] archive = new ZipBuilder()
            .Add(new ZipEntrySpec("a.xml", s_slideXml) { GapBefore = [1, 2, 3] })
            .Add(new ZipEntrySpec("b.xml", s_slideXml) { CentralOffsetPointsToEntry = 0 })
            .Build();

        var model = ZipModel.TryParse(archive);

        Assert.IsNotNull(model);
        CollectionAssert.AreEqual(archive, model.Write());
    }

    [TestMethod]
    public void Model_DataThatIsNotAnArchive_DoesNotParse()
    {
        Assert.IsNull(ZipModel.TryParse([]));
        Assert.IsNull(ZipModel.TryParse("not a zip file at all, no end record"u8));
        Assert.IsNull(ZipModel.TryParse(StoredArchive().AsSpan(0, 40)));
    }

    // ------------------------------------------------------------------ keeping archives readable

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_ParseablePercentIs100_ArchivesStayReadable()
    {
        var mutator = new ZipMutator(parseablePercent: 100);
        int checkedArchives = 0;

        foreach (byte[] seed in Archives())
        {
            Assert.IsTrue(ZipFacts.IsReadable(seed), "The seed must be readable.");
            for (long run = 0; run < 150; run++)
            {
                // A chain of mutations: the output of one is the input of the next, as in the engine.
                byte[] current = seed;
                var context = new MutationContext(new FuzzRandom(run), MaxLength, []);
                for (int step = 0; step < 4; step++)
                {
                    current = mutator.Mutate(current, context);
                    Assert.IsTrue(ZipFacts.IsReadable(current), $"Run {run} step {step}: the archive is not readable.");
                    checkedArchives++;
                }
            }
        }

        Assert.IsGreaterThan(1_000, checkedArchives);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_ParseablePercentIs0_SomeArchivesAreRejectedAndSomeAreStillReadable()
    {
        var mutator = new ZipMutator(parseablePercent: 0);
        int readable = 0;
        int rejected = 0;

        for (long run = 0; run < 600; run++)
        {
            byte[] output = Mutate(mutator, Archives()[run % 3], run);
            if (ZipFacts.IsReadable(output))
            {
                readable++;
            }
            else
            {
                rejected++;
            }
        }

        Assert.IsGreaterThan(100, rejected, "Hostile mutations must break archives.");
        Assert.IsGreaterThan(5, readable, "A reader that ignores a lie must still be able to read some of them.");
    }

    [TestMethod]
    public void Mutate_ParseablePercent_DecidesHowManyArchivesStayReadable()
    {
        int fewer = Enumerable.Range(0, 400).Count(run => ZipFacts.IsReadable(Mutate(new ZipMutator(10), MixedArchive(), run)));
        int more = Enumerable.Range(0, 400).Count(run => ZipFacts.IsReadable(Mutate(new ZipMutator(90), MixedArchive(), run)));

        Assert.IsGreaterThan(fewer + 30, more);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ZipMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ZipMutator(101));
    }

    // ------------------------------------------------------------------ what the mutator changes

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_AcrossManyRuns_ReachesEveryKindOfStructure()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (int percent in new[] { 0, 100 })
        {
            var mutator = new ZipMutator(percent);
            for (long run = 0; run < 2_000; run++)
            {
                byte[] output = Mutate(mutator, Archives()[run % 3], run, steps: 2);
                Observe(output, seen);
            }
        }

        string[] expected =
        [
            "traversal-name", "backslash-name", "duplicate-name", "reordered-central-directory", "offset-beyond-end", "offset-not-a-header", "shared-local-record",
            "zip64-locator", "ratio-over-100", "size-mismatch-local-central", "crc-mismatch-local-central", "method-mismatch-local-central", "unknown-method",
            "encrypted-flag", "descriptor-flag", "end-count-too-high", "end-count-too-low", "no-end-record", "extra-field", "empty-name", "very-long-name", "added-entry",
            "removed-entry", "comment",
        ];
        string[] missing = [.. expected.Where(feature => !seen.Contains(feature))];
        Assert.IsEmpty(missing, "Never produced: " + string.Join(", ", missing));
    }

    private static void Observe(byte[] output, HashSet<string> seen)
    {
        var facts = ZipFacts.TryRead(output);
        if (facts is null)
        {
            seen.Add("no-end-record");
            return;
        }

        IReadOnlyList<ZipFactEntry> entries = facts.Entries;
        Note(entries.Any(static entry => entry.NameText.Contains("../", StringComparison.Ordinal)), "traversal-name", seen);
        Note(entries.Any(static entry => entry.NameText.Contains('\\', StringComparison.Ordinal)), "backslash-name", seen);
        Note(entries.GroupBy(static entry => entry.NameText, StringComparer.Ordinal).Any(static group => group.Count() > 1), "duplicate-name", seen);
        Note(entries.Select(static entry => entry.Offset).SequenceEqual(entries.Select(static entry => entry.Offset).Order()) is false, "reordered-central-directory", seen);
        Note(entries.Any(entry => entry.Offset >= output.Length), "offset-beyond-end", seen);
        Note(entries.Any(entry => entry.Offset < output.Length && !entry.LocalHeaderFound), "offset-not-a-header", seen);
        Note(entries.GroupBy(static entry => entry.Offset).Any(static group => group.Count() > 1), "shared-local-record", seen);
        Note(facts.HasZip64Locator && facts.Zip64RecordSizeLow != 44, "zip64-locator", seen);
        Note(entries.Any(static entry => entry.Method == 8 && entry.CompressedSize > 0 && entry.UncompressedSize / 100UL >= entry.CompressedSize), "ratio-over-100", seen);
        Note(entries.Any(static entry => entry.LocalHeaderFound && (entry.Flags & 8) == 0 && entry.LocalCompressedSize != entry.CompressedSize), "size-mismatch-local-central", seen);
        Note(entries.Any(static entry => entry.LocalHeaderFound && (entry.Flags & 8) == 0 && entry.LocalCrc != entry.Crc), "crc-mismatch-local-central", seen);
        Note(entries.Any(static entry => entry.LocalHeaderFound && entry.LocalMethod != entry.Method), "method-mismatch-local-central", seen);
        Note(entries.Any(static entry => entry.Method is not (0 or 8)), "unknown-method", seen);
        Note(entries.Any(static entry => (entry.Flags & 1) != 0), "encrypted-flag", seen);
        Note(entries.Any(static entry => (entry.Flags & 8) != 0), "descriptor-flag", seen);
        Note(facts.TotalEntriesField > entries.Count, "end-count-too-high", seen);
        Note(facts.TotalEntriesField < entries.Count, "end-count-too-low", seen);
        Note(entries.Any(static entry => entry.CentralExtra.Length > 0), "extra-field", seen);
        Note(entries.Any(static entry => entry.Name.Length == 0), "empty-name", seen);
        Note(entries.Any(static entry => entry.Name.Length > 200), "very-long-name", seen);
        Note(entries.Count > 3, "added-entry", seen);
        Note(entries.Count is > 0 and < 2, "removed-entry", seen);
        Note(facts.CommentLength > 0, "comment", seen);
    }
    private static void Note(bool condition, string feature, HashSet<string> seen)
    {
        if (condition)
        {
            seen.Add(feature);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_AnyInput_ChangesMostOfTheTime()
    {
        var mutator = new ZipMutator();
        byte[] seed = MixedArchive();

        int changed = Enumerable.Range(0, 300).Count(run => !Mutate(mutator, seed, run).AsSpan().SequenceEqual(seed));

        Assert.IsGreaterThan(270, changed);
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_PayloadThatIsXml_IsChangedByTheXmlMutator()
    {
        var mutator = new ZipMutator(parseablePercent: 100);
        byte[] seed = StoredArchive();
        bool payloadChanged = false;

        for (long run = 0; run < 400 && !payloadChanged; run++)
        {
            byte[] output = Mutate(mutator, seed, run);
            byte[]? content = ZipFacts.ReadEntry(output, "ppt/slides/slide1.xml");
            payloadChanged = content is not null && !content.AsSpan().SequenceEqual(s_slideXml);
        }
        Assert.IsTrue(payloadChanged, "No run changed the content of the slide part.");
    }

    // ------------------------------------------------------------------ input that is not an archive

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_EmptyInput_BuildsAPlausibleArchive()
    {
        var mutator = new ZipMutator(parseablePercent: 100);

        byte[] output = Mutate(mutator, [], seed: 5);

        Assert.IsTrue(ZipFacts.IsReadable(output));
        var facts = ZipFacts.TryRead(output);
        Assert.IsNotNull(facts);
        Assert.IsTrue(facts.Entries.Any(static entry => entry.NameText == "[Content_Types].xml"));
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_BrokenArchive_ChangesAFieldOfAHeaderItContains()
    {
        byte[] archive = StoredArchive();
        byte[] broken = archive[..^3];
        var mutator = new ZipMutator();

        int changed = 0;
        for (long run = 0; run < 100; run++)
        {
            byte[] output = Mutate(mutator, broken, run);
            Assert.HasCount(broken.Length, output, "A field mutation does not change the length.");
            if (!output.AsSpan().SequenceEqual(broken))
            {
                changed++;
            }
        }

        Assert.IsGreaterThan(80, changed);
    }

    [TestMethod]
    public void Mutate_RespectsTheLengthLimit()
    {
        foreach (int limit in new[] { 100, 400, 2_000 })
        {
            foreach (int percent in new[] { 0, 100 })
            {
                var mutator = new ZipMutator(percent);
                for (long run = 0; run < 200; run++)
                {
                    byte[] output = Mutate(mutator, MixedArchive(), run, steps: 2, maxLength: limit);

                    Assert.IsLessThanOrEqualTo(limit, output.Length, $"Limit {limit}, percent {percent}, run {run}.");
                }
            }
        }
    }

    // ------------------------------------------------------------------ the mutator as the engine uses it

    [TestMethod]
    [Requirement("FR-TST-212")]
    [TestCategory(TestCategories.Determinism)]
    public void Mutate_SameGeneratorState_GivesTheSameBytes()
    {
        var mutator = new ZipMutator();
        foreach (byte[] seed in Archives())
        {
            for (long run = 0; run < 40; run++)
            {
                CollectionAssert.AreEqual(Mutate(mutator, seed, run, steps: 3), Mutate(new ZipMutator(), seed, run, steps: 3), $"Run {run}.");
            }
        }
    }

    [TestMethod]
    public void Mutate_DoesNotChangeItsInput()
    {
        byte[] seed = MixedArchive();
        byte[] copy = [.. seed];

        _ = Mutate(new ZipMutator(), seed, 3, steps: 10);

        CollectionAssert.AreEqual(copy, seed);
    }

    [TestMethod]
    public void Mutator_Describes_ItselfToTheEngine()
    {
        var mutator = new ZipMutator();

        Assert.AreEqual(MutatorKind.Structure, mutator.Kind);
        Assert.IsTrue(mutator.AppliesTo(FuzzInputFormat.Zip));
        Assert.IsFalse(mutator.AppliesTo(FuzzInputFormat.Xml));
        Assert.IsFalse(string.IsNullOrWhiteSpace(mutator.Name));
    }

    [TestMethod]
    [Requirement("TR-TST-004")]
    [DataRow("DuplicateNames")]
    [DataRow("OffsetBeyondEnd")]
    [DataRow("RatioBomb")]
    [DataRow("Zip64RecordSize")]
    [DataRow("TraversalName")]
    [DataRow("EntryCountMismatch")]
    public void Engine_WithTheZipMutator_FindsThePlantedZipBug(string name)
    {
        PlantedZipBug bug = Enum.Parse<PlantedZipBug>(name);
        var target = new PlantedZipBugTarget(bug, [StoredArchive(), MixedArchive()]);
        var options = new FuzzCampaignOptions
        {
            Seed = 11,
            MaxInputs = 40_000,
            MaxDuration = Timeout.InfiniteTimeSpan,
            MaxFindings = 1,
            MaxInputLength = 8_192,
            Mutators = [new ZipMutator(), .. ByteMutators.All],
        };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.HasCount(1, result.Findings, $"The planted bug {bug} was not found in {result.Executions} inputs.");
        Assert.AreEqual(FindingKind.UnexpectedException, result.Findings[0].Kind);
        StringAssert.Contains(result.Findings[0].Message, bug.ToString());
        Assert.IsLessThan(20_000L, result.Executions, "The bug should be found well within the budget.");
    }
    [TestMethod]
    [Requirement("TR-TST-004")]
    public void Engine_WithoutTheZipMutator_DoesNotReachTheStructuralBugs()
    {
        // The generic byte mutators alone almost never produce a Zip64 record of the wrong size: the structure-aware mutator is what finds it.
        var target = new PlantedZipBugTarget(PlantedZipBug.Zip64RecordSize, [StoredArchive(), MixedArchive()]);
        var options = new FuzzCampaignOptions { Seed = 11, MaxInputs = 5_000, MaxDuration = Timeout.InfiniteTimeSpan, MaxFindings = 1, MaxInputLength = 8_192, Mutators = [.. ByteMutators.All] };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.IsEmpty(result.Findings);
    }
}
