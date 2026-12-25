// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Markdown.Syntax;

namespace PowerSharp.Import.Markdown.Tests.Syntax;

[TestClass]
public sealed class AstTests
{
    private static readonly SourceSpan s_span = new(3, 1, 4, 9);

    private static readonly string[] s_expectedConcreteTypes =
    [
        "DocumentNode", "BlockQuoteNode", "ListNode", "ListItemNode", "ThematicBreakNode", "AtxHeadingNode",
        "SetextHeadingNode", "IndentedCodeBlockNode", "FencedCodeBlockNode", "MathBlockNode", "HtmlBlockNode",
        "LinkReferenceDefinitionNode", "ParagraphNode", "TableNode", "TableRowNode", "TableCellNode", "TextNode",
        "CodeSpanNode", "MathSpanNode", "EmphasisNode", "StrongNode", "StrikethroughNode", "LinkNode", "ImageNode", "AutolinkNode",
        "RawHtmlNode", "SoftBreakNode", "HardBreakNode", "TaskListMarkerNode",
    ];

    [TestMethod]
    public void EveryCommonMarkAndGfmNodeTypeExistsAndIsSealed()
    {
        var concrete = typeof(MarkdownNode).Assembly.GetTypes()
            .Where(t => typeof(MarkdownNode).IsAssignableFrom(t) && !t.IsAbstract)
            .ToList();

        CollectionAssert.AreEquivalent(s_expectedConcreteTypes, concrete.Select(t => t.Name).ToList());
        Assert.IsTrue(concrete.All(t => t.IsSealed), "Every concrete node type must be sealed.");
        Assert.IsTrue(concrete.All(t => !t.IsPublic), "The syntax tree is internal (spec 40 defines no public AST).");
    }

    [TestMethod]
    public void EveryNodeKeepsItsSpan()
    {
        foreach (MarkdownNode node in CreateOneOfEach())
        {
            Assert.AreEqual(s_span, node.Span, node.GetType().Name);
            Assert.IsNull(node.Parent, node.GetType().Name);
            Assert.AreEqual(0, node.Children.Count, node.GetType().Name);
        }
    }

    [TestMethod]
    public void EveryNodeAcceptsIntoItsOwnVisitMethod()
    {
        foreach (MarkdownNode node in CreateOneOfEach())
        {
            RecordingVisitor visitor = new();

            visitor.Visit(node);

            CollectionAssert.AreEqual(new[] { node.GetType().Name }, visitor.Visited, node.GetType().Name);
        }
    }

    [TestMethod]
    public void ChildSpansAreIndependentOfTheirParents()
    {
        DocumentNode document = new(new SourceSpan(1, 1, 5, 1));
        ParagraphNode paragraph = new(new SourceSpan(2, 1, 3, 7));
        document.Append(paragraph);
        TextNode text = new(new SourceSpan(2, 1, 2, 5), "word");
        paragraph.Append(text);

        Assert.AreEqual(new SourceSpan(2, 1, 3, 7), document.Children[0].Span);
        Assert.AreEqual(new SourceSpan(2, 1, 2, 5), paragraph.Children[0].Span);
        Assert.IsTrue(document.Span.Contains(text.Span.StartLine, text.Span.StartColumn));
    }

    [TestMethod]
    public void NodesWithoutSourcePositionUseNone()
    {
        TextNode text = new(SourceSpan.None, "x");

        Assert.IsTrue(text.Span.IsNone);
    }

    [TestMethod]
    public void SpanCanBeExtendedByTheParsers()
    {
        ParagraphNode paragraph = new(new SourceSpan(1, 1, 1, 5));

        paragraph.Span = paragraph.Span.Union(new SourceSpan(2, 1, 2, 9));

        Assert.AreEqual(new SourceSpan(1, 1, 2, 9), paragraph.Span);
    }

    [TestMethod]
    public void Append_SetsParentAndKeepsOrder()
    {
        DocumentNode document = new(s_span);
        ParagraphNode first = new(s_span);
        ThematicBreakNode second = new(s_span);

        document.Append(first);
        document.Append(second);

        Assert.AreSame(document, first.Parent);
        Assert.AreSame(document, second.Parent);
        Assert.AreEqual(2, document.Children.Count);
        Assert.AreSame(first, document.Children[0]);
        Assert.AreSame(second, document.Children[1]);
    }

