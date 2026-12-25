// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz target of the flat OPC reader (T06.13.05, TR-PKG-016): the seeds and what the reader makes of them (part names, content
/// types, relationships and bytes are written out by hand from the documents), the rejection of what is not a flat OPC package, the
/// independence of the result from the encoding and the base64 layout, and a short seeded campaign with the XML mutator.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-016")]
public sealed class FlatOpcTargetTests
{
    private static IFuzzTarget Target()
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet("flat-opc", out IFuzzTarget? target), "The target 'flat-opc' is not registered.");
        return target;
    }

    private static FuzzExecution Run(string document)
    {
        return Engine.RunInput(Target(), Encoding.UTF8.GetBytes(document));
    }

    private static string DescribeViolation(FuzzExecution execution)
    {
        return execution.Verdict.Primary is { } violation ? $"{violation.Kind} {violation.Message}" : string.Empty;
    }

    private static string PartNames(byte[] document)
    {
        using OperationScope scope = CfbSeeds.NewScope();
        using var stream = new MemoryStream(document, writable: false);
        using OpcPackage package = FlatOpcReader.Read(stream, PackageReadOptions.Default, scope);
        return string.Join("|", package.Parts.Select(static part => part.Name.Value));
    }

    [TestMethod]
    public void Target_IsRegisteredForXmlWithADeterminismCheck()
    {
        IFuzzTarget target = Target();

        Assert.AreEqual(FuzzInputFormat.Xml, target.InputFormat);
        Assert.IsTrue(target.CheckDeterminism);
        Assert.IsNotEmpty(target.Dictionary);
    }

    [TestMethod]
    public void Seeds_FitTheEngineLimitAndPassTheOracle()
    {
        Assert.HasCount(8, Target().Seeds);
        foreach (ReadOnlyMemory<byte> seed in Target().Seeds)
        {
            Assert.IsLessThanOrEqualTo(FuzzCampaignOptions.DefaultMaxInputLength, seed.Length);
            FuzzExecution execution = Engine.RunInput(Target(), seed.Span);
            Assert.IsNull(execution.Verdict.Primary, DescribeViolation(execution));
        }
    }

    [TestMethod]
    public void DeckSeed_IsReadAsFourPartsAndFiveRelationships()
    {
        byte[] deck = Target().Seeds[0].ToArray();

        FuzzExecution execution = Engine.RunInput(Target(), deck);

        // Parts: presentation, slide, image, core properties (relationships parts are not parts). Relationships: two of the package,
        // one of the presentation, two of the slide.
        Assert.AreEqual(9, execution.Result.Elements);
        Assert.AreEqual("ok", execution.Result.Outcome);
        Assert.AreEqual("/ppt/presentation.xml|/ppt/slides/slide1.xml|/ppt/media/image1.png|/docProps/core.xml", PartNames(deck));
    }

    [TestMethod]
    public void TheLayoutOfTheBase64_DoesNotChangeTheResult()
    {
        string deck = Encoding.UTF8.GetString(Target().Seeds[0].Span);
        string png = Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52, 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89]);
        Assert.Contains(png, deck);

        string wrapped = deck.Replace(png, png[..20] + "\r\n      " + png[20..40] + "\n" + png[40..], StringComparison.Ordinal);

        Assert.AreNotEqual(deck, wrapped);
        Assert.AreEqual(Run(deck).Result.Digest, Run(wrapped).Result.Digest);
    }

    [TestMethod]
    public void AChangedImageByte_ChangesTheDigest()
    {
        string deck = Encoding.UTF8.GetString(Target().Seeds[0].Span);
        string changed = deck.Replace("iVBORw0KGgo", "iVBORw0KGgp", StringComparison.Ordinal);

        Assert.AreNotEqual(deck, changed);
        Assert.AreNotEqual(Run(deck).Result.Digest, Run(changed).Result.Digest);
    }

    [TestMethod]
    public void TheEncodingOfTheDocument_DoesNotChangeTheResult()
    {
        FuzzExecution utf8 = Engine.RunInput(Target(), Target().Seeds[1].Span);
        FuzzExecution utf16 = Engine.RunInput(Target(), Target().Seeds[7].Span);

        Assert.AreEqual(1, utf8.Result.Elements);
        Assert.AreEqual(utf8.Result.Digest, utf16.Result.Digest);
    }

    [TestMethod]
    public void MinimalAndEmptySeeds_HaveOnePartAndNoPart()
    {
        Assert.AreEqual(1, Engine.RunInput(Target(), Target().Seeds[1].Span).Result.Elements);
        FuzzExecution empty = Engine.RunInput(Target(), Target().Seeds[2].Span);
        Assert.AreEqual(0, empty.Result.Elements);
        Assert.AreEqual("ok", empty.Result.Outcome);
    }

    [TestMethod]
    public void NameProblemsSeed_KeepsTheFirstPartOfARepeatedNameAndIgnoresWhatIsNotAPartName()
    {
        byte[] document = Target().Seeds[3].ToArray();

        // /a.xml (repeated, the first is kept), the invalid names relative.xml and /x//y.xml are ignored, /folder/file.xml is ignored because
        // /folder is a part and so cannot be a folder (PS0621), /nocontenttype.xml gets an inferred type, and the relationships part of a
        // part that does not exist is an ordinary part.
        Assert.AreEqual("/a.xml|/folder|/nocontenttype.xml|/missing/_rels/part.xml.rels", PartNames(document));
        Assert.AreEqual(4, Engine.RunInput(Target(), document).Result.Elements);
    }

    [TestMethod]
    public void BadBinaryDataSeed_IgnoresThePartsWhoseBase64IsInvalid()
    {
        byte[] document = Target().Seeds[5].ToArray();

        Assert.AreEqual("/ok.png|/empty.png", PartNames(document));
        Assert.AreEqual(2, Engine.RunInput(Target(), document).Result.Elements);
    }

    [TestMethod]
    public void ADocumentThatIsNotAFlatOpcPackage_IsRejectedWithTheReadersException()
    {
        FuzzExecution wrongRoot = Engine.RunInput(Target(), Target().Seeds[6].Span);
        FuzzExecution notXml = Run("PK this is not XML");

        Assert.IsNull(wrongRoot.Verdict.Primary, DescribeViolation(wrongRoot));
        Assert.AreEqual(typeof(UnsupportedFormatException).FullName, wrongRoot.Verdict.AcceptedExceptionType);
        Assert.IsNull(notXml.Verdict.Primary, DescribeViolation(notXml));
        Assert.AreEqual(typeof(CorruptDocumentException).FullName, notXml.Verdict.AcceptedExceptionType);
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void ADeckCutAtEveryTenthByte_IsNeverAFinding()
    {
        byte[] deck = Target().Seeds[0].ToArray();

        for (int length = 0; length < deck.Length; length += 10)
        {
            FuzzExecution execution = Engine.RunInput(Target(), deck.AsSpan(0, length));

            Assert.IsNull(execution.Verdict.Primary, $"cut at {length}: {DescribeViolation(execution)}");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    public void ThreeThousandSeededMutations_FindNothingAndGrowTheCorpus()
    {
        IFuzzTarget target = Target();
        var stopwatch = Stopwatch.StartNew();

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261211, MaxInputs = 3_000, MaxDuration = TimeSpan.FromSeconds(30) });

        stopwatch.Stop();
        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThanOrEqualTo(3_000L, result.Executions, $"The campaign stopped after {result.Executions} inputs ({result.StopReason}).");
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, "The campaign found no new behaviour.");
        Assert.IsLessThan(TimeSpan.FromSeconds(20), stopwatch.Elapsed);
    }
}
