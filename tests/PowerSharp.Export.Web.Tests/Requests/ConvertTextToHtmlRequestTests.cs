// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Requests;

/// <summary><c>convertTextToHtml</c> (T30.26.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-344")]
public sealed class ConvertTextToHtmlRequestTests
{
    [TestMethod]
    [DataRow("/shape:{0}")]
    [DataRow("/shape:{0}/text")]
    public void ShapeAndText_GiveTheWholeText(string target)
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"]);
        TextBody text = Text(deck, 1);
        _ = text.AddParagraph("C");

        JsonElement result = Run(deck, Target(deck, 1, target));

        string expected = text.ToHtml();
        Assert.AreEqual(expected, result.GetProperty("text").GetString());
        Assert.AreEqual("utf-8", result.GetProperty("encoding").GetString());
        Assert.AreEqual(Encoding.UTF8.GetByteCount(expected), result.GetProperty("byteLength").GetInt32());
    }

    [TestMethod]
    public void Paragraph_GivesOne_OrAsManyAsCount()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        TextBody text = Text(deck, 0);
        _ = text.AddParagraph("B");
        _ = text.AddParagraph("C");
        string second = Target(deck, 0, "/shape:{0}/text/para:1");

        Assert.AreEqual(text.ToHtml(1, 1), Run(deck, second).GetProperty("text").GetString());
        Assert.AreEqual(text.ToHtml(1, 2), Run(deck, second, ",\"count\":2").GetProperty("text").GetString());
        AssertError(Run(deck, second, ",\"count\":3"), "PSA3806", "/count", "1 to 2");
        AssertError(Run(deck, second, ",\"count\":0"), "PSA3806", "/count", "1 to 2");
        AssertError(Run(deck, Target(deck, 0, "/shape:{0}"), ",\"count\":1"), "PSA3805", "/count", "/para:");
    }

    [TestMethod]
    public void Options_AreThoseOfTheExporter()
    {
        using Presentation deck = HtmlDeck.Create(["A\u0416"]);
        TextBody text = Text(deck, 0);
        string target = Target(deck, 0, "/shape:{0}");

        foreach ((string name, TextInheritanceScope scope) in new[] { ("all", TextInheritanceScope.All), ("textBody", TextInheritanceScope.TextBody), ("paragraphOnly", TextInheritanceScope.ParagraphOnly) })
        {
            Assert.AreEqual(text.ToHtml(new TextToHtmlOptions { Inheritance = scope }), Run(deck, target, ",\"inheritance\":\"" + name + "\"").GetProperty("text").GetString());
        }

        JsonElement clipboard = Run(deck, target, ",\"clipboardHeader\":true");
        byte[] bytes = text.ToHtmlBytes(new TextToHtmlOptions { ClipboardFragmentHeader = true });
        Assert.AreEqual(Encoding.UTF8.GetString(bytes), clipboard.GetProperty("text").GetString());
        Assert.AreEqual(bytes.Length, clipboard.GetProperty("byteLength").GetInt32());

        JsonElement western = Run(deck, target, ",\"encoding\":\"windows-1252\",\"mathAsMathML\":false");
        Assert.Contains("A&#", western.GetProperty("text").GetString()!);
        Assert.AreEqual("windows-1252", western.GetProperty("encoding").GetString());
        Assert.AreEqual(western.GetProperty("text").GetString()!.Length, western.GetProperty("byteLength").GetInt32());

        JsonElement wide = Run(deck, target, ",\"encoding\":\"utf-16\"");
        Assert.AreEqual(wide.GetProperty("text").GetString()!.Length * 2, wide.GetProperty("byteLength").GetInt32());
    }

    [TestMethod]
    public void TargetWithoutText_NamesTheNearestText()
    {
        using Presentation deck = HtmlDeck.Create(["A", "B"], []);
        _ = deck.Slides[0].Shapes.Shapes.AddLine(default, new Point2D(Length.FromPoints(50), Length.FromPoints(50)));
        _ = deck.Slides[1].Shapes.Shapes.AddLine(default, new Point2D(Length.FromPoints(50), Length.FromPoints(50)));

        JsonElement near = Run(deck, Target(deck, 2, "/shape:{0}"));
        AssertError(near, "PSA3005", "/target", ElementRefOf(deck, 0, 1));
        Assert.AreEqual(ElementRefOf(deck, 0, 2), near.GetProperty("error").GetProperty("target").GetString());

        AssertError(Run(deck, ElementRefOf(deck, 1, 0)), "PSA3005", "/target", "No shape of this page has text");
    }

    [TestMethod]
    public void WrongRequests_AreRefused_WithoutAnException()
    {
        using Presentation deck = HtmlDeck.Create(["A"]);
        string target = Target(deck, 0, "/shape:{0}");
        string slide = target[..target.IndexOf('/', StringComparison.Ordinal)];

        AssertError(Run(deck, slide + "/shape:9999"), "PSA3803", "/target", slide);
        AssertError(Run(deck, slide), "PSA3804", "/target", "ref of a shape with text");
        AssertError(Run(deck, target + "/text/para:0/run:0"), "PSA3804", "/target", "paragraph with count");
        AssertError(Run(deck, target + "/text@0..1"), "PSA3804", "/target", "paragraph with count");
        AssertError(Run(deck, "the title"), "PSA3805", "/target", "deck view");
        AssertError(Run(deck, target, ",\"encoding\":\"klingon\""), "PSA3805", "/encoding", "UTF-8");
        AssertError(Run(deck, target, ",\"encoding\":\"utf-16\",\"clipboardHeader\":true"), "PSA3805", "/encoding", "Leave encoding out");
        AssertError(Run(deck, target, ",\"inheritance\":\"none\""), "PSA3805", "/inheritance", "paragraphOnly");
        AssertError(Run(deck, target, ",\"resourcePolicy\":{}"), "PSA3805", "/resourcePolicy", "clipboardHeader");
        AssertError(ConvertTextToHtmlRequest.Execute(deck, Parse("{}")), "PSA3805", string.Empty, "target");
        AssertError(ConvertTextToHtmlRequest.Execute(deck, Parse("[]")), "PSA3805", string.Empty, "object");
    }

    internal static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    internal static void AssertError(JsonElement result, string code, string pointer, string says)
    {
        JsonElement error = result.GetProperty("error");
        Assert.AreEqual(code, error.GetProperty("code").GetString(), result.GetRawText());
        Assert.AreEqual(pointer, error.GetProperty("jsonPointer").GetString());
        Assert.Contains(says, error.GetRawText());
    }

    private static JsonElement Run(Presentation deck, string target, string more = "")
    {
        return ConvertTextToHtmlRequest.Execute(deck, Parse("{\"target\":\"" + target + "\"" + more + "}"));
    }

    private static TextBody Text(Presentation deck, int shape)
    {
        return HtmlDeck.Shape(deck, 0, shape).TextBody!;
    }

    private static string Target(Presentation deck, int shape, string pattern)
    {
        string whole = ElementRefOf(deck, 0, shape);
        return whole + pattern["/shape:{0}".Length..];
    }

    private static string ElementRefOf(Presentation deck, int slide, int shape)
    {
        return AgentInterface.ElementRef.Of(deck.Slides[slide].Shapes.Shapes[shape]).ToString();
    }
}
