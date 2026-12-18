// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Testing;

namespace PowerSharp.Export.Web.Tests.Html;

/// <summary>
/// Tests of the HTML writer (T30.01.02, FR-WEB-009, FR-WEB-004, FR-WEB-007): lowercase names, void elements without end tags, double-quoted
/// attributes in a fixed order that does not depend on the order of the calls, escaping in every position, and the refusals that keep a page from
/// holding an event handler or a script that can be closed from inside. The expected markup is written out character by character.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-009")]
[Requirement("FR-WEB-004")]
public sealed class HtmlWriterTests
{
    private static string Write(Action<HtmlWriter> build)
    {
        var text = new StringWriter { NewLine = "\r\n" };
        using (var writer = new HtmlWriter(text))
        {
            build(writer);
        }

        return text.ToString();
    }

    [TestMethod]
    public void Document_WritesDoctypeLowercaseNamesVoidElementsAndDoubleQuotedAttributes()
    {
        string html = Write(w =>
        {
            w.WriteDoctype();
            w.StartElement("html").Attribute("lang", "en");
            w.StartElement("head");
            w.StartElement("meta").Attribute("charset", "utf-8").EndElement();
            w.StartElement("title").Text("A & B").EndElement();
            w.EndElement();
            w.StartElement("body");
            w.StartElement("p").Attribute("id", "y").Attribute("class", "x").Text("hi");
            w.StartElement("br").EndElement();
            w.Text("there").EndElement();
            w.StartElement("img").Attribute("src", "a.png").Attribute("alt", string.Empty).EndElement();
            w.EndAllElements();
        });

        Assert.AreEqual(
            "<!DOCTYPE html>\n<html lang=\"en\"><head><meta charset=\"utf-8\"><title>A &amp; B</title></head><body><p id=\"y\" class=\"x\">hi<br>there</p><img alt=\"\" src=\"a.png\"></body></html>",
            html);
    }

    [TestMethod]
    public void Attributes_AreWrittenInAFixedOrder_WhateverTheOrderOfTheCalls()
    {
        const string Expected = "<a id=\"i\" class=\"c\" aria-label=\"l\" data-x=\"1\" href=\"u\" title=\"t\">";
        string[] names = ["title", "href", "data-x", "aria-label", "class", "id"];
        string[] values = ["t", "u", "1", "l", "c", "i"];
        var random = new Random(5);

        for (int round = 0; round < 25; round++)
        {
            int[] order = [.. Enumerable.Range(0, names.Length).OrderBy(_ => random.Next())];
            string html = Write(w =>
            {
                w.StartElement("a");
                foreach (int i in order)
                {
                    w.Attribute(names[i], values[i]);
                }

                w.Text(string.Empty);
            });

            Assert.AreEqual(Expected, html, "Order " + string.Join(",", order));
        }
    }

    [TestMethod]
    public void BooleanAttribute_IsTheBareName_InTheSameOrder()
    {
        string html = Write(w => w.StartElement("input").Attribute("type", "checkbox").BooleanAttribute("disabled").BooleanAttribute("checked").EndElement());

        Assert.AreEqual("<input checked disabled type=\"checkbox\">", html);
    }

    [TestMethod]
    public void Attribute_HostileValue_StaysInsideItsQuotes()
    {
        string html = Write(w => w.StartElement("p").Attribute("title", "\" onmouseover=\"alert(1)").Text("x").EndElement());

        Assert.AreEqual("<p title=\"&quot; onmouseover=&quot;alert(1)\">x</p>", html);
    }

    [TestMethod]
    public void UrlAttribute_EncodesTheUrl()
    {
        string html = Write(w => w.StartElement("a").UrlAttribute("href", "https://x.example/a b?x=1&y=\u00E9").Text("l").EndElement());

        Assert.AreEqual("<a href=\"https://x.example/a%20b?x=1&amp;y=%C3%A9\">l</a>", html);
    }

    [TestMethod]
    public void Text_IsEscaped_AndRawIsNot()
    {
        string html = Write(w => w.StartElement("div").Text("<b>&</b>").Raw("<svg viewBox=\"0 0 1 1\"></svg>").NewLine().EndElement());

        Assert.AreEqual("<div>&lt;b&gt;&amp;&lt;/b&gt;<svg viewBox=\"0 0 1 1\"></svg>\n</div>", html);
    }

