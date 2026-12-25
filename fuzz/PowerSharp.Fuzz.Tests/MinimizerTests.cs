// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Fuzz.Workers;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the minimizer of T36.06.07 (FR-TST-214, TR-TST-004): each planted bug is reduced to the planted structure, with the same
/// stack signature, deterministically and within the execution budget.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MinimizerTests
{
    private static readonly DateTimeOffset s_seen = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private static readonly byte[] s_xml = Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"urn:p\"><p:cSld/></p:sld>");

    private static Finding FindingOf(IFuzzTarget target, byte[] input)
    {
        FuzzExecution execution = Engine.RunInput(target, input);
        Assert.IsNotNull(execution.Verdict.Primary, "The input must fail for the test to make sense.");
        return Finding.Create(target.Name, execution.Verdict.Primary, input, 1, Engine.EngineName, Engine.EngineVersion, s_seen);
    }

    private static MinimizationResult Minimize(IFuzzTarget target, byte[] input, out Finding finding, int budget = 3000)
    {
        finding = FindingOf(target, input);
        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { MaxExecutions = budget });
        Assert.IsTrue(result.Reproduced);
        AssertSameSignature(target, finding, result);
        return result;
    }

    private static void AssertSameSignature(IFuzzTarget target, Finding finding, MinimizationResult result)
    {
        FuzzExecution again = Engine.RunInput(target, result.Minimized.Span);

        Assert.IsNotNull(again.Verdict.Primary, "The minimized input no longer fails.");
        Assert.AreEqual(finding.Signature.Hash, again.Verdict.Primary.Signature.Hash);
        Assert.AreEqual(finding.Signature.Text, again.Verdict.Primary.Signature.Text);
    }

    // ------------------------------------------------------------------ bytes and text

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Text_PlantedBug_IsReducedToTheTriggerAlone()
    {
        var target = new PlantedBugTarget();

        MinimizationResult result = Minimize(target, "first line\nsecond BUG line\nthird line with more text\n"u8.ToArray(), out Finding finding);

        CollectionAssert.AreEqual("BUG"u8.ToArray(), result.Minimized.ToArray());
        Assert.AreEqual(MinimizationStop.Completed, result.Stop);
        Assert.IsTrue(result.Steps.Any(static step => step.Pass == "lines"), "The text passes run before the bytes.");
        Assert.AreEqual(finding.Input.Length, result.OriginalLength);
        Assert.AreEqual("BUG", Encoding.UTF8.GetString(result.ApplyTo(finding).Minimized!.Value.Span));
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Bytes_StructureOff_ByteLevelDeltaDebuggingAloneFindsTheTrigger()
    {
        var target = new PlantedBugTarget();
        Finding finding = FindingOf(target, "aaaaaaaaaaBUGbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb"u8.ToArray());

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { Structural = false });

        CollectionAssert.AreEqual("BUG"u8.ToArray(), result.Minimized.ToArray());
        CollectionAssert.AreEqual(new[] { "bytes" }, result.Steps.Select(static step => step.Pass).ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Minimize_IsDeterministic()
    {
        var target = new PlantedBugTarget();
        byte[] input = "noise noise BUG noise noise noise noise"u8.ToArray();

        MinimizationResult first = Minimize(target, input, out _);
        MinimizationResult second = Minimize(target, input, out _);

        CollectionAssert.AreEqual(first.Minimized.ToArray(), second.Minimized.ToArray());
        Assert.AreEqual(first.Executions, second.Executions);
        CollectionAssert.AreEqual(first.Steps.ToArray(), second.Steps.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Minimize_ExecutionBudget_BoundsTheRunsAndKeepsAnInputThatFails()
    {
        var target = new PlantedBugTarget();
        Finding finding = FindingOf(target, [.. new byte[200], .. "BUG"u8, .. new byte[200]]);

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { MaxExecutions = 12, ReproductionAttempts = 1 });

        Assert.AreEqual(MinimizationStop.ExecutionBudget, result.Stop);
        Assert.IsLessThanOrEqualTo(12, result.Executions);
        Assert.IsLessThan(finding.Input.Length, result.MinimizedLength, "Twelve runs still remove something.");
        AssertSameSignature(target, finding, result);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Minimize_InputThatDoesNotReproduce_IsReturnedAsItIs()
    {
        var target = new PlantedBugTarget();
        Finding finding = FindingOf(target, "xx BUG xx"u8.ToArray()) with { Input = "no trigger here"u8.ToArray() };

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { ReproductionAttempts = 2 });

        Assert.IsFalse(result.Reproduced);
        Assert.AreEqual(2, result.Executions);
        CollectionAssert.AreEqual("no trigger here"u8.ToArray(), result.Minimized.ToArray());
        Assert.IsNull(result.ApplyTo(finding).Minimized);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Minimize_OtherFailure_IsNotTheSameSignature()
    {
        var target = new TwoBugTarget();

        // "AAA" is judged first; removing it leaves "BBB", which fails in another method and must not count as the same finding.
        MinimizationResult result = Minimize(target, "xx AAA xx BBB xx"u8.ToArray(), out Finding finding);

        CollectionAssert.AreEqual("AAA"u8.ToArray(), result.Minimized.ToArray());
        FuzzExecution other = Engine.RunInput(target, "BBB"u8);
        Assert.IsNotNull(other.Verdict.Primary);
        Assert.AreNotEqual(finding.Signature.Hash, other.Verdict.Primary.Signature.Hash);
    }

    [TestMethod]
    public void Minimize_TargetOfAnotherName_IsRefused()
    {
        Finding finding = FindingOf(new PlantedBugTarget(), "BUG"u8.ToArray());

        Assert.ThrowsExactly<ArgumentException>(() => Minimizer.Minimize(new RecordingTarget("other"), finding));
    }

    [TestMethod]
    public void Minimize_CrashFindingWithoutWorkers_IsRefused()
    {
        var target = new PlantedFaultTarget(PlantedFault.Crash);
        Finding finding = FindingOf(new PlantedBugTarget(), "BUG"u8.ToArray()) with
        {
            Target = target.Name,
            Kind = FindingKind.WorkerCrash,
        };

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Minimizer.Minimize(target, finding));
        Assert.IsTrue(Minimizer.RequiresWorkers(FindingKind.StackOverflow));
        Assert.IsFalse(Minimizer.RequiresWorkers(FindingKind.UnexpectedException));
    }

    // ------------------------------------------------------------------ ZIP

    private static byte[] Archive(params (string Name, byte[] Data)[] entries)
    {
        var builder = new ZipBuilder { Comment = "archive comment"u8.ToArray() };
        foreach ((string name, byte[] data) in entries)
        {
            _ = builder.Add(name, data);
        }

        return builder.Build();
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Zip_DuplicateNames_AreReducedToTwoEntries()
    {
        var target = new PlantedZipBugTarget(PlantedZipBug.DuplicateNames, []);
        byte[] input = Archive(("[Content_Types].xml", s_xml), ("ppt/a.xml", s_xml), ("_rels/.rels", s_xml), ("ppt/a.xml", s_xml), ("docProps/app.xml", s_xml));

        MinimizationResult result = Minimize(target, input, out _);

        ZipFacts facts = ZipFacts.TryRead(result.Minimized.Span)!;
        Assert.HasCount(2, facts.Entries);
        Assert.AreEqual(facts.Entries[0].NameText, facts.Entries[1].NameText);
        Assert.IsLessThan(input.Length / 3, result.MinimizedLength, "The minimized archive must hold the two names and nothing else.");
        Assert.AreEqual("zip-entries", result.Steps[0].Pass, "The entries come off before any byte.");
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Zip_TraversalName_IsReducedToOneEntryWithEmptyContent()
    {
        var target = new PlantedZipBugTarget(PlantedZipBug.TraversalName, []);
        byte[] input = Archive(("a.xml", s_xml), ("b/c.xml", s_xml), ("../escape.xml", s_xml), ("d.xml", s_xml));

        MinimizationResult result = Minimize(target, input, out _);

        ZipFacts facts = ZipFacts.TryRead(result.Minimized.Span)!;
        Assert.HasCount(1, facts.Entries);
        Assert.Contains("../", facts.Entries[0].NameText);
        Assert.AreEqual(0u, facts.Entries[0].UncompressedSize);
        Assert.IsLessThan(input.Length / 4, result.MinimizedLength);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Zip_EntryCountMismatch_KeepsTheLieOfTheEndRecord()
    {
        var target = new PlantedZipBugTarget(PlantedZipBug.EntryCountMismatch, []);
        byte[] input = Archive(("a.xml", s_xml), ("b.xml", s_xml), ("c.xml", s_xml));
        BinaryPrimitives.WriteUInt16LittleEndian(input.AsSpan(input.Length - 22 - 15 + 10), 7);

        MinimizationResult result = Minimize(target, input, out _);

        ZipFacts facts = ZipFacts.TryRead(result.Minimized.Span)!;
        Assert.IsGreaterThan(facts.Entries.Count, facts.TotalEntriesField);
        Assert.IsLessThan(input.Length / 2, result.MinimizedLength);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Zip_DeflatedXmlContent_IsStoredAndMinimizedInsideTheArchive()
    {
        var target = new ZipContentBugTarget();
        byte[] content = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><r><x a=\"1\" b=\"2\"><y cx=\"2147483648\" cy=\"5\"/></x><z>some text</z></r>");
        byte[] input = new ZipBuilder()
            .Add("keep.bin", new byte[40])
            .Add(new ZipEntrySpec("ppt/slides/slide1.xml", content) { Method = ZipEntrySpec.MethodDeflate, DeflateMode = ZipDeflateMode.StoredBlocks })
            .Build();

        MinimizationResult result = Minimize(target, input, out _);

        ZipFacts facts = ZipFacts.TryRead(result.Minimized.Span)!;
        Assert.HasCount(1, facts.Entries);
        Assert.AreEqual((ushort)0, facts.Entries[0].Method, "The deflated entry was stored to be edited.");
        byte[] marker = Encoding.ASCII.GetBytes(ZipContentBugTarget.Marker);
        Assert.IsLessThan(input.Length / 2, result.MinimizedLength);
        Assert.IsGreaterThanOrEqualTo(0, result.Minimized.Span.IndexOf(marker));
        Assert.IsTrue(result.Steps.Any(static step => step.Pass == "zip-content"));
    }

    // ------------------------------------------------------------------ XML

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Xml_NestedSameName_IsReducedToTheNestedPair()
    {
        var target = new PlantedXmlBugTarget(PlantedXmlBug.NestedSameName, []);
        byte[] input = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><root xmlns:q=\"urn:q\" id=\"1\"><!-- c --><wrap><b>text</b><a k=\"v\"><a/></a></wrap><other/></root>");

        MinimizationResult result = Minimize(target, input, out _);

        string text = Encoding.UTF8.GetString(result.Minimized.Span);
        Assert.IsLessThanOrEqualTo(14, text.Length, text);
        Assert.IsTrue(text is "<a><a/></a>" or "<a><a></a></a>", text);
        Assert.IsTrue(result.Steps.Any(static step => step.Pass == "xml-unwrap"), "The wrappers around the pair come off by unwrapping.");
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Xml_WideSiblings_AreReducedToTheTwentyOneThatMatter()
    {
        var target = new PlantedXmlBugTarget(PlantedXmlBug.WideSiblings, []);
        string siblings = string.Concat(Enumerable.Repeat("<a x=\"1\"/>", 30));
        byte[] input = Encoding.UTF8.GetBytes($"<r><b/>{siblings}<c/></r>");

        MinimizationResult result = Minimize(target, input, out _);

        string text = Encoding.UTF8.GetString(result.Minimized.Span);
        Assert.AreEqual(21, text.Split("<a/>").Length - 1, text);
        Assert.AreEqual("<r>" + string.Concat(Enumerable.Repeat("<a/>", 21)) + "</r>", text);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Xml_CoordinateBeyondInt32_KeepsTheAttributeAndDropsTheRest()
    {
        var target = new PlantedXmlBugTarget(PlantedXmlBug.CoordinateBeyondInt32, []);
        byte[] input = Encoding.UTF8.GetBytes("<a:ext xmlns:a=\"urn:a\" cy=\"5\" cx=\"3000000000\"><n/>text</a:ext>");

        MinimizationResult result = Minimize(target, input, out _);

        string text = Encoding.UTF8.GetString(result.Minimized.Span);
        Assert.Contains("cx=\"3000000000\"", text);
        Assert.IsFalse(text.Contains("cy", StringComparison.Ordinal) || text.Contains("<n", StringComparison.Ordinal) || text.Contains("text", StringComparison.Ordinal), text);
        Assert.IsLessThan(input.Length * 3 / 4, text.Length, text);
    }

    // ------------------------------------------------------------------ CFB

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Cfb_DirectoryEntryLinkingToItself_IsReducedToTheHeaderFatAndDirectory()
    {
        var target = new PlantedCfbTarget();
        CfbLayout layout = StructureSeeds.CfbLayout();
        byte[] input = layout.ToArray();
        int directory = (int)layout.SectorOffset(layout.DirectorySectors[0]);
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(directory + 128 + 0x44), 1);

        MinimizationResult result = Minimize(target, input, out _);

        byte[] minimized = result.Minimized.ToArray();
        int sector = 1 << BinaryPrimitives.ReadUInt16LittleEndian(minimized.AsSpan(0x1E));
        Assert.IsLessThan(input.Length, minimized.Length);
        Assert.IsLessThanOrEqualTo(4 * sector, minimized.Length, "Header, FAT and directory sector, and what lies before the last of them.");
        CfbModel model = CfbModel.TryCreate(minimized)!;
        List<int> entries = model.DirectoryEntries(model.FatSectors());
        int allocated = entries.Count(offset => minimized[offset + 0x42] != 0);
        Assert.IsLessThanOrEqualTo(2, allocated, "Only the root and the entry with the planted link stay allocated.");
        Assert.IsTrue(result.Steps.Any(static step => step.Pass == "cfb-entries" || step.Pass == "cfb-sectors"));
        Assert.IsLessThan(input.Length, minimized.Length);
    }

    // ------------------------------------------------------------------ records

    [TestMethod]
    [Requirement("FR-TST-214")]
    [Requirement("TR-TST-004")]
    public void Records_OverlongLength_IsReducedToTheRecordWithItsContainersAndTheirLengthsStayRight()
    {
        var target = new PlantedRecordTarget();
        byte[] bad = StructureSeeds.Atom(1005, []);
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(4), 0xFFFF_FFFF);
        byte[] slide = StructureSeeds.Container(1006, StructureSeeds.Atom(1007, new byte[24]), StructureSeeds.Atom(4000, new byte[12]), bad);
        byte[] input = StructureSeeds.Container(1000, StructureSeeds.Atom(1001, new byte[20]), slide, StructureSeeds.Atom(1002, []));

        MinimizationResult result = Minimize(target, input, out _);

        byte[] minimized = result.Minimized.ToArray();
        Assert.AreEqual("records", result.Steps[0].Pass);
        Assert.IsLessThanOrEqualTo(24, minimized.Length, "The record, at most with the two containers around it.");
        Assert.IsGreaterThanOrEqualTo(0x8000_0000u, BinaryPrimitives.ReadUInt32LittleEndian(minimized.AsSpan(minimized.Length - 4)), "The overflowing length stays.");
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Records_RemovingSiblings_KeepsTheLengthsOfTheContainersRight()
    {
        var target = new PlantedRecordTarget();
        byte[] bad = StructureSeeds.Atom(1005, []);
        BinaryPrimitives.WriteUInt32LittleEndian(bad.AsSpan(4), 0xFFFF_FFFF);
        byte[] slide = StructureSeeds.Container(1006, StructureSeeds.Atom(1007, new byte[24]), StructureSeeds.Atom(4000, new byte[12]), bad);
        byte[] input = StructureSeeds.Container(1000, StructureSeeds.Atom(1001, new byte[20]), slide, StructureSeeds.Atom(1002, []));
        var session = new MinimizationSession(candidate => Engine.RunInput(target, candidate).Verdict.IsFailure, 1000, Timeout.InfiniteTimeSpan, CancellationToken.None);

        byte[] minimized = MinimizerStructure.Records(input, session.Test, session);

        Assert.AreEqual(24, minimized.Length, "Two containers around the record, nothing else.");
        Assert.AreEqual(16u, BinaryPrimitives.ReadUInt32LittleEndian(minimized.AsSpan(4)), "The outer container's length follows the removal.");
        Assert.AreEqual(8u, BinaryPrimitives.ReadUInt32LittleEndian(minimized.AsSpan(12)), "The inner container's length follows the removal.");
        Assert.AreEqual(0xFFFF_FFFFu, BinaryPrimitives.ReadUInt32LittleEndian(minimized.AsSpan(20)));
    }

    // ------------------------------------------------------------------ worker processes

    private static WorkerOptions SelfTest(TimeSpan? grace = null)
    {
        return new WorkerOptions { Registry = WorkerOptions.SelfTestRegistry, HangGrace = grace ?? WorkerOptions.DefaultHangGrace };
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Requirement("FR-TST-214")]
    [Requirement("FR-TST-217")]
    public void Crash_IsMinimizedInWorkers_AndTheToolSurvivesEveryCandidate()
    {
        var target = new PlantedFaultTarget(PlantedFault.Crash);
        using var host = new WorkerHost(target, null, SelfTest());
        FuzzExecution crash = host.Run("some padding BOOM and more padding"u8);
        Assert.AreEqual(FindingKind.WorkerCrash, crash.Verdict.Primary?.Kind);
        var finding = Finding.Create(target.Name, crash.Verdict.Primary!, "some padding BOOM and more padding"u8, 1, Engine.EngineName, Engine.EngineVersion, s_seen);

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { Workers = SelfTest(), MaxExecutions = 200 });

        Assert.IsTrue(result.Reproduced);
        CollectionAssert.AreEqual("BOOM"u8.ToArray(), result.Minimized.ToArray());
        Assert.IsLessThanOrEqualTo(200, result.Executions);
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    [Requirement("FR-TST-214")]
    [Requirement("FR-TST-217")]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Hang_IsMinimizedInWorkers_WithTheSignatureOfTheHang()
    {
        var target = new PlantedFaultTarget(PlantedFault.Hang);
        var oracle = new OracleOptions { TimeBudget = TimeSpan.FromMilliseconds(700) };
        WorkerOptions workers = SelfTest(TimeSpan.FromMilliseconds(500));
        using var host = new WorkerHost(target, oracle, workers);
        byte[] input = "pBOOMp"u8.ToArray();
        FuzzExecution hang = host.Run(input);
        Assert.AreEqual(FindingKind.TimeBudgetExceeded, hang.Verdict.Primary?.Kind);
        var finding = Finding.Create(target.Name, hang.Verdict.Primary!, input, 1, Engine.EngineName, Engine.EngineVersion, s_seen);

        MinimizationResult result = Minimizer.Minimize(target, finding, new MinimizerOptions { Workers = workers, Oracle = oracle, MaxExecutions = 100 });

        Assert.IsTrue(result.Reproduced);
        CollectionAssert.AreEqual("BOOM"u8.ToArray(), result.Minimized.ToArray());
    }
}

/// <summary>Bug: the text "AAA" and the text "BBB" each fail with an exception type of their own, so the two failures have two signatures (frames of the harness never count); "AAA" is checked first.</summary>
internal sealed class TwoBugTarget : IFuzzTarget
{
    public string Name => "two-bugs";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Text;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = ["x"u8.ToArray()];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        if (input.IndexOf("AAA"u8) >= 0)
        {
            FailA();
        }

        if (input.IndexOf("BBB"u8) >= 0)
        {
            FailB();
        }

        return new FuzzRunResult(input.Length, "ok");
    }

    private static void FailA()
    {
        throw new InvalidOperationException("a");
    }

    private static void FailB()
    {
        throw new NotSupportedException("b");
    }
}

/// <summary>Bug: an archive that has an entry and contains the text <see cref="Marker"/> (an attribute value beyond Int32) in its bytes, stored or in stored deflate blocks.</summary>
internal sealed class ZipContentBugTarget : IFuzzTarget
{
    public const string Marker = "cx=\"2147483648\"";

    public string Name => "planted-zip-content";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => [];

    public IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => false;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        var facts = ZipFacts.TryRead(input);
        if (facts is null || facts.Entries.Count == 0)
        {
            return new FuzzRunResult(0, "invalid");
        }

        if (input.IndexOf(Encoding.ASCII.GetBytes(Marker)) >= 0)
        {
            Fail();
        }

        return new FuzzRunResult(facts.Entries.Count, "ok");
    }

    private static void Fail()
    {
        throw new InvalidOperationException("planted: coordinate beyond Int32");
    }
}
