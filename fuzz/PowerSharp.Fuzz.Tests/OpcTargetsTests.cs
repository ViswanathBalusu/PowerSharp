// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>
/// Tests of the fuzz targets of the OPC readers (T06.13.02, FR-PKG-100 to FR-PKG-110, TR-PKG-016): part names, content types, relationships and core
/// properties. The names that are valid and those that are not come from the rules of ECMA-376 part 2, the parts from small documents whose contents
/// are counted by hand, and every target is run for a short seeded campaign.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-016")]
public sealed class OpcTargetsTests
{
    private static readonly string[] s_names = ["opc-content-types", "opc-core-properties", "opc-part-names", "opc-relationships"];

    private static IFuzzTarget Target(string name)
    {
        Assert.IsTrue(TargetRegistry.CreateDefault().TryGet(name, out IFuzzTarget? target), $"The target '{name}' is not registered.");
        return target;
    }

    private static FuzzRunResult Run(string name, string text)
    {
        using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return Target(name).Run(Encoding.UTF8.GetBytes(text), scope);
    }

    [TestMethod]
    public void CreateDefault_RegistersTheOpcTargets()
    {
        string[] registered = [.. TargetRegistry.CreateDefault().Targets.Select(static t => t.Name).Where(static n => s_names.Contains(n))];

        CollectionAssert.AreEqual(s_names, registered);
        foreach (string name in s_names)
        {
            IFuzzTarget target = Target(name);
            Assert.AreEqual(name == "opc-part-names" ? FuzzInputFormat.Text : FuzzInputFormat.Xml, target.InputFormat, name);
            Assert.IsTrue(target.CheckDeterminism, name);
            Assert.IsNotEmpty(target.Dictionary, name);
            Assert.IsNotEmpty(target.Seeds, name);
        }
    }

    [TestMethod]
    [DataRow("opc-part-names")]
    [DataRow("opc-content-types")]
    [DataRow("opc-relationships")]
    [DataRow("opc-core-properties")]
    public void Seeds_AndTinyInputs_PassTheOracle(string name)
    {
        IFuzzTarget target = Target(name);
        List<ReadOnlyMemory<byte>> inputs = [.. target.Seeds, ReadOnlyMemory<byte>.Empty, new byte[1], new byte[3], new byte[4096]];

        foreach (ReadOnlyMemory<byte> input in inputs)
        {
            FuzzExecution execution = Engine.RunInput(target, input.Span);

            Assert.IsNull(execution.Verdict.Primary, $"{name}: {execution.Verdict.Primary?.Kind} {execution.Verdict.Primary?.Message}");
        }
    }

    [TestMethod]
    [DataRow("/ppt/slides/slide1.xml")]
    [DataRow("/_rels/.rels")]
    [DataRow("/ppt/media/image%C3%A9.png")]
    [DataRow("/a/b.c.d")]
    public void PartNames_OfThePackageConvention_AreAccepted(string name)
    {
        Assert.AreEqual(TextInput.Ok, Run("opc-part-names", name + "\n../media/image1.png").Outcome);
    }

    [TestMethod]
    [DataRow("", "an empty name")]
    [DataRow("ppt/slides/slide1.xml", "no leading slash")]
    [DataRow("/a/b/", "a trailing slash")]
    [DataRow("/a//b.xml", "an empty segment")]
    [DataRow("/a/./b.xml", "a dot segment")]
    [DataRow("/a/../b.xml", "a dot dot segment")]
    [DataRow("/A%2fB.xml", "an encoded slash")]
    [DataRow("/a b.xml", "a space that is not encoded")]
    [DataRow("/a\\b.xml", "a backslash")]
    [DataRow("/a/b.", "a segment that ends with a dot")]
    public void PartNames_ThatBreakARule_AreRefusedWithTheirReason(string name, string why)
    {
        FuzzRunResult result = Run("opc-part-names", name + "\n/ppt/presentation.xml");

        StringAssert.StartsWith(result.Outcome, "invalid-", why);
    }

    [TestMethod]
    public void ContentTypes_OfTheDocument_AreInTheMap()
    {
        // Two defaults and one override at least: the map also holds the entries that the reader adds for the parts of the wrapper archive.
        FuzzRunResult result = Run("opc-content-types", ZipFuzz.ContentTypesText);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.IsGreaterThanOrEqualTo(3, result.Elements);
    }

    [TestMethod]
    public void ContentTypes_ThatAreNotXml_AreAnXmlError_OrArePartsOfTheRecovery()
    {
        // The wrapper archive is damaged the same way for every input: the target ends in a label or in an accepted failure, never in a crash.
        IFuzzTarget target = Target("opc-content-types");
        FuzzExecution execution = Engine.RunInput(target, "<Types"u8);

        Assert.IsNull(execution.Verdict.Primary);
    }

    [TestMethod]
    public void Relationships_OfThePackage_AreReadAsThePackageAndAsASlide()
    {
        // One relationship, read once as /_rels/.rels and once as the relationships of a slide: both give the same document, so 2 elements.
        FuzzRunResult result = Run("opc-relationships", ZipFuzz.PackageRelationshipsText);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(2, result.Elements);
        Assert.AreEqual("xml-error", Run("opc-relationships", "<Relationships").Outcome);
    }

    [TestMethod]
    public void CoreProperties_AreWrittenAndReadBack_ToTheSameBytes()
    {
        const string Text = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" xmlns:dcterms=\"http://purl.org/dc/terms/\" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><dc:title>Quarterly</dc:title><dc:creator>A. Writer</dc:creator><dcterms:created xsi:type=\"dcterms:W3CDTF\">2024-03-01T09:30:00Z</dcterms:created></cp:coreProperties>";

        FuzzRunResult result = Run("opc-core-properties", Text);

        Assert.AreEqual(TextInput.Ok, result.Outcome);
        Assert.AreEqual(3, result.Elements);
        Assert.AreEqual("xml-error", Run("opc-core-properties", "<cp:coreProperties").Outcome);
    }

    [TestMethod]
    public void CoreProperties_WithAnElementOfTheReservedPrefix_AreRejectedAsACorruptDocument()
    {
        // <xmlns:x/> is a name that the XML reader accepts and the XML writer that copies the element refuses; the library ends the read in a
        // CorruptDocumentException (PS0610), an accepted failure, and not in the ArgumentException of the writer (found by this target).
        const string Text = "<cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"><xmlns:x>1</xmlns:x></cp:coreProperties>";

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Run("opc-core-properties", Text));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    [TestCategory(TestCategories.Fuzz)]
    [DataRow("opc-part-names")]
    [DataRow("opc-content-types")]
    [DataRow("opc-relationships")]
    [DataRow("opc-core-properties")]
    public void ShortCampaign_FindsNothingAndGrowsTheCorpus(string name)
    {
        IFuzzTarget target = Target(name);

        FuzzCampaignResult result = new Engine().Run(target, new FuzzCampaignOptions { Seed = 20261217, MaxInputs = 1500, MaxDuration = TimeSpan.FromSeconds(60) });

        Assert.IsEmpty(result.Findings.Select(static f => $"{f.Kind} {f.Message}").ToArray());
        Assert.IsGreaterThan(target.Seeds.Count, result.Corpus.Count, $"{name} found no new behaviour in 1,500 inputs.");
    }
}