    [TestMethod]
    public void NewLine_IsLineFeed_EvenWhenTheTextWriterUsesCarriageReturnLineFeed()
    {
        string html = Write(w => w.StartElement("p").Text("a\r\nb").EndElement().NewLine());

        Assert.AreEqual("<p>a\nb</p>\n", html);
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    [DataRow("DIV")]
    [DataRow("Div")]
    [DataRow("")]
    [DataRow("1a")]
    [DataRow("-a")]
    [DataRow("a b")]
    [DataRow("a_b")]
    [DataRow("a<b")]
    [DataRow("a>")]
    [DataRow("a/b")]
    [DataRow("a\"")]
    [DataRow("caf\u00E9")]
    public void StartElement_InvalidName_IsRefused(string name)
    {
        var writer = new HtmlWriter(new StringWriter());

        Assert.ThrowsExactly<ArgumentException>(() => writer.StartElement(name));
    }

    [TestMethod]
    [DataRow("a")]
    [DataRow("h1")]
    [DataRow("my-element")]
    public void StartElement_ValidName_IsAccepted(string name)
    {
        Assert.AreEqual("<" + name + "></" + name + ">", Write(w => w.StartElement(name).EndElement()));
    }

    [TestMethod]
    [DataRow("onclick")]
    [DataRow("onerror")]
    [DataRow("onload")]
    [DataRow("onmouseover")]
    [DataRow("on")]
    [DataRow("onx-y")]
    public void Attribute_EventHandlerName_IsAlwaysRefused(string name)
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.StartElement("p");

        Assert.ThrowsExactly<ArgumentException>(() => writer.Attribute(name, "alert(1)"));
        Assert.ThrowsExactly<ArgumentException>(() => writer.BooleanAttribute(name));
        Assert.ThrowsExactly<ArgumentException>(() => writer.UrlAttribute(name, "x"));
    }

    [TestMethod]
    [DataRow("ONCLICK")]
    [DataRow("Title")]
    [DataRow("")]
    [DataRow("1x")]
    [DataRow("a b")]
    [DataRow("a=b")]
    [DataRow("a\"")]
    [DataRow("a>")]
    [DataRow("a/")]
    public void Attribute_InvalidName_IsRefused(string name)
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.StartElement("p");