    [TestMethod]
    public void Insert_PlacesTheChildAtTheIndex()
    {
        DocumentNode document = new(s_span);
        ParagraphNode a = new(s_span);
        ParagraphNode b = new(s_span);
        ParagraphNode c = new(s_span);
        document.Append(a);
        document.Append(c);

        document.Insert(1, b);

        CollectionAssert.AreEqual(new MarkdownNode[] { a, b, c }, document.Children.ToList());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.Insert(4, new ParagraphNode(s_span)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => document.Insert(-1, new ParagraphNode(s_span)));
    }

    [TestMethod]
    public void Append_NodeThatHasAParent_Throws()
    {
        DocumentNode first = new(s_span);
        DocumentNode second = new(s_span);
        ParagraphNode paragraph = new(s_span);
        first.Append(paragraph);

        Assert.ThrowsExactly<InvalidOperationException>(() => second.Append(paragraph));
        Assert.AreSame(first, paragraph.Parent);
        Assert.AreEqual(0, second.Children.Count);
    }

    [TestMethod]
    public void Append_AncestorOrSelf_Throws()
    {
        BlockQuoteNode outer = new(s_span);
        BlockQuoteNode inner = new(s_span);
        outer.Append(inner);

        Assert.ThrowsExactly<InvalidOperationException>(() => inner.Append(outer));
        Assert.ThrowsExactly<InvalidOperationException>(() => outer.Append(outer));
    }

    [TestMethod]
    public void Append_Null_Throws()
    {
        DocumentNode document = new(s_span);

        Assert.ThrowsExactly<ArgumentNullException>(() => document.Append(null!));
    }

    [TestMethod]
    public void Remove_DetachesAChildAndAllowsMovingIt()
    {
        BlockQuoteNode quote = new(s_span);
        DocumentNode document = new(s_span);
        ParagraphNode paragraph = new(s_span);
        document.Append(paragraph);

        Assert.IsTrue(document.Remove(paragraph));
        Assert.IsNull(paragraph.Parent);
        Assert.AreEqual(0, document.Children.Count);
        Assert.IsFalse(document.Remove(paragraph));

        quote.Append(paragraph);
        Assert.AreSame(quote, paragraph.Parent);
        Assert.IsFalse(document.Remove(paragraph), "A node is only removed from its own parent.");
    }

    [TestMethod]
    public void Clear_DetachesAllInlineChildren()
    {
        ParagraphNode paragraph = new(s_span);
        TextNode a = new(s_span, "a");
        TextNode b = new(s_span, "b");
        paragraph.Append(a);
        paragraph.Append(b);

        paragraph.Clear();

        Assert.AreEqual(0, paragraph.Children.Count);
        Assert.IsNull(a.Parent);
        Assert.IsNull(b.Parent);
    }

    [TestMethod]
    public void InlineContainers_HoldInlineChildren()
    {
        EmphasisNode emphasis = new(s_span);
        StrongNode strong = new(s_span);
        StrikethroughNode strike = new(s_span);
        LinkNode link = new(s_span, "/url", "title");
        ImageNode image = new(s_span, "/img.png");
        TextNode text = new(s_span, "t");

        emphasis.Append(strong);
        strong.Append(strike);
        strike.Append(link);
        link.Append(image);
        image.Append(text);

        Assert.AreSame(text, emphasis.DescendantsAndSelf().Last());
        Assert.IsTrue(link.Remove(image));
        Assert.AreEqual(0, link.Children.Count);
    }

    [TestMethod]
    public void NodesCompareByReference()
    {
        TextNode a = new(s_span, "same");
        TextNode b = new(s_span, "same");

        Assert.AreNotEqual(a, b);
    }

