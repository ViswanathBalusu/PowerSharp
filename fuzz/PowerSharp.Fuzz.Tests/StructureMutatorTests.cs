// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the structure-aware mutators of T36.06.06 (FR-TST-212): the CFB, record, image and font mutators keep what they must (limits,
/// determinism, structure, checksums) and find a planted bug per format (TR-TST-004).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StructureMutatorTests
{
    private const int Rounds = 3_000;

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    // ------------------------------------------------------------------ the mutator set

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void All_ListsOneStructureMutatorPerFormat()
    {
        FuzzInputFormat[] formats = [FuzzInputFormat.Cfb, FuzzInputFormat.BinaryRecords, FuzzInputFormat.Image, FuzzInputFormat.Font, FuzzInputFormat.Metafile];

        Assert.HasCount(formats.Length, StructureMutators.All);
        for (int i = 0; i < formats.Length; i++)
        {
            IMutator mutator = StructureMutators.All[i];
            Assert.AreEqual(MutatorKind.Structure, mutator.Kind);
            foreach (FuzzInputFormat format in Enum.GetValues<FuzzInputFormat>())
            {
                Assert.AreEqual(format == formats[i], mutator.AppliesTo(format), $"{mutator.Name} for {format}.");
            }
        }

        Assert.HasCount(StructureMutators.All.Select(static mutator => mutator.Name).Distinct(StringComparer.Ordinal).Count(), StructureMutators.All);
    }

    [TestMethod]
    public void Constructors_PercentOutOfRange_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RecordMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new RecordMutator(101));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageMutator(101));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontMutator(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontMutator(101));
    }

    // ------------------------------------------------------------------ properties shared by all mutators

    private static IEnumerable<(IMutator Mutator, string Name, byte[] Seed)> Cases()
    {
        yield return (new CfbMutator(), "cfb", StructureSeeds.Cfb());
        yield return (new RecordMutator(), "ppt", StructureSeeds.PptRecords());
        yield return (new RecordMutator(), "emf", StructureSeeds.Emf());
        yield return (new ImageMutator(), "png", StructureSeeds.Png());
        yield return (new ImageMutator(), "jpeg", StructureSeeds.Jpeg());
        yield return (new ImageMutator(), "gif", StructureSeeds.Gif());
        yield return (new ImageMutator(), "tiff", StructureSeeds.Tiff());
        yield return (new ImageMutator(), "bmp", StructureSeeds.Bmp());
        yield return (new MetafileMutator(), "metafile-emf", StructureSeeds.Emf());
        yield return (new FontMutator(), "font", StructureSeeds.Font());
        yield return (new FontMutator(), "ttc", StructureSeeds.FontCollection());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [TestCategory(TestCategories.Determinism)]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Mutate_ValidSeed_RespectsTheLimitKeepsTheInputAndIsDeterministic()
    {
        foreach ((IMutator mutator, string name, byte[] seed) in Cases())
        {
            foreach (int maxLength in new[] { 1 << 16, 300 })
            {
                List<byte[]> first = Mutations(mutator, seed, 11, Rounds, maxLength, chain: true);
                List<byte[]> second = Mutations(mutator, seed, 11, Rounds, maxLength, chain: true);

                for (int i = 0; i < first.Count; i++)
                {
                    Assert.IsLessThanOrEqualTo(maxLength, first[i].Length, $"{name}: output {i} is longer than the limit.");
                    CollectionAssert.AreEqual(first[i], second[i], $"{name}: output {i} differs between two runs with the same seed.");
                }

                int changed = first.Count(output => !output.AsSpan().SequenceEqual(seed));
                Assert.IsGreaterThan(Rounds * 8 / 10, changed, $"{name}: only {changed} of {Rounds} outputs differ from the seed.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_OtherSeed_ProducesOtherOutputs()
    {
        foreach ((IMutator mutator, string name, byte[] seed) in Cases())
        {
            List<byte[]> first = Mutations(mutator, seed, 1, 200, 1 << 16, chain: false);
            List<byte[]> second = Mutations(mutator, seed, 2, 200, 1 << 16, chain: false);

            Assert.IsFalse(first.Zip(second).All(static pair => pair.First.AsSpan().SequenceEqual(pair.Second)), $"{name}: two seeds gave the same 200 outputs.");
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Mutate_DamagedAndTruncatedInput_NeverThrows()
    {
        var random = new FuzzRandom(5);
        foreach ((IMutator mutator, string name, byte[] seed) in Cases())
        {
            var context = new MutationContext(new FuzzRandom(3), 1 << 14, []);

            // Every prefix of the seed (short ones one by one), then bit-flipped seeds and random bytes.
            for (int length = 0; length <= seed.Length; length += length < 700 ? 1 : 29)
            {
                for (int repeat = 0; repeat < 4; repeat++)
                {
                    byte[] output = mutator.Mutate(seed.AsSpan(0, length), context);
                    Assert.IsLessThanOrEqualTo(context.MaxLength, output.Length, $"{name}: prefix {length}.");
                }
            }

            for (int i = 0; i < 600; i++)
            {
                byte[] damaged = (byte[])seed.Clone();
                for (int flips = 1 + random.Next(6); flips > 0; flips--)
                {
                    damaged[random.Next(damaged.Length)] ^= (byte)(1 << random.Next(8));
                }

                byte[] output = mutator.Mutate(damaged, context);
                Assert.IsLessThanOrEqualTo(context.MaxLength, output.Length, $"{name}: damaged seed {i}.");
            }

            for (int i = 0; i < 300; i++)
            {
                byte[] noise = new byte[random.Next(2_000)];
                random.NextBytes(noise);
                _ = mutator.Mutate(noise, context);
            }

            Assert.IsGreaterThan(0, mutator.Mutate([], context).Length, $"{name}: an empty input stays empty.");
        }
    }

    // ------------------------------------------------------------------ CFB

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Cfb_Mutations_ReachFatDifatDirectoryAndShiftFields()
    {
        CfbLayout layout = StructureSeeds.CfbLayout();
        byte[] seed = layout.ToArray();
        int fat = (int)layout.SectorOffset(layout.FatSectors[0]);
        int directory = (int)layout.SectorOffset(layout.DirectorySectors[0]);
        HashSet<string> reached = [];

        foreach (byte[] output in Mutations(new CfbMutator(), seed, 21, 6_000, 1 << 16, chain: false))
        {
            if (output.Length != seed.Length)
            {
                continue;
            }

            List<int> diffs = [.. Enumerable.Range(0, seed.Length).Where(i => seed[i] != output[i])];
            if (diffs.Count == 0)
            {
                continue;
            }

            if (diffs.All(i => i is >= 0x1A and < 0x22) && diffs.Any(i => i is 0x1E or 0x1F))
            {
                reached.Add("sector-shift");
            }

            if (diffs.All(i => i >= fat && i < fat + 512))
            {
                reached.Add("fat");
            }

            if (diffs.All(i => i is >= 0x4C and < 0x200))
            {
                reached.Add("difat-slot");
            }

            int entry = diffs.Count > 0 && diffs[0] >= directory && diffs[0] < directory + 512 ? (diffs[0] - directory) % 128 : -1;
            if (entry >= 0 && diffs.All(i => i >= directory && i < directory + 512 && (i - directory) % 128 is >= 0x44 and < 0x50))
            {
                reached.Add("directory-link");
            }

            if (entry >= 0 && diffs.All(i => i >= directory && i < directory + 512 && (i - directory) % 128 is >= 0x74 and < 0x80))
            {
                reached.Add("directory-size");
            }

            if (entry >= 0 && diffs.All(i => i >= directory && i < directory + 512 && (i - directory) % 128 < 0x42))
            {
                reached.Add("directory-name");
            }
        }

        CollectionAssert.AreEquivalent(
            new[] { "sector-shift", "fat", "difat-slot", "directory-link", "directory-size", "directory-name" },
            reached.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Cfb_Mutations_AppendADifatSectorToAFileWithout()
    {
        byte[] seed = StructureSeeds.Cfb();
        bool appended = false;

        foreach (byte[] output in Mutations(new CfbMutator(), seed, 4, 3_000, 1 << 16, chain: false))
        {
            if (output.Length == seed.Length + 512 && BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(0x44)) == (uint)((seed.Length / 512) - 1) && BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(0x48)) == 1)
            {
                appended = true;
                break;
            }
        }

        Assert.IsTrue(appended, "No mutation appended a DIFAT sector.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Cfb_Mutations_KeepTheSignatureOfAValidFile()
    {
        byte[] seed = StructureSeeds.Cfb();

        foreach (byte[] output in Mutations(new CfbMutator(), seed, 8, 2_000, 1 << 16, chain: false))
        {
            Assert.IsTrue(output.AsSpan(0, 8).SequenceEqual(seed.AsSpan(0, 8)), "The signature changed.");
        }
    }

    // ------------------------------------------------------------------ records

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Records_StructuralMutations_KeepTheLengthsOfTheEnclosingRecords()
    {
        byte[] seed = StructureSeeds.PptRecords();

        int consistent = CountResized(new RecordMutator(0), seed, PptWellFormed);
        int inconsistent = CountResized(new RecordMutator(100), seed, PptWellFormed);

        Assert.IsGreaterThan(Rounds / 10, consistent, "Too few resized outputs keep a well-formed tree.");
        Assert.IsGreaterThan(inconsistent * 2, consistent, $"The lengths are fixed in {consistent} outputs and left alone in {inconsistent}.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Records_StructuralMutationsOfAnEmf_KeepSizesAndHeaderCounts()
    {
        byte[] seed = StructureSeeds.Emf();

        int consistent = CountResized(new RecordMutator(0), seed, EmfWellFormed);
        int inconsistent = CountResized(new RecordMutator(100), seed, EmfWellFormed);

        Assert.IsGreaterThan(Rounds / 10, consistent, "Too few resized outputs keep a well-formed metafile.");
        Assert.IsGreaterThan(inconsistent * 2, consistent, $"The header is fixed in {consistent} outputs and left alone in {inconsistent}.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Records_Mutations_ReachHeaderFieldsAndDeepNesting()
    {
        byte[] seed = StructureSeeds.PptRecords();
        bool version = false;
        bool instance = false;
        bool type = false;
        bool length = false;
        bool deep = false;

        foreach (byte[] output in Mutations(new RecordMutator(), seed, 17, 6_000, 1 << 16, chain: false))
        {
            if (output.Length == seed.Length)
            {
                List<int> diffs = [.. Enumerable.Range(0, seed.Length).Where(i => seed[i] != output[i])];
                version |= diffs.Count == 1 && diffs[0] == 0;
                instance |= diffs.Count >= 1 && diffs.All(i => i == 1 || (i == 0 && ((seed[0] ^ output[0]) & 0xF0) != 0));
                type |= diffs.Count >= 1 && diffs.All(i => i is 2 or 3);
                length |= diffs.Count >= 1 && diffs.All(i => i is 4 or 5 or 6 or 7);
            }

            deep |= MaxDepth(output) >= 100;
        }

        Assert.IsTrue(version, "No mutation changed only recVer.");
        Assert.IsTrue(instance, "No mutation changed only recInstance.");
        Assert.IsTrue(type, "No mutation changed only recType.");
        Assert.IsTrue(length, "No mutation changed only recLen.");
        Assert.IsTrue(deep, "No mutation nested records 100 levels deep.");
    }

    // ------------------------------------------------------------------ images

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Png_WithoutStaleChecksums_EveryWellFramedOutputHasValidCrcs()
    {
        byte[] seed = StructureSeeds.Png();
        int wellFramed = 0;

        foreach (byte[] output in Mutations(new ImageMutator(0), seed, 31, 5_000, 1 << 16, chain: true))
        {
            if (PngFraming(output, out bool crcsValid))
            {
                wellFramed++;
                Assert.IsTrue(crcsValid, "A PNG with intact chunk framing has a wrong CRC. " + Convert.ToHexString(output));
            }
        }

        Assert.IsGreaterThan(1_000, wellFramed, "Too few outputs keep the chunk framing.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Png_WithOnlyStaleChecksums_LeavesWrongCrcsInPlace()
    {
        byte[] seed = StructureSeeds.Png();
        int stale = 0;

        foreach (byte[] output in Mutations(new ImageMutator(100), seed, 31, 3_000, 1 << 16, chain: false))
        {
            if (PngFraming(output, out bool crcsValid) && !crcsValid)
            {
                stale++;
            }
        }

        Assert.IsGreaterThan(100, stale, "Too few outputs keep the framing and the wrong CRC.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Png_Mutations_ReachTheHeaderChunkWithValidCrc()
    {
        byte[] seed = StructureSeeds.Png();
        bool hugeWidth = false;
        bool badColorType = false;

        foreach (byte[] output in Mutations(new ImageMutator(0), seed, 6, 5_000, 1 << 16, chain: false))
        {
            if (PngFraming(output, out bool crcsValid) && crcsValid && output.Length >= 33)
            {
                hugeWidth |= BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(16)) >= 0x7FFFFFFF;
                badColorType |= output[25] is 1 or 5 or 7 or > 7;
            }
        }

        Assert.IsTrue(hugeWidth, "No output has a huge width with valid CRCs.");
        Assert.IsTrue(badColorType, "No output has an invalid color type with valid CRCs.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Jpeg_Mutations_ChangeMarkersLengthsAndScanData()
    {
        byte[] seed = StructureSeeds.Jpeg();
        int keepsStart = 0;
        bool longLength = false;
        bool restart = false;
        bool unknownMarker = false;
        bool cutScan = false;

        foreach (byte[] output in Mutations(new ImageMutator(), seed, 12, 6_000, 1 << 16, chain: false))
        {
            if (output.Length >= 2 && output[0] == 0xFF && output[1] == 0xD8)
            {
                keepsStart++;
            }

            if (output.Length == seed.Length)
            {
                // The APP0 segment at offset 2 claims more than the file holds.
                longLength |= BinaryPrimitives.ReadUInt16BigEndian(output.AsSpan(4)) > seed.Length - 4;
                unknownMarker |= output[3] != 0xE0 && output[2] == 0xFF;
            }

            restart |= output.Length > seed.Length && output.AsSpan().IndexOf(new byte[] { 0xFF, 0xD3 }) >= 0;
            cutScan |= output.Length < seed.Length && output.AsSpan().IndexOf(new byte[] { 0xFF, 0xDA }) >= 0 && output.AsSpan().IndexOf(new byte[] { 0xFF, 0xD9 }) < 0;
        }

        Assert.IsGreaterThan(Rounds, keepsStart, "Most outputs keep the start of image marker.");
        Assert.IsTrue(longLength, "No segment length ran past the end of the file.");
        Assert.IsTrue(unknownMarker, "No marker changed.");
        Assert.IsTrue(restart, "No restart marker joined the scan.");
        Assert.IsTrue(cutScan, "No scan lost its end.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Gif_Mutations_RepeatBlocksAndChangeCodeSizes()
    {
        byte[] seed = StructureSeeds.Gif();
        int imageOffset = Array.IndexOf(seed, (byte)0x2C);
        bool manyFrames = false;
        bool codeSize = false;

        foreach (byte[] output in Mutations(new ImageMutator(), seed, 14, 6_000, 1 << 16, chain: true))
        {
            manyFrames |= output.AsSpan().Count((byte)0x2C) >= 20;
            codeSize |= output.Length == seed.Length && output[imageOffset + 10] is 12 or 13 or 255;
        }

        Assert.IsTrue(manyFrames, "No output repeats the image block.");
        Assert.IsTrue(codeSize, "No output changes the LZW minimum code size to a large value.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Tiff_Mutations_ChangeByteOrderEntriesAndDirectoryLinks()
    {
        byte[] seed = StructureSeeds.Tiff();
        bool byteOrder = false;
        bool cycle = false;
        bool count = false;
        bool entryType = false;

        foreach (byte[] output in Mutations(new ImageMutator(), seed, 19, 6_000, 1 << 16, chain: false))
        {
            byteOrder |= output.Length >= 2 && output[0] == 'M' && output[1] == 'M';
            if (output.Length == seed.Length)
            {
                cycle |= BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(94)) is 8 or 10;
                count |= BinaryPrimitives.ReadUInt16LittleEndian(output.AsSpan(8)) != 7;
                entryType |= BinaryPrimitives.ReadUInt16LittleEndian(output.AsSpan(12)) is 0 or > 12;
            }
        }

        Assert.IsTrue(byteOrder, "The byte order never changed.");
        Assert.IsTrue(cycle, "No next-directory link pointed back into the file.");
        Assert.IsTrue(count, "The entry count never changed.");
        Assert.IsTrue(entryType, "No entry got an invalid field type.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Bmp_Mutations_ChangeHeaderFieldsAndSize()
    {
        byte[] seed = StructureSeeds.Bmp();
        bool zeroBits = false;
        bool shortFile = false;
        bool longFile = false;
        bool hugeWidth = false;

        foreach (byte[] output in Mutations(new ImageMutator(), seed, 23, 6_000, 1 << 16, chain: false))
        {
            shortFile |= output.Length < seed.Length;
            longFile |= output.Length > seed.Length;
            if (output.Length >= 30)
            {
                zeroBits |= BinaryPrimitives.ReadUInt16LittleEndian(output.AsSpan(28)) == 0;
                hugeWidth |= BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(18)) >= 0x7FFFFFFF;
            }
        }

        Assert.IsTrue(zeroBits && shortFile && longFile && hugeWidth, $"zero bits {zeroBits}, short {shortFile}, long {longFile}, huge width {hugeWidth}.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Image_EmptyOrUnknownInput_BecomesAnImage()
    {
        var mutator = new ImageMutator();
        var context = new MutationContext(new FuzzRandom(2), 1 << 16, []);
        HashSet<string> formats = [];

        for (int i = 0; i < 200; i++)
        {
            byte[] output = mutator.Mutate([], context);
            formats.Add(output.AsSpan().StartsWith(s_pngSignature) ? "png" : output[0] == 0xFF ? "jpeg" : output[0] == 'G' ? "gif" : output[0] == 'I' ? "tiff" : output[0] == 'B' ? "bmp" : "other");
        }

        CollectionAssert.AreEquivalent(new[] { "png", "jpeg", "gif", "tiff", "bmp" }, formats.ToArray());
    }

    // ------------------------------------------------------------------ fonts

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Font_WithoutStaleChecksums_EveryCleanOutputHasValidChecksums()
    {
        byte[] seed = StructureSeeds.Font();
        int clean = 0;

        foreach (byte[] output in Mutations(new FontMutator(0), seed, 41, 5_000, 1 << 16, chain: true))
        {
            if (FontDirectory(output, out bool checksumsValid))
            {
                clean++;
                Assert.IsTrue(checksumsValid, "A font with a clean table directory has a wrong checksum.");
            }
        }

        Assert.IsGreaterThan(500, clean, "Too few outputs keep a clean table directory.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Font_WithOnlyStaleChecksums_LeavesWrongChecksumsInPlace()
    {
        byte[] seed = StructureSeeds.Font();
        int stale = 0;

        foreach (byte[] output in Mutations(new FontMutator(100), seed, 41, 3_000, 1 << 16, chain: false))
        {
            if (FontDirectory(output, out bool checksumsValid) && !checksumsValid)
            {
                stale++;
            }
        }

        Assert.IsGreaterThan(100, stale, "Too few outputs keep the directory and a wrong checksum.");
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    public void Font_Mutations_ReachDirectoryRecordsAndCollectionHeader()
    {
        byte[] font = StructureSeeds.Font();
        bool tableCount = false;
        bool unsorted = false;
        bool duplicate = false;
        bool offset = false;

        foreach (byte[] output in Mutations(new FontMutator(), font, 9, 6_000, 1 << 16, chain: false))
        {
            tableCount |= output.Length >= 6 && BinaryPrimitives.ReadUInt16BigEndian(output.AsSpan(4)) is 0 or > 4;
            if (output.Length >= 12 + 48)
            {
                uint first = BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(12));
                uint second = BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(28));
                uint third = BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(44));
                unsorted |= first > second || second > third;
                duplicate |= first == second || second == third;
                offset |= BinaryPrimitives.ReadUInt32BigEndian(output.AsSpan(20)) is 0 or > 1_000_000;
            }
        }

        Assert.IsTrue(tableCount && unsorted && duplicate && offset, $"table count {tableCount}, unsorted {unsorted}, duplicate {duplicate}, offset {offset}.");

        byte[] collection = StructureSeeds.FontCollection();
        bool collectionHeader = Mutations(new FontMutator(), collection, 9, 3_000, 1 << 16, chain: false)
            .Any(output => output.Length >= 20 && !output.AsSpan(4, 16).SequenceEqual(collection.AsSpan(4, 16)));
        Assert.IsTrue(collectionHeader, "The collection header never changed.");
    }

    // ------------------------------------------------------------------ planted bugs (TR-TST-004)

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void PlantedTargets_Seeds_RunClean()
    {
        IFuzzTarget[] targets =
        [
            new PlantedCfbTarget(), new PlantedRecordTarget(), new PlantedPngTarget(), new PlantedJpegTarget(), new PlantedGifTarget(),
            new PlantedTiffTarget(), new PlantedBmpTarget(), new PlantedFontTarget(),
        ];

        foreach (IFuzzTarget target in targets)
        {
            FuzzExecution execution = Engine.RunInput(target, target.Seeds[0].Span);

            Assert.IsNull(execution.Verdict.Primary, $"{target.Name}: the seed is a finding.");
            Assert.AreEqual("ok", execution.Result.Outcome, $"{target.Name}: the seed is rejected.");
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Cfb_PlantedBug_IsFound()
    {
        AssertFound(new PlantedCfbTarget(), new CfbMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Records_PlantedBug_IsFound()
    {
        AssertFound(new PlantedRecordTarget(), new RecordMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Png_PlantedBug_BehindTheCrcCheck_IsFound()
    {
        AssertFound(new PlantedPngTarget(), new ImageMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Jpeg_PlantedBug_IsFound()
    {
        AssertFound(new PlantedJpegTarget(), new ImageMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Gif_PlantedBug_IsFound()
    {
        AssertFound(new PlantedGifTarget(), new ImageMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Tiff_PlantedBug_IsFound()
    {
        AssertFound(new PlantedTiffTarget(), new ImageMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Bmp_PlantedBug_IsFound()
    {
        AssertFound(new PlantedBmpTarget(), new ImageMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Font_PlantedBug_BehindTheChecksums_IsFound()
    {
        AssertFound(new PlantedFontTarget(), new FontMutator());
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Font_PlantedBug_IsNotFoundWithoutChecksumRepair()
    {
        // The bug needs a changed head table and right checksums; a mutator that never repairs them cannot reach it.
        for (long seed = 1; seed <= 3; seed++)
        {
            FuzzCampaignResult result = Campaign(new PlantedFontTarget(), new FontMutator(100), seed, 10_000);

            Assert.IsEmpty(result.Findings, $"Seed {seed}.");
            Assert.AreEqual(CampaignStopReason.InputLimit, result.StopReason);
        }
    }

    [TestMethod]
    [Requirement("FR-TST-212")]
    [Requirement("TR-TST-004")]
    public void Campaign_WithTheStructureMutators_FindsAPlantedBugInEveryFormat()
    {
        // The default list of a campaign is BaselineMutators.All; a campaign with StructureMutators.All and the byte mutators finds them too.
        IReadOnlyList<IMutator> mutators = [.. StructureMutators.All, .. BaselineMutators.All];
        IFuzzTarget[] targets = [new PlantedCfbTarget(), new PlantedRecordTarget(), new PlantedFontTarget()];

        foreach (IFuzzTarget target in targets)
        {
            (_, FuzzCampaignResult result) = FindWithSomeSeed(target, mutators, 40_000);

            Assert.HasCount(1, result.Findings, $"{target.Name} was not found.");
        }
    }
    // ------------------------------------------------------------------ helpers

    private static FuzzCampaignResult Campaign(IFuzzTarget target, IMutator mutator, long seed, int inputs)
    {
        var options = new FuzzCampaignOptions
        {
            Seed = seed,
            MaxInputs = inputs,
            MaxDuration = Timeout.InfiniteTimeSpan,
            MaxInputLength = 16_384,
            MaxFindings = 1,
            Mutators = [mutator],
        };
        return new Engine().Run(target, options);
    }

    /// <summary>Runs campaigns with seeds 1 to 4 (a campaign is deterministic, but a corpus can drift away from the seed input) until one finds a bug.</summary>
    private static (long Seed, FuzzCampaignResult Result) FindWithSomeSeed(IFuzzTarget target, IReadOnlyList<IMutator> mutators, int inputs)
    {
        FuzzCampaignResult? last = null;
        for (long seed = 1; seed <= 4; seed++)
        {
            var options = new FuzzCampaignOptions
            {
                Seed = seed,
                MaxInputs = inputs,
                MaxDuration = Timeout.InfiniteTimeSpan,
                MaxInputLength = 16_384,
                MaxFindings = 1,
                Mutators = mutators,
            };
            last = new Engine().Run(target, options);
            if (last.Findings.Count > 0)
            {
                return (seed, last);
            }
        }

        return (4, last!);
    }

    private static void AssertFound(IFuzzTarget target, IMutator mutator)
    {
        (long seed, FuzzCampaignResult first) = FindWithSomeSeed(target, [mutator], 40_000);

        Assert.HasCount(1, first.Findings, $"{target.Name}: the planted bug was not found in {first.Executions} inputs.");
        Assert.AreEqual(FindingKind.UnexpectedException, first.Findings[0].Kind);
        Assert.AreEqual(target.Name, first.Findings[0].Target);
        Assert.AreEqual(seed, first.Findings[0].Seed);

        // The same seed gives the same input.
        FuzzCampaignResult again = Campaign(target, mutator, seed, 40_000);
        Assert.HasCount(1, again.Findings);
        CollectionAssert.AreEqual(first.Findings[0].Input.ToArray(), again.Findings[0].Input.ToArray(), $"{target.Name}: the same seed found another input.");
    }
    private static List<byte[]> Mutations(IMutator mutator, byte[] seed, long randomSeed, int count, int maxLength, bool chain)
    {
        var context = new MutationContext(new FuzzRandom(randomSeed), maxLength, []);
        var chooser = new FuzzRandom(randomSeed + 1000);
        List<byte[]> outputs = [];
        byte[] current = seed;
        for (int i = 0; i < count; i++)
        {
            byte[] before = (byte[])current.Clone();
            byte[] next = mutator.Mutate(current, context);
            Assert.IsTrue(before.AsSpan().SequenceEqual(current), "The mutator changed its input.");
            outputs.Add(next);
            current = chain && chooser.OneIn(3) && next.Length > 0 ? next : seed;
        }

        return outputs;
    }

    /// <summary>Counts the single-step outputs that differ in length from the seed and that pass a well-formedness check.</summary>
    private static int CountResized(IMutator mutator, byte[] seed, Func<byte[], bool> wellFormed)
    {
        int count = 0;
        foreach (byte[] output in Mutations(mutator, seed, 13, Rounds, 1 << 16, chain: false))
        {
            if (output.Length != seed.Length && wellFormed(output))
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Whether a stream is a sequence of PowerPoint records whose containers hold exactly their children.</summary>
    private static bool PptWellFormed(byte[] data)
    {
        return data.Length >= 8 && PptWellFormed(data, 0, data.Length);
    }

    private static bool PptWellFormed(byte[] data, int start, int end)
    {
        int position = start;
        while (position < end)
        {
            if (position + 8 > end)
            {
                return false;
            }

            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
            if (length > (uint)(end - position - 8))
            {
                return false;
            }

            if ((data[position] & 0xF) == 0xF && !PptWellFormed(data, position + 8, position + 8 + (int)length))
            {
                return false;
            }

            position += 8 + (int)length;
        }

        return true;
    }

    private static int MaxDepth(byte[] data)
    {
        int depth = 0;
        int position = 0;
        while (position + 8 <= data.Length && (data[position] & 0xF) == 0xF && depth < 10_000)
        {
            depth++;
            position += 8;
        }

        return depth;
    }

    /// <summary>Whether a stream is an EMF whose record sizes tile it exactly and whose header counts match.</summary>
    private static bool EmfWellFormed(byte[] data)
    {
        if (data.Length < 88 || BinaryPrimitives.ReadUInt32LittleEndian(data) != 1)
        {
            return false;
        }

        int position = 0;
        int records = 0;
        while (position < data.Length)
        {
            if (position + 8 > data.Length)
            {
                return false;
            }

            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 4));
            if (size < 8 || size % 4 != 0 || size > data.Length - position)
            {
                return false;
            }

            position += (int)size;
            records++;
        }

        return BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(48)) == data.Length && BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(52)) == records;
    }

    /// <summary>Whether the chunks of a PNG file tile it exactly; <paramref name="crcsValid"/> tells whether every CRC is right.</summary>
    private static bool PngFraming(byte[] data, out bool crcsValid)
    {
        crcsValid = true;
        if (data.Length < 20 || !data.AsSpan(0, 8).SequenceEqual(s_pngSignature))
        {
            return false;
        }

        int position = 8;
        while (position < data.Length)
        {
            if (position + 12 > data.Length)
            {
                return false;
            }

            uint length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position));
            if (length > (uint)(data.Length - position - 12))
            {
                return false;
            }

            uint crc = StructureSeeds.Crc32(data.AsSpan(position + 4, 4 + (int)length));
            if (crc != BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position + 8 + (int)length)))
            {
                crcsValid = false;
            }

            position += 12 + (int)length;
        }

        return true;
    }

    /// <summary>
    /// Whether a font has a clean table directory (the tables lie after the directory, inside the file, apart from each other, with at most
    /// one <c>head</c>); <paramref name="checksumsValid"/> tells whether the table checksums and the checksum adjustment are right.
    /// </summary>
    private static bool FontDirectory(byte[] data, out bool checksumsValid)
    {
        checksumsValid = false;
        if (data.Length < 12 || BinaryPrimitives.ReadUInt32BigEndian(data) != 0x00010000)
        {
            return false;
        }

        int tables = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(4));
        if (tables == 0 || 12 + (16 * tables) > data.Length)
        {
            return false;
        }

        List<(long Offset, long End)> ranges = [];
        int heads = 0;
        bool adjustable = false;
        bool valid = true;
        for (int i = 0; i < tables; i++)
        {
            int record = 12 + (16 * i);
            long offset = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(record + 8));
            long length = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(record + 12));
            if (offset < 12 + (16L * tables) || offset + length > data.Length)
            {
                return false;
            }

            byte[] body = data.AsSpan((int)offset, (int)length).ToArray();
            if (data.AsSpan(record, 4).SequenceEqual("head"u8))
            {
                heads++;
                if (body.Length >= 12)
                {
                    // The adjustment only works on a word boundary of the file.
                    adjustable = offset % 4 == 0;
                    body.AsSpan(8, 4).Clear();
                }
            }

            valid &= StructureSeeds.WordSum(body) == BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(record + 4));
            if (length > 0)
            {
                ranges.Add((offset, offset + length));
            }
        }

        ranges.Sort();
        for (int i = 1; i < ranges.Count; i++)
        {
            if (ranges[i].Offset < ranges[i - 1].End)
            {
                return false;
            }
        }

        if (heads > 1)
        {
            return false;
        }

        if (heads == 1 && adjustable)
        {
            valid &= StructureSeeds.WordSum(data) == 0xB1B0AFBA;
        }

        checksumsValid = valid;
        return true;
    }
}
