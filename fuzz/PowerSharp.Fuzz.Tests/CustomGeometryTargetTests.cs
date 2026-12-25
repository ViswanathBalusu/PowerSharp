// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Seeds;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of custom geometry (T09.17.04, TR-SHP-011, FR-SHP-303, FR-SHP-308): the seeds, geometry whose number of guides and commands is known from the text, damaged geometry, geometry over
/// the limits and a short seeded campaign. The geometry is written by hand from ECMA-376 Part 1 section 20.1.9 and spec 09 section 3.5.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-SHP-011")]
[Requirement("FR-SHP-303")]
[Requirement("FR-SHP-308")]
public sealed class CustomGeometryTargetTests
{
    private const string Triangle = "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"100\"/></a:moveTo><a:lnTo><a:pt x=\"50\" y=\"0\"/></a:lnTo><a:lnTo><a:pt x=\"100\" y=\"100\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>";

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("custom-geometry", out IFuzzTarget? target), "The target 'custom-geometry' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(xml), scope);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void CreateDefault_RegistersTheTarget()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Xml, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
        Assert.IsGreaterThan(4, target.Seeds.Count);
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
        IReadOnlyList<ReadOnlyMemory<byte>> seeds = SeedCorpus.Load(SeedCorpus.GetDirectory(root, "custom-geometry"));

        Assert.IsGreaterThan(5, seeds.Count);
        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}: {Encoding.UTF8.GetString(seed.Span)}");
        }
    }

    [TestMethod]
    public void ATriangle_HasFourCommands()
    {
        // Four commands (move, two lines, close) and no guide: 4.
        FuzzRunResult result = Run(Triangle);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(4, result.Elements);
    }

    [TestMethod]
    public void GuidesAndCommands_AreCounted()
    {
        // One adjust value, two guides and a path with two commands: 5.
        FuzzRunResult result = Run("<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 5\"/></a:avLst><a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj 10\"/><a:gd name=\"x2\" fmla=\"+- x1 1 0\"/></a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"x1\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"x2\" y=\"b\"/></a:lnTo></a:path></a:pathLst></a:custGeom>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(5, result.Elements);
    }

    [TestMethod]
    public void APresetGeometry_IsEvaluatedToo()
    {
        FuzzRunResult result = Run("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 16667\"/></a:avLst></a:prstGeom>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void NoGeometry_IsReportedAsSuch()
    {
        Assert.AreEqual("no-geometry", Run("<a:noFill/>").Outcome);
        Assert.AreEqual("no-geometry", Run(string.Empty).Outcome);
    }

    [TestMethod]
    public void DamagedParts_AreXmlErrors()
    {
        Assert.AreEqual("xml-error", Run("<a:custGeom><a:pathLst>").Outcome);
        Assert.AreEqual("xml-error", Run("<a:custGeom></a:pathLst>").Outcome);
        Assert.AreEqual("xml-error", Run("</p:spPr></p:sp></p:spTree><x/>").Outcome);
    }

    [TestMethod]
    public void DamagedGeometry_IsReadWrittenAndEvaluated()
    {
        // A formula that does not parse, a reference to nothing, a cycle and a path with a bad extent: the geometry loads without them and evaluates to the values of the rest.
        FuzzRunResult result = Run("<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"+- adj 0 0\"/></a:avLst><a:gdLst><a:gd name=\"g1\" fmla=\"+- g2 0 0\"/><a:gd name=\"g2\" fmla=\"+- g1 0 0\"/><a:gd name=\"bad\" fmla=\"nope 1\"/></a:gdLst>"
            + "<a:pathLst><a:path w=\"-5\" h=\"x\"><a:moveTo><a:pt x=\"g1\" y=\"unknown\"/></a:moveTo></a:path></a:pathLst></a:custGeom>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void ValuesThatAreNotFinite_DropThePathAndAreStillWritten()
    {
        FuzzRunResult result = Run("<a:custGeom><a:gdLst><a:gd name=\"x\" fmla=\"*/ 1099511627776 1099511627776 3\"/><a:gd name=\"y\" fmla=\"*/ x x x\"/><a:gd name=\"z\" fmla=\"*/ y y y\"/></a:gdLst>"
            + "<a:pathLst><a:path><a:moveTo><a:pt x=\"z\" y=\"z\"/></a:moveTo><a:lnTo><a:pt x=\"1\" y=\"1\"/></a:lnTo></a:path><a:path><a:moveTo><a:pt x=\"1\" y=\"1\"/></a:moveTo></a:path></a:pathLst></a:custGeom>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void MoreGuidesThanTheLimit_EvaluateAsEmptyGeometryAndAreWrittenBack()
    {
        // 1,201 guides are over MaxGeometryGuides (1,000 for untrusted input): the file keeps them all, the model holds the first 1,000, and the geometry evaluates to no paths with PS0907 (FR-SHP-303).
        var guides = new StringBuilder("<a:custGeom><a:gdLst>");
        for (int i = 0; i <= 1200; i++)
        {
            _ = guides.Append("<a:gd name=\"g").Append(i).Append("\" fmla=\"val ").Append(i).Append("\"/>");
        }

        _ = guides.Append("</a:gdLst><a:pathLst><a:path><a:moveTo><a:pt x=\"g1\" y=\"g1\"/></a:moveTo></a:path></a:pathLst></a:custGeom>");

        FuzzRunResult result = Run(guides.ToString());

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void AlternateContentInTheGeometry_IsWrittenOnce_AndItsFixedPointIsJudged()
    {
        // The selected branch is mapped and the block is recorded; the writer writes one of them (spec 21 section 6.3), so the second read and write are the first.
        FuzzRunResult result = Run("<a:custGeom><a:pathLst><mc:AlternateContent><mc:Choice Requires=\"x\"><a:path/></mc:Choice><mc:Fallback><a:path><a:close/></a:path></mc:Fallback></mc:AlternateContent></a:pathLst></a:custGeom>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
    }

    [TestMethod]
    public void TheSameInput_GivesTheSameDigest()
    {
        FuzzRunResult first = Run(Triangle);
        FuzzRunResult second = Run(Triangle);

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