        Assert.ThrowsExactly<ArgumentException>(() => writer.Attribute(name, "v"));
    }

    [TestMethod]
    public void Attribute_NamesWithAllowedPunctuation_AreAccepted()
    {
        string html = Write(w => w.StartElement("p").Attribute("data-a.b_c:d", "v").Text(string.Empty));

        Assert.AreEqual("<p data-a.b_c:d=\"v\">", html);
    }

    [TestMethod]
    public void Attribute_Twice_IsRefused()
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.StartElement("p").Attribute("id", "a");

        Assert.ThrowsExactly<ArgumentException>(() => writer.Attribute("id", "b"));
        Assert.ThrowsExactly<ArgumentException>(() => writer.BooleanAttribute("id"));
    }

    [TestMethod]
    public void Attribute_AfterContentOrWithoutAnElement_IsAnInvalidOperation()
    {
        var writer = new HtmlWriter(new StringWriter());
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Attribute("id", "a"));

        writer.StartElement("p").Text("x");
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Attribute("id", "a"));
    }

    // ------------------------------------------------------------------ structure

    [TestMethod]
    public void VoidElement_CannotHaveContent()
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.StartElement("br");

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Text("x"));
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.Raw("<b></b>"));
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.StartElement("span"));
    }

    [TestMethod]
    [DataRow("area")]
    [DataRow("base")]
    [DataRow("br")]
    [DataRow("col")]
    [DataRow("embed")]
    [DataRow("hr")]
    [DataRow("img")]
    [DataRow("input")]
    [DataRow("link")]
    [DataRow("meta")]
    [DataRow("source")]
    [DataRow("track")]
    [DataRow("wbr")]
    public void VoidElements_HaveNoEndTagAndNoSlash(string name)
    {
        Assert.AreEqual("<" + name + ">", Write(w => w.StartElement(name).EndElement()));
        Assert.IsTrue(HtmlWriter.IsVoidElement(name));
    }

    [TestMethod]
    public void NonVoidElements_AlwaysHaveAnEndTag_EvenWhenEmpty()
    {
        Assert.AreEqual("<div></div><span></span><p></p><td></td>", Write(w => w.StartElement("div").EndElement().StartElement("span").EndElement().StartElement("p").EndElement().StartElement("td").EndElement()));
        Assert.IsFalse(HtmlWriter.IsVoidElement("div"));
    }

    [TestMethod]
    public void EndElement_WithNothingOpen_IsAnInvalidOperation()
    {
        var writer = new HtmlWriter(new StringWriter());

        Assert.ThrowsExactly<InvalidOperationException>(() => writer.EndElement());
        writer.StartElement("p").EndElement();
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.EndElement());
    }

    [TestMethod]
    public void EndAllElements_ClosesInnermostFirst_AndCountsThem()
    {
        var text = new StringWriter();
        var writer = new HtmlWriter(text);
        writer.StartElement("div").StartElement("ul").StartElement("li").Text("x");

        Assert.AreEqual(3, writer.OpenElementCount);
        Assert.AreEqual(3, writer.EndAllElements());
        Assert.AreEqual(0, writer.OpenElementCount);
        Assert.AreEqual(0, writer.EndAllElements());
        Assert.AreEqual("<div><ul><li>x</li></ul></div>", text.ToString());
    }

    // ------------------------------------------------------------------ script and style

    [TestMethod]
    public void JsonScript_EscapesTheJson_AndOrdersIdBeforeType()
    {
        string html = Write(w => w.JsonScript("ps-timeline", "{\"t\":\"</script><!--&\u2028\"}"));

        Assert.AreEqual("<script id=\"ps-timeline\" type=\"application/json\">{\"t\":\"\\u003c/script\\u003e\\u003c!--\\u0026\\u2028\"}</script>", html);
    }

    [TestMethod]
    public void JsonScript_WithoutId_HasOnlyTheType()
    {
        Assert.AreEqual("<script type=\"application/json\">{}</script>", Write(w => w.JsonScript(null, "{}")));
    }

    [TestMethod]
    public void JsonScript_Hostile_ProducesNoSecondScriptEndOrComment()
    {
        string html = Write(w => w.StartElement("body").JsonScript("d", "[\"</script><script>alert(1)</script>\",\"<!--\",\"<script>\"]").EndElement());
        string inner = html["<body><script id=\"d\" type=\"application/json\">".Length..^"</script></body>".Length];

        Assert.IsFalse(inner.Contains('<', StringComparison.Ordinal));
        Assert.AreEqual(1, CountOf(html, "</script"));
        Assert.AreEqual(0, CountOf(html, "<!--"));
    }

    private static int CountOf(string text, string needle)
    {
        int count = 0;
        for (int at = text.IndexOf(needle, StringComparison.OrdinalIgnoreCase); at >= 0; at = text.IndexOf(needle, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        return count;
    }

    [TestMethod]
    public void RawText_InScriptAndStyle_IsWrittenUnchanged()
    {
        string html = Write(w =>
        {
            w.StartElement("script").RawText("if (a < b && c > d) { x = \"</p>\"; }").EndElement();
            w.StartElement("style").RawText("a > b { content: \"&\"; }").EndElement();
        });

        Assert.AreEqual("<script>if (a < b && c > d) { x = \"</p>\"; }</script><style>a > b { content: \"&\"; }</style>", html);
    }

    [TestMethod]
    [DataRow("script", "x</script>y")]
    [DataRow("script", "x</SCRIPT>y")]
    [DataRow("script", "x</ScRiPt >y")]
    [DataRow("script", "x</script")]
    [DataRow("script", "<!-- x")]
    [DataRow("script", "x<!--")]
    [DataRow("style", "a{}</style><script>alert(1)</script>")]
    [DataRow("style", "</STYLE>")]
    [DataRow("style", "<!--")]
    public void RawText_ThatCouldEndTheElementOrOpenAComment_IsRefused(string element, string content)
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.StartElement(element);

        Assert.ThrowsExactly<ArgumentException>(() => writer.RawText(content));
    }

    [TestMethod]
    public void RawText_EndTagOfTheOtherRawElement_IsAllowed()
    {
        Assert.AreEqual("<script>x</style>y</script>", Write(w => w.StartElement("script").RawText("x</style>y").EndElement()));
    }

    [TestMethod]
    public void RawText_OutsideScriptAndStyle_IsAnInvalidOperation()
    {
        var writer = new HtmlWriter(new StringWriter());
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.RawText("x"));

        writer.StartElement("div");
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.RawText("x"));
    }

    [TestMethod]
    public void ScriptAndStyle_RefuseTextRawMarkupAndChildren()
    {
        foreach (string name in new[] { "script", "style" })
        {
            var writer = new HtmlWriter(new StringWriter());
            writer.StartElement(name);

            Assert.ThrowsExactly<InvalidOperationException>(() => writer.Text("x"), name);
            Assert.ThrowsExactly<InvalidOperationException>(() => writer.Raw("<b>"), name);
            Assert.ThrowsExactly<InvalidOperationException>(() => writer.StartElement("span"), name);
        }
    }

    // ------------------------------------------------------------------ output encoding

    [TestMethod]
    public void StreamOutput_IsUtf8WithoutByteOrderMark_AndKeepsTheStreamOpen()
    {
        using var stream = new MemoryStream();
        using (var writer = new HtmlWriter(stream))
        {
            writer.WriteDoctype();
            writer.StartElement("p").Text("caf\u00E9 \u65E5 \uD83D\uDE00").NewLine().EndElement();
        }

        Assert.IsTrue(stream.CanWrite, "The stream stays open.");
        byte[] bytes = stream.ToArray();
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("<!DOCTYPE html>\n<p>caf\u00E9 \u65E5 \uD83D\uDE00\n</p>"), bytes);
        Assert.AreNotEqual(0xEF, bytes[0], "No byte order mark.");
        Assert.IsFalse(bytes.Contains((byte)'\r'));
    }

    [TestMethod]
    public void Constructors_RefuseNullAndUnwritableStreams()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new HtmlWriter((Stream)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new HtmlWriter((TextWriter)null!));
        using var readOnly = new MemoryStream([], writable: false);
        Assert.ThrowsExactly<ArgumentException>(() => new HtmlWriter(readOnly));
    }

    [TestMethod]
    public void Dispose_Twice_IsHarmless()
    {
        var writer = new HtmlWriter(new StringWriter());
        writer.Dispose();
        writer.Dispose();
    }
}
