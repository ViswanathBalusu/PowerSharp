// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Html.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Html.Tests.TreeBuilder;

/// <summary>
/// Tests of <see cref="HtmlTreeBuilder"/> (T31.24.04, FR-IMP-346, FR-IMP-347, FR-IMP-348, FR-IMP-350): the insertion modes of spec 31 section 6.12 with implied
/// tags, formatting-element reconstruction, void elements, skipped foreign content and depth flattening. Each expected tree was worked out by hand from the tree
/// construction rules of WHATWG HTML 13.2.6 and the simplifications of section 6.12, not from the code under test.
/// </summary>
/// <remarks>
/// Trees are written as <c>name[attr=value]{children}</c> for elements, <c>"text"</c> for text and <c>&lt;!--data--&gt;</c> for comments, with no separators.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-346")]
[Requirement("FR-IMP-347")]
[Requirement("FR-IMP-348")]
[Requirement("FR-IMP-350")]
public sealed class HtmlTreeBuilderTests
{
    private static readonly string[] s_svgAndMath = ["math", "svg"];
    private static readonly string[] s_descendants = ["div", "p", "a", "b", "b"];
    private static readonly string[] s_skippedHtml = ["button", "embed", "form", "iframe", "input", "object", "select", "video"];

    private static HtmlDocument Build(string html, HtmlImportLimits? limits = null, ImportDiagnosticAggregator? aggregator = null, CollectingDiagnosticsSink? sink = null)
    {
        var guard = new LimitGuard(new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()), CancellationToken.None);
        return HtmlTreeBuilder.Build(html, limits ?? HtmlImportLimits.Default, guard, aggregator);
    }

    private static string Body(string html, HtmlImportLimits? limits = null)
    {
        return Children(Build(html, limits).Body);
    }

    private static string Children(HtmlNode node)
    {
        var builder = new StringBuilder();
        foreach (HtmlNode child in node.Children)
        {
            Write(child, builder);
        }

        return builder.ToString();
    }

    private static void Write(HtmlNode node, StringBuilder builder)
    {
        switch (node.Kind)
        {
            case HtmlNodeKind.Text:
                builder.Append('"').Append(node.Text).Append('"');
                return;
            case HtmlNodeKind.Comment:
                builder.Append("<!--").Append(node.Text).Append("-->");
                return;
            case HtmlNodeKind.Element:
                builder.Append(node.Name);
                foreach (HtmlAttribute attribute in node.Attributes)
                {
                    builder.Append('[').Append(attribute.Name).Append('=').Append(attribute.Value).Append(']');
                }

                builder.Append('{');
                foreach (HtmlNode child in node.Children)
                {
                    Write(child, builder);
                }

                builder.Append('}');
                return;
            default:
                foreach (HtmlNode child in node.Children)
                {
                    Write(child, builder);
                }

                return;
        }
    }

    private static int MaxLevel(HtmlNode root)
    {
        int max = 0;
        int depth = 0;
        foreach (HtmlNode node in root.Descendants())
        {
            if (node.Kind == HtmlNodeKind.Element)
            {
                int level = 0;
                for (HtmlNode? parent = node.Parent; parent is not null && parent != root; parent = parent.Parent)
                {
                    level++;
                }

                depth = level + 1;
                max = Math.Max(max, depth);
            }
        }

        return max;
    }

    // ------------------------------------------------------------------ implied html, head and body

    [TestMethod]
    public void Build_TextOnly_ImpliesHtmlHeadAndBody()
    {
        HtmlDocument document = Build("Hello");

        Assert.AreEqual("html{head{}body{\"Hello\"}}", Children(document.Root));
        Assert.AreSame(document.Html, document.Root.Children[0]);
        Assert.AreSame(document.Head, document.Html.Children[0]);
        Assert.AreSame(document.Body, document.Html.Children[1]);
    }

    [TestMethod]
    public void Build_EmptyInput_StillHasHtmlHeadAndBody()
    {
        Assert.AreEqual("html{head{}body{}}", Children(Build(string.Empty).Root));
    }

    [TestMethod]
    public void Build_ExplicitStructureWithDoctypeAndWhitespace_KeepsAttributesAndDropsTheDoctype()
    {
        HtmlDocument document = Build("<!DOCTYPE html>\n<html lang=en>\n<head>\n<title>T</title>\n</head>\n<body class=b>x</body>\n</html>\n");

        Assert.AreEqual("html[lang=en]{head{\"\n\"title{\"T\"}\"\n\"}\"\n\"body[class=b]{\"x\n\n\"}}", Children(document.Root));
    }

    [TestMethod]
    public void Build_CommentsBeforeHtmlAndAfterTheEnd_GoToTheDocument()
    {
        HtmlDocument document = Build("<!--a--><html><body>x</body></html><!--b-->");

        Assert.AreEqual("<!--a-->html{head{}body{\"x\"}}<!--b-->", Children(document.Root));
    }

    [TestMethod]
    public void Build_CommentAfterBody_GoesToTheHtmlElement()
    {
        Assert.AreEqual("html{head{}body{\"x\"}<!--c-->}", Children(Build("<body>x</body><!--c-->").Root));
    }

    [TestMethod]
    public void Build_CommentsInTheBody_AreKeptForClipboardFragments()
    {
        Assert.AreEqual("<!--StartFragment-->b{\"x\"}<!--EndFragment-->", Body("<body><!--StartFragment--><b>x</b><!--EndFragment-->"));
    }

    [TestMethod]
    public void Build_ContentAfterTheBodyEnds_IsAppendedToTheBody()
    {
        Assert.AreEqual("\"ab\"p{\"c\"}", Body("<body>a</body>b</html><p>c"));
    }

    [TestMethod]
    public void Build_RepeatedHtmlAndBodyTags_MergeOnlyNewAttributes()
    {
        HtmlDocument document = Build("<html a=1><body b=1><html a=2 c=3><body b=2 d=4>x");

        Assert.AreEqual("html[a=1][c=3]{head{}body[b=1][d=4]{\"x\"}}", Children(document.Root));
    }

    [TestMethod]
    public void Build_RepeatedBodyTags_MergeAtMostMaxAttributesPerElement()
    {
        var sink = new CollectingDiagnosticsSink();
        HtmlDocument document = Build("<body a=1><body b=2 c=3>", new HtmlImportLimits { MaxAttributesPerElement = 2 }, sink: sink);

        Assert.AreEqual("head{}body[a=1][b=2]{}", Children(document.Html));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS3137"));
    }

    // ------------------------------------------------------------------ head

    [TestMethod]
    public void Build_HeadElements_GoToTheHead()
    {
        HtmlDocument document = Build("<meta charset=utf-8><title>a<b>c</title><link rel=x><style>p{}</style><p>x");

        Assert.AreEqual("meta[charset=utf-8]{}title{\"a<b>c\"}link[rel=x]{}style{\"p{}\"}", Children(document.Head));
        Assert.AreEqual("p{\"x\"}", Children(document.Body));
    }

    [TestMethod]
    public void Build_HeadOnlyElementsInTheBody_AreRoutedToTheHead()
    {
        HtmlDocument document = Build("<p>a<style>b{}</style>b<meta name=m>c<title>t</title>d</p>");

        Assert.AreEqual("style{\"b{}\"}meta[name=m]{}title{\"t\"}", Children(document.Head));
        Assert.AreEqual("p{\"abcd\"}", Children(document.Body));
    }

    [TestMethod]
    public void Build_ScriptContent_IsRawText()
    {
        HtmlDocument document = Build("<script>if (a<b) x = '</p>';</script>z");

        Assert.AreEqual("script{\"if (a<b) x = '</p>';\"}", Children(document.Head));
        Assert.AreEqual("\"z\"", Children(document.Body));
    }

    [TestMethod]
    public void Build_NoscriptInHead_KeepsHeadElementsAndEndsAtOtherContent()
    {
        HtmlDocument linked = Build("<head><noscript><link rel=a></noscript></head><p>x");
        HtmlDocument texted = Build("<head><noscript>x</noscript>y");

        Assert.AreEqual("noscript{link[rel=a]{}}", Children(linked.Head));
        Assert.AreEqual("noscript{}", Children(texted.Head));
        Assert.AreEqual("\"xy\"", Children(texted.Body));
    }

    [TestMethod]
    public void Build_NoscriptInBody_IsParsedAsMarkup()
    {
        Assert.AreEqual("noscript{b{\"x\"}}", Body("<body><noscript><b>x</b></noscript>"));
    }

    [TestMethod]
    public void Build_ProcessingInstructions_AreIgnored()
    {
        Assert.AreEqual("p{\"ab\"}", Body("<p>a<?php echo 1 ?>b"));
    }

    // ------------------------------------------------------------------ implied end tags

    [TestMethod]
    public void Build_Paragraphs_CloseEachOtherAndCloseBeforeBlocks()
    {
        Assert.AreEqual("p{\"a\"}p{\"b\"}div{\"c\"}p{}h1{\"d\"}p{}ul{li{\"e\"}}", Body("<p>a<p>b<div>c</div><p><h1>d</h1><p><ul><li>e</ul>"));
    }

    [TestMethod]
    public void Build_ParagraphBeforeABlock_IsClosedByIt()
    {
        Assert.AreEqual("p{\"a\"}div{\"b\"}", Body("<p>a<div>b</div>"));
    }

    [TestMethod]
    public void Build_ListItems_CloseThePreviousItem()
    {
        Assert.AreEqual("ul{li{\"a\"}li{\"b\"ol{li{\"c\"}li{\"d\"}}}li{\"e\"}}", Body("<ul><li>a<li>b<ol><li>c<li>d</ol><li>e</ul>"));
    }

    [TestMethod]
    public void Build_DefinitionItems_CloseEachOther()
    {
        Assert.AreEqual("dl{dt{\"a\"}dd{\"b\"}dt{\"c\"}dd{\"d\"}}", Body("<dl><dt>a<dd>b<dt>c<dd>d</dl>"));
    }

    [TestMethod]
    public void Build_Options_CloseThePreviousOption()
    {
        Assert.AreEqual("option{\"a\"}option{\"b\"}", Body("<option>a<option>b"));
    }

    [TestMethod]
    public void Build_Headings_CloseAnOpenHeading()
    {
        Assert.AreEqual("h1{\"a\"}h2{\"b\"}\"c\"", Body("<h1>a<h2>b</h3>c"));
    }

    [TestMethod]
    public void Build_PreAndTextarea_DropTheFirstNewline()
    {
        Assert.AreEqual("pre{\"x\n\"}textarea{\"<b>y\"}", Body("<pre>\nx\n</pre><textarea>\n<b>y</textarea>"));
    }

    [TestMethod]
    public void Build_EndTagsWithoutAMatchingElementInScope_AreIgnored()
    {
        Assert.AreEqual("div{\"ab\"}\"cd\"", Body("<div>a</span>b</div>c</div>d"));
    }

    [TestMethod]
    public void Build_EndTagOfAnOrdinaryElement_DoesNotCrossASpecialElement()
    {
        Assert.AreEqual("span{div{\"ab\"}}", Body("<span><div>a</span>b"));
    }

    [TestMethod]
    public void Build_UnknownElements_AreOrdinaryContainers()
    {
        Assert.AreEqual("p{\"a\"custom-tag[x=1]{\"b\"}\"c\"}", Body("<p>a<custom-tag x=1>b</custom-tag>c"));
    }

    // ------------------------------------------------------------------ void elements

    [TestMethod]
    public void Build_VoidElements_NeverTakeChildren()
    {
        Assert.AreEqual("p{\"a\"br{}\"b\"img[src=x]{}\"c\"wbr{}}hr{}", Body("<p>a<br>b<img src=x>c<wbr><hr>"));
    }

    [TestMethod]
    public void Build_SelfClosingFlagOnANonVoidElement_IsIgnored()
    {
        Assert.AreEqual("div{\"x\"}", Body("<div/>x"));
    }

    [TestMethod]
    public void Build_BrEndTag_IsReadAsABrStartTag()
    {
        Assert.AreEqual("\"a\"br{}\"b\"", Body("a</br>b"));
    }

    [TestMethod]
    public void Build_PEndTagWithoutAnOpenP_ProducesAnEmptyParagraph()
    {
        Assert.AreEqual("\"a\"p{}\"b\"", Body("a</p>b"));
    }

    [TestMethod]
    public void Build_ImageStartTag_BecomesImg()
    {
        Assert.AreEqual("img[src=a]{}", Body("<image src=a>"));
    }

    // ------------------------------------------------------------------ formatting elements

    [TestMethod]
    public void Build_FormattingAcrossParagraphs_IsReconstructed()
    {
        Assert.AreEqual("p{b{\"a\"}}p{b{\"b\"}\"c\"}", Body("<p><b>a</p><p>b</b>c"));
    }

    [TestMethod]
    public void Build_FormattingAcrossListItems_IsReconstructedInEachItem()
    {
        Assert.AreEqual("ul{li{i{\"a\"}}li{i{\"b\"}}}\"c\"", Body("<ul><li><i>a<li>b</i></ul>c"));
    }

    [TestMethod]
    public void Build_MisnestedFormatting_IsClosedInStackOrder()
    {
        Assert.AreEqual("b{i{\"a\"}}i{\"b\"}\"c\"", Body("<b><i>a</b>b</i>c"));
    }

    [TestMethod]
    public void Build_FormattingEndTagAcrossABlock_ClosesTheBlockInStackOrder()
    {
        // Not the adoption agency algorithm (FR-IMP-346): the div is popped with the b, so the text after </b> is outside both.
        Assert.AreEqual("b{\"a\"div{\"b\"}}\"cd\"", Body("<b>a<div>b</b>c</div>d"));
    }

    [TestMethod]
    public void Build_FormattingWithAttributes_IsReconstructedWithThem()
    {
        Assert.AreEqual("p{font[color=red]{\"a\"}}p{font[color=red]{\"b\"}}", Body("<p><font color=red>a<p>b"));
    }

    [TestMethod]
    public void Build_FourIdenticalFormattingElements_ReconstructOnlyThree()
    {
        Assert.AreEqual("p{b{b{b{b{\"x\"}}}}}p{b{b{b{\"y\"}}}}", Body("<p><b><b><b><b>x</p><p>y"));
    }

    [TestMethod]
    public void Build_FormattingElementsWithDifferentAttributes_AreDifferentFamilies()
    {
        Assert.AreEqual("p{b[x=1]{b[x=2]{b[x=3]{b[x=4]{\"x\"}}}}}p{b[x=1]{b[x=2]{b[x=3]{b[x=4]{\"y\"}}}}}", Body("<p><b x=1><b x=2><b x=3><b x=4>x</p><p>y"));
    }

    [TestMethod]
    public void Build_SecondAnchor_ClosesTheFirst()
    {
        Assert.AreEqual("a[href=1]{\"x\"}a[href=2]{\"y\"}", Body("<a href=1>x<a href=2>y"));
    }

    [TestMethod]
    public void Build_FormattingEndTagWithoutAStartTag_IsIgnored()
    {
        Assert.AreEqual("p{\"ab\"}", Body("<p>a</b>b"));
    }

    [TestMethod]
    public void Build_FormattingDoesNotLeakIntoTheNextCell()
    {
        Assert.AreEqual("table{tbody{tr{td{b{\"x\"}}td{\"y\"}}}}", Body("<table><tr><td><b>x</td><td>y</table>"));
    }

    [TestMethod]
    public void Build_FormattingOpenAroundATable_ContainsTheTableAndTheTextAfterIt()
    {
        Assert.AreEqual("b{table{tbody{tr{td{\"x\"}}}}\"y\"}", Body("<b><table><tr><td>x</table>y"));
    }

    // ------------------------------------------------------------------ tables

    [TestMethod]
    public void Build_RowsWithoutTbody_ImplyTbodyAndCloseCellsAndRows()
    {
        Assert.AreEqual("table{tbody{tr{td{\"a\"}th{\"b\"}}tr{td{\"c\"}}}}\"d\"", Body("<table><tr><td>a<th>b<tr><td>c</table>d"));
    }

    [TestMethod]
    public void Build_CellWithoutRow_ImpliesTbodyAndTr()
    {
        Assert.AreEqual("table{tbody{tr{td{\"a\"}}}}", Body("<table><td>a</table>"));
    }

    [TestMethod]
    public void Build_TheadTbodyTfootAndCaption_AreKept()
    {
        Assert.AreEqual(
            "table{caption{\"c\"}colgroup{col[span=2]{}}thead{tr{th{\"h\"}}}tbody{tr{td{\"b\"}}}tfoot{tr{td{\"f\"}}}}",
            Body("<table><caption>c<col span=2><thead><tr><th>h<tbody><tr><td>b<tfoot><tr><td>f</table>"));
    }

    [TestMethod]
    public void Build_TextOutsideCells_GoesIntoOneParagraphBeforeTheTable()
    {
        Assert.AreEqual("p{\"xz\"}table{tbody{tr{td{\"y\"}}}}", Body("<table>x<tr><td>y</td></tr>z</table>"));
    }

    [TestMethod]
    public void Build_WhitespaceOutsideCells_StaysInTheTable()
    {
        Assert.AreEqual("table{\" \"tbody{tr{td{\"y\"}}}}", Body("<table> <tr><td>y</table>"));
    }

    [TestMethod]
    public void Build_ElementsOutsideCells_AreFosterParentedBeforeTheTable()
    {
        Assert.AreEqual("b{\"x\"}table{tbody{tr{td{\"y\"}}}}", Body("<table><b>x</b><tr><td>y</table>"));
    }

    [TestMethod]
    public void Build_NestedTableInACell_IsKept()
    {
        Assert.AreEqual("table{tbody{tr{td{table{tbody{tr{td{\"a\"}}}}\"b\"}}}}", Body("<table><tr><td><table><tr><td>a</table>b</table>"));
    }

    [TestMethod]
    public void Build_TableStartTagInsideATable_ClosesTheFirstTable()
    {
        Assert.AreEqual("table{tbody{tr{}}}table{}", Body("<table><tr><table>"));
    }

    [TestMethod]
    public void Build_TableClosesAnOpenParagraph()
    {
        Assert.AreEqual("p{\"a\"}table{}", Body("<p>a<table></table>"));
    }

    // ------------------------------------------------------------------ foreign content and skipped elements

    [TestMethod]
    public void Build_SvgAndMath_AreSkippedWithTheirSubtrees()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var aggregator = new ImportDiagnosticAggregator(reporter, "html");

        HtmlDocument document = Build("<p>a<svg><text>x<tspan>?</tspan></text></svg>b<math><mi>y</mi></math>c<svg/>d<svg><g/></svg>", aggregator: aggregator);

        Assert.AreEqual("p{\"abcd\"}", Children(document.Body));
        CollectionAssert.AreEqual(s_svgAndMath, document.IgnoredElements.ToArray());
        Assert.AreEqual(2, aggregator.GetCount(DiagnosticDescriptors.HtmlElementIgnored.Code));
    }

    [TestMethod]
    public void Build_HtmlStartTagInForeignContent_BreaksOut()
    {
        Assert.AreEqual("p{\"x\"}", Body("<svg><circle><p>x"));
    }

    [TestMethod]
    public void Build_FontWithoutColorFaceOrSize_DoesNotBreakOut()
    {
        Assert.AreEqual("\"y\"", Body("<svg><font>x</font></svg>y"));
        Assert.AreEqual("font[size=2]{\"x\"}\"y\"", Body("<svg><font size=2>x</font></svg>y"));
    }

    [TestMethod]
    public void Build_PEndTagInForeignContent_BreaksOut()
    {
        Assert.AreEqual("p{\"a\"}\"b\"", Body("<p>a<svg><g></p>b"));
    }

    [TestMethod]
    public void Build_EndTagOfAnOuterElement_EndsForeignContent()
    {
        Assert.AreEqual("div{\"a\"}\"b\"", Body("<div>a<svg><g></div>b"));
    }

    [TestMethod]
    public void Build_CdataInForeignContent_IsNotMarkup()
    {
        Assert.AreEqual("\"after\"", Body("<svg><![CDATA[</svg><p>]]></svg>after"));
    }

    [TestMethod]
    public void Build_HtmlInsideAnIntegrationPoint_StaysInTheSkippedSubtree()
    {
        Assert.AreEqual("\"y\"", Body("<svg><foreignObject><p>x</p><div>z</div></foreignObject></svg>y"));
        Assert.AreEqual("\"y\"", Body("<math><mtext><b>x</b></mtext></math>y"));
    }

    [TestMethod]
    public void Build_StyleInsideSvg_IsNotRawText()
    {
        Assert.AreEqual("\"y\"", Body("<svg><style></svg>y"));
    }

    [TestMethod]
    public void Build_FormsEmbeddedContentAndFramesets_AreSkipped()
    {
        HtmlDocument document = Build(
            "<form><p>f</p><form>g</form></form>a<select><option>s</select>b<input value=i>c<button><b>t</b></button>d<object><p>o</object>e"
            + "<iframe><p>x</p></iframe>f<video><source src=v></video>g<embed src=e>h");

        Assert.AreEqual("\"abcdefgh\"", Children(document.Body));
        CollectionAssert.AreEqual(s_skippedHtml, document.IgnoredElements.ToArray());
    }

    [TestMethod]
    public void Build_SkippedFormInsideABlock_EndsWithTheBlock()
    {
        Assert.AreEqual("div{}\"y\"", Body("<div><form>x</div>y"));
    }

    [TestMethod]
    public void Build_SkippedSelect_IsAScopeBoundary()
    {
        Assert.AreEqual("div{\"y\"}", Body("<div><select><option>x</div></select>y"));
    }

    [TestMethod]
    public void Build_TemplateInHead_IsSkipped()
    {
        HtmlDocument document = Build("<head><template><p>t<template>u</template></template><title>x</title></head>z");

        Assert.AreEqual("title{\"x\"}", Children(document.Head));
        Assert.AreEqual("\"z\"", Children(document.Body));
    }

    [TestMethod]
    public void Build_Frameset_IsSkipped()
    {
        HtmlDocument document = Build("<frameset><frame src=a><frameset></frameset></frameset>");

        Assert.AreEqual(string.Empty, Children(document.Body));
        CollectionAssert.Contains(document.IgnoredElements.ToArray(), "frameset");
    }

    [TestMethod]
    public void Build_RawTextInsideASkippedSubtree_DoesNotEndIt()
    {
        Assert.AreEqual("\"y\"", Body("<form><style></form></style><textarea></form></textarea></form>y"));
    }

    // ------------------------------------------------------------------ depth limit

    [TestMethod]
    public void Build_ElementsBeyondMaxNestingDepth_AreFlattenedWithTheirText()
    {
        var sink = new CollectingDiagnosticsSink();

        HtmlDocument document = Build("<div><div><div><div><b>x</b></div></div></div></div>y", new HtmlImportLimits { MaxNestingDepth = 3 }, sink: sink);

        Assert.AreEqual("div{div{div{\"x\"}}}\"y\"", Children(document.Body));
        Assert.IsTrue(document.NestingLimited);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS3137"));
    }

    [TestMethod]
    public void Build_DeepNestingAtTheDefaultLimit_KeepsAllTextAndReportsOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        string html = string.Concat(Enumerable.Repeat("<span>a", 1_000)) + string.Concat(Enumerable.Repeat("</span>", 1_000));

        HtmlDocument document = Build(html, sink: sink);

        Assert.AreEqual(256, MaxLevel(document.Body));
        Assert.AreEqual(new string('a', 1_000), document.Body.TextContent);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.Value == "PS3137"));
    }

    [TestMethod]
    public void Build_TableThatDoesNotFitUnderTheLimit_IsFlattened()
    {
        Assert.AreEqual("div{div{\"ab\"}}", Body("<div><div><table><tr><td>a</td><td>b</td></tr></table></div></div>", new HtmlImportLimits { MaxNestingDepth = 4 }));
        Assert.AreEqual("table{tbody{tr{td{\"a\"}}}}", Body("<table><tr><td><b>a</b></table>", new HtmlImportLimits { MaxNestingDepth = 4 }));
    }

    [TestMethod]
    public void Build_RcdataElementBeyondTheLimit_KeepsItsTextInTheParent()
    {
        Assert.AreEqual("div{\"<b>x\"}\"y\"", Body("<div><textarea><b>x</textarea></div>y", new HtmlImportLimits { MaxNestingDepth = 1 }));
    }

    [TestMethod]
    public void Build_HostileNesting_StaysBoundedAndFinishes()
    {
        string html = string.Concat(Enumerable.Repeat("<div><b x=1><table><tr><td><svg><g>", 20_000)) + "end";

        HtmlDocument document = Build(html);

        Assert.IsLessThanOrEqualTo(256, MaxLevel(document.Body));
        Assert.IsTrue(document.NestingLimited);
    }

    [TestMethod]
    public void Build_ManyUnclosedFormattingElements_StayBounded()
    {
        // Every paragraph reconstructs the open formatting elements; the reconstructed elements are bounded by the length of the input.
        var builder = new StringBuilder("<p>");
        for (int i = 0; i < 300; i++)
        {
            builder.Append("<b x=").Append(i).Append('>');
        }

        builder.Append(string.Concat(Enumerable.Repeat("<p>x", 2_000)));
        string html = builder.ToString();

        HtmlDocument document = Build(html);

        Assert.IsLessThanOrEqualTo(256, MaxLevel(document.Body));
        Assert.AreEqual(new string('x', 2_000), document.Body.TextContent);
        Assert.IsLessThanOrEqualTo(2 * html.Length, document.Body.Descendants().Count(static n => n.Kind == HtmlNodeKind.Element));
        Assert.IsTrue(document.NestingLimited);
    }

    [TestMethod]
    public void Build_InputLongerThanMaxInputChars_Throws()
    {
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Build("<p>abc", new HtmlImportLimits { MaxInputChars = 4 }));
    }

    [TestMethod]
    public void Build_NullArguments_Throw()
    {
        var guard = new LimitGuard(new DiagnosticsReporter(new CollectingDiagnosticsSink()), CancellationToken.None);

        Assert.ThrowsExactly<ArgumentNullException>(() => HtmlTreeBuilder.Build("x", null!, guard));
        Assert.ThrowsExactly<ArgumentNullException>(() => HtmlTreeBuilder.Build("x", HtmlImportLimits.Default, null!));
    }

    // ------------------------------------------------------------------ nodes

    [TestMethod]
    public void Node_ParentsLevelsAndAttributes_AreConsistent()
    {
        HtmlDocument document = Build("<div id=d><p class=c>a<b>b</b></p></div>");
        HtmlNode div = document.Body.Children[0];
        HtmlNode p = div.Children[0];
        HtmlNode b = p.Children[1];

        Assert.AreSame(document.Body, div.Parent);
        Assert.AreEqual(1, div.Level);
        Assert.AreEqual(2, p.Level);
        Assert.AreEqual(3, b.Level);
        Assert.AreEqual("d", div.GetAttribute("id"));
        Assert.IsNull(div.GetAttribute("class"));
        Assert.AreEqual("ab", div.TextContent);
        Assert.AreEqual(0, document.Body.Level);
        CollectionAssert.AreEqual(s_descendants, document.Body.Descendants().Select(static n => n.Name ?? n.Text).ToArray());
    }
}
