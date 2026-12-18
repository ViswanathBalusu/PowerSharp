// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the text body fuzz target (T11.25.03, FR-TXT-345, TR-TXT-012): the seeds, bodies whose number of paragraphs and items is known from the text of the part, the damaged
/// parts and a short seeded campaign. The documents are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-345")]
[Requirement("TR-TXT-012")]
public sealed class TextBodyTargetTests
{
    private const string Head = "<p:txBody><a:bodyPr/><a:lstStyle/>";

    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("text-body", out IFuzzTarget? target), "The target 'text-body' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string xml)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target().Run(Encoding.UTF8.GetBytes(xml), scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheTextBodyTarget()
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
    public void EverySeed_IsReadAndWrittenToAFixedPoint()
    {
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));

            FuzzRunResult result = Target().Run(seed.Span, scope);

            Assert.AreEqual(TextInput.Ok, result.Outcome, Encoding.UTF8.GetString(seed.Span));
            Assert.IsGreaterThan(1, result.Elements);
        }
    }

    [TestMethod]
    public void OneRun_CountsTheParagraphAndItsItem()
    {
        // One paragraph and one run: 1 + 1.
        FuzzRunResult result = Run(Head + "<a:p><a:r><a:t>hi</a:t></a:r></a:p></p:txBody>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);
    }

    [TestMethod]
    public void LineEndingsInText_BecomeBreaksAndRuns()
    {
        // "a CR LF b": a run, a break and a run, in one paragraph: 1 + 3. The text of the second run is written and read back as it is.
        FuzzRunResult result = Run(Head + "<a:p><a:r><a:t>a&#13;&#10;b</a:t></a:r></a:p></p:txBody>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(4, result.Elements);
    }

    [TestMethod]
    public void AFragmentWithoutParagraphs_GetsTheEmptyParagraphOfTheModel()
    {
        FuzzRunResult result = Run("<p:txBody/>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(1, result.Elements);
    }

    [TestMethod]
    public void AnInputWithoutAnElement_IsEmpty()
    {
        Assert.AreEqual("empty", Run(string.Empty).Outcome);
        Assert.AreEqual("empty", Run("<!-- nothing -->").Outcome);
    }

    [TestMethod]
    public void DamagedParts_AreXmlErrors()
    {
        Assert.AreEqual("xml-error", Run("<p:txBody><a:p>").Outcome);
        Assert.AreEqual("xml-error", Run(Head + "<a:p><a:r><a:t>x</a:r></a:t></a:p></p:txBody>").Outcome);
        Assert.AreEqual("xml-error", Run(Head + "<a:p><a:r><a:t>&#xZZ;</a:t></a:r></a:p></p:txBody>").Outcome);
        Assert.AreEqual("xml-error", Run("<?xml version=\"1.0\"?><p:txBody/>").Outcome);
    }

    [TestMethod]
    public void ForbiddenCharacterReferences_AreReplacedAndTheBodyIsStable()
    {
        // The safe reader recovers a reference to a character that XML 1.0 forbids as U+FFFD (PS0692); the writer then never writes it again. One run in one paragraph: 1 + 1.
        FuzzRunResult result = Run(Head + "<a:p><a:r><a:t>a&#0;b&#xFFFE;c</a:t></a:r></a:p></p:txBody>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);
    }

    [TestMethod]
    public void AlternateContentOutsideAParagraph_IsReadAndWritten_AndItsFixedPointIsNotJudged()
    {
        // The known gap of the target: a block below the body is written with its branches and its selected paragraph again, so the second read holds one more.
        FuzzRunResult result = Run(Head + "<mc:AlternateContent><mc:Choice Requires=\"x\"><a:p/></mc:Choice><mc:Fallback><a:p/></mc:Fallback></mc:AlternateContent></p:txBody>");

        Assert.AreEqual("mc-outside-paragraph", result.Outcome);
    }

    [TestMethod]
    [DataRow("<a:p><mc:AlternateContent><mc:Fallback><mc:AlternateContent></mc:AlternateContent></mc:Fallback></mc:AlternateContent></a:p>", DisplayName = "a block in the branch of another")]
    [DataRow("<a:p><a:pPr></a:pPr><a:pPr><mc:AlternateContent><mc:Fallback><a:r/></mc:Fallback></mc:AlternateContent></a:pPr></a:p>", DisplayName = "a block in a paragraph element that is dropped")]
    public void AlternateContentThatTheParagraphDoesNotTrack_IsReadAndWritten_AndItsFixedPointIsNotJudged(string paragraph)
    {
        // Found by the campaign: the written part holds the block of the input in a place where the next read records it again, which the writer then writes once more.
        FuzzRunResult result = Run(Head + paragraph + "</p:txBody>");

        Assert.AreEqual("mc-outside-paragraph", result.Outcome);
    }

    [TestMethod]
    public void TheHyperlinkRelationships_AreNamedByTheInput()
    {
        // rId1 is an external hyperlink, and rId9 names nothing: both parts are written and read back without a difference.
        FuzzRunResult result = Run(Head + "<a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId1\"/></a:rPr><a:t>a</a:t></a:r><a:r><a:rPr><a:hlinkClick r:id=\"rId9\"/></a:rPr><a:t>b</a:t></a:r></a:p></p:txBody>");

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(3, result.Elements);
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
