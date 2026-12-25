// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Import.Markdown.Parsing;
using PowerSharp.Import.Markdown.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Markdown.Tests.Parsing;

// Phase 1 of the CommonMark parsing strategy (T40.10.02): the block tree. The block sections of the CommonMark spec
// are in SpecBlockExamplesTests; this class covers line endings, the BOM, source positions, containers, the GFM
// extensions at block level, link reference definitions, raw inline content and the robustness limits.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-060")]
public sealed class BlockParserTests
{
    private const string SampleDocument = "# Title\n\nPara one\ncontinues here  \n\n    code\n\n> quote\n\n- a\n- b\n\n```cs\nx\n```\n\n---\n<div>\nx\n</div>\n";

    private const string SampleTree = """
        document @1:1-20:6
          atx_heading 1 "Title" @1:1-1:7
          paragraph "Para one\ncontinues here" @3:1-4:14
          indented_code "code\n" @6:5-6:8
          block_quote @8:1-8:7
            paragraph "quote" @8:3-8:7
          bullet_list - tight @10:1-11:3
            item @10:1-10:3
              paragraph "a" @10:3-10:3
            item @11:1-11:3
              paragraph "b" @11:3-11:3
          fenced_code `3 info="cs" "x\n" @13:1-15:3
          thematic_break @17:1-17:3
          html_block 6 "<div>\nx\n</div>" @18:1-20:6
        """;

    private static string Tree(string markdown, bool spans = false)
    {
        return BlockTreeFormatter.Format(BlockParser.Parse(markdown).Document, spans);
    }

    private static void AssertTree(string expected, string markdown, bool spans = false)
    {
        Assert.AreEqual(expected.ReplaceLineEndings("\n"), Tree(markdown, spans));
    }

    // ---------------------------------------------------------------- line endings, BOM, NUL

    [TestMethod]
    [DataRow("\n", DisplayName = "LF")]
    [DataRow("\r\n", DisplayName = "CRLF")]
    [DataRow("\r", DisplayName = "CR")]
    public void Parse_LineEndingVariant_GivesTheTreeAndSpansOfLf(string lineEnding)
    {
        string source = SampleDocument.Replace("\n", lineEnding, StringComparison.Ordinal);

        AssertTree(SampleTree, source, spans: true);
    }

    [TestMethod]
    [DataRow("\n")]
    [DataRow("\r\n")]
    [DataRow("\r")]
    public void Parse_LineEndingVariant_DoesNotLeakIntoCodeAndHtmlLiterals(string lineEnding)
    {
        string source = string.Join(lineEnding, "```", "a", "", "b", "```", "<div>", "x", "</div>", "");

        BlockParseResult result = BlockParser.Parse(source);

        Assert.AreEqual("a\n\nb\n", ((FencedCodeBlockNode)result.Document.Children[0]).Literal);
        Assert.AreEqual("<div>\nx\n</div>", ((HtmlBlockNode)result.Document.Children[1]).Literal);
    }

    [TestMethod]
    public void Parse_MixedLineEndings_TreatsEachAsOneLineEnding()
    {
        AssertTree(
            """
            document @1:1-5:1
              paragraph "a\nb\nc" @1:1-3:1
              paragraph "d" @5:1-5:1
            """,
            "a\r\nb\rc\n\r\nd",
            spans: true);
    }

    [TestMethod]
    [DataRow("a\nb")]
    [DataRow("a\r\nb\r\n")]
    public void Parse_WithAndWithoutFinalLineEnding_GivesTheSameTree(string source)
    {
        AssertTree(
            """
            document
              paragraph "a\nb"
            """,
            source);
    }

    [TestMethod]
    public void Parse_CrLfIsOneLineEnding_SoABlankLineBetweenParagraphsIsOneLine()
    {
        AssertTree(
            """
            document @1:1-3:1
              paragraph "a" @1:1-1:1
              paragraph "b" @3:1-3:1
            """,
            "a\r\n\r\nb",
            spans: true);
    }

    [TestMethod]
    public void Parse_ByteOrderMark_IsSkippedAndColumnOneIsTheFirstCharacterAfterIt()
    {
        AssertTree(
            """
            document @1:1-2:4
              atx_heading 1 "Title" @1:1-1:7
              paragraph "text" @2:1-2:4
            """,
            "\uFEFF# Title\ntext\n",
            spans: true);
    }
    [TestMethod]
    public void Parse_ByteOrderMarkWithCrLf_GivesTheSameSpansAsWithout()
    {
        string withBom = Tree("\uFEFF# Title\r\n\r\ntext\r\n", spans: true);

        Assert.AreEqual(Tree("# Title\n\ntext\n", spans: true), withBom);
    }

    [TestMethod]
    public void Parse_ByteOrderMarkOnly_IsAnEmptyDocument()
    {
        BlockParseResult result = BlockParser.Parse("\uFEFF");

        Assert.IsEmpty(result.Document.Children);
        Assert.IsTrue(result.Document.Span.IsNone);
    }

    [TestMethod]
    public void Parse_ByteOrderMarkAfterTheStart_StaysText()
    {
        AssertTree("document\n  paragraph \"a\\n\uFEFFb\"", "a\n\uFEFFb\n");
    }

    [TestMethod]
    public void Parse_NulCharacter_BecomesTheReplacementCharacterWithoutShiftingColumns()
    {
        AssertTree(
            "document @1:1-1:3\n  paragraph \"a\uFFFDb\" @1:1-1:3",
            "a\0b\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_EmptySource_IsAnEmptyDocumentWithoutSpan()
    {
        BlockParseResult result = BlockParser.Parse(string.Empty);

        Assert.IsEmpty(result.Document.Children);
        Assert.IsTrue(result.Document.Span.IsNone);
        Assert.AreEqual(0, result.References.Count);
    }

    [TestMethod]
    public void Parse_OnlyBlankLines_IsAnEmptyDocumentThatSpansTheSource()
    {
        BlockParseResult result = BlockParser.Parse("\n  \n\t\n");

        Assert.IsEmpty(result.Document.Children);
        Assert.AreEqual(new SourceSpan(1, 1, 3, 1), result.Document.Span);
    }

    [TestMethod]
    public void Parse_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => BlockParser.Parse(null!));
    }

