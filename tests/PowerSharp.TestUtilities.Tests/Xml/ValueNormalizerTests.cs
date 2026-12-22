// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Testing.Tests.Xml;

/// <summary>T36.03.02: the canonical values of each type, the tables, and the errors that keep a wrong table from hiding a difference.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-113")]
public sealed class ValueNormalizerTests
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_aStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static bool Same(XmlValueKind kind, string one, string other)
    {
        return string.Equals(ValueNormalizers.Normalize(kind, one), ValueNormalizers.Normalize(kind, other), StringComparison.Ordinal);
    }

    private static NormalizationProfile Profile(string json)
    {
        return NormalizationProfile.Parse(new KeyValuePair<string, string>("test.json", json));
    }

    // ---- values ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow(XmlValueKind.Boolean, "1", "true")]
    [DataRow(XmlValueKind.Boolean, "0", " false ")]
    [DataRow(XmlValueKind.OnOff, "on", "1")]
    [DataRow(XmlValueKind.OnOff, "off", "false")]
    [DataRow(XmlValueKind.Integer, "007", "+7")]
    [DataRow(XmlValueKind.Integer, "-0", "0")]
    [DataRow(XmlValueKind.Integer, "0123456789012345678901234567890", "123456789012345678901234567890")]
    [DataRow(XmlValueKind.Decimal, "1.0", "1")]
    [DataRow(XmlValueKind.Decimal, "-.50", "-0.5")]
    [DataRow(XmlValueKind.Double, "1E3", "1000.0")]
    [DataRow(XmlValueKind.Double, "12.5e-1", "1.25")]
    [DataRow(XmlValueKind.Percentage, "50000", "50%")]
    [DataRow(XmlValueKind.Percentage, "-12345", "-12.345%")]
    [DataRow(XmlValueKind.Percentage, "100%", "100.0%")]
    [DataRow(XmlValueKind.HexColor, "ff00Aa", "FF00AA")]
    [DataRow(XmlValueKind.HexBinary, "020f0502020204030204", "020F0502020204030204")]
    [DataRow(XmlValueKind.Guid, "{5c22544a-7ee6-4342-b048-85bdc9fd1c3a}", "{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}")]
    public void Normalize_FormsOfOneValue_AreEqual(XmlValueKind kind, string one, string other)
    {
        Assert.IsTrue(Same(kind, one, other));
    }

    [TestMethod]
    [DataRow(XmlValueKind.Boolean, "1", "0")]
    [DataRow(XmlValueKind.Boolean, "true", "True", DisplayName = "True is not a boolean of XML Schema")]
    [DataRow(XmlValueKind.Boolean, "1", "on", DisplayName = "on is a value of ST_OnOff only")]
    [DataRow(XmlValueKind.Integer, "7", "70")]
    [DataRow(XmlValueKind.Integer, "7", "-7")]
    [DataRow(XmlValueKind.Integer, "7", "7.0", DisplayName = "7.0 is not an integer")]
    [DataRow(XmlValueKind.Integer, "914400", "1in", DisplayName = "a universal measure is not an integer")]
    [DataRow(XmlValueKind.Integer, "9007199254740993", "9007199254740992", DisplayName = "equal as double, not as integer")]
    [DataRow(XmlValueKind.Decimal, "0.1", "0.10000000000000000000000000000000001", DisplayName = "equal as decimal of 28 digits, not as number")]
    [DataRow(XmlValueKind.Decimal, "1000", "1E3", DisplayName = "xsd:decimal has no exponent")]
    [DataRow(XmlValueKind.Percentage, "33.3333%", "33333.3", DisplayName = "the integer form of a percentage has no fraction")]
    [DataRow(XmlValueKind.Percentage, "50%", "5E4", DisplayName = "a percentage has no exponent")]
    [DataRow(XmlValueKind.Double, "0", "-0", DisplayName = "xsd:double has a negative zero")]
    [DataRow(XmlValueKind.Double, "INF", "-INF")]
    [DataRow(XmlValueKind.Percentage, "50", "50%", DisplayName = "an integer counts thousandths of a percent")]
    [DataRow(XmlValueKind.Percentage, "33333", "33.3333%", DisplayName = "nothing is rounded")]
    [DataRow(XmlValueKind.Percentage, "50000", "+50%", DisplayName = "the pattern of ST_Percentage has no plus sign")]
    [DataRow(XmlValueKind.HexColor, "FF0000", "FF0001")]
    [DataRow(XmlValueKind.HexColor, "ff", "FF", DisplayName = "two digits are not a colour")]
    [DataRow(XmlValueKind.Guid, "5c22544a-7ee6-4342-b048-85bdc9fd1c3a", "5C22544A-7EE6-4342-B048-85BDC9FD1C3A", DisplayName = "ST_Guid has braces")]
    [DataRow(XmlValueKind.Text, "ff00aa", "FF00AA", DisplayName = "a value of no listed type is compared as written")]
    [DataRow(XmlValueKind.Text, "a", "a ")]
    public void Normalize_OtherValues_StayDifferent(XmlValueKind kind, string one, string other)
    {
        Assert.IsFalse(Same(kind, one, other));
    }

    [TestMethod]
    [DataRow(XmlValueKind.Decimal, "-001.500", "-1.5")]
    [DataRow(XmlValueKind.Decimal, "0.050", "0.05")]
    [DataRow(XmlValueKind.Decimal, "1200", "1200")]
    [DataRow(XmlValueKind.Double, "1200", "12E2")]
    [DataRow(XmlValueKind.Percentage, "1", "0.001%")]
    [DataRow(XmlValueKind.Percentage, "100000", "100%")]
    [DataRow(XmlValueKind.Percentage, "-0", "0%")]
    [DataRow(XmlValueKind.HexColor, "red", "red", DisplayName = "what is not a value of the type stays as it is")]
    public void Normalize_Value_GivesAValidFormOfItsType(XmlValueKind kind, string value, string expected)
    {
        Assert.AreEqual(expected, ValueNormalizers.Normalize(kind, value));
        Assert.AreEqual(expected, ValueNormalizers.Normalize(kind, expected));
    }

    [TestMethod]
    [Requirement("FR-TST-118")]
    [DataRow("33.3333%", "33333")]
    [DataRow("33.3335%", "33334", DisplayName = "a tie goes away from zero")]
    [DataRow("-33.3335%", "-33334", DisplayName = "a negative tie goes away from zero")]
    [DataRow("33.33349999%", "33333")]
    [DataRow("0.0004%", "0")]
    public void RoundToModelPrecision_Percentage_GivesWholeThousandths(string value, string expected)
    {
        Assert.AreEqual(ValueNormalizers.Normalize(XmlValueKind.Percentage, expected), ValueNormalizers.RoundToModelPrecision(XmlValueKind.Percentage, value));
    }

    [TestMethod]
    [Requirement("FR-TST-118")]
    public void RoundToModelPrecision_OtherTypesAndText_HaveNone()
    {
        Assert.IsNull(ValueNormalizers.RoundToModelPrecision(XmlValueKind.Double, "1.23456"));
        Assert.IsNull(ValueNormalizers.RoundToModelPrecision(XmlValueKind.Percentage, "half"));
    }

    [TestMethod]
    [Requirement("FR-TST-118")]
    public void IsWithinTolerance_IsExactAtTheBoundaryAndForNumbersOnly()
    {
        Assert.IsTrue(ValueNormalizers.IsWithinTolerance(XmlValueKind.Integer, "100", "101", 1));
        Assert.IsFalse(ValueNormalizers.IsWithinTolerance(XmlValueKind.Integer, "100", "102", 1));
        Assert.IsTrue(ValueNormalizers.IsWithinTolerance(XmlValueKind.Double, "0.1", "0.3", 0.2m), "As doubles the difference would be more than 0.2.");
        Assert.IsFalse(ValueNormalizers.IsWithinTolerance(XmlValueKind.Decimal, "0", "1.00000000000000000000000000000000001", 1));
        Assert.IsFalse(ValueNormalizers.IsWithinTolerance(XmlValueKind.Double, "1E999999", "0", 1));
        Assert.IsFalse(ValueNormalizers.IsWithinTolerance(XmlValueKind.Text, "1", "1", 1), "Text is not a number.");
        Assert.IsFalse(ValueNormalizers.IsWithinTolerance(XmlValueKind.Integer, "indefinite", "1", 1));
    }

    [TestMethod]
    [Requirement("FR-TST-117")]
    public void NamespaceSet_ComparesNamespacesAndNotPrefixes()
    {
        NormalizedXmlElement one = NormalizedXmlReader.Read(new StringReader("<x xmlns:a='urn:1' xmlns:b='urn:2'/>")).Root;
        NormalizedXmlElement other = NormalizedXmlReader.Read(new StringReader("<x xmlns:a='urn:2' xmlns:c='urn:1'/>")).Root;

        Assert.AreEqual(ValueNormalizers.NamespaceSet("a b", one), ValueNormalizers.NamespaceSet(" a  c a", other));
        Assert.AreNotEqual(ValueNormalizers.NamespaceSet("a", one), ValueNormalizers.NamespaceSet("a", other), "The same prefix for another namespace.");
        Assert.AreNotEqual(ValueNormalizers.NamespaceSet("a", one), ValueNormalizers.NamespaceSet("a b", one));
        StringAssert.Contains(ValueNormalizers.NamespaceSet("q", one), "unbound prefix 'q'");
    }

    // ---- the tables of the repository ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Default_Types_ServeBothConformanceClassesAndNothingElse()
    {
        NormalizationProfile profile = NormalizationProfile.Default;

        Assert.AreEqual(XmlValueKind.Integer, profile.GetAttributeKind(s_a + "off", "x"));
        Assert.AreEqual(XmlValueKind.Integer, profile.GetAttributeKind(s_aStrict + "off", "x"));
        Assert.AreEqual(XmlValueKind.HexColor, profile.GetAttributeKind(s_a + "srgbClr", "val"));
        Assert.AreEqual(XmlValueKind.Text, profile.GetAttributeKind(s_a + "schemeClr", "val"), "The same attribute name of another element.");
        Assert.AreEqual(XmlValueKind.Text, profile.GetAttributeKind(s_p + "off", "x"), "The same local names in another namespace.");
        Assert.AreEqual(XmlValueKind.RelationshipId, profile.GetAttributeKind("{urn:any}thing", s_r + "whatever"));
        Assert.AreEqual(XmlValueKind.Text, profile.GetAttributeKind("{urn:any}thing", "id"));
    }

    [TestMethod]
    [Requirement("FR-TST-111")]
    public void Default_SchemaDefaults_AreTheValuesOfTheSchema()
    {
        NormalizationProfile profile = NormalizationProfile.Default;

        // ECMA-376 Part 1, pml.xsd CT_Placeholder and dml-main.xsd CT_OuterShadowEffect, written out here.
        Assert.AreEqual("obj", profile.GetDefault(s_p + "ph", "type"));
        Assert.AreEqual("0", profile.GetDefault(s_p + "ph", "idx"));
        Assert.AreEqual(ValueNormalizers.Normalize(XmlValueKind.Percentage, "100%"), profile.GetDefault(s_a + "outerShdw", "sx"));
        Assert.AreEqual("1", profile.GetDefault(s_a + "outerShdw", "rotWithShape"));
        Assert.IsNull(profile.GetDefault(s_a + "rPr", "cap"), "An absent cap is inherited.");
        Assert.IsNull(profile.GetDefault(s_a + "ln", "w"), "The schema states no default.");
        Assert.IsNull(profile.GetDefault(s_p + "cNvPr", "descr"), "The loss of an empty alternative text must be seen.");
    }

    // ---- wrong files ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-TST-010")]
    [DataRow("{", "test.json", DisplayName = "not JSON")]
    [DataRow("{\"rule\":[]}", "unknown property 'rule'", DisplayName = "misspelt section")]
    [DataRow("{\"types\":[{\"source\":\"s\",\"elements\":[\"q:a\"],\"attributes\":{\"x\":\"integer\"}}]}", "prefix", DisplayName = "unknown prefix")]
    [DataRow("{\"types\":[{\"source\":\"s\",\"elements\":[\"a\"],\"attributes\":{\"x\":\"int\"}}]}", "'int' is not", DisplayName = "unknown type")]
    [DataRow("{\"types\":[{\"source\":\"s\",\"elements\":[\"a\"],\"attributes\":{\"x\":\"1\"}}]}", "'1' is not", DisplayName = "a type by number")]
    [DataRow("{\"types\":[{\"source\":\"s\",\"elements\":[\"*\"],\"attributes\":{\"id\":\"integer\"}}]}", "no namespace", DisplayName = "an unqualified attribute for every element")]
    [DataRow("{\"types\":[{\"elements\":[\"a\"],\"attributes\":{\"x\":\"integer\"}}]}", "'source'", DisplayName = "a type without a source")]
    [DataRow("{\"types\":[{\"source\":\"s\",\"elements\":[\"a\",\"a\"],\"attributes\":{\"x\":\"integer\"}}]}", "has a type already", DisplayName = "a type twice")]
    [DataRow("{\"defaults\":[{\"source\":\"s\",\"elements\":[\"a\"],\"attributes\":{\"x\":\"1\"}}]}", "'chapter'", DisplayName = "a default without a chapter")]
    [DataRow("{\"notDefaults\":[{\"elements\":[\"a\"],\"attributes\":[\"x\"],\"reason\":\"inherited\"}],\"defaults\":[{\"source\":\"s\",\"chapter\":9,\"elements\":[\"a\"],\"attributes\":{\"x\":\"1\"}}]}", "inherited", DisplayName = "a refused default")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":21,\"normalization\":\"typedValues\",\"scope\":{\"contentTypes\":[\"*\"]},\"description\":\"d\"}]}", "'justification'", DisplayName = "a rule without a reason")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":22,\"normalization\":\"typedValues\",\"scope\":{\"contentTypes\":[\"*\"]},\"description\":\"d\",\"justification\":\"j\"}]}", "owning chapter", DisplayName = "a rule ID of another chapter")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":21,\"normalization\":\"typedValues\",\"scope\":{},\"description\":\"d\",\"justification\":\"j\"}]}", "scope is empty", DisplayName = "an empty scope")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":21,\"normalization\":\"unorderedChildren\",\"scope\":{\"elements\":[\"*\"]},\"description\":\"d\",\"justification\":\"j\"}]}", "must name its elements", DisplayName = "no order anywhere")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":21,\"normalization\":\"tolerance\",\"scope\":{\"elements\":[\"a\"]},\"tolerance\":1,\"description\":\"d\",\"justification\":\"j\"}]}", "must name its elements", DisplayName = "a tolerance for every attribute")]
    [DataRow("{\"rules\":[{\"id\":\"NR-21-01\",\"chapter\":21,\"normalization\":\"tolerance\",\"scope\":{\"elements\":[\"a\"],\"attributes\":[\"x\"]},\"description\":\"d\",\"justification\":\"j\"}]}", "'tolerance' is a number", DisplayName = "a tolerance without a number")]
    public void Parse_WrongFile_IsAnErrorThatNamesTheProblem(string json, string message)
    {
        StringAssert.Contains(Assert.ThrowsExactly<NormalizationProfileException>(() => Profile(json)).Message, message);
    }

    [TestMethod]
    public void With_AContradictionToTheRepositoryTables_IsAnError()
    {
        Assert.ThrowsExactly<NormalizationProfileException>(() => NormalizationProfile.Default.With(
            "more.json",
            "{\"types\":[{\"source\":\"s\",\"elements\":[\"a:off\"],\"attributes\":{\"x\":\"decimal\"}}]}"));
        Assert.ThrowsExactly<ArgumentException>(() => NormalizationProfile.Default.Without("NR-36-99"));
    }
}
