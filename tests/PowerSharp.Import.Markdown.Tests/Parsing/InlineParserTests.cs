// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Import.Markdown.Tests.Conformance;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// Phase 2 of the CommonMark parsing strategy (T40.10.03): the inline tree. The inline sections of the CommonMark
// spec are covered by CommonMarkSpecExamplesTests; this class covers the tree shape, source spans through
// containers, the GFM inline extensions and the bounds of links.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
public sealed class InlineParserTests
{
    private static string Tree(string markdown, bool spans = false, InlineExtensions extensions = InlineExtensions.All)
    {
        return BlockTreeFormatter.Format(MarkdownParser.Parse(markdown, extensions: extensions).Document, spans);
    }

    private static void AssertTree(string expected, string markdown, bool spans = false, InlineExtensions extensions = InlineExtensions.All)
    {
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), Tree(markdown, spans, extensions));
    }

    private static string Html(string markdown, InlineExtensions extensions = InlineExtensions.All)
    {
        return TestHtmlRenderer.Render(MarkdownParser.Parse(markdown, extensions: extensions).Document);
    }

    // ---------------------------------------------------------------- tree shape and spans

    [TestMethod]
    public void Parse_OneLine_GivesNodesWithColumnSpans()
    {
        AssertTree(
            """
            document @1:1-1:9
              paragraph "a *b* `c`" @1:1-1:9
                text "a " @1:1-1:2
                emph @1:3-1:5
                  text "b" @1:4-1:4
                text " " @1:6-1:6
                code "c" @1:7-1:9
            """,
            "a *b* `c`",
            spans: true);
    }

    [TestMethod]
    public void Parse_LinesInsideABlockQuote_MapsSpansThroughTheContainerPrefix()
    {
        AssertTree(
            """
            document @1:1-3:3
              block_quote @1:1-3:3
                paragraph "x  \n*y*\nz" @1:3-3:3
                  text "x" @1:3-1:3
                  hardbreak @1:4-1:6
                  emph @2:3-2:5
                    text "y" @2:4-2:4
                  softbreak @2:6-2:6
                  text "z" @3:3-3:3
            """,
            "> x  \n> *y*\n> z",
            spans: true);
    }

    [TestMethod]
    public void Parse_LinkAndImage_SpanTheWholeConstruct()
    {
        AssertTree(
            """
            document @1:1-1:18
              paragraph "[a](b) ![x](y \"t\")" @1:1-1:18
                link "b" @1:1-1:6
                  text "a" @1:2-1:2
                text " " @1:7-1:7
                image "y" title="t" @1:8-1:18
                  text "x" @1:10-1:10
            """,
            "[a](b) ![x](y \"t\")",
            spans: true);
    }

    [TestMethod]
    public void Parse_EscapesAndReferences_MergeIntoOneTextNode()
    {
        AssertTree(
            """
            document @1:1-1:10
              paragraph "a\\*b&amp;c" @1:1-1:10
                text "a*b&c" @1:1-1:10
            """,
            "a\\*b&amp;c",
            spans: true);
    }

    [TestMethod]
    public void Parse_TaskListItem_KeepsTheMarkerBeforeTheInlines()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  paragraph "*done*"
                    task_marker checked
                    emph
                      text "done"
            """,
            "- [x] *done*");
    }

    [TestMethod]
    public void Parse_HeadingAndTableCells_GetInlines()
    {
        AssertTree(
            """
            document
              atx_heading 1 "*a* b"
                emph
                  text "a"
                text " b"
              table none,none
                table_row header
                  table_cell "**h**"
                    strong
                      text "h"
                  table_cell "i"
                    text "i"
                table_row
                  table_cell "`c`"
                    code "c"
                  table_cell "d"
                    text "d"
            """,
            "# *a* b #\n\n| **h** | i |\n|---|---|\n| `c` | d |");
    }

    [TestMethod]
    public void Parse_ReferenceLink_TakesDestinationAndTitleFromTheDefinition()
    {
        AssertTree(
            """
            document
              paragraph "[Foo] [bar][] [x][BAR]"
                link "/u" title="T"
                  text "Foo"
                text " "
                link "/v"
                  text "bar"
                text " "
                link "/v"
                  text "x"
              link_definition label="foo" "/u" title="T"
              link_definition label="Bar" "/v"
            """,
            "[Foo] [bar][] [x][BAR]\n\n[foo]: /u \"T\"\n[Bar]: /v");
    }

    [TestMethod]
    public void Parse_Autolinks_KeepKindDestinationAndText()
    {
        AssertTree(
            """
            document
              paragraph "<https://a.b/c> <me@x.org> <span a=\"1\">"
                autolink uri "https://a.b/c" "https://a.b/c"
                text " "
                autolink email "mailto:me@x.org" "me@x.org"
                text " "
                html_inline "<span a=\"1\">"
            """,
            "<https://a.b/c> <me@x.org> <span a=\"1\">");
    }

    [TestMethod]
    public void Parse_BlockParserOnly_LeavesNoInlineChildren()
    {
        BlockParseResult result = BlockParser.Parse("*a*");

        Assert.IsEmpty(result.Document.Children[0].Children);
    }

    // ---------------------------------------------------------------- bounds of links

    [TestMethod]
    public void Parse_LabelOf999Characters_IsALinkLabelAnd1000IsNot()
    {
        string ok = new('a', 999);
        string tooLong = new('a', 1000);

        Assert.AreEqual($"<p><a href=\"/u\">{ok}</a></p>\n", Html($"[{ok}]\n\n[{ok}]: /u"));
        Assert.AreEqual($"<p>[{tooLong}]</p>\n<p>[{tooLong}]: /u</p>\n", Html($"[{tooLong}]\n\n[{tooLong}]: /u"));
    }

    [TestMethod]
    public void Parse_DestinationParentheses_NestUpTo32Levels()
    {
        string nested32 = new string('(', 32) + "x" + new string(')', 32);
        string nested33 = new string('(', 33) + "x" + new string(')', 33);

        Assert.StartsWith("<p><a href=\"", Html($"[a]({nested32})"));
        Assert.StartsWith("<p>[a](", Html($"[a]({nested33})"));
    }

    [TestMethod]
    public void Parse_LinkInsideLinkText_InnerLinkWinsAndOuterBracketsStayText()
    {
        Assert.AreEqual("<p>[a <a href=\"/i\">b</a>](/o)</p>\n", Html("[a [b](/i)](/o)"));
        Assert.AreEqual("<p><img src=\"/o\" alt=\"a b\" /></p>\n", Html("![a [b](/i)](/o)"));
    }

    // ---------------------------------------------------------------- GFM strikethrough (GFM spec section 6.5)

    [TestMethod]
    [DataRow("~~Hi~~ Hello, ~there~ world!\n", "<p><del>Hi</del> Hello, <del>there</del> world!</p>\n", DisplayName = "GFM 491")]
    [DataRow("This ~~has a\n\nnew paragraph~~.\n", "<p>This ~~has a</p>\n<p>new paragraph~~.</p>\n", DisplayName = "GFM 492")]
    [DataRow("This will ~~~not~~~ strike.\n", "<p>This will ~~~not~~~ strike.</p>\n", DisplayName = "GFM 493")]
    [DataRow("~~a~ b~\n", "<p>~~a~ b~</p>\n", DisplayName = "lengths must match")]
    [DataRow("*~~a~~*\n", "<p><em><del>a</del></em></p>\n", DisplayName = "inside emphasis")]
    public void Parse_Strikethrough_FollowsTheGfmExamples(string markdown, string html)
    {
        Assert.AreEqual(html, Html(markdown));
    }

    [TestMethod]
    public void Parse_StrikethroughOff_LeavesTildesAsText()
    {
        Assert.AreEqual("<p>~~Hi~~</p>\n", Html("~~Hi~~", InlineExtensions.None));
    }

    // ---------------------------------------------------------------- GFM extended autolinks (GFM spec section 6.9)

    [TestMethod]
    [DataRow("www.commonmark.org\n", "<p><a href=\"http://www.commonmark.org\">www.commonmark.org</a></p>\n", DisplayName = "GFM 622")]
    [DataRow("Visit www.commonmark.org/help for more information.\n", "<p>Visit <a href=\"http://www.commonmark.org/help\">www.commonmark.org/help</a> for more information.</p>\n", DisplayName = "GFM 623")]
    [DataRow("Visit www.commonmark.org.\n\nVisit www.commonmark.org/a.b.\n", "<p>Visit <a href=\"http://www.commonmark.org\">www.commonmark.org</a>.</p>\n<p>Visit <a href=\"http://www.commonmark.org/a.b\">www.commonmark.org/a.b</a>.</p>\n", DisplayName = "GFM 624")]
    [DataRow("www.google.com/search?q=Markup+(business)\n\nwww.google.com/search?q=Markup+(business)))\n\n(www.google.com/search?q=Markup+(business))\n\n(www.google.com/search?q=Markup+(business)\n", "<p><a href=\"http://www.google.com/search?q=Markup+(business)\">www.google.com/search?q=Markup+(business)</a></p>\n<p><a href=\"http://www.google.com/search?q=Markup+(business)\">www.google.com/search?q=Markup+(business)</a>))</p>\n<p>(<a href=\"http://www.google.com/search?q=Markup+(business)\">www.google.com/search?q=Markup+(business)</a>)</p>\n<p>(<a href=\"http://www.google.com/search?q=Markup+(business)\">www.google.com/search?q=Markup+(business)</a></p>\n", DisplayName = "GFM 625")]
    [DataRow("www.google.com/search?q=(business))+ok\n", "<p><a href=\"http://www.google.com/search?q=(business))+ok\">www.google.com/search?q=(business))+ok</a></p>\n", DisplayName = "GFM 626")]
    [DataRow("www.google.com/search?q=commonmark&hl=en\n\nwww.google.com/search?q=commonmark&hl;\n", "<p><a href=\"http://www.google.com/search?q=commonmark&amp;hl=en\">www.google.com/search?q=commonmark&amp;hl=en</a></p>\n<p><a href=\"http://www.google.com/search?q=commonmark\">www.google.com/search?q=commonmark</a>&amp;hl;</p>\n", DisplayName = "GFM 627")]
    [DataRow("www.commonmark.org/he<lp\n", "<p><a href=\"http://www.commonmark.org/he\">www.commonmark.org/he</a>&lt;lp</p>\n", DisplayName = "GFM 628")]
    [DataRow("http://commonmark.org\n\n(Visit https://encrypted.google.com/search?q=Markup+(business))\n", "<p><a href=\"http://commonmark.org\">http://commonmark.org</a></p>\n<p>(Visit <a href=\"https://encrypted.google.com/search?q=Markup+(business)\">https://encrypted.google.com/search?q=Markup+(business)</a>)</p>\n", DisplayName = "GFM 629")]
    [DataRow("foo@bar.baz\n", "<p><a href=\"mailto:foo@bar.baz\">foo@bar.baz</a></p>\n", DisplayName = "GFM 630")]
    [DataRow("hello@mail+xyz.example isn't valid, but hello+xyz@mail.example is.\n", "<p>hello@mail+xyz.example isn't valid, but <a href=\"mailto:hello+xyz@mail.example\">hello+xyz@mail.example</a> is.</p>\n", DisplayName = "GFM 631")]
    [DataRow("a.b-c_d@a.b\n\na.b-c_d@a.b.\n\na.b-c_d@a.b-\n\na.b-c_d@a.b_\n", "<p><a href=\"mailto:a.b-c_d@a.b\">a.b-c_d@a.b</a></p>\n<p><a href=\"mailto:a.b-c_d@a.b\">a.b-c_d@a.b</a>.</p>\n<p>a.b-c_d@a.b-</p>\n<p>a.b-c_d@a.b_</p>\n", DisplayName = "GFM 632")]
    [DataRow("mailto:foo@bar.baz\n\nmailto:a.b-c_d@a.b\n\nmailto:a.b-c_d@a.b.\n\nmailto:a.b-c_d@a.b/\n\nmailto:a.b-c_d@a.b-\n\nmailto:a.b-c_d@a.b_\n\nxmpp:foo@bar.baz\n\nxmpp:foo@bar.baz.\n", "<p><a href=\"mailto:foo@bar.baz\">mailto:foo@bar.baz</a></p>\n<p><a href=\"mailto:a.b-c_d@a.b\">mailto:a.b-c_d@a.b</a></p>\n<p><a href=\"mailto:a.b-c_d@a.b\">mailto:a.b-c_d@a.b</a>.</p>\n<p><a href=\"mailto:a.b-c_d@a.b\">mailto:a.b-c_d@a.b</a>/</p>\n<p>mailto:a.b-c_d@a.b-</p>\n<p>mailto:a.b-c_d@a.b_</p>\n<p><a href=\"xmpp:foo@bar.baz\">xmpp:foo@bar.baz</a></p>\n<p><a href=\"xmpp:foo@bar.baz\">xmpp:foo@bar.baz</a>.</p>\n", DisplayName = "GFM 633")]
    [DataRow("xmpp:foo@bar.baz/txt\n\nxmpp:foo@bar.baz/txt@bin\n\nxmpp:foo@bar.baz/txt@bin.com\n", "<p><a href=\"xmpp:foo@bar.baz/txt\">xmpp:foo@bar.baz/txt</a></p>\n<p><a href=\"xmpp:foo@bar.baz/txt@bin\">xmpp:foo@bar.baz/txt@bin</a></p>\n<p><a href=\"xmpp:foo@bar.baz/txt@bin.com\">xmpp:foo@bar.baz/txt@bin.com</a></p>\n", DisplayName = "GFM 634")]
    [DataRow("xmpp:foo@bar.baz/txt/bin\n", "<p><a href=\"xmpp:foo@bar.baz/txt\">xmpp:foo@bar.baz/txt</a>/bin</p>\n", DisplayName = "GFM 635")]
    public void Parse_ExtendedAutolink_FollowsTheGfmExamples(string markdown, string html)
    {
        Assert.AreEqual(html, Html(markdown));
    }

    [TestMethod]
    [DataRow("www.a.com/x_y_z\n", "<p><a href=\"http://www.a.com/x_y_z\">www.a.com/x_y_z</a></p>\n", DisplayName = "underscores in the path are not emphasis")]
    [DataRow("*www.a.com*\n", "<p><em><a href=\"http://www.a.com\">www.a.com</a></em></p>\n", DisplayName = "after an asterisk, trailing asterisk dropped")]
    [DataRow("xwww.a.com\n", "<p>xwww.a.com</p>\n", DisplayName = "not after a letter")]
    [DataRow("www.a_b.c_d\n", "<p>www.a_b.c_d</p>\n", DisplayName = "underscore in the last two segments")]
    [DataRow("www.a_b.c.d\n", "<p><a href=\"http://www.a_b.c.d\">www.a_b.c.d</a></p>\n", DisplayName = "underscore before the last two segments")]
    [DataRow("[www.a.com](/x)\n", "<p><a href=\"/x\">www.a.com</a></p>\n", DisplayName = "not inside link text")]
    [DataRow("see http://localhost:8080/x.\n", "<p>see <a href=\"http://localhost:8080/x\">http://localhost:8080/x</a>.</p>\n", DisplayName = "URL domain without period")]
    [DataRow("xhttp://a.com ftp://a.com\n", "<p>xhttp://a.com ftp://a.com</p>\n", DisplayName = "scheme after a letter, other scheme")]
    [DataRow("`a@b.c` [x@y.z](/u)\n", "<p><code>a@b.c</code> <a href=\"/u\">x@y.z</a></p>\n", DisplayName = "no e-mail links in code or links")]
    public void Parse_ExtendedAutolink_Boundaries(string markdown, string html)
    {
        Assert.AreEqual(html, Html(markdown));
    }

    [TestMethod]
    public void Parse_ExtendedAutolinks_HaveTheirKindAndSpan()
    {
        AssertTree(
            """
            document @1:1-1:33
              paragraph "go www.a.com or https://b.c e@f.g" @1:1-1:33
                text "go " @1:1-1:3
                autolink extendedwww "http://www.a.com" "www.a.com" @1:4-1:12
                text " or " @1:13-1:16
                autolink extendedurl "https://b.c" "https://b.c" @1:17-1:27
                text " " @1:28-1:28
                autolink extendedemail "mailto:e@f.g" "e@f.g" @1:29-1:33
            """,
            "go www.a.com or https://b.c e@f.g",
            spans: true);
    }

    [TestMethod]
    public void Parse_ExtendedAutolinksOff_LeavesText()
    {
        Assert.AreEqual("<p>www.a.com http://b.c e@f.g</p>\n", Html("www.a.com http://b.c e@f.g", InlineExtensions.None));
    }
}
