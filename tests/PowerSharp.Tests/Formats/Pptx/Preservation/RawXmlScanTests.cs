// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
}