    [TestMethod]
    public void Headings_ValidateTheLevel()
    {
        Assert.AreEqual(6, new AtxHeadingNode(s_span, 6).Level);
        Assert.AreEqual(1, new AtxHeadingNode(s_span, 1).Level);
        Assert.AreEqual(2, new SetextHeadingNode(s_span, 2).Level);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AtxHeadingNode(s_span, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AtxHeadingNode(s_span, 7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SetextHeadingNode(s_span, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SetextHeadingNode(s_span, 3));
    }

    [TestMethod]
    public void Lists_DescribeBulletAndOrderedForms()
    {
        var bullet = ListNode.CreateBullet(s_span, '*');
        var ordered = ListNode.CreateOrdered(s_span, ')', 7, isTight: false);

        Assert.AreEqual(ListKind.Bullet, bullet.Kind);
        Assert.AreEqual('*', bullet.Marker);
        Assert.AreEqual(0, bullet.StartNumber);
        Assert.IsTrue(bullet.IsTight);
        Assert.AreEqual(ListKind.Ordered, ordered.Kind);
        Assert.AreEqual(')', ordered.Marker);
        Assert.AreEqual(7, ordered.StartNumber);
        Assert.IsFalse(ordered.IsTight);

        bullet.IsTight = false;
        Assert.IsFalse(bullet.IsTight);
        Assert.AreEqual(1, ListNode.CreateOrdered(s_span, '.').StartNumber);
        Assert.AreEqual(0, ListNode.CreateOrdered(s_span, '.', 0).StartNumber);
    }

    [TestMethod]
    public void Lists_RejectInvalidMarkers()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ListNode.CreateBullet(s_span, '.'));
        Assert.ThrowsExactly<ArgumentException>(() => ListNode.CreateOrdered(s_span, '-'));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ListNode.CreateOrdered(s_span, '.', -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ListNode.CreateOrdered(s_span, '.', 1_000_000_000));
    }

    [TestMethod]
    public void FencedCodeBlock_KeepsTheFenceAndDerivesTheLanguage()
    {
        FencedCodeBlockNode block = new(s_span, '~', 4, "  csharp  {.numbered}  ", "int x;\n");

        Assert.AreEqual('~', block.FenceCharacter);
        Assert.AreEqual(4, block.FenceLength);
        Assert.AreEqual("csharp", block.Language);
        Assert.AreEqual("int x;\n", block.Literal);
        Assert.AreEqual(string.Empty, new FencedCodeBlockNode(s_span, '`', 3).Language);
        Assert.AreEqual("tab", new FencedCodeBlockNode(s_span, '`', 3, "tab\tinfo").Language);
    }

