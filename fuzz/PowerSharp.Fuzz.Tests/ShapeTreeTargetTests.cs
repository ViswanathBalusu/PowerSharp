// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the shape-tree reader and writer (T09.17.05, TR-SHP-011, FR-SHP-270, FR-SHP-271, FR-SHP-301, FR-SHP-302): the seeds, trees whose number of shapes is known from the text, trees
/// with duplicate IDs, trees over the limits of depth and size, damaged parts and a short seeded campaign. The trees are written by hand from ECMA-376 Part 1 section 19.3.1 and spec 09 sections 3.3 and 6.14.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-011")]
[Requirement("FR-SHP-270")]
[Requirement("FR-SHP-271")]
[Requirement("FR-SHP-301")]
[Requirement("FR-SHP-302")]
public sealed class ShapeTreeTargetTests
{
    private const string Header = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("shape-tree", out IFuzzTarget? target), "The target 'shape-tree' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(xml), scope);
    }

    private static string Shape(long id)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Tree(string shapes)
    {
        return "<p:spTree>" + Header + shapes + "</p:spTree>";
    }

    private static string Groups(int depth)
    {
        var text = new StringBuilder();
        for (int i = 0; i < depth; i++)
        {
            _ = text.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"").Append(i + 2).Append("\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>");
        }

        _ = text.Append(Shape(depth + 2));
        for (int i = 0; i < depth; i++)
        {
            _ = text.Append("</p:grpSp>");
        }

        return text.ToString();
    }

    [TestMethod]
    public void CreateDefault_RegistersTheTarget()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Xml, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(8, target.Seeds.Count);
    }

    [TestMethod]
    public void Seeds_AndTinyInputs_PassTheOracle()
    {
        IFuzzTarget target = Target();
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096]];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    public void TheSeedCorpusOfThePresets_PassesTheOracle()
    {
        string? root = SeedCorpus.FindDefaultRoot();
        Assert.IsNotNull(root, "fuzz/seeds was not found.");
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = SeedCorpus.Load(SeedCorpus.GetDirectory(root, "shape-tree"));

        Assert.IsGreaterThan(1, seeds.Count);
        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(seed.Span)}");
        }
    }

    [TestMethod]
    public void AnEmptyTree_HasNoShapes()
    {
        FuzzRunResult result = Run(Tree(string.Empty));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(0, result.Elements);
    }

    [TestMethod]
    public void ShapesAtAnyDepth_AreCounted()
    {
        // Two shapes, and a group with a shape and a group with a shape: 2 + 1 + 1 + 1 + 1 = 6.
        FuzzRunResult result = Run(Tree(Shape(2) + Shape(3) + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"4\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + Shape(5) + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"6\" name=\"H\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + Shape(7) + "</p:grpSp></p:grpSp>"));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(6, result.Elements);
    }

    [TestMethod]
    [DataRow("2,2,2,2", DisplayName = "the same ID four times")]
    [DataRow("1,1", DisplayName = "the ID of the root")]
    [DataRow("0,0,0", DisplayName = "the ID 0")]
    [DataRow("4294967295,4294967295,2147483647", DisplayName = "the largest IDs")]
    [DataRow("3,2,3,2,3,2", DisplayName = "alternating IDs")]
    public void DuplicateIds_AreRepairedSoThatEveryShapeHasItsOwn(string ids)
    {
        // The target checks that the IDs are unique, that every shape has one and that the repaired tree is written and read back unchanged (FR-SHP-270, FR-SHP-271).
        FuzzRunResult result = Run(Tree(string.Concat(ids.Split(',').Select(static id => Shape(long.Parse(id, CultureInfo.InvariantCulture))))));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(ids.Split(',').Length, result.Elements);
    }

    [TestMethod]
    public void AlternateContentAmongTheShapes_IsTrackedAndItsFixedPointIsJudged()
    {
        FuzzRunResult result = Run(Tree("<mc:AlternateContent><mc:Choice Requires=\"a14\">" + Shape(2) + "</mc:Choice><mc:Fallback>" + Shape(2) + "</mc:Fallback></mc:AlternateContent>" + Shape(2)));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void AlternateContentBelowAShape_IsWrittenOnce_AndItsFixedPointIsJudged()
    {
        // A block below the non-visual properties of a shape is recorded and its selected element is mapped; the writer writes one of them (spec 21 section 6.3).
        FuzzRunResult result = Run(Tree("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><mc:AlternateContent><mc:Fallback><p:nvPr/></mc:Fallback></mc:AlternateContent><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void SeveralNonVisualProperties_WithTheSameUnknownAttribute_AreWrittenWithOneOfThem()
    {
        const string NonVisual = "<p:nvSpPr><p:cNvPr id=\"2\" na=\"Free\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>";

        FuzzRunResult result = Run(Tree("<p:sp>" + NonVisual + NonVisual + NonVisual + "<p:spPr/></p:sp>"));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(1, result.Elements);
    }

    [TestMethod]
    public void AlternateContentBehindTheTree_IsNotContentOfTheTree()
    {
        // Found by the target: the block of a second p:spTree was written into the first one.
        string block = "<mc:AlternateContent><mc:Fallback>" + Shape(2) + "</mc:Fallback></mc:AlternateContent>";

        foreach (string input in new[] { Tree(string.Empty) + Tree(block), Tree(string.Empty) + block })
        {
            FuzzRunResult result = Run(input);

            Assert.AreEqual(TextInput.Ok, result.Outcome);
            Assert.AreEqual(0, result.Elements);
        }
    }

    [TestMethod]
    public void AShapeWithoutAnIdInABlock_KeepsTheIdThatTheReaderGivesIt()
    {
        const string NoId = "<p:sp><p:nvSpPr><p:cNvPr name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

        FuzzRunResult result = Run(Tree("<mc:AlternateContent><mc:Fallback>" + NoId + "</mc:Fallback></mc:AlternateContent>" + NoId));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);

        // An element of that name in no namespace is unknown content, not where the ID stands.
        result = Run(Tree("<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:sp><nvSpPr/></p:sp></mc:Choice></mc:AlternateContent>" + NoId));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);
    }

    [TestMethod]
    public void GroupsNestedWithinTheLimit_AreRead()
    {
        FuzzRunResult result = Run(Tree(Groups(32)));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(33, result.Elements);
    }

    [TestMethod]
    public void GroupsNestedBeyondTheLimit_AreKeptVerbatimOnTheDeepestGroup()
    {
        // MaxGroupDepth is 32 for untrusted input (FR-SHP-302): the 33rd group and what it holds stay an opaque payload, so the tree has the 32 groups only, and the target checks that
        // what was read is written and read again without a change.
        FuzzRunResult result = Run(Tree(Groups(40)));

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(32, result.Elements);
    }

    [TestMethod]
    public void MoreShapesThanTheLimit_EndTheRunThroughTheLimitFramework()
    {
        // MaxShapesPerSlide is 10,000 for untrusted input (FR-SHP-301).
        var shapes = new StringBuilder();
        for (int i = 0; i < 10_001; i++)
        {
            _ = shapes.Append(Shape(i + 2));
        }

        try
        {
            _ = Run(Tree(shapes.ToString()));
        }
        catch (ResourceLimitExceededException exception)
        {
            StringAssert.Contains(exception.Message, "MaxShapesPerSlide", StringComparison.Ordinal);
            return;
        }

        Assert.Fail("The reader accepted 10,001 shapes.");
    }

    [TestMethod]
    public void DamagedParts_AreXmlErrors_OrHaveNoTree()
    {
        Assert.AreEqual("xml-error", Run("<p:spTree>").Outcome);
        Assert.AreEqual("xml-error", Run("<p:spTree></p:sp>").Outcome);
        Assert.AreEqual("no-tree", Run(string.Empty).Outcome);
        Assert.AreEqual("no-tree", Run("<p:grpSp/>").Outcome);
    }

    [TestMethod]
    public void TheSameInput_GivesTheSameDigest()
    {
        FuzzRunResult first = Run(Tree(Shape(2) + Shape(2)));
        FuzzRunResult second = Run(Tree(Shape(2) + Shape(2)));

        Assert.IsNotNull(first.Digest);
        Assert.AreEqual(first.Digest, second.Digest);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus()
    {
        IFuzzTarget target = Target();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261218, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The target found no new behaviour in 1,500 inputs.");
    }
}
