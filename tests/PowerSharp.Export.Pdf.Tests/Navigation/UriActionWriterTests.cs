// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Navigation;
using PowerSharp.Testing;
namespace PowerSharp.Export.Pdf.Tests.Navigation;

[TestClass]
public sealed class UriActionWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-231")]
    [DataRow("https://example.com/a?b=1&c=%20#d", "https://example.com/a?b=1&c=%20#d")]
    [DataRow("https://ex\u00e4mple.com/stra\u00dfe a", "https://ex%C3%A4mple.com/stra%C3%9Fe%20a")]
    [DataRow("file:///C:/x/y.pdf", "file:///C:/x/y.pdf")]
    [DataRow("other deck.pptx", "other%20deck.pptx")]
    [DataRow(" http://a/<b>", "http://a/%3Cb%3E")]
    public void ToUri_PercentEncodesAnIri(string iri, string uri)
    {
        Assert.AreEqual(uri, UriActionWriter.ToUri(iri));
    }

    [TestMethod]
    [Requirement("FR-PDF-231")]
    [DataRow("javascript:alert(1)")]
    [DataRow("  JaVaScRiPt:alert(1)")]
    [DataRow("\tjava\nscript:alert(1)")]
    [DataRow("VBScript:x")]
    [DataRow(" DaTa:text/html,x")]
    [DataRow("")]
    public void ToUri_NeverWritesScriptsOrData(string target)
    {
        Assert.IsNull(UriActionWriter.ToUri(target));
    }

    [TestMethod]
    [Requirement("FR-PDF-234")]
    public void ToMailto_EncodesAddressAndSubject()
    {
        Assert.AreEqual("mailto:a+b@example.com?subject=Q%26A%20%3F%0D%0Ax", UriActionWriter.ToMailto("a+b@example.com", "Q&A ?\r\nx"));
        Assert.AreEqual("mailto:a%3Fcc%3Dz@example.com", UriActionWriter.ToMailto("a?cc=z@example.com", null));
    }
}
