// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Testing.Tests.Xml;

/// <summary>T36.03.01: what the normalized tree keeps and what it leaves out.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class NormalizedTreeTests
{
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private static readonly XNamespace s_u = "urn:u";

    // Every element of urn:u may have element-only content; those of other namespaces are not known to.
    private static NormalizedXmlTree Read(string xml)
    {
        return NormalizedXmlReader.Read(new StringReader(xml), static name => name.Namespace == s_u);
    }

    private static string Texts(NormalizedXmlElement element)
    {
        return string.Join('|', element.Nodes.Select(static n => n is NormalizedXmlText text ? "'" + text.Value + "'" : ((NormalizedXmlElement)n).Name.LocalName));
    }

    [TestMethod]
    [Requirement("FR-TST-110")]
    public void Read_PrefixedAndDefaultNamespaces_GiveTheSameExpandedNames()
    {
        NormalizedXmlElement prefixed = Read("<x:a xmlns:x='urn:u' xmlns:y='urn:y' y:k='1' k='2'><x:b/></x:a>").Root;
        NormalizedXmlElement unprefixed = Read("<a xmlns='urn:u' xmlns:z='urn:y' z:k='1' k='2'><b/></a>").Root;

        Assert.AreEqual(s_u + "a", prefixed.Name);
        Assert.AreEqual(prefixed.Name, unprefixed.Name);
        Assert.AreEqual(((NormalizedXmlElement)prefixed.Nodes[0]).Name, ((NormalizedXmlElement)unprefixed.Nodes[0]).Name);
        XName[] expected = [XName.Get("k", "urn:y"), XName.Get("k")];
        CollectionAssert.AreEqual(expected, prefixed.Attributes.Select(static x => x.Name).ToArray(), "Namespace declarations are not attributes, and an attribute without a prefix has no namespace.");
        CollectionAssert.AreEqual(expected, unprefixed.Attributes.Select(static x => x.Name).ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-110")]
    public void ResolvePrefix_UsesTheNearestDeclaration()
    {
        NormalizedXmlElement root = Read("<a xmlns='urn:u' xmlns:p='urn:1'><b xmlns:p='urn:2'/></a>").Root;
        var child = (NormalizedXmlElement)root.Nodes[0];

        Assert.AreEqual("urn:1", root.ResolvePrefix("p"));
        Assert.AreEqual("urn:2", child.ResolvePrefix("p"));
        Assert.AreEqual("urn:u", child.ResolvePrefix(string.Empty));
        Assert.IsNull(child.ResolvePrefix("q"));
    }

    [TestMethod]
    [Requirement("FR-TST-114")]
    [DataRow("<a xmlns='urn:u'>\n  <b/>\t<c/>\r\n</a>", "b|c", DisplayName = "dropped between the elements of element-only content")]
    [DataRow("<a xmlns='urn:u'> <b/>x<c/> </a>", "' '|b|'x'|c|' '", DisplayName = "kept in mixed content")]
    [DataRow("<a xmlns='urn:u'>  </a>", "'  '", DisplayName = "kept in an element without child elements, such as a:t")]
    [DataRow("<a xmlns='urn:u' xml:space='preserve'> <b/></a>", "' '|b", DisplayName = "kept under xml:space=preserve")]
    [DataRow("<a xmlns='urn:other'> <b/></a>", "' '|b", DisplayName = "kept in a vocabulary whose content models are not known")]
    [DataRow("<a xmlns='urn:u'>\u00A0<b/></a>", "'\u00A0'|b", DisplayName = "a no-break space is text")]
    public void Read_Whitespace_FollowsTheContent(string xml, string expected)
    {
        Assert.AreEqual(expected, Texts(Read(xml).Root));
    }

    [TestMethod]
    [Requirement("FR-TST-114")]
    public void Read_XmlSpace_IsInheritedAndCanBeSwitchedBack()
    {
        NormalizedXmlElement root = Read("<a xmlns='urn:u' xml:space='preserve'><b> <d/></b><c xml:space='default'> <d/></c></a>").Root;

        Assert.AreEqual("' '|d", Texts((NormalizedXmlElement)root.Nodes[0]));
        Assert.AreEqual("d", Texts((NormalizedXmlElement)root.Nodes[1]));
        Assert.AreEqual(1, ((NormalizedXmlElement)root.Nodes[1]).IgnoredWhitespace, "What was dropped is counted, so the diff can name the rule.");
        Assert.HasCount(1, root.Attributes, "xml:space itself stays an attribute.");
    }

    [TestMethod]
    [Requirement("FR-TST-114")]
    public void Read_WithoutAListOfElements_KeepsAllWhitespace()
    {
        Assert.AreEqual("' '|b", Texts(NormalizedXmlReader.Read(new StringReader("<a> <b/></a>")).Root));
    }

    [TestMethod]
    [Requirement("FR-TST-115")]
    public void Read_CommentsInstructionsAndDeclaration_AreNotContentButStayReadable()
    {
        NormalizedXmlTree tree = Read("<?xml version='1.0' encoding='utf-8' standalone='yes'?><!--one--><a xmlns='urn:u'>te<!--two-->x<?pi data?>t<![CDATA[ &]]>&#33;</a>");

        Assert.AreEqual("'text &!'", Texts(tree.Root), "Text on both sides of a comment is one run, and CDATA and character references are text.");
        Assert.AreEqual("<!--one--><!--two--><?pi data?>", string.Concat(tree.IgnoredMarkup));
        StringAssert.Contains(tree.Declaration, "standalone='yes'");
    }

    [TestMethod]
    [Requirement("FR-TST-110")]
    public void Read_DocumentTypeDeclaration_IsRefused()
    {
        Assert.ThrowsExactly<XmlException>(() => Read("<!DOCTYPE a [<!ENTITY e 'x'>]><a>&e;</a>"));
    }

    [TestMethod]
    public void Read_NestingDeeperThanTheLimit_IsRefusedAndTheLimitIsNot()
    {
        string Nested(int depth)
        {
            return string.Concat(Enumerable.Repeat("<a>", depth)) + string.Concat(Enumerable.Repeat("</a>", depth));
        }

        Assert.IsNotNull(Read(Nested(NormalizedXmlReader.MaxDepth)).Root);
        Assert.ThrowsExactly<XmlException>(() => Read(Nested(NormalizedXmlReader.MaxDepth + 1)));
    }

    [TestMethod]
    public void Read_StreamInAnotherEncoding_GivesTheSameText()
    {
        const string Body = "<t xmlns='" + A + "'>é 中</t>";
        using var utf8 = new MemoryStream(Encoding.UTF8.GetBytes("<?xml version='1.0' encoding='UTF-8'?>" + Body));
        using var utf16 = new MemoryStream([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("<?xml version='1.0' encoding='UTF-16'?>" + Body)]);

        Assert.AreEqual("'é 中'", Texts(NormalizedXmlReader.Read(utf8).Root));
        Assert.AreEqual("'é 中'", Texts(NormalizedXmlReader.Read(utf16).Root));
        Assert.IsTrue(utf8.CanRead, "The stream is left open.");
    }
}
