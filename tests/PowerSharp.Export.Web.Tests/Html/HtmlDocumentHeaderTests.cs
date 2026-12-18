// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>
/// Tests of the page header (T30.01.05, FR-WEB-008, FR-WEB-010): the start of a page is written out character by character, it is UTF-8 without a byte
/// order mark, the page language comes from the option or the deck, and an element whose content has another language gets its own <c>lang</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-008")]
[Requirement("FR-WEB-010")]
public sealed class HtmlDocumentHeaderTests
{
    private static string Header(string language, string? version = "1.2.3")
    {
        var text = new StringWriter { NewLine = "\r\n" };
        using (var writer = new HtmlWriter(text))
        {
            _ = HtmlDocumentHeader.Write(writer, language, version);
            Assert.AreEqual(2, writer.OpenElementCount, "html and head stay open.");
        }

        return text.ToString();
    }

    [TestMethod]
    public void Write_StartsThePageWithDoctypeLanguageCharsetViewportAndGenerator()
    {
        string html = Header("en-US");

        Assert.AreEqual(
            "<!DOCTYPE html>\n<html lang=\"en-US\">\n<head>\n<meta charset=\"utf-8\">\n" +
            "<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n" +
            "<meta name=\"generator\" content=\"PowerSharp 1.2.3\">\n",
            html);
    }

    [TestMethod]
    public void Write_ToAStream_IsUtf8WithoutAByteOrderMarkAndUsesLineFeeds()
    {
        using var stream = new MemoryStream();
        using (var writer = new HtmlWriter(stream))
        {
            _ = HtmlDocumentHeader.Write(writer, "ja", "1.0.0");
            _ = writer.StartElement("title").Text("\u65E5\u672C\u8A9E").EndElement().EndAllElements();
        }

        byte[] bytes = stream.ToArray();
        CollectionAssert.AreEqual("<!DOCTYPE html>"u8.ToArray(), bytes[..15]);
        Assert.DoesNotContain((byte)'\r', bytes);
        string text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("<title>\u65E5\u672C\u8A9E</title>", text);
        Assert.IsTrue(text.EndsWith("</head></html>", StringComparison.Ordinal));
        // The charset declaration is within the first 1024 bytes, as HTML requires.
        Assert.IsLessThan(1024, Array.IndexOf(bytes, (byte)'>', Encoding.ASCII.GetString(bytes).IndexOf("<meta charset", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Write_WithoutAVersion_WritesTheVersionOfTheLibrary()
    {
        string html = Header("en", version: null);

        string version = HtmlDocumentHeader.ProductVersion;
        Assert.IsFalse(string.IsNullOrEmpty(version));
        Assert.DoesNotContain("+", version, "The build metadata after + is not part of the version.");
        Assert.Contains("<meta name=\"generator\" content=\"PowerSharp " + version + "\">\n", html);
        Assert.AreEqual("PowerSharp " + version, HtmlDocumentHeader.GeneratorContent());
        Assert.AreEqual("PowerSharp 4.5.6-beta.1", HtmlDocumentHeader.GeneratorContent("4.5.6-beta.1"));
    }

    [TestMethod]
    public void Write_EscapesTheVersionInTheGeneratorElement()
    {
        string html = Header("en", "1.0\"><script>alert(1)</script>");

        Assert.Contains("content=\"PowerSharp 1.0&quot;&gt;&lt;script&gt;alert(1)&lt;/script&gt;\"", html);
        Assert.DoesNotContain("<script>", html);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("en_US")]
    [DataRow("0409")]
    [DataRow("en US")]
    [DataRow("\"><script>")]
    [DataRow("en-")]
    public void Write_WithALanguageThatIsNotWellFormed_IsRefused(string language)
    {
        var text = new StringWriter();
        using var writer = new HtmlWriter(text);

        _ = Assert.ThrowsExactly<ArgumentException>(() => HtmlDocumentHeader.Write(writer, language));
        Assert.AreEqual(0, writer.OpenElementCount);
    }

    [TestMethod]
    public void Write_AfterSomethingWasWritten_IsRefused()
    {
        var text = new StringWriter();
        using var writer = new HtmlWriter(text);
        _ = writer.StartElement("div");

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => HtmlDocumentHeader.Write(writer, "en"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => HtmlDocumentHeader.Write(null!, "en"));
    }

    // ------------------------------------------------------------------ the language of the page and of elements

    [TestMethod]
    [DataRow("fr", "de", "fr")]
    [DataRow("zh-Hant-TW", "en", "zh-Hant-TW")]
    [DataRow("", "de-AT", "de-AT")]
    [DataRow(null, "de-AT", "de-AT")]
    [DataRow(null, null, "en")]
    [DataRow("", "", "en")]
    [DataRow("en_US", "pt-BR", "pt-BR")]
    [DataRow(null, "0409", "en")]
    [DataRow(null, "x-private", "x-private")]
    [DataRow("a b", "c d", "en")]
    public void ResolveLanguage_TakesTheOptionThenTheDeckThenEnglish(string? option, string? deck, string expected)
    {
        Assert.AreEqual(expected, HtmlDocumentHeader.ResolveLanguage(option, deck));
    }

    [TestMethod]
    [DataRow("de", "en", "de")]
    [DataRow("en-GB", "en-US", "en-GB")]
    [DataRow("en", "en-US", "en")]
    [DataRow("ar-EG", "en", "ar-EG")]
    [DataRow("EN", "en", null)]
    [DataRow("en-us", "en-US", null)]
    [DataRow("en-US", "en-US", null)]
    [DataRow(null, "en", null)]
    [DataRow("", "en", null)]
    [DataRow("0409", "en", null)]
    [DataRow("en_US", "de", null)]
    [DataRow("\" onload=\"x", "de", null)]
    public void ElementLanguage_IsWrittenOnlyWhenTheContentLanguageDiffers(string? content, string page, string? expected)
    {
        Assert.AreEqual(expected, HtmlDocumentHeader.ElementLanguage(content, page));
    }

    [TestMethod]
    public void ElementLanguage_WithoutAPageLanguage_Throws()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => HtmlDocumentHeader.ElementLanguage("de", null!));
    }

    [TestMethod]
    public void AnElementLanguage_WrittenThroughTheWriter_IsEscapedLikeAnyAttribute()
    {
        var text = new StringWriter();
        using (var writer = new HtmlWriter(text))
        {
            string? lang = HtmlDocumentHeader.ElementLanguage("fr-CA", "en");
            _ = writer.StartElement("p").Attribute("lang", lang).Text("Bonjour").EndElement();
        }

        Assert.AreEqual("<p lang=\"fr-CA\">Bonjour</p>", text.ToString());
    }
}
