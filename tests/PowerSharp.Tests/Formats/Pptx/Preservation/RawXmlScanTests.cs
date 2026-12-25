// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Linq;
using System.Xml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>What <see cref="RawXmlScan"/> reads from the text of a fragment, and what it leaves to a reader.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class RawXmlScanTests
{
    [TestMethod]
    [DataRow("<p:x xmlns:p=\"urn:p\"/>", "urn:p", "x", "p")]
    [DataRow("<x a=\"1\" xmlns=\"urn:d\"><y/></x>", "urn:d", "x", "")]
    [DataRow("<p:x xmlns:pp=\"urn:other\" xmlns:p=\"urn:p\">t</p:x>", "urn:p", "x", "p")]
    [DataRow("<p:x a=\" xmlns:p=\" b=\"urn:b\" xmlns:p=\"urn:p\"/>", "urn:p", "x", "p")]
    public void TryGetRootName_ReadsTheDeclarationOfTheStartTag(string xml, string namespaceUri, string localName, string prefix)
    {
        Assert.IsTrue(RawXmlScan.TryGetRootName(xml, out string? uri, out string? local, out string? before));
        Assert.AreEqual((namespaceUri, localName, prefix), (uri, local, before));
    }

    [TestMethod]
    [DataRow("<p:x/>")]
    [DataRow("<x/>")]
    [DataRow("<p:x xmlns:p=\"urn:a&amp;b\"/>")]
    [DataRow("<p:x  xmlns:p=\"urn:p\"/>")]
    [DataRow("<!-- a --><p:x xmlns:p=\"urn:p\"/>")]
    [DataRow("")]
    public void TryGetRootName_LeavesTheUnusualToAReader(string xml)
    {
        Assert.IsFalse(RawXmlScan.TryGetRootName(xml, out _, out _, out _));
    }

    [TestMethod]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:y id=\"7\"/></p:x>", true, 7U)]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:y name=\"id=\" r:id=\"5\" id=\"7\"/></p:x>", true, 7U)]
    [DataRow("<x><p:y xmlns:p=\"urn:p\" id=\"7\"/></x>", true, 7U)]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:y xmlns:p=\"urn:q\" id=\"7\"/></p:x>", false, 0U)]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:z/><p:y id=\"7\"/></p:x>", false, 0U)]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:y id=\"-7\"/></p:x>", false, 0U)]
    [DataRow("<p:x xmlns:p=\"urn:p\"/>", false, 0U)]
    public void TryGetFirstChildNumber_ReadsOnlyThatChild(string xml, bool found, uint expected)
    {
        Assert.AreEqual(found, RawXmlScan.TryGetFirstChildNumber(xml, "urn:p", "y", "id", out uint number));
        Assert.AreEqual(expected, number);
    }

    [TestMethod]
    [DataRow("<p:x xmlns:p=\"urn:p\"><p:y xmlns:p=\"urn:p\"/></p:x>", true)]
    [DataRow("<p:x xmlns:p=\"urn:p\"><q:y xmlns:q=\"urn:q\"/></p:x>", false)]
    [DataRow("<p:x xmlns:p=\"urn:p\">xmlns</p:x>", false)]
    [DataRow("<x/>", true)]
    public void DeclaresOnly_LooksAtEveryDeclaration(string xml, bool expected)
    {
        Assert.AreEqual(expected, RawXmlScan.DeclaresOnly(xml, static uri => uri == "urn:p"));
    }

    // A reader is what the scan stands for, so each text is put to both.
    [TestMethod]
    [DataRow("<a:t/>")]
    [DataRow("<o:m><m:oMath xmlns:m=\"urn:m\"><m:r w:x=\"1\"><a:t b='&lt;&amp;'>x &gt; y</a:t ></m:r><m:r\n/></m:oMath></o:m>")]
    [DataRow("<x xmlns=\"urn:x\"><y a:b=\"1\"/><y xmlns=\"urn:z\"/><y/></x>")]
    [DataRow("<x><a:y xmlns:a=\"urn:other\"/><a:y/><a:y xmlns:a=\"urn:a\"/></x>")]
    [DataRow("<x/><a:y/>")]
    [DataRow("<x a:_n-1.b=\"\"/>")]
    [DataRow("<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice xmlns:q=\"urn:q\" Requires=\" a  q\"><q:x/></mc:Choice><mc:Fallback/></mc:AlternateContent>")]
    public void TryGetNames_FindsWhatAReaderFinds(string xml)
    {
        PreservedNamespace[] outer = [new("a", "urn:a"), new("o", "urn:o"), new("w", "urn:w"), new("unused", "urn:unused")];
        (List<PreservedNamespace> names, List<string> declared, List<string> required) = ([], [], []);
        Assert.IsTrue(RawXmlScan.TryGetNames(xml, outer, names, declared, required));
        (string[] expectedNames, string[] expectedDeclared) = ReadNames(xml, outer);
        CollectionAssert.AreEqual(expectedNames, names.Select(static name => name.Prefix + "=" + name.NamespaceUri).Distinct().ToArray());
        CollectionAssert.AreEqual(expectedDeclared, declared);
        Assert.AreEqual(xml.Contains("Requires", StringComparison.Ordinal) ? "a q" : string.Empty, string.Join(' ', required));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("text")]
    [DataRow("<a:t>")]
    [DataRow("<a:t></a:u>")]
    [DataRow("<a:t/></a:t>")]
    [DataRow("<a:t b=\"1\" b=\"2\"/>")]
    [DataRow("<a:t b=\"1\"c=\"2\"/>")]
    [DataRow("<a:t b=\"<\"/>")]
    [DataRow("<a:t b=1/>")]
    [DataRow("<a:t b/>")]
    [DataRow("<a:t b=\"1")]
    [DataRow("<a:t b=\"1\"")]
    [DataRow("<a:t /x>")]
    [DataRow("<a:t>&#65;</a:t>")]
    [DataRow("<a:t>&other;</a:t>")]
    [DataRow("<a:t>]]></a:t>")]
    [DataRow("<a:t><!-- c --></a:t>")]
    [DataRow("<a:t><![CDATA[x]]></a:t>")]
    [DataRow("<a:t><?p?></a:t>")]
    [DataRow("<undeclared:t/>")]
    [DataRow("<a:t undeclared:b=\"1\"/>")]
    [DataRow("<a:t xml:space=\"preserve\"/>")]
    [DataRow("<a:t xmlns:p=\"\"/>")]
    [DataRow("<a:t xmlns:p=\"urn:p\" xmlns:p=\"urn:p\"/>")]
    [DataRow("<a:t xmlns:p=\"urn:&amp;\"/>")]
    [DataRow("<a:t><b mc:Ignorable=\"a\"/></a:t>")]
    [DataRow("<a:1/>")]
    [DataRow("<a:b:c/>")]
    [DataRow("<\u00e4/>")]
    public void TryGetNames_LeavesTheUnusualToAReader(string xml)
    {
        Assert.IsFalse(RawXmlScan.TryGetNames(xml, [new("a", "urn:a"), new("mc", "http://schemas.openxmlformats.org/markup-compatibility/2006")], [], [], []));
    }

    private static (string[] Names, string[] Declared) ReadNames(string xml, PreservedNamespace[] outer)
    {
        var table = new NameTable();
        var manager = new XmlNamespaceManager(table);
        foreach (PreservedNamespace declaration in outer)
        {
            manager.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
        }

        (List<string> names, List<string> declared) = ([], []);
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment }, new XmlParserContext(table, manager, null, XmlSpace.None));
        bool isFirst = true;
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            names.Add(reader.Prefix + "=" + reader.NamespaceURI);
            while (reader.MoveToNextAttribute())
            {
                if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
                {
                    if (isFirst)
                    {
                        declared.Add(reader.Prefix.Length == 0 ? string.Empty : reader.LocalName);
                    }
                }
                else if (reader.Prefix.Length != 0)
                {
                    names.Add(reader.Prefix + "=" + reader.NamespaceURI);
                }
            }

            isFirst = false;
        }

        return ([.. names.Distinct()], [.. declared]);
    }

    [TestMethod]
    [DataRow("<p:sp><p:cNvPr id=\"4\" name=\"cNvPr id=5\"/><a:t>cNvPr</a:t><cNvPr name=\"x\" id=\"7\"><a/></cNvPr></p:sp>", "4 7")]
    [DataRow("<p:cNvPr/><p:cNvPr name=\"a\"/><p:cNvPrX id=\"3\"/><p:cNvPr id=\"-1\"/><p:cNvPr r:id=\"9\"/>", "")]
    [DataRow("<p:cNvPr id=\"4294967295\"/><p:cNvPr id=\"4294967296\"/>", "4294967295")]
    [DataRow("<p:cNvPr id=\"1\"/><p:cNvPr id=\"&#49;\"/>", null)]
    [DataRow("<p:cNvPr id=\"1\"/><p:cNvPr id='2'/>", null)]
    [DataRow("<a><!-- <p:cNvPr id=\"1\"/> --></a>", null)]
    [DataRow("<a><![CDATA[<p:cNvPr id=\"1\"/>]]></a>", null)]
    public void TryGetIds_FindsTheNumbersOrLeavesThemToAReader(string xml, string? expected)
    {
        List<uint> ids = [99];

        Assert.AreEqual(expected is not null, RawXmlScan.TryGetIds(xml, "cNvPr", ids));
        Assert.AreEqual(("99 " + expected).TrimEnd(), string.Join(' ', ids));
    }
}
