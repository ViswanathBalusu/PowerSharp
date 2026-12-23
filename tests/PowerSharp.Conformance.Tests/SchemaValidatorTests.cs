// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Conformance;
using OpcPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Conformance.Tests;

/// <summary>Tests of the validation of packages (T36.05.02; TR-TST-005, FR-TST-190, FR-TST-191) with the published schemas and with fixture schemas.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TST-005")]
[Requirement("FR-TST-191")]
public sealed class SchemaValidatorTests
{
    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional, ConformanceClass.Transitional)]
    [DataRow(MinimalPptxVariant.Strict, ConformanceClass.Strict)]
    public void MinimalDeck_IsValid(MinimalPptxVariant variant, ConformanceClass conformance)
    {
        SchemaValidationResult result = Validate(MinimalPptx.CreateBuilder(variant));

        Assert.AreEqual(string.Empty, string.Join("\n", result.Findings));
        Assert.AreEqual(conformance, result.Conformance);
        CollectionAssert.IsSubsetOf(MinimalPptx.PartNames.ToArray(), result.ValidatedParts.ToArray());
        CollectionAssert.IsSubsetOf((string[])["/[Content_Types].xml", "/_rels/.rels"], result.ValidatedParts.ToArray());
    }

    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional, "<p:cSld>", "<p:cSld injected=\"1\">", "injected")]
    [DataRow(MinimalPptxVariant.Strict, "<p:cSld>", "<p:cSld injected=\"1\">", "injected")]
    [DataRow(MinimalPptxVariant.Transitional, "</p:cSld>", "</p:cSld><p:cSld><p:spTree/></p:cSld>", "cSld")]
    [DataRow(MinimalPptxVariant.Strict, "</p:cSld>", "</p:cSld><p:cSld><p:spTree/></p:cSld>", "cSld")]
    public void InjectedFault_IsReported(MinimalPptxVariant variant, string text, string replacement, string expected)
    {
        SchemaValidationResult result = Validate(WithSlide(variant, xml => ReplaceOnce(xml, text, replacement)));

        Assert.IsFalse(result.IsValid);
        Assert.IsTrue(result.Findings.All(static f => f.Part == MinimalPptx.SlidePartName && f.RuleId == "PSH-SC-001"), string.Join("\n", result.Findings));
        StringAssert.Contains(result.Findings[0].Message, expected);
    }

    // Transitional markup in a Strict package: the root is not the Strict one.
    [TestMethod]
    public void OtherConformanceClass_IsReported()
    {
        OpcBuilder builder = WithSlide(MinimalPptxVariant.Strict, static _ => MinimalPptx.GetPartXml(MinimalPptxVariant.Transitional, MinimalPptx.SlidePartName));

        SchemaValidationResult result = Validate(builder);

        Assert.AreEqual(ConformanceClass.Strict, result.Conformance);
        StringAssert.Contains(result.Findings.Single().Message, "http://purl.oclc.org/ooxml/presentationml/main:sld");
    }

    // The slide is valid only after markup compatibility: an ignorable attribute and an alternate content block, which no schema allows.
    [TestMethod]
    [DataRow(MinimalPptxVariant.Transitional)]
    [DataRow(MinimalPptxVariant.Strict)]
    public void MarkupCompatibility_IsProcessedFirst(MinimalPptxVariant variant)
    {
        SchemaValidationResult valid = Validate(WithSlide(variant, static xml => AddCompatibility(xml, "fade", ignorable: true)));
        SchemaValidationResult fallback = Validate(WithSlide(variant, static xml => AddCompatibility(xml, "notATransition", ignorable: true)));
        SchemaValidationResult notIgnorable = Validate(WithSlide(variant, static xml => AddCompatibility(xml, "fade", ignorable: false)));

        Assert.AreEqual(string.Empty, string.Join("\n", valid.Findings));
        StringAssert.Contains(fallback.Findings.Single().Message, "notATransition");
        StringAssert.Contains(notIgnorable.Findings.Single().Message, "urn:vendor");
    }

    // The library understands p14, the schemas do not: the harness must take the fallback, not the choice.
    [TestMethod]
    public void ChoiceThatOnlyTheLibraryUnderstands_IsNotTaken()
    {
        const string Block = """
            <mc:AlternateContent xmlns:mc="http://schemas.openxmlformats.org/markup-compatibility/2006" xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main">
              <mc:Choice Requires="p14"><p:transition p14:dur="1600"><p14:prism/></p:transition></mc:Choice>
              <mc:Fallback><p:transition><p:fade/></p:transition></mc:Fallback>
            </mc:AlternateContent>
            """;

        SchemaValidationResult result = Validate(WithSlide(MinimalPptxVariant.Transitional, static xml => InsertAfterColorMap(xml, Block)));

        Assert.AreEqual(string.Empty, string.Join("\n", result.Findings));
    }

    [TestMethod]
    public void MustUnderstandAndBrokenMarkup_AreFindings()
    {
        SchemaValidationResult must = SchemaFixtures.Validate("<doc xmlns='urn:fixture' xmlns:mc='http://schemas.openxmlformats.org/markup-compatibility/2006' xmlns:v='urn:vendor' mc:MustUnderstand='v'/>");
        SchemaValidationResult broken = SchemaFixtures.Validate("<doc xmlns='urn:fixture'><item size='1'></doc>");

        Assert.AreEqual("PSH-SC-002", must.Findings.Single().RuleId);
        Assert.AreEqual("PSH-SC-002", broken.Findings.Single().RuleId);
    }

    [TestMethod]
    public void NoPackage_IsAFinding()
    {
        SchemaValidationResult result = new SchemaValidator(SchemaFixtures.Sets()).Validate(new MemoryStream([1, 2, 3]));

        Assert.AreEqual("PSH-SC-002", result.Findings.Single().RuleId);
    }

    // The published Transitional schema gives a:buSzPct the type of the Strict one; the harness corrects this, and still checks the range (SR-TXT-058).
    [TestMethod]
    [DataRow("80000", true)]
    [DataRow("80%", true)]
    [DataRow("8000", false)]
    public void BulletSize_TakesTheTransitionalNumbers(string value, bool expected)
    {
        OpcBuilder builder = WithSlide(MinimalPptxVariant.Transitional, xml => xml.Replace(
            "</p:spTree>",
            $"<p:sp><p:nvSpPr><p:cNvPr id=\"77\" name=\"x\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:pPr><a:buSzPct val=\"{value}\"/></a:pPr></a:p></p:txBody></p:sp></p:spTree>",
            StringComparison.Ordinal));

        SchemaValidationResult result = Validate(builder);

        Assert.AreEqual(expected, result.IsValid, string.Join('\n', result.Findings));
    }

    private static SchemaValidationResult Validate(OpcBuilder builder)
    {
        return new SchemaValidator(SchemaAssert.RequireSchemas()).Validate(new MemoryStream(builder.Build()));
    }

    private static OpcBuilder WithSlide(MinimalPptxVariant variant, Func<string, string> change)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder(variant);
        int index = builder.Parts.ToList().FindIndex(static part => part.PartName == MinimalPptx.SlidePartName);
        OpcPart old = builder.Parts[index];
        OpcPart changed = new(old.PartName, old.ContentType, change(old.Xml!));
        foreach (OpcRelationship relationship in old.Relationships)
        {
            changed.Relationships.Add(relationship);
        }

        builder.Parts[index] = changed;
        return builder;
    }

    private static string AddCompatibility(string xml, string effect, bool ignorable)
    {
        string block = "<mc:AlternateContent><mc:Choice Requires=\"v\"><v:unknown/></mc:Choice><mc:Fallback><p:transition><p:" + effect + "/></p:transition></mc:Fallback></mc:AlternateContent>";
        string declarations = " xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:v=\"urn:vendor\"" + (ignorable ? " mc:Ignorable=\"v\"" : string.Empty) + " v:mark=\"1\"";
        return ReplaceOnce(InsertAfterColorMap(xml, block), "<p:sld", "<p:sld" + declarations);
    }

    private static string InsertAfterColorMap(string xml, string block)
    {
        return ReplaceOnce(xml, "</p:clrMapOvr>", "</p:clrMapOvr>" + block);
    }

    private static string ReplaceOnce(string xml, string text, string replacement)
    {
        int at = xml.IndexOf(text, StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, at, text);
        return xml[..at] + replacement + xml[(at + text.Length)..];
    }
}