    // ---------------------------------------------------------------- source positions

    [TestMethod]
    public void Parse_SetextHeading_SpansFromTheFirstLineToTheUnderline()
    {
        AssertTree(
            """
            document @1:1-3:3
              setext_heading 2 "Foo\nbar" @1:1-3:3
            """,
            "Foo\nbar\n---\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_LinesAreCountedInUtf16Units()
    {
        // U+1F600 is two UTF-16 code units, so the paragraph ends in column 4 although it has three characters.
        AssertTree(
            """
            document @1:1-1:4
              paragraph "a😀b" @1:1-1:4
            """,
            "a\uD83D\uDE00b\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_TabIsOneColumnInSpans()
    {
        AssertTree(
            """
            document @1:1-1:5
              bullet_list - tight @1:1-1:5
                item @1:1-1:5
                  paragraph "foo" @1:3-1:5
            """,
            "-\tfoo\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_TrailingBlankLinesInContainers_AreNotPartOfTheirSpans()
    {
        AssertTree(
            """
            document @1:1-5:1
              bullet_list - loose @1:1-3:3
                item @1:1-1:3
                  paragraph "a" @1:3-1:3
                item @3:1-3:3
                  paragraph "b" @3:3-3:3
              paragraph "c" @5:1-5:1
            """,
            "- a\n\n- b\n\nc\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_LazyContinuationLine_ExtendsEveryContainerAbove()
    {
        AssertTree(
            """
            document @1:1-3:3
              block_quote @1:1-3:3
                paragraph "a\nb\nc" @1:3-3:3
            """,
            "> a\nb\n> c\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_LazyContinuationInListItem_StaysInTheItem()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  paragraph "a\nb"
            """,
            "- a\nb\n");
    }

    [TestMethod]
    public void Parse_LazyContinuationDoesNotApplyToFencedCode()
    {
        AssertTree(
            """
            document
              block_quote
                fenced_code `3 "a\n"
              paragraph "b"
            """,
            "> ```\n> a\nb\n");
    }

    [TestMethod]
    public void Parse_PartiallyConsumedTab_LeavesTheRestOfTheTabAsSpacesInCode()
    {
        // The block quote marker takes one column of the tab; three columns remain, one of them is the code indent.
        AssertTree(
            """
            document
              block_quote
                indented_code "  foo\n"
            """,
            ">\t\tfoo\n");
    }

    [TestMethod]
    public void Parse_TabsInTheIndentOfListContinuation_CountToTheNextTabStop()
    {
        AssertTree(
            """
            document
              ordered_list start=1 . tight
                item
                  paragraph "a"
                  bullet_list - tight
                    item
                      paragraph "b"
            """,
            "1.\ta\n\t- b\n");
    }

    // ---------------------------------------------------------------- containers and lists

    [TestMethod]
    public void Parse_ListWithBlankLineBetweenItems_IsLoose()
    {
        AssertTree(
            """
            document
              bullet_list * loose
                item
                  paragraph "a"
                item
                  paragraph "b"
            """,
            "* a\n\n* b\n");
    }

    [TestMethod]
    public void Parse_BlankLineInsideAFencedCodeBlockInAnItem_DoesNotLoosenTheList()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  fenced_code `3 "a\n\nb\n"
                item
                  paragraph "c"
            """,
            "- ```\n  a\n\n  b\n  ```\n- c\n");
    }

    [TestMethod]
    public void Parse_BlankLineBetweenNestedItems_LoosensOnlyTheInnerList()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
                  bullet_list - loose
                    item
                      paragraph "b"
                    item
                      paragraph "c"
                item
                  paragraph "d"
            """,
            "- a\n  - b\n\n  - c\n- d\n");
    }

    [TestMethod]
    public void Parse_ChangeOfBulletOrDelimiter_StartsANewList()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  paragraph "a"
              bullet_list + tight
                item
                  paragraph "b"
              ordered_list start=1 . tight
                item
                  paragraph "c"
              ordered_list start=2 ) tight
                item
                  paragraph "d"
            """,
            "- a\n+ b\n\n1. c\n2) d\n");
    }

    [TestMethod]
    public void Parse_OrderedListThatDoesNotStartWithOne_CannotInterruptAParagraph()
    {
        AssertTree(
            """
            document
              paragraph "a\n2. b"
              ordered_list start=1 . tight
                item
                  paragraph "c"
            """,
            "a\n2. b\n\n1. c\n");
    }

    [TestMethod]
    public void Parse_EmptyListItemMarker_CannotInterruptAParagraph()
    {
        AssertTree(
            """
            document
              paragraph "a\n*"
              paragraph "b"
              bullet_list - tight
                item
                  paragraph "c"
            """,
            "a\n*\n\nb\n- c\n");
    }

    [TestMethod]
    public void Parse_ItemThatStartsWithBlankLine_TakesTheNextLineIndentation()
    {
        AssertTree(
            """
            document @1:1-2:5
              bullet_list - tight @1:1-2:5
                item @1:1-2:5
                  paragraph "foo" @2:3-2:5
            """,
            "-\n  foo\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_NestedContainers_KeepTheirOrder()
    {
        AssertTree(
            """
            document
              block_quote
                bullet_list - tight
                  item
                    paragraph "a"
                    block_quote
                      paragraph "b"
                  item
                    paragraph "c"
            """,
            "> - a\n>   > b\n> - c\n");
    }

    [TestMethod]
    public void Parse_ListMarkerWithFiveOrMoreSpaces_MakesIndentedCodeOfTheRest()
    {
        AssertTree(
            """
            document
              bullet_list - tight
                item
                  indented_code "a\n"
            """,
            "-     a\n");
    }

    [TestMethod]
    public void Parse_ThematicBreakBetweenListItems_SplitsTheList()
    {
        AssertTree(
            """
            document
              bullet_list * tight
                item
                  paragraph "a"
              thematic_break
              bullet_list * tight
                item
                  paragraph "b"
            """,
            "* a\n* * *\n* b\n");
    }

    // ---------------------------------------------------------------- leaf blocks

    [TestMethod]
    [DataRow("<script>\nx\n</script>\ny\n", 1, "<script>\nx\n</script>")]
    [DataRow("<!-- c\n\nd -->\n", 2, "<!-- c\n\nd -->")]
    [DataRow("<?php\n\n?>\n", 3, "<?php\n\n?>")]
    [DataRow("<!DOCTYPE html>\nx\n", 4, "<!DOCTYPE html>")]
    [DataRow("<![CDATA[\n\n]]>\n", 5, "<![CDATA[\n\n]]>")]
    [DataRow("<div>\n\nx\n", 6, "<div>")]
    [DataRow("<custom-tag a=\"b\">\n\nx\n", 7, "<custom-tag a=\"b\">")]
    public void Parse_HtmlBlockStart_RecordsTheConditionAndEndsWhereItsRuleSays(string source, int kind, string literal)
    {
        var first = (BlockNode)BlockParser.Parse(source).Document.Children[0];

        HtmlBlockNode html = Assert.IsInstanceOfType<HtmlBlockNode>(first);
        Assert.AreEqual((HtmlBlockKind)kind, html.Kind);
        Assert.AreEqual(literal, html.Literal);
    }

    [TestMethod]
    public void Parse_HtmlBlockOfKindSeven_CannotInterruptAParagraph()
    {
        AssertTree(
            """
            document
              paragraph "a\n<custom>"
            """,
            "a\n<custom>\n");
    }

    [TestMethod]
    public void Parse_HtmlBlockOfKindSix_InterruptsAParagraph()
    {
        AssertTree(
            """
            document
              paragraph "a"
              html_block 6 "<div>"
            """,
            "a\n<div>\n");
    }

    [TestMethod]
    public void Parse_BacktickFenceWithBacktickInInfo_IsNotAnOpeningFence()
    {
        AssertTree(
            """
            document
              paragraph "``` a`b\nc"
              fenced_code `3 ""
            """,
            "``` a`b\nc\n```\n");
    }

    [TestMethod]
    public void Parse_TildeFenceInfo_MayContainBackticks()
    {
        AssertTree(
            """
            document
              fenced_code ~3 info="a`b" "c\n"
            """,
            "~~~ a`b\nc\n~~~\n");
    }

    [TestMethod]
    public void Parse_FenceInfo_ResolvesEscapesAndCharacterReferences()
    {
        AssertTree(
            """
            document
              fenced_code `3 info="ruby*&<ö" ""
            """,
            "``` ruby\\*&amp;&lt;&ouml;\n```\n");
    }

    [TestMethod]
    public void Parse_FenceLanguage_IsTheFirstWordOfTheInfo()
    {
        FencedCodeBlockNode fence = Assert.IsInstanceOfType<FencedCodeBlockNode>(BlockParser.Parse("```csharp title=x\n```\n").Document.Children[0]);

        Assert.AreEqual("csharp", fence.Language);
        Assert.AreEqual("csharp title=x", fence.Info);
        Assert.AreEqual(3, fence.FenceLength);
        Assert.AreEqual('`', fence.FenceCharacter);
    }

    [TestMethod]
    public void Parse_IndentedFence_RemovesUpToThatIndentationFromTheContent()
    {
        AssertTree(
            """
            document @1:1-4:5
              fenced_code `3 "aaa\naaa\n" @1:3-4:5
            """,
            "  ```\n  aaa\n  aaa\n  ```\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_UnclosedFence_RunsToTheEndOfTheContainer()
    {
        AssertTree(
            """
            document
              block_quote
                fenced_code `3 "a\n"
              paragraph "b"
            """,
            "> ```\n> a\n\nb\n");
    }

    [TestMethod]
    [DataRow("# foo #\n", "foo")]
    [DataRow("# foo ##   \n", "foo")]
    [DataRow("# foo#\n", "foo#")]
    [DataRow("### foo \\###\n", "foo \\###")]
    [DataRow("# #\n", "")]
    [DataRow("#\n", "")]
    [DataRow("#\tfoo\t\n", "foo")]
    public void Parse_AtxHeading_StripsTheClosingSequenceAndSurroundingWhitespace(string source, string expectedContent)
    {
        AtxHeadingNode heading = Assert.IsInstanceOfType<AtxHeadingNode>(BlockParser.Parse(source).Document.Children[0]);

        Assert.AreEqual(expectedContent, heading.RawContent!.Text);
    }

    [TestMethod]
    public void Parse_AtxHeading_RawContentMapsToTheSourceColumns()
    {
        AtxHeadingNode heading = Assert.IsInstanceOfType<AtxHeadingNode>(BlockParser.Parse("  ##   foo bar ##\n").Document.Children[0]);

        Assert.AreEqual(2, heading.Level);
        Assert.IsTrue(heading.RawContent!.TryGetPosition(0, out int line, out int column));
        Assert.AreEqual((1, 8), (line, column));
        Assert.IsTrue(heading.RawContent.TryGetPosition(6, out line, out column));
        Assert.AreEqual((1, 14), (line, column));
        Assert.AreEqual(new SourceSpan(1, 3, 1, 17), heading.Span);
    }

    // ---------------------------------------------------------------- paragraphs and raw inline content

    [TestMethod]
    public void Parse_Paragraph_KeepsInteriorTrailingSpacesAndDropsTheFinalOnes()
    {
        ParagraphNode paragraph = Assert.IsInstanceOfType<ParagraphNode>(BlockParser.Parse("  foo  \n   bar \t \n").Document.Children[0]);

        Assert.AreEqual("foo  \nbar", paragraph.RawContent!.Text);
    }

    [TestMethod]
    public void Parse_ParagraphInBlockQuote_RawContentMapsEachLineToTheSource()
    {
        BlockQuoteNode quote = Assert.IsInstanceOfType<BlockQuoteNode>(BlockParser.Parse("> foo\n>   bar\nbaz\n").Document.Children[0]);
        ParagraphNode paragraph = Assert.IsInstanceOfType<ParagraphNode>(quote.Children[0]);
        RawInlineContent raw = paragraph.RawContent!;

        Assert.AreEqual("foo\nbar\nbaz", raw.Text);
        CollectionAssert.AreEqual(
            new[] { new RawSegment(0, 3, 1, 3), new RawSegment(4, 3, 2, 5), new RawSegment(8, 3, 3, 1) },
            raw.Segments.ToArray());
        Assert.IsTrue(raw.TryGetPosition(9, out int line, out int column));
        Assert.AreEqual((3, 2), (line, column));
        Assert.IsTrue(raw.TryGetPosition(raw.Text.Length, out line, out column));
        Assert.AreEqual((3, 4), (line, column));
        Assert.IsFalse(raw.TryGetPosition(raw.Text.Length + 1, out _, out _));
        Assert.IsFalse(raw.TryGetPosition(-1, out _, out _));
    }

    [TestMethod]
    public void RawInlineContent_Slice_ClipsAndMovesTheSegments()
    {
        RawInlineContent raw = new("ab\ncd", [new RawSegment(0, 2, 4, 3), new RawSegment(3, 2, 5, 1)]);

        RawInlineContent slice = raw.Slice(1, 3);

        Assert.AreEqual("b\nc", slice.Text);
        CollectionAssert.AreEqual(new[] { new RawSegment(0, 1, 4, 4), new RawSegment(2, 1, 5, 1) }, slice.Segments.ToArray());
        Assert.IsTrue(raw.Slice(2, 0).IsEmpty);
        Assert.IsFalse(RawInlineContent.Empty.TryGetPosition(0, out _, out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => raw.Slice(4, 2));
    }

    [TestMethod]
    public void Parse_SetextHeadingWithLinkDefinitionsAbove_StartsAfterTheDefinitions()
    {
        AssertTree(
            """
            document @1:1-3:3
              link_definition label="a" "/u" @1:1-1:7
              setext_heading 1 "Foo" @2:1-3:3
            """,
            "[a]: /u\nFoo\n===\n",
            spans: true);
    }

    [TestMethod]
    public void Parse_ParagraphAfterDefinitions_StartsAfterThem()
    {
        AssertTree(
            """
            document @1:1-3:3
              link_definition label="a" "/u" @1:1-1:7
              paragraph "Foo\nbar" @2:1-3:3
            """,
            "[a]: /u\nFoo\nbar\n",
            spans: true);
    }

    // ---------------------------------------------------------------- link reference definitions

    [TestMethod]
    public void Parse_Definitions_AreCollectedByNormalizedLabel()
    {
        BlockParseResult result = BlockParser.Parse("[Foo   Bar]: /one \"T\"\n[ΑΓΩ]: /two\n[ẞ]: /three\n");

        Assert.AreEqual(3, result.References.Count);
        Assert.IsTrue(result.References.TryGetDefinition("foo\nbar", out LinkReferenceDefinitionNode? one));
        Assert.AreEqual("/one", one.Destination);
        Assert.AreEqual("T", one.Title);
        Assert.IsTrue(result.References.TryGetDefinition("αγω", out LinkReferenceDefinitionNode? two));
        Assert.AreEqual("/two", two.Destination);
        Assert.IsTrue(result.References.TryGetDefinition("SS", out LinkReferenceDefinitionNode? three));
        Assert.AreEqual("/three", three.Destination);
        Assert.IsFalse(result.References.TryGetDefinition("missing", out _));
        Assert.IsFalse(result.References.TryGetDefinition(" \t ", out _));
    }

    [TestMethod]
    public void Parse_DuplicateDefinition_FirstOneWinsAndBothStayInTheTree()
    {
        BlockParseResult result = BlockParser.Parse("[a]: first\n\n[A]: second\n");

        Assert.IsTrue(result.References.TryGetDefinition("a", out LinkReferenceDefinitionNode? definition));
        Assert.AreEqual("first", definition.Destination);
        Assert.AreEqual(1, result.References.Count);
        Assert.AreEqual(2, result.Document.Children.OfType<LinkReferenceDefinitionNode>().Count());
    }

    [TestMethod]
    public void Parse_DefinitionsInContainers_AreCollectedForTheWholeDocument()
    {
        BlockParseResult result = BlockParser.Parse("> [q]: /quote\n\n- [i]: /item\n");

        Assert.IsTrue(result.References.TryGetDefinition("q", out _));
        Assert.IsTrue(result.References.TryGetDefinition("i", out _));
    }

    [TestMethod]
    public void Parse_DefinitionInCodeOrAfterParagraphText_IsNotCollected()
    {
        BlockParseResult result = BlockParser.Parse("    [a]: /u\n\n```\n[b]: /u\n```\n\ntext\n[c]: /u\n");

        Assert.AreEqual(0, result.References.Count);
    }

    [TestMethod]
    public void Parse_DefinitionDestinationAndTitle_ResolveEscapesAndReferences()
    {
        BlockParseResult result = BlockParser.Parse("[a]: <b\\>c&amp;d> \"t&ouml;\\\"x\"\n");

        Assert.IsTrue(result.References.TryGetDefinition("a", out LinkReferenceDefinitionNode? definition));
        Assert.AreEqual("b>c&d", definition.Destination);
        Assert.AreEqual("tö\"x", definition.Title);
        Assert.AreEqual("a", definition.Label);
    }

    [TestMethod]
    public void Parse_DefinitionWithEmptyTitle_KeepsTheEmptyTitle()
    {
        BlockParseResult result = BlockParser.Parse("[a]: /u \"\"\n");

        Assert.IsTrue(result.References.TryGetDefinition("a", out LinkReferenceDefinitionNode? definition));
        Assert.AreEqual(string.Empty, definition.Title);
    }

    [TestMethod]
    public void Parse_DefinitionSpan_CoversTheLinesOfTheDefinition()
    {
        AssertTree(
            """
            document @1:1-4:3
              link_definition label="foo" "/url" title="a\nb" @1:1-3:2
              paragraph "end" @4:1-4:3
            """,
            "[foo]: /url\n  \"a\nb\"\nend\n",
            spans: true);
    }
    // ---------------------------------------------------------------- GFM tables

    // The second line looks like a setext heading underline, so the definition leaves the paragraph, and then like a delimiter row without a header row.
    [TestMethod]
    [DataRow("-")]
    [DataRow("--")]
    public void Parse_UnderlineBelowADefinition_IsAParagraph(string line)
    {
        AssertTree(
            $"""
            document
              link_definition label="r" "-"
              paragraph "{line}"
            """,
            "[r]:-\n" + line);
    }

    [TestMethod]
    public void Parse_Table_BuildsHeaderAndBodyRowsWithAlignments()
    {
        AssertTree(
            """
            document @1:1-4:13
              table left,center,right,none @1:1-4:13
                table_row header @1:1-1:17
                  table_cell "a" @1:3-1:3
                  table_cell "b" @1:7-1:7
                  table_cell "c" @1:11-1:11
                  table_cell "d" @1:15-1:15
                table_row @3:1-3:13
                  table_cell "1" @3:3-3:3
                  table_cell "2" @3:7-3:7
                  table_cell "3" @3:11-3:11
                table_row @4:1-4:13
                  table_cell "" @4:2-4:2
                  table_cell "x" @4:7-4:7
                  table_cell "" @4:10-4:10
            """,
            "| a | b | c | d |\n|:--|:-:|--:|---|\n| 1 | 2 | 3 |\n|   | x |   |\n",
            spans: true);
    }
    [TestMethod]
    public void Parse_TableWithoutOuterPipes_IsATable()
    {
        AssertTree(
            """
            document
              table center,right
                table_row header
                  table_cell "abc"
                  table_cell "defghi"
                table_row
                  table_cell "bar"
                  table_cell "baz"
            """,
            "| abc | defghi |\n:-: | -----------:\nbar | baz\n");
    }

    [TestMethod]
    public void Parse_TableCellWithEscapedPipe_KeepsThePipeInTheCell()
    {
        AssertTree(
            """
            document
              table none
                table_row header
                  table_cell "f|oo"
                table_row
                  table_cell "b `|` az"
                table_row
                  table_cell "b **|** im"
            """,
            "| f\\|oo  |\n| ------ |\n| b `\\|` az |\n| b **\\|** im |\n");
    }

    [TestMethod]
    public void Parse_TableCellWithEscapedPipe_MapsBothSidesOfTheRemovedBackslash()
    {
        TableNode table = Assert.IsInstanceOfType<TableNode>(BlockParser.Parse("| a\\|b |\n|---|\n").Document.Children[0]);
        TableCellNode cell = Assert.IsInstanceOfType<TableCellNode>(table.Children[0].Children[0]);

        Assert.AreEqual("a|b", cell.RawContent!.Text);
        CollectionAssert.AreEqual(new[] { new RawSegment(0, 1, 1, 3), new RawSegment(1, 2, 1, 5) }, cell.RawContent.Segments.ToArray());
    }

    [TestMethod]
    public void Parse_TableRows_AreNotPaddedAndExcessCellsAreDropped()
    {
        AssertTree(
            """
            document
              table none,none
                table_row header
                  table_cell "abc"
                  table_cell "def"
                table_row
                  table_cell "bar"
                table_row
                  table_cell "bar"
                  table_cell "baz"
            """,
            "| abc | def |\n| --- | --- |\n| bar |\n| bar | baz | boo |\n");
    }

    [TestMethod]
    public void Parse_TableEndsAtABlankLineOrAnotherBlock()
    {
        AssertTree(
            """
            document
              table none,none
                table_row header
                  table_cell "abc"
                  table_cell "def"
                table_row
                  table_cell "bar"
                  table_cell "baz"
              block_quote
                paragraph "bar"
              paragraph "para"
              table none
                table_row header
                  table_cell "h"
                table_row
                  table_cell "x"
              atx_heading 1 "head"
            """,
            "| abc | def |\n| --- | --- |\n| bar | baz |\n> bar\n\npara\n\n| h |\n|---|\n| x |\n# head\n");
    }

    [TestMethod]
    public void Parse_TableWithOnlyAHeaderRow_IsATable()
    {
        AssertTree(
            """
            document
              table none,none
                table_row header
                  table_cell "abc"
                  table_cell "def"
            """,
            "| abc | def |\n| --- | --- |\n");
    }

    [TestMethod]
    public void Parse_HeaderAndDelimiterWithDifferentCellCounts_IsAParagraph()
    {
        AssertTree(
            """
            document
              paragraph "| abc | def |\n| --- |\n| bar |"
            """,
            "| abc | def |\n| --- |\n| bar |\n");
    }

    [TestMethod]
    public void Parse_TableAfterParagraphLines_KeepsThemAsAParagraph()
    {
        AssertTree(
            """
            document @1:1-4:9
              paragraph "Hello\nworld" @1:1-2:5
              table none,none @3:1-4:9
                table_row header @3:1-3:9
                  table_cell "a" @3:3-3:3
                  table_cell "b" @3:7-3:7
            """,
            "Hello\nworld\n| a | b |\n| - | - |\n",
            spans: true);
    }

    [TestMethod]
    [DataRow("a\n:-\n", DisplayName = "no pipe in header or delimiter row")]
    [DataRow("| a | b |\n|---|-a-|\n", DisplayName = "delimiter cell with a letter")]
    [DataRow("| a | b |\n|---||---|\n", DisplayName = "empty delimiter cell")]
    [DataRow("| a | b |\n|---|--: x|\n", DisplayName = "delimiter cell with trailing text")]
    [DataRow("| a | b |\n    |---|---|\n", DisplayName = "indented delimiter row")]
    public void Parse_NotATable_StaysAParagraph(string source)
    {
        var first = (BlockNode)BlockParser.Parse(source).Document.Children[0];

        Assert.IsInstanceOfType<ParagraphNode>(first);
    }

    [TestMethod]
    public void Parse_TableInsideBlockQuoteAndListItem_UsesTheContainerPrefix()
    {
        AssertTree(
            """
            document
              block_quote
                table none
                  table_row header
                    table_cell "a"
                  table_row
                    table_cell "1"
                paragraph "lazy"
              bullet_list - tight
                item
                  table none,none
                    table_row header
                      table_cell "x"
                      table_cell "y"
                    table_row
                      table_cell "1"
                      table_cell "2"
            """,
            "> | a |\n> |---|\n> | 1 |\n>\n> lazy\n\n- | x | y |\n  |---|---|\n  | 1 | 2 |\n");
    }

    [TestMethod]
    public void Parse_TableWithMoreColumnsThanTheLimit_IsAParagraph()
    {
        MarkdownLimits limits = new() { MaxTableColumns = 2 };

        BlockParseResult narrow = BlockParser.Parse("| a | b |\n|---|---|\n", limits);
        BlockParseResult wide = BlockParser.Parse("| a | b | c |\n|---|---|---|\n", limits);

        Assert.IsInstanceOfType<TableNode>(narrow.Document.Children[0]);
        Assert.IsInstanceOfType<ParagraphNode>(wide.Document.Children[0]);
    }

    // ---------------------------------------------------------------- GFM task lists

    [TestMethod]
    public void Parse_TaskListItems_SplitTheMarkerOffTheFirstParagraph()
    {
        AssertTree(
            """
            document @1:1-5:3
              bullet_list - tight @1:1-5:3
                item @1:1-1:7
                  paragraph "a" @1:3-1:7
                    task_marker unchecked @1:3-1:5
                item @2:1-2:7
                  paragraph "b" @2:3-2:7
                    task_marker checked @2:3-2:5
                item @3:1-3:10
                  paragraph "c" @3:5-3:10
                    task_marker checked @3:5-3:7
                item @4:1-5:3
                  paragraph "d\ne" @4:3-5:3
                    task_marker unchecked @4:3-4:5
            """,
            "- [ ] a\n- [x] b\n-   [X]  c\n- [ ]\td\n  e\n",
            spans: true);
    }
    [TestMethod]
    [DataRow("- []  a\n", "[]  a", DisplayName = "no box")]
    [DataRow("- [ ]a\n", "[ ]a", DisplayName = "no space after the box")]
    [DataRow("- [y] a\n", "[y] a", DisplayName = "other letter")]
    [DataRow("- [ ]\n", "[ ]", DisplayName = "nothing after the box")]
    [DataRow("- a\n  [ ] b\n", "a\n[ ] b", DisplayName = "not at the start of the paragraph")]
    [DataRow("[ ] a\n", "[ ] a", DisplayName = "not in a list item")]
    public void Parse_NotATaskMarker_StaysTextOfTheParagraph(string source, string expectedText)
    {
        MarkdownNode paragraph = BlockParser.Parse(source).Document.DescendantsAndSelf().OfType<ParagraphNode>().First();

        Assert.AreEqual(expectedText, ((ParagraphNode)paragraph).RawContent!.Text);
        Assert.IsEmpty(paragraph.Children);
    }

    [TestMethod]
    public void Parse_TaskMarkerInOrderedAndNestedItems_IsRecognized()
    {
        BlockParseResult result = BlockParser.Parse("1. [x] a\n   - [ ] b\n");

        TaskListMarkerNode[] markers = [.. result.Document.DescendantsAndSelf().OfType<TaskListMarkerNode>()];
        Assert.HasCount(2, markers);
        Assert.IsTrue(markers[0].IsChecked);
        Assert.IsFalse(markers[1].IsChecked);
    }

    // ---------------------------------------------------------------- limits and robustness

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_BlockQuotesAtTheDepthLimit_Parse()
    {
        BlockParseResult result = BlockParser.Parse(new string('>', MarkdownLimits.DefaultMaxBlockDepth) + " x\n");

        Assert.AreEqual(MarkdownLimits.DefaultMaxBlockDepth, result.Document.Descendants().OfType<BlockQuoteNode>().Count());
        Assert.AreEqual(MarkdownLimits.DefaultMaxBlockDepth + 1, MaxDepth(result.Document));
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_BlockQuotesBeyondTheDepthLimit_ThrowAtTheMarkerThatExceedsIt()
    {
        string source = new('>', MarkdownLimits.DefaultMaxBlockDepth + 1000);

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse(source));

        Assert.AreEqual(MarkdownLimits.BlockDepthLimitName, exception.LimitId.Name);
        Assert.AreEqual(64L, exception.ConfiguredValue);
        Assert.AreEqual(65L, exception.ObservedValue);
        Assert.AreEqual(1, exception.Location!.Line);
        Assert.AreEqual(65, exception.Location.Column);
        Assert.AreEqual("PS0511", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_NestingLimit_CanBeLowered()
    {
        MarkdownLimits limits = new() { MaxBlockDepth = 3 };

        BlockParseResult ok = BlockParser.Parse("> > > x\n", limits);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse("> > > > x\n", limits));

        Assert.AreEqual(3, ok.Document.Descendants().OfType<BlockQuoteNode>().Count());
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(7, exception.Location!.Column);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_NestedListsBeyondTheLimit_Throw()
    {
        MarkdownLimits limits = new() { MaxBlockDepth = 4 };

        BlockParseResult ok = BlockParser.Parse("- - x\n", limits);
        ResourceLimitExceededException onOneLine = Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse("- - - x\n", limits));
        ResourceLimitExceededException indented = Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse("- a\n  - b\n    1. c\n", limits));

        Assert.AreEqual(2, ok.Document.Descendants().OfType<ListNode>().Count());
        Assert.AreEqual(6L, onOneLine.ObservedValue);
        Assert.AreEqual(5, onOneLine.Location!.Column);
        Assert.AreEqual(3, indented.Location!.Line);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_SiblingItemsOfAList_DoNotDeepenTheNesting()
    {
        MarkdownLimits limits = new() { MaxBlockDepth = 2 };

        BlockParseResult result = BlockParser.Parse("- a\n- b\n- c\n\n  d\n", limits);

        Assert.HasCount(3, result.Document.Descendants().OfType<ListItemNode>().ToArray());
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_MarkersThatOpenNoContainer_AreNotCountedAgainstTheDepthLimit()
    {
        MarkdownLimits limits = new() { MaxBlockDepth = 1 };

        // A thematic break, an ordered marker that cannot interrupt a paragraph, an empty item that cannot interrupt a paragraph and an
        // indented code block are not containers, so a limit of one level does not reject them.
        BlockParseResult result = BlockParser.Parse("- - -\n\npara\n2. x\n\npara\n*\n\n    - code\n", limits);

        Assert.IsEmpty(result.Document.Descendants().OfType<ListNode>().ToArray());
    }

    [TestMethod]
    public void Parse_DocumentWithinTheLimits_Parses()
    {
        BlockParseResult result = BlockParser.Parse("> - a\n");

        Assert.HasCount(1, result.Document.Descendants().OfType<ListNode>().ToArray());
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_SourceLongerThanTheLimit_ThrowsAndSourceAtTheLimitParses()
    {
        MarkdownLimits limits = new() { MaxInputLength = 10 };

        BlockParseResult ok = BlockParser.Parse("0123456789", limits);
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse("0123456789a", limits));

        Assert.HasCount(1, ok.Document.Children);
        Assert.AreEqual(MarkdownLimits.InputLengthLimitName, exception.LimitId.Name);
        Assert.AreEqual(10L, exception.ConfiguredValue);
        Assert.AreEqual(11L, exception.ObservedValue);
        Assert.Contains("MaxMarkdownInputLength", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-DIA-112")]
    public void Parse_LimitExceeded_DeliversPs0511BeforeTheExceptionIsThrown()
    {
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new DiagnosticsOptions { Sink = sink }.CreateReporter();

        Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse("> > > x", new MarkdownLimits { MaxBlockDepth = 2 }, reporter));

        Diagnostic diagnostic = Assert.ContainsSingle(sink.Diagnostics);
        Assert.AreEqual("PS0511", diagnostic.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(1, diagnostic.Location!.Line);
        Assert.AreEqual(5, diagnostic.Location.Column);
        Assert.Contains("MaxMarkdownBlockDepth", diagnostic.Message);
    }

    [TestMethod]
    public void Limits_InvalidValues_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarkdownLimits { MaxInputLength = -1 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarkdownLimits { MaxBlockDepth = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarkdownLimits { MaxInlineDepth = 0 });
        Assert.Throws<ArgumentOutOfRangeException>(() => new MarkdownLimits { MaxTableColumns = 0 });
    }

    [TestMethod]
    public void Limits_Defaults_AreTheValuesOfTheBacklog()
    {
        MarkdownLimits limits = MarkdownLimits.Default;

        Assert.AreEqual(10 * 1024 * 1024, limits.MaxInputLength);
        Assert.AreEqual(64, limits.MaxBlockDepth);
        Assert.AreEqual(64, limits.MaxInlineDepth);
        Assert.AreEqual(1000, limits.MaxTableColumns);
    }

    // The inputs below are the shapes that make a naive block parser overflow the stack or take quadratic time. They
    // are sized so that a quadratic algorithm would take minutes; the test timeout fails them. The depth limit ends the
    // deep ones early, so the long-running ones are the wide shapes.

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_OneMillionBlockQuoteMarkers_ThrowsAtTheDepthLimitWithoutOverflowingTheStack()
    {
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => BlockParser.Parse(new string('>', 1_000_000), new MarkdownLimits { MaxInputLength = 2_000_000 }));

        Assert.AreEqual(65L, exception.ObservedValue);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_HundredThousandListMarkersOnOneLine_AreBoundedByTheDepthLimit()
    {
        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => BlockParser.Parse(string.Concat(Enumerable.Repeat("- ", 100_000)) + "x\n"));

        Assert.AreEqual(MarkdownLimits.BlockDepthLimitName, exception.LimitId.Name);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_ManyLinesAtMaximumDepth_ParsesInLinearTime()
    {
        string line = new string('>', MarkdownLimits.DefaultMaxBlockDepth) + " x\n";

        BlockParseResult result = BlockParser.Parse(string.Concat(Enumerable.Repeat(line, 2000)));

        Assert.AreEqual(MarkdownLimits.DefaultMaxBlockDepth + 1, MaxDepth(result.Document));
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_ThreeHundredThousandSetextHeadings_ParsesInLinearTime()
    {
        BlockParseResult result = BlockParser.Parse(string.Concat(Enumerable.Repeat("a\n===\n", 300_000)));

        Assert.HasCount(300_000, result.Document.Children);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_ManyDefinitionOnlyParagraphs_ParsesInLinearTime()
    {
        BlockParseResult result = BlockParser.Parse(string.Concat(Enumerable.Repeat("[a]: /u\n\n", 200_000)));

        Assert.HasCount(200_000, result.Document.Children);
        Assert.AreEqual(1, result.References.Count);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_UnclosedTitlesAndBracketsInAParagraph_ParseInLinearTime()
    {
        BlockParseResult result = BlockParser.Parse(string.Concat(Enumerable.Repeat("[a]: /u\n(x\n", 200_000)));

        Assert.IsGreaterThan(0, result.Document.Children.Count);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_WideTableWithManyShortRows_DoesNotPadTheRows()
    {
        const int Columns = 900;
        string header = "|" + string.Concat(Enumerable.Repeat("a|", Columns)) + "\n";
        string delimiter = "|" + string.Concat(Enumerable.Repeat("-|", Columns)) + "\n";

        BlockParseResult result = BlockParser.Parse(header + delimiter + string.Concat(Enumerable.Repeat("x\n", 100_000)));

        TableNode table = Assert.IsInstanceOfType<TableNode>(result.Document.Children[0]);
        Assert.HasCount(100_001, table.Children);
        Assert.AreEqual(1, table.Children[100_000].Children.Count);
        Assert.AreEqual(Columns, table.ColumnAlignments.Count);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_LongListsAndLooseItems_ParseInLinearTime()
    {
        BlockParseResult tight = BlockParser.Parse(string.Concat(Enumerable.Repeat("- a\n", 300_000)));
        BlockParseResult loose = BlockParser.Parse(string.Concat(Enumerable.Repeat("- a\n\n", 200_000)));

        Assert.IsTrue(((ListNode)tight.Document.Children[0]).IsTight);
        Assert.IsFalse(((ListNode)loose.Document.Children[0]).IsTight);
    }

    [TestMethod]
    [Requirement("FR-ENH-401")]
    public void Parse_IndentedListsThatKeepNesting_ThrowWhenTheTreeWouldBeDeeperThanTheLimitAllows()
    {
        string source = string.Concat(Enumerable.Range(0, 3000).Select(i => new string(' ', i * 2) + "- x\n"));

        Assert.Throws<ResourceLimitExceededException>(() => BlockParser.Parse(source));
    }

    private static int MaxDepth(MarkdownNode root)
    {
        int max = 0;
        Stack<(MarkdownNode Node, int Depth)> pending = new();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            (MarkdownNode node, int depth) = pending.Pop();
            max = Math.Max(max, depth);
            foreach (MarkdownNode child in node.Children)
            {
                pending.Push((child, depth + 1));
            }
        }

        return max;
    }

    [TestMethod]
    public void Parse_SameSourceTwice_GivesTheSameTree()
    {
        Assert.AreEqual(Tree(SampleDocument, spans: true), Tree(SampleDocument, spans: true));
    }

    [TestMethod]
    public void Parse_Culture_DoesNotChangeTheTree()
    {
        // Needs culture data: only meaningful in the InvariantGlobalizationOff configuration (FR-TST-008).
        TestGlobalization.RequireCultureData();
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
            string turkish = Tree("1. I\n\n[I]: /I\n\n<DIV>\nx\n");

            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.AreEqual(Tree("1. I\n\n[I]: /I\n\n<DIV>\nx\n"), turkish);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Parse_EveryNodeOfTheTree_HasASourceSpanInsideItsParent()
    {
        BlockParseResult result = BlockParser.Parse(SampleDocument + "\n| a | b |\n|---|---|\n| 1 | 2 |\n\n- [ ] t\n\n[r]: /u\n");

        foreach (MarkdownNode node in result.Document.Descendants())
        {
            Assert.IsFalse(node.Span.IsNone, node.GetType().Name);
            Assert.IsTrue(node.Parent!.Span.Contains(node.Span.StartLine, node.Span.StartColumn), $"{node.GetType().Name} {node.Span} in {node.Parent.Span}");
            Assert.IsTrue(node.Parent.Span.Contains(node.Span.EndLine, node.Span.EndColumn), $"{node.GetType().Name} {node.Span} in {node.Parent.Span}");
        }
    }

    [TestMethod]
    public void Parse_LargeRandomishDocument_BuildsATreeThatTheFormatterCanWalk()
    {
        StringBuilder builder = new();
        string[] pieces = ["# h\n", "> q\n", "- i\n", "  - n\n", "1. o\n", "\n", "    c\n", "```\n", "text\n", "---\n", "<div>\n", "| a | b |\n", "|---|---|\n", "[l]: /u\n", "\t> \t- x\n"];
        Random random = TestRandom.Create();
        for (int i = 0; i < 20_000; i++)
        {
            builder.Append(pieces[random.Next(pieces.Length)]);
        }

        BlockParseResult result = BlockParser.Parse(builder.ToString());

        Assert.IsGreaterThan(0, BlockTreeFormatter.Format(result.Document).Length);
    }
}
