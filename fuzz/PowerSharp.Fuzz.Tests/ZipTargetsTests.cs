// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Targets;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the ZIP fuzz targets (T06.13.01, TR-PKG-005, TR-PKG-016): the pre-scan, the reading of the entries and the recovery of a damaged archive.
/// The seeds are compared with what their construction promises, the bombs are shown to end as limits and not as allocations, and every target is
/// run for a short seeded campaign (the fuzz smoke job runs them for a million inputs).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-005")]
[Requirement("TR-PKG-016")]
public sealed class ZipTargetsTests
{
    private static readonly string[] s_names = ["zip-entries", "zip-prescan", "zip-recovery"];

    // The indexes of the seeds, in the order that ZipFuzz.CreateSeeds adds them.
    private const int StoredPackage = 0;
    private const int DeflatePackage = 1;
    private const int DescriptorPackage = 2;
    private const int Zip64Package = 3;
    private const int EmptyArchive = 4;
    private const int RatioBomb = 7;
    private const int ClassicCountBomb = 9;
    private const int Zip64CountBomb = 10;
    private const int NoDirectory = 12;

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(IFuzzTarget target, ReadOnlySpan<byte> input)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return target.Run(input, scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheZipTargets()
    {
        string[] registered = [.. TargetRegistry.CreateDefault().Targets.Select(static t => t.Name).Where(static n => s_names.Contains(n))];

        CollectionAssert.AreEqual(s_names, registered);
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.AreEqual(FuzzInputFormat.Zip, target.InputFormat, name);
            Assert.IsTrue(target.CheckDeterminism, name);
            Assert.IsNotEmpty(target.Dictionary, name);
            Assert.IsNotEmpty(target.Seeds, name);
        }
    }