    [TestMethod]
    public void FencedCodeBlock_ValidatesTheFence()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new FencedCodeBlockNode(s_span, '-', 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FencedCodeBlockNode(s_span, '`', 2));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FencedCodeBlockNode(s_span, '`', 3, null!));
    }

    [TestMethod]
    public void CodeBlocks_LiteralCanBeFilledByTheParser()
    {
        IndentedCodeBlockNode block = new(s_span);
        Assert.AreEqual(string.Empty, block.Literal);

        block.Literal = "a\nb\n";

        Assert.AreEqual("a\nb\n", block.Literal);
        Assert.ThrowsExactly<ArgumentNullException>(() => block.Literal = null!);
    }

    [TestMethod]
    public void HtmlBlock_KeepsKindAndLiteral()
    {
        HtmlBlockNode block = new(s_span, HtmlBlockKind.Comment, "<!-- notes: hi -->");

        Assert.AreEqual(HtmlBlockKind.Comment, block.Kind);
        Assert.AreEqual(2, (int)block.Kind);
        Assert.AreEqual("<!-- notes: hi -->", block.Literal);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HtmlBlockNode(s_span, (HtmlBlockKind)0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new HtmlBlockNode(s_span, (HtmlBlockKind)8));
    }

    [TestMethod]
    public void LinkReferenceDefinition_KeepsLabelDestinationAndOptionalTitle()
    {
        LinkReferenceDefinitionNode withTitle = new(s_span, "Foo", "/url", "t");
        LinkReferenceDefinitionNode withoutTitle = new(s_span, "bar", string.Empty);

        Assert.AreEqual("Foo", withTitle.Label);
        Assert.AreEqual("/url", withTitle.Destination);
        Assert.AreEqual("t", withTitle.Title);
        Assert.IsNull(withoutTitle.Title);
        Assert.AreEqual(string.Empty, withoutTitle.Destination);
        Assert.ThrowsExactly<ArgumentNullException>(() => new LinkReferenceDefinitionNode(s_span, null!, "/u"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LinkReferenceDefinitionNode(s_span, "l", null!));
    }

    [TestMethod]
    public void Table_KeepsColumnAlignmentsAsASnapshot()
    {
        List<TableAlignment> source = [TableAlignment.Left, TableAlignment.Center, TableAlignment.Right, TableAlignment.None];
        TableNode table = new(s_span, source);
        source.Clear();

        CollectionAssert.AreEqual(
            new[] { TableAlignment.Left, TableAlignment.Center, TableAlignment.Right, TableAlignment.None },
            table.ColumnAlignments.ToList());
    }

    [TestMethod]
    public void Table_RowsAndCellsCarryHeaderFlagAndAlignment()
    {
        TableNode table = new(s_span, [TableAlignment.Left, TableAlignment.Right]);
        TableRowNode header = new(s_span, isHeader: true);
        TableRowNode body = new(s_span);
        TableCellNode left = new(s_span, TableAlignment.Left);
        TableCellNode right = new(s_span, TableAlignment.Right);
        table.Append(header);
        table.Append(body);
        header.Append(left);
        header.Append(right);
        left.Append(new TextNode(s_span, "a"));

        Assert.IsTrue(header.IsHeader);
        Assert.IsFalse(body.IsHeader);
        Assert.AreEqual(TableAlignment.Left, left.Alignment);
        Assert.AreEqual(TableAlignment.Right, right.Alignment);
        Assert.AreEqual(TableAlignment.None, new TableCellNode(s_span).Alignment);
        Assert.AreSame(header, left.Parent);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TableCellNode(s_span, (TableAlignment)9));
    }

    [TestMethod]
    public void Autolink_KeepsKindDestinationAndText()
    {
        AutolinkNode email = new(s_span, AutolinkKind.Email, "mailto:a@b.c", "a@b.c");

        Assert.AreEqual(AutolinkKind.Email, email.Kind);
        Assert.AreEqual("mailto:a@b.c", email.Destination);
        Assert.AreEqual("a@b.c", email.Text);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new AutolinkNode(s_span, (AutolinkKind)99, "d", "t"));
    }

    [TestMethod]
    public void LeafInlines_ValidateTheirStrings()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new TextNode(s_span, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new CodeSpanNode(s_span, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new RawHtmlNode(s_span, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new LinkNode(s_span, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new ImageNode(s_span, null!));
        Assert.IsNull(new LinkNode(s_span, "/u").Title);
        Assert.IsTrue(new TaskListMarkerNode(s_span, true).IsChecked);
        Assert.IsFalse(new TaskListMarkerNode(s_span, false).IsChecked);
    }

    [TestMethod]
    public void TextLiteral_CanBeMergedByTheInlineParser()
    {
        TextNode text = new(s_span, "ab");

        text.Literal += "cd";

        Assert.AreEqual("abcd", text.Literal);
    }

    [TestMethod]
    public void Visitor_VisitsInDocumentOrder()
    {
        DocumentNode document = BuildSampleDocument();
        RecordingVisitor visitor = new();

        visitor.Visit(document);

        string[] expected =
        [
            "DocumentNode",
            "AtxHeadingNode", "TextNode",
            "ParagraphNode", "TextNode", "SoftBreakNode", "EmphasisNode", "StrongNode", "TextNode", "CodeSpanNode",
            "LinkNode", "TextNode", "ImageNode", "TextNode", "AutolinkNode", "RawHtmlNode", "HardBreakNode",
            "StrikethroughNode", "TextNode",
            "BlockQuoteNode", "ParagraphNode", "TextNode",
            "ListNode", "ListItemNode", "ParagraphNode", "TaskListMarkerNode", "TextNode",
            "ListItemNode", "ParagraphNode", "TextNode",
            "ThematicBreakNode",
            "SetextHeadingNode", "TextNode",
            "IndentedCodeBlockNode",
            "FencedCodeBlockNode",
            "HtmlBlockNode",
            "LinkReferenceDefinitionNode",
            "TableNode", "TableRowNode", "TableCellNode", "TextNode", "TableCellNode", "TextNode",
            "TableRowNode", "TableCellNode", "TextNode", "TableCellNode",
        ];
        CollectionAssert.AreEqual(expected, visitor.Visited);
    }

    [TestMethod]
    public void Descendants_MatchTheVisitorOrder()
    {
        DocumentNode document = BuildSampleDocument();
        RecordingVisitor visitor = new();
        visitor.Visit(document);

        var all = document.DescendantsAndSelf().Select(n => n.GetType().Name).ToList();
        var below = document.Descendants().Select(n => n.GetType().Name).ToList();

        CollectionAssert.AreEqual(visitor.Visited, all);
        CollectionAssert.AreEqual(visitor.Visited.Skip(1).ToList(), below);
    }

    [TestMethod]
    public void Visitor_CanSkipChildrenByNotCallingBase()
    {
        DocumentNode document = BuildSampleDocument();
        SkippingListVisitor visitor = new();

        visitor.Visit(document);

        Assert.IsTrue(visitor.Visited.Contains("ListNode"));
        Assert.IsFalse(visitor.Visited.Contains("ListItemNode"));
        Assert.IsTrue(visitor.Visited.Contains("ThematicBreakNode"));
    }

    [TestMethod]
    public void Visitor_DefaultVisitSeesEveryNode()
    {
        DocumentNode document = BuildSampleDocument();
        CountingVisitor visitor = new();

        visitor.Visit(document);

        Assert.AreEqual(document.DescendantsAndSelf().Count(), visitor.Count);
    }

    [TestMethod]
    public void Visit_Null_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new CountingVisitor().Visit(null!));
    }

    [TestMethod]
    public void Descendants_OfAVeryDeepTree_DoNotOverflowTheStack()
    {
        // Build bottom-up: Append walks the ancestors of the new parent to reject cycles, so appending top-down at
        // depth d costs O(d) and 50,000 levels took seconds. A parent that is still a root makes every append O(1).
        BlockQuoteNode current = new(s_span);
        for (int i = 1; i < 50_000; i++)
        {
            BlockQuoteNode parent = new(s_span);
            parent.Append(current);
            current = parent;
        }

        DocumentNode document = new(s_span);
        document.Append(current);

        Assert.AreEqual(50_001, document.DescendantsAndSelf().Count());
    }

    private static MarkdownNode[] CreateOneOfEach()
    {
        return
        [
            new DocumentNode(s_span),
            new BlockQuoteNode(s_span),
            ListNode.CreateBullet(s_span, '-'),
            new ListItemNode(s_span),
            new ThematicBreakNode(s_span),
            new AtxHeadingNode(s_span, 1),
            new SetextHeadingNode(s_span, 2),
            new IndentedCodeBlockNode(s_span, "x"),
            new FencedCodeBlockNode(s_span, '`', 3),
            new MathBlockNode(s_span),
            new HtmlBlockNode(s_span, HtmlBlockKind.BlockElement),
            new LinkReferenceDefinitionNode(s_span, "l", "/u"),
            new ParagraphNode(s_span),
            new TableNode(s_span, [TableAlignment.None]),
            new TableRowNode(s_span),
            new TableCellNode(s_span),
            new TextNode(s_span, "t"),
            new CodeSpanNode(s_span, "c"),
            new MathSpanNode(s_span, "x"),
            new EmphasisNode(s_span),
            new StrongNode(s_span),
            new StrikethroughNode(s_span),
            new LinkNode(s_span, "/u"),
            new ImageNode(s_span, "/i"),
            new AutolinkNode(s_span, AutolinkKind.Uri, "http://x", "http://x"),
            new RawHtmlNode(s_span, "<b>"),
            new SoftBreakNode(s_span),
            new HardBreakNode(s_span),
            new TaskListMarkerNode(s_span, false),
        ];
    }

    private static DocumentNode BuildSampleDocument()
    {
        DocumentNode document = new(new SourceSpan(1, 1, 30, 1));

        AtxHeadingNode heading = new(s_span, 1);
        heading.Append(new TextNode(s_span, "Title"));
        document.Append(heading);

        ParagraphNode paragraph = new(s_span);
        paragraph.Append(new TextNode(s_span, "a"));
        paragraph.Append(new SoftBreakNode(s_span));
        EmphasisNode emphasis = new(s_span);
        StrongNode strong = new(s_span);
        strong.Append(new TextNode(s_span, "b"));
        emphasis.Append(strong);
        paragraph.Append(emphasis);
        paragraph.Append(new CodeSpanNode(s_span, "c"));
        LinkNode link = new(s_span, "/u");
        link.Append(new TextNode(s_span, "l"));
        paragraph.Append(link);
        ImageNode image = new(s_span, "/i.png");
        image.Append(new TextNode(s_span, "alt"));
        paragraph.Append(image);
        paragraph.Append(new AutolinkNode(s_span, AutolinkKind.Uri, "http://x", "http://x"));
        paragraph.Append(new RawHtmlNode(s_span, "<b>"));
        paragraph.Append(new HardBreakNode(s_span));
        StrikethroughNode strike = new(s_span);
        strike.Append(new TextNode(s_span, "s"));
        paragraph.Append(strike);
        document.Append(paragraph);

        BlockQuoteNode quote = new(s_span);
        ParagraphNode quoted = new(s_span);
        quoted.Append(new TextNode(s_span, "q"));
        quote.Append(quoted);
        document.Append(quote);

        var list = ListNode.CreateBullet(s_span, '-');
        ListItemNode task = new(s_span);
        ParagraphNode taskParagraph = new(s_span);
        taskParagraph.Append(new TaskListMarkerNode(s_span, true));
        taskParagraph.Append(new TextNode(s_span, "done"));
        task.Append(taskParagraph);
        list.Append(task);
        ListItemNode plain = new(s_span);
        ParagraphNode plainParagraph = new(s_span);
        plainParagraph.Append(new TextNode(s_span, "item"));
        plain.Append(plainParagraph);
        list.Append(plain);
        document.Append(list);

        document.Append(new ThematicBreakNode(s_span));

        SetextHeadingNode setext = new(s_span, 2);
        setext.Append(new TextNode(s_span, "Sub"));
        document.Append(setext);

        document.Append(new IndentedCodeBlockNode(s_span, "code\n"));
        document.Append(new FencedCodeBlockNode(s_span, '`', 3, "csharp", "x\n"));
        document.Append(new HtmlBlockNode(s_span, HtmlBlockKind.BlockElement, "<div>"));
        document.Append(new LinkReferenceDefinitionNode(s_span, "ref", "/ref"));

        TableNode table = new(s_span, [TableAlignment.Left, TableAlignment.None]);
        TableRowNode header = new(s_span, isHeader: true);
        TableCellNode h1 = new(s_span, TableAlignment.Left);
        h1.Append(new TextNode(s_span, "h1"));
        TableCellNode h2 = new(s_span);
        h2.Append(new TextNode(s_span, "h2"));
        header.Append(h1);
        header.Append(h2);
        TableRowNode row = new(s_span);
        TableCellNode c1 = new(s_span, TableAlignment.Left);
        c1.Append(new TextNode(s_span, "c1"));
        TableCellNode c2 = new(s_span);
        row.Append(c1);
        row.Append(c2);
        table.Append(header);
        table.Append(row);
        document.Append(table);

        return document;
    }

    private sealed class RecordingVisitor : MarkdownVisitor
    {
        public List<string> Visited { get; } = [];

        public override void VisitDocument(DocumentNode node)
        {
            Visited.Add(nameof(DocumentNode));
            base.VisitDocument(node);
        }

        public override void VisitBlockQuote(BlockQuoteNode node)
        {
            Visited.Add(nameof(BlockQuoteNode));
            base.VisitBlockQuote(node);
        }

        public override void VisitList(ListNode node)
        {
            Visited.Add(nameof(ListNode));
            base.VisitList(node);
        }

        public override void VisitListItem(ListItemNode node)
        {
            Visited.Add(nameof(ListItemNode));
            base.VisitListItem(node);
        }

        public override void VisitThematicBreak(ThematicBreakNode node)
        {
            Visited.Add(nameof(ThematicBreakNode));
            base.VisitThematicBreak(node);
        }

        public override void VisitAtxHeading(AtxHeadingNode node)
        {
            Visited.Add(nameof(AtxHeadingNode));
            base.VisitAtxHeading(node);
        }

        public override void VisitSetextHeading(SetextHeadingNode node)
        {
            Visited.Add(nameof(SetextHeadingNode));
            base.VisitSetextHeading(node);
        }

        public override void VisitIndentedCodeBlock(IndentedCodeBlockNode node)
        {
            Visited.Add(nameof(IndentedCodeBlockNode));
            base.VisitIndentedCodeBlock(node);
        }

        public override void VisitFencedCodeBlock(FencedCodeBlockNode node)
        {
            Visited.Add(nameof(FencedCodeBlockNode));
            base.VisitFencedCodeBlock(node);
        }

        public override void VisitMathBlock(MathBlockNode node)
        {
            Visited.Add(nameof(MathBlockNode));
            base.VisitMathBlock(node);
        }

        public override void VisitHtmlBlock(HtmlBlockNode node)
        {
            Visited.Add(nameof(HtmlBlockNode));
            base.VisitHtmlBlock(node);
        }

        public override void VisitLinkReferenceDefinition(LinkReferenceDefinitionNode node)
        {
            Visited.Add(nameof(LinkReferenceDefinitionNode));
            base.VisitLinkReferenceDefinition(node);
        }

        public override void VisitParagraph(ParagraphNode node)
        {
            Visited.Add(nameof(ParagraphNode));
            base.VisitParagraph(node);
        }

        public override void VisitTable(TableNode node)
        {
            Visited.Add(nameof(TableNode));
            base.VisitTable(node);
        }

        public override void VisitTableRow(TableRowNode node)
        {
            Visited.Add(nameof(TableRowNode));
            base.VisitTableRow(node);
        }

        public override void VisitTableCell(TableCellNode node)
        {
            Visited.Add(nameof(TableCellNode));
            base.VisitTableCell(node);
        }

        public override void VisitText(TextNode node)
        {
            Visited.Add(nameof(TextNode));
            base.VisitText(node);
        }

        public override void VisitCodeSpan(CodeSpanNode node)
        {
            Visited.Add(nameof(CodeSpanNode));
            base.VisitCodeSpan(node);
        }

        public override void VisitMathSpan(MathSpanNode node)
        {
            Visited.Add(nameof(MathSpanNode));
            base.VisitMathSpan(node);
        }

        public override void VisitEmphasis(EmphasisNode node)
        {
            Visited.Add(nameof(EmphasisNode));
            base.VisitEmphasis(node);
        }

        public override void VisitStrong(StrongNode node)
        {
            Visited.Add(nameof(StrongNode));
            base.VisitStrong(node);
        }

        public override void VisitStrikethrough(StrikethroughNode node)
        {
            Visited.Add(nameof(StrikethroughNode));
            base.VisitStrikethrough(node);
        }

        public override void VisitLink(LinkNode node)
        {
            Visited.Add(nameof(LinkNode));
            base.VisitLink(node);
        }

        public override void VisitImage(ImageNode node)
        {
            Visited.Add(nameof(ImageNode));
            base.VisitImage(node);
        }

        public override void VisitAutolink(AutolinkNode node)
        {
            Visited.Add(nameof(AutolinkNode));
            base.VisitAutolink(node);
        }

        public override void VisitRawHtml(RawHtmlNode node)
        {
            Visited.Add(nameof(RawHtmlNode));
            base.VisitRawHtml(node);
        }

        public override void VisitSoftBreak(SoftBreakNode node)
        {
            Visited.Add(nameof(SoftBreakNode));
            base.VisitSoftBreak(node);
        }

        public override void VisitHardBreak(HardBreakNode node)
        {
            Visited.Add(nameof(HardBreakNode));
            base.VisitHardBreak(node);
        }

        public override void VisitTaskListMarker(TaskListMarkerNode node)
        {
            Visited.Add(nameof(TaskListMarkerNode));
            base.VisitTaskListMarker(node);
        }
    }

    private sealed class SkippingListVisitor : MarkdownVisitor
    {
        public List<string> Visited { get; } = [];

        public override void VisitList(ListNode node)
        {
            Visited.Add(nameof(ListNode));
        }

        public override void VisitListItem(ListItemNode node)
        {
            Visited.Add(nameof(ListItemNode));
            base.VisitListItem(node);
        }

        public override void VisitThematicBreak(ThematicBreakNode node)
        {
            Visited.Add(nameof(ThematicBreakNode));
        }
    }

    private sealed class CountingVisitor : MarkdownVisitor
    {
        public int Count { get; private set; }

        protected override void DefaultVisit(MarkdownNode node)
        {
            Count++;
            base.DefaultVisit(node);
        }
    }
}
