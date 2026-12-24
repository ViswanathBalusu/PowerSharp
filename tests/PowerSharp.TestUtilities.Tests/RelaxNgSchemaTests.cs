// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Testing.Tests;

/// <summary>Tests of <see cref="RelaxNgSchema"/> (T23.22.01, FR-ODP-431) on schemas small enough to say by hand which documents are valid.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-431")]
public sealed class RelaxNgSchemaTests
{
    private const string Grammar = """
        <grammar xmlns="http://relaxng.org/ns/structure/1.0" ns="urn:t" xmlns:t="urn:t" datatypeLibrary="http://www.w3.org/2001/XMLSchema-datatypes">
          <start><ref name="doc"/></start>
          <define name="doc"><element name="doc">{0}</element></define>
          <define name="item"><element name="item"><optional><attribute name="t:id"><data type="ID"/></attribute></optional><zeroOrMore><ref name="item"/></zeroOrMore></element></define>
        </grammar>
        """;

    private static IReadOnlyList<string> Validate(string content, string document)
    {
        var schema = RelaxNgSchema.Load(Encoding.UTF8.GetBytes(Grammar.Replace("{0}", content, StringComparison.Ordinal)));
        return schema.Validate(XElement.Parse(document, LoadOptions.PreserveWhitespace));
    }

    private static void Check(string content, string document, bool isValid)
    {
        IReadOnlyList<string> errors = Validate(content, document);
        Assert.AreEqual(isValid, errors.Count == 0, document + ": " + string.Join("; ", errors));
    }

    [TestMethod]
    [DataRow("<doc xmlns='urn:t'/>", true)]
    [DataRow("<doc xmlns='urn:t'><a/></doc>", false)]
    [DataRow("<doc xmlns='urn:t'><a/><b/></doc>", true)]
    [DataRow("<doc xmlns='urn:t'><b/><a/></doc>", false)]
    [DataRow("<doc xmlns='urn:t'> <a/> <!-- c --> <b/> </doc>", true)]
    [DataRow("<doc xmlns='urn:t'><a/>x<b/></doc>", false)]
    public void Group_HasAnOrderAndNoText(string document, bool isValid)
    {
        Check("<optional><element name='a'><empty/></element><element name='b'><empty/></element></optional>", document, isValid);
    }

    [TestMethod]
    [DataRow("<doc xmlns='urn:t'><b/><a/><b/></doc>", true)]
    [DataRow("<doc xmlns='urn:t'><b/></doc>", false)]
    [DataRow("<doc xmlns='urn:t'><a/><a/></doc>", false)]
    public void Interleave_AllowsAnyOrder(string document, bool isValid)
    {
        Check("<interleave><element name='a'><empty/></element><zeroOrMore><element name='b'><empty/></element></zeroOrMore></interleave>", document, isValid);
    }

    [TestMethod]
    [DataRow("<doc xmlns='urn:t'>x<a/>y</doc>", true)]
    [DataRow("<doc xmlns='urn:t'><a/></doc>", true)]
    [DataRow("<doc xmlns='urn:t'>x</doc>", false)]
    public void Mixed_TakesText(string document, bool isValid)
    {
        Check("<mixed><element name='a'><empty/></element></mixed>", document, isValid);
    }

    [TestMethod]
    [DataRow("", false)]
    [DataRow("n='1'", true)]
    [DataRow("n='11'", false)]
    [DataRow("n='x'", false)]
    [DataRow("n='1' m='on'", true)]
    [DataRow("n='1' m='onn'", false)]
    [DataRow("n='1' o='2'", false)]
    public void Attributes_HaveTypesAndMayBeRequired(string attributes, bool isValid)
    {
        Check(
            "<attribute name='n'><data type='integer'><param name='maxInclusive'>10</param></data></attribute><optional><attribute name='m'><choice><value>on</value><value>off</value></choice></attribute></optional>",
            "<doc xmlns='urn:t' " + attributes + "/>",
            isValid);
    }

    [TestMethod]
    [DataRow("1 2 3", true)]
    [DataRow(" 1  2 3 ", true)]
    [DataRow("1 2", false)]
    [DataRow("1 2 x", false)]
    public void List_SplitsAtWhitespace(string value, bool isValid)
    {
        Check("<list><data type='integer'/><data type='integer'/><data type='integer'/></list>", "<doc xmlns='urn:t'>" + value + "</doc>", isValid);
    }

    [TestMethod]
    [DataRow("-1.5cm", true)]
    [DataRow("1.5$", true)]
    [DataRow("1.5 cm", false)]
    public void Pattern_TakesADollarSignAsACharacter(string value, bool isValid)
    {
        Check("<data type='string'><param name='pattern'>-?[0-9]+(\\.[0-9]+)?(cm|$)</param></data>", "<doc xmlns='urn:t'>" + value + "</doc>", isValid);
    }

    [TestMethod]
    public void RecursiveDefinition_IsFollowedAndAPathNamesTheElement()
    {
        Check("<ref name='item'/>", "<doc xmlns='urn:t' xmlns:t='urn:t'><item t:id='a'><item><item/></item></item></doc>", true);

        IReadOnlyList<string> errors = Validate("<ref name='item'/>", "<doc xmlns='urn:t' xmlns:t='urn:t'><item><item/><item t:id='1'/><other/></item></doc>");

        Assert.HasCount(2, errors);
        Assert.Contains("item[1]/item[2]/@", errors[0].Replace("t:", string.Empty, StringComparison.Ordinal));
        Assert.Contains("the element is not allowed here; allowed: item", errors[1].Replace("t:", string.Empty, StringComparison.Ordinal));
    }

    [TestMethod]
    public void UnsupportedConstruct_IsRefusedAndNotIgnored()
    {
        _ = Assert.ThrowsExactly<NotSupportedException>(() => Validate("<externalRef href='x'/>", "<doc xmlns='urn:t'/>"));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => RelaxNgSchema.Load("<schema/>"u8.ToArray()));
        _ = Assert.ThrowsExactly<InvalidDataException>(() => Validate("<ref name='missing'/>", "<doc xmlns='urn:t'/>"));
    }
}