    [TestMethod]
    [DataRow("zip-prescan")]
    [DataRow("zip-entries")]
    [DataRow("zip-recovery")]
    public void Seeds_AreSmall_AndPassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[21], new byte[22], new byte[4096]];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            Assert.IsLessThanOrEqualTo(4096, input.Length);
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{name}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [DataRow(StoredPackage, 3, 3)]
    [DataRow(DeflatePackage, 3, 3)]
    [DataRow(DescriptorPackage, 2, 1)]
    [DataRow(Zip64Package, 2, 2)]
    [DataRow(EmptyArchive, 0, 0)]
    public void ConformingSeeds_AreReadWithTheirEntries(int seed, int entries, int scanned)
    {
        // The entry counts are those that the seed builders write; the independent reader of the tests agrees with them. A scan of the local headers
        // (zip-recovery, which scans always) finds one entry less in the seed with a data descriptor: a stored entry that ends in a descriptor has no
        // size in its local header, so nothing tells a scan where its data ends and the last entry cannot be delimited.
        byte[] data = Target("zip-entries").Seeds[seed].ToArray();
        var facts = ZipFacts.TryRead(data);
        Assert.IsNotNull(facts);
        Assert.HasCount(entries, facts.Entries);

        foreach (string name in new[] { "zip-prescan", "zip-entries" })
        {
            FuzzRunResult result = Run(Target(name), data);

            Assert.AreEqual(entries, result.Elements, name);
            Assert.AreEqual(TextInput.Ok, result.Outcome, name);
        }

        FuzzRunResult recovery = Run(Target("zip-recovery"), data);
        Assert.AreEqual(scanned, recovery.Elements);
        Assert.AreEqual(scanned == 0 ? TextInput.Ok : ZipFuzz.Recovered, recovery.Outcome);
    }

    [TestMethod]
    public void AnEntryWithALocalHeaderOffsetBeyondTheSource_IsListedUnreadable_AndItsExtraFieldLengthIsZero()
    {
        // The offset 0xFFFFFFF0 in the central directory entry of the first entry lies beyond the 2 GiB that a MemoryStream accepts as a position; the target
        // asks for the local extra field length of every entry, and the answer for an entry whose header cannot be read is 0.
        byte[] data = Target("zip-entries").Seeds[StoredPackage].ToArray();
        int central = data.AsSpan().IndexOf("PK\u0001\u0002"u8);
        Assert.IsGreaterThan(0, central);
        data[central + 42] = 0xF0;
        data[central + 43] = 0xFF;
        data[central + 44] = 0xFF;
        data[central + 45] = 0xFF;

        FuzzRunResult result = Run(Target("zip-entries"), data);

        Assert.AreEqual(3, result.Elements);
        Assert.AreNotEqual(ZipFuzz.EntryError, result.Outcome);
    }

    [TestMethod]
    public void DamagedSeeds_NeedTheRecovery()
    {
        // The seed without a central directory and without an end record has three entries in front of nobody.
        ReadOnlyMemory<byte> data = Target("zip-entries").Seeds[NoDirectory];

        FuzzExecution plain = Engine.RunInput(Target("zip-prescan"), data.Span);
        FuzzRunResult recovered = Run(Target("zip-recovery"), data.Span);

        Assert.AreEqual(RunOutcome.AcceptedFailure, plain.Verdict.Outcome);
        Assert.AreEqual(ZipFuzz.Recovered, recovered.Outcome);
        Assert.AreEqual(3, recovered.Elements);
    }

    [TestMethod]
    [DataRow(ClassicCountBomb)]
    [DataRow(Zip64CountBomb)]
    public void CountBombs_AreNotAllocatedForTheirPromisedEntries(int seed)
    {
        // The end record promises 65,535 entries and the Zip64 record 2^40; the directory holds two.
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            long before = GC.GetAllocatedBytesForCurrentThread();

            FuzzExecution execution = Engine.RunInput(target, target.Seeds[seed].Span);

            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.IsNull(execution.Verdict.Primary, name);
            Assert.IsLessThan(8L * 1024 * 1024, allocated, $"{name} allocated {allocated} bytes.");
            if (execution.Verdict.Outcome == RunOutcome.Clean)
            {
                Assert.IsLessThanOrEqualTo(2, execution.Result.Elements, name);
            }
        }
    }

    [TestMethod]
    public void RatioBomb_WithinTheGraceIsRead_AndBeyondItIsRefused()
    {
        // Untrusted limits: a ratio of 100 once an entry has produced 1 MiB. The seed inflates to 1 + 258 * 2,000 = 516,001 bytes (read in full);
        // 20,000 matches inflate to 5,160,001 bytes from a payload of about 5 KiB, a ratio far above 100 (the entry ends with PS0511).
        IFuzzTarget target = Target("zip-entries");

        FuzzRunResult small = Run(target, target.Seeds[RatioBomb].Span);
        byte[] large = ZipFuzz.RatioBombArchive(20_000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        FuzzRunResult refused = Run(target, large);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(TextInput.Ok, small.Outcome);
        Assert.AreEqual(2, small.Elements);
        Assert.AreEqual(ZipFuzz.EntryError, refused.Outcome);
        Assert.IsLessThan(16L * 1024 * 1024, allocated, $"Reading the bomb allocated {allocated} bytes.");
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("zip-prescan")]
    [DataRow("zip-entries")]
    [DataRow("zip-recovery")]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261217, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{name} found no new behaviour in 1,500 inputs.");
    }

    [TestMethod]
    public void ItemNameRule_IsTheRuleOfFrPkg035()
    {
        Assert.IsTrue(ZipFuzz.IsItemName("ppt/slides/slide1.xml"));
        Assert.IsTrue(ZipFuzz.IsItemName("[Content_Types].xml"));
        foreach (string bad in new[] { string.Empty, "a//b", "a/./b", "a/../b", "/a", "a/", "C:x", "a\\b", "a\0b", "a\u0085b" })
        {
            Assert.IsFalse(ZipFuzz.IsItemName(bad), bad.Replace("\0", "\\0", StringComparison.Ordinal));
        }

        Assert.AreEqual("abc.xml", ZipFuzz.AsciiLower("AbC.XmL"));
        Assert.AreEqual("\u00C9a", ZipFuzz.AsciiLower("\u00C9A"), "Only the ASCII letters are folded.");
    }
}
