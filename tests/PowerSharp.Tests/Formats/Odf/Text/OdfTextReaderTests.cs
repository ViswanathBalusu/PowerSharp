// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>
/// Tests of <see cref="OdfTextReader"/> (T23.08.01, FR-ODP-190, FR-ODP-191, FR-ODP-193, FR-ODP-207): text bodies, paragraphs, spans, spaces, tabs
/// and line breaks, the white-space processing of ODF 1.4 part 3 section 6.1.2 (replace tab, CR and LF by space, remove leading and trailing spaces,
/// collapse runs of spaces, then read <c>text:s</c>, <c>text:tab</c> and <c>text:line-break</c> as the characters they stand for), the preservation of
/// bookmarks, notes, metadata and ruby, and the end properties of empty paragraphs. The expected texts are worked out by hand from the algorithm of
/// the standard; a paragraph is described as <c>[run]</c> for each run, <c>&lt;br&gt;</c> for each line break and <c>{name}</c> for each preserved item.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-190")]
[Requirement("FR-ODP-191")]
[Requirement("FR-ODP-193")]
[Requirement("FR-ODP-207")]
public sealed class OdfTextReaderTests
{
    private const string PartName = "content.xml";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private const string RootStart =
        "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\""
        + " xmlns:text=\"" + TextNs + "\""
        + " xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\""
        + " xmlns:table=\"urn:oasis:names:tc:opendocument:xmlns:table:1.0\""
        + " xmlns:xlink=\"http://www.w3.org/1999/xlink\""
        + " xmlns:xhtml=\"http://www.w3.org/1999/xhtml\""
        + " xmlns:x=\"urn:vendor:x\" office:version=\"1.4\">";

    private sealed class Fixture : IDisposable
    {
        public Fixture(ResourceLimits? limits = null, IOdfTextExtension? extension = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Capture = new OdfPreservationCapture(Scope, true, PartName);
            Names = new StyleNameMemory(Scope, PartName);
            Reader = new OdfTextReader(Scope, OdfStyleSource.Content, Capture, Names, PartName, extension);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfPreservationCapture Capture { get; }

        public StyleNameMemory Names { get; }

        public OdfTextReader Reader { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        // A reader on the draw:text-box element that wraps the body.
        public XmlReader Open(string body)
        {
            string xml = RootStart + "<draw:text-box>" + body + "</draw:text-box><text:p>after</text:p></office:document-content>";
            XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, PartName);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "text-box")
                {
                    return reader;
                }
            }

            throw new InvalidOperationException("No text box");
        }

        public TextBody Read(string body)
        {
            using XmlReader reader = Open(body);
            return Reader.ReadTextBody(reader);
        }

        public Paragraph ReadParagraph(string content, string attributes = "")
        {
            return Read("<text:p" + attributes + ">" + content + "</text:p>").Paragraphs[0];
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // Records what the reader asks of the mappers of formatting and gives the one field and the one link of the tests a meaning.
    private sealed class RecordingExtension : IOdfTextExtension
    {
        public List<string> Paragraphs { get; } = [];

        public void FormatParagraph(Paragraph paragraph, in OdfParagraphStyleRefs refs)
        {
            Paragraphs.Add(refs.StyleName ?? "-");
        }

        public void FormatRun(RunProperties target, in OdfParagraphStyleRefs paragraph, IReadOnlyList<OdfSpanStyleRefs> spans)
        {
            target.Bookmark = (paragraph.StyleName ?? "-") + "/" + string.Join(",", spans.Select(static s => s.StyleName ?? "-"));
        }

        public bool TryReadInline(XmlReader reader, OdfInlineSink sink)
        {
            if (reader.NamespaceURI != TextNs)
            {
                return false;
            }

            if (reader.LocalName == "a")
            {
                string href = reader.GetAttribute("href", "http://www.w3.org/1999/xlink") ?? string.Empty;
                sink.ReadContent(reader, properties => properties.Bookmark = "link:" + href);
                return true;
            }

            if (reader.LocalName == "page-number")
            {
                sink.Add(new Run("7"));
                reader.Skip();
                return true;
            }

            return false;
        }
    }

    private static string Describe(Paragraph paragraph)
    {
        var text = new StringBuilder();
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    _ = text.Append('[').Append(run.Text).Append(']');
                    break;
                case LineBreak:
                    _ = text.Append("<br>");
                    break;
                case PreservedInline preserved:
                    _ = text.Append('{').Append(preserved.Payload.LocalName).Append('}');
                    break;
                default:
                    _ = text.Append('?');
                    break;
            }
        }

        return text.ToString();
    }

    private static PreservedPayload Attribute(ModelNode node, string localName, string? namespaceUri = null)
    {
        return node.Preserved.Single(p => p.Kind == PreservedKind.Attribute && p.LocalName == localName && (namespaceUri is null || p.NamespaceUri == namespaceUri));
    }

    // ---- White-space processing (ODF 1.4 part 3 section 6.1.2) ----

    [TestMethod]
    [DataRow("  a  ", "[a]", DisplayName = "Leading and trailing spaces are removed")]
    [DataRow("a   b", "[a b]", DisplayName = "A run of spaces becomes one space")]
    [DataRow("a&#9;b&#10;c", "[a b c]", DisplayName = "Tab and line feed in character data are spaces")]
    [DataRow("a\r\nb", "[a b]", DisplayName = "A carriage return and line feed in the file are one space")]
    [DataRow("a \t \n b", "[a b]", DisplayName = "Mixed white space is one space")]
    [DataRow("<text:s/>a", "[ a]", DisplayName = "text:s at the start is a space")]
    [DataRow("a<text:s text:c=\"3\"/>b", "[a   b]", DisplayName = "text:s with a count")]
    [DataRow("a <text:s/>b", "[a  b]", DisplayName = "A space before text:s is kept, so that they give two")]
    [DataRow("a<text:s text:c=\"2\"/> b", "[a   b]", DisplayName = "A space after text:s is kept")]
    [DataRow("x<text:s/>", "[x ]", DisplayName = "text:s at the end is kept")]
    [DataRow("<text:s text:c=\"2\"/>", "[  ]", DisplayName = "A paragraph of text:s only")]
    [DataRow("a<text:s text:c=\"0\"/>b", "[ab]", DisplayName = "text:s with a count of 0 adds nothing")]
    [DataRow("a<text:tab/>b", "[a\tb]", DisplayName = "text:tab is a tab character")]
    [DataRow("a <text:tab/> b", "[a \t b]", DisplayName = "Spaces around text:tab are kept")]
    [DataRow("<text:tab/>a", "[\ta]", DisplayName = "text:tab at the start")]
    [DataRow("a<text:line-break/>b", "[a]<br>[b]", DisplayName = "text:line-break is a line break")]
    [DataRow("a <text:line-break/> b", "[a ]<br>[ b]", DisplayName = "Spaces around a line break are kept")]
    [DataRow("<text:line-break/>", "<br>", DisplayName = "A paragraph of one line break")]
    [DataRow("a <text:span> b</text:span>", "[a ][b]", DisplayName = "Spaces collapse across the start of a span")]
    [DataRow("<text:span>a </text:span> b", "[a ][b]", DisplayName = "Spaces collapse across the end of a span")]
    [DataRow("<text:span>a</text:span> <text:span>b</text:span>", "[a][ ][b]", DisplayName = "A space between spans is kept")]
    [DataRow("a<text:span> </text:span>b", "[a][ ][b]", DisplayName = "A span of one space is kept")]
    [DataRow("  <text:span>  a</text:span>  ", "[a]", DisplayName = "Leading and trailing spaces around spans are removed")]
    [DataRow("a<text:span><text:span>b</text:span>c</text:span>d", "[a][b][c][d]", DisplayName = "Each span is a run")]
    [DataRow("a<text:soft-page-break/>b", "[ab]", DisplayName = "A soft page break is ignored")]
    [DataRow("a&#x2028;b", "[a]<br>[b]", DisplayName = "A line separator in character data is a line break")]
    [DataRow("a<!-- c -->b<?pi x?>c", "[abc]", DisplayName = "Comments and instructions are ignored")]
    [DataRow("a<text:meta xml:id=\"m1\">b</text:meta>c", "[abc]", DisplayName = "text:meta gives its text to the paragraph")]
    [DataRow("a <text:a xlink:href=\"http://x\" xlink:type=\"simple\">l</text:a> b", "[a l b]", DisplayName = "text:a gives its text to the paragraph")]
    public void Paragraph_ProcessesWhiteSpaceAsTheStandardSays(string content, string expected)
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph(content);

        Assert.AreEqual(expected, Describe(paragraph));
    }

    [TestMethod]
    public void Heading_IsAParagraph_AndKeepsItsOutlineLevel()
    {
        using var fixture = new Fixture();

        TextBody body = fixture.Read("<text:h text:style-name=\"H1\" text:outline-level=\"2\">Title</text:h><text:p>x</text:p>");

        Assert.HasCount(2, body.Paragraphs);
        Assert.AreEqual("[Title]", Describe(body.Paragraphs[0]));
        Assert.AreEqual("outline-level", Attribute(body.Paragraphs[0], "outline-level").LocalName);
        Assert.AreEqual("2", Attribute(body.Paragraphs[0], "outline-level").Text);
        Assert.IsTrue(StyleNameMemory.TryGet(body.Paragraphs[0], OdfNamespace.Text, "style-name", out string name));
        Assert.AreEqual("H1", name);
        Assert.AreEqual(0, body.Paragraphs[0].Level);
    }

    [TestMethod]
    public void TextBody_ReadsEveryParagraphInOrder_AndLeavesTheReaderAfterTheElement()
    {
        using var fixture = new Fixture();
        using XmlReader reader = fixture.Open("<text:p>one</text:p><text:p/><text:p> two </text:p>");

        TextBody body = fixture.Reader.ReadTextBody(reader);

        Assert.AreEqual("[one]||[two]", string.Join('|', body.Paragraphs.Select(Describe)));
        Assert.IsFalse(body.IsLayoutDirty);
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("p", reader.LocalName);
        Assert.AreEqual("after", reader.ReadElementContentAsString());
    }

    [TestMethod]
    public void TextBody_WithoutParagraphs_KeepsTheOneEmptyParagraphOfEveryBody()
    {
        using var fixture = new Fixture();

        TextBody body = fixture.Read(string.Empty);

        Assert.HasCount(1, body.Paragraphs);
        Assert.IsEmpty(body.Paragraphs[0].Items);
    }

    [TestMethod]
    public void TextBody_PreservesChildrenThatAreNotText_AtTheirPosition()
    {
        using var fixture = new Fixture();

        TextBody body = fixture.Read("<text:p>a</text:p><table:table table:name=\"t\"/><text:p>b</text:p><x:extra/>");

        Assert.HasCount(2, body.Paragraphs);
        Assert.HasCount(2, body.Preserved);
        PreservedPayload table = body.Preserved[0];
        Assert.AreEqual(PreservedFormat.Odf, table.Format);
        Assert.AreEqual("table", table.LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), table.Anchor);
        Assert.AreEqual("extra", body.Preserved[1].LocalName);
        Assert.AreEqual(PreservedAnchor.BeforeChild(2), body.Preserved[1].Anchor);
        CollectionAssert.Contains(fixture.Codes, "PS2305");
    }

    [TestMethod]
    public void Builder_LeavesTheChildrenOfTheCallerToTheCaller()
    {
        using var fixture = new Fixture();
        using XmlReader reader = fixture.Open("<draw:thing/><text:p>a</text:p>");
        OdfTextBodyBuilder builder = fixture.Reader.CreateBody();
        _ = reader.Read();

        Assert.IsFalse(builder.TryReadChild(reader));
        Assert.AreEqual("thing", reader.LocalName);
        reader.Skip();
        Assert.IsTrue(builder.TryReadChild(reader));
        TextBody body = builder.Complete();

        Assert.AreEqual("[a]", Describe(body.Paragraphs[0]));
        Assert.IsEmpty(body.Preserved);
    }

    // ---- Preservation (FR-ODP-193) ----

    [TestMethod]
    [DataRow("a <text:bookmark text:name=\"m\"/> b", "[a ]{bookmark}[b]", DisplayName = "A bookmark does not interrupt a run of spaces")]
    [DataRow("a <text:bookmark text:name=\"m\"/>", "[a]{bookmark}", DisplayName = "A trailing space before a bookmark is removed")]
    [DataRow("<text:bookmark-start text:name=\"m\"/>  a<text:bookmark-end text:name=\"m\"/>", "{bookmark-start}[a]{bookmark-end}", DisplayName = "A bookmark does not make a space leading")]
    [DataRow("a<text:reference-mark text:name=\"r\"/>b", "[a]{reference-mark}[b]", DisplayName = "A reference mark is kept")]
    [DataRow("a<text:alphabetical-index-mark text:string-value=\"k\"/>b", "[a]{alphabetical-index-mark}[b]", DisplayName = "An index mark is kept")]
    [DataRow("a<text:note text:note-class=\"footnote\"><text:note-citation>1</text:note-citation><text:note-body><text:p>n</text:p></text:note-body></text:note>b", "[a]{note}[b]", DisplayName = "A note is kept as a whole")]
    [DataRow("a <text:note text:note-class=\"endnote\"><text:note-body><text:p>n</text:p></text:note-body></text:note> b", "[a ]{note}[ b]", DisplayName = "A note interrupts a run of spaces")]
    [DataRow("a<x:thing x:k=\"v\"/>b", "[a]{thing}[b]", DisplayName = "A foreign element is kept")]
    [DataRow("<text:page-number>3</text:page-number>", "{page-number}", DisplayName = "A field that no mapper reads is kept")]
    public void Paragraph_KeepsWhatTheModelDoesNotMap_AtItsPosition(string content, string expected)
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph(content);

        Assert.AreEqual(expected, Describe(paragraph));
    }

    [TestMethod]
    public void PreservedInline_HoldsTheElementAsRead_WithItsNamespaces()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph("a<text:bookmark text:name=\"m1\"/>b");

        PreservedPayload payload = ((PreservedInline)paragraph.Items[1]).Payload;
        Assert.AreEqual(PreservedFormat.Odf, payload.Format);
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual(TextNs, payload.NamespaceUri);
        Assert.AreEqual("bookmark", payload.LocalName);
        Assert.AreEqual("<text:bookmark text:name=\"m1\" xmlns:text=\"" + TextNs + "\" />", payload.Text);
        Assert.IsFalse(paragraph.HasPreserved, "the item holds the payload; the paragraph does not");
    }

    [TestMethod]
    public void Ruby_KeepsTheBaseTextAndThePreservedRubyText_AndReportsOnce()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph(
            "<text:ruby text:style-name=\"Ru1\"><text:ruby-base>\u6F22\u5B57</text:ruby-base><text:ruby-text>kanji</text:ruby-text></text:ruby>"
            + " and <text:ruby><text:ruby-base>\u65E5</text:ruby-base><text:ruby-text>hi</text:ruby-text></text:ruby>");

        Assert.AreEqual("[\u6F22\u5B57]{ruby-text}[ and \u65E5]{ruby-text}", Describe(paragraph));
        Assert.AreEqual("<text:ruby-text xmlns:text=\"" + TextNs + "\">kanji</text:ruby-text>", ((PreservedInline)paragraph.Items[1]).Payload.Text);
        Assert.AreEqual(1, fixture.Codes.Count(static c => c == "PS2325"));
    }

    [TestMethod]
    public void Ruby_BaseTextTakesPartInWhiteSpaceProcessing()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph("a<text:ruby><text:ruby-base> b </text:ruby-base><text:ruby-text>x</text:ruby-text></text:ruby> c");

        Assert.AreEqual("[a b ]{ruby-text}[c]", Describe(paragraph));
    }

    [TestMethod]
    public void Meta_AndLinkWithoutAMapper_KeepTheirAttributesOnTheParagraph_AndDropStyleNamesWithAReport()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph(
            "<text:meta xml:id=\"m1\" text:style-name=\"M\">m</text:meta><text:a xlink:href=\"http://x\" text:style-name=\"L\">l</text:a>");

        Assert.AreEqual("[ml]", Describe(paragraph));
        Assert.AreEqual("m1", Attribute(paragraph, "id", "http://www.w3.org/XML/1998/namespace").Text);
        Assert.AreEqual("http://x", Attribute(paragraph, "href").Text);
        Assert.IsFalse(StyleNameMemory.TryGet(paragraph, OdfNamespace.Text, "style-name", out _));
        Assert.AreEqual(1, fixture.Codes.Count(static c => c == "PS2325"));
    }

    // ---- Style names and the mappers of formatting ----

    [TestMethod]
    public void StyleNames_AreRecordedOnTheNodesTheyBelongTo()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph(
            "a<text:span text:style-name=\"T1\" text:class-names=\"C1 C2\">b<text:span text:style-name=\"T2\">c</text:span></text:span>",
            " text:style-name=\"P1\" text:class-names=\"PC\" text:cond-style-name=\"PX\"");

        Assert.AreEqual("[a][b][c]", Describe(paragraph));
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph, OdfNamespace.Text, "style-name", out string style));
        Assert.AreEqual("P1", style);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph, OdfNamespace.Text, "class-names", out string classes));
        Assert.AreEqual("PC", classes);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph, OdfNamespace.Text, "cond-style-name", out string cond));
        Assert.AreEqual("PX", cond);
        Assert.IsFalse(StyleNameMemory.TryGet(paragraph.Items[0], OdfNamespace.Text, "style-name", out _), "text outside spans names no span");
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph.Items[1], OdfNamespace.Text, "style-name", out string span));
        Assert.AreEqual("T1", span);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph.Items[1], OdfNamespace.Text, "class-names", out string spanClasses));
        Assert.AreEqual("C1 C2", spanClasses);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph.Items[2], OdfNamespace.Text, "style-name", out string inner));
        Assert.AreEqual("T2", inner, "the innermost span names a run of nested spans");
        Assert.IsFalse(paragraph.Preserved.Any(static p => p.LocalName == "style-name" && p.Text == "T1"));
        Assert.IsEmpty(fixture.Codes);
    }

    [TestMethod]
    public void Extension_IsAskedToFormatEachParagraphRunAndBreakWithTheStylesThatApply()
    {
        var extension = new RecordingExtension();
        using var fixture = new Fixture(extension: extension);

        Paragraph paragraph = fixture.ReadParagraph(
            "a<text:span text:style-name=\"T1\">b<text:line-break/><text:span>c</text:span></text:span>",
            " text:style-name=\"P1\"");

        Assert.AreEqual("[a][b]<br>[c]", Describe(paragraph));
        Assert.AreEqual("P1", string.Join(',', extension.Paragraphs));
        Assert.AreEqual("P1/", ((Run)paragraph.Items[0]).Properties.Bookmark);
        Assert.AreEqual("P1/T1", ((Run)paragraph.Items[1]).Properties.Bookmark);
        Assert.AreEqual("P1/T1", ((LineBreak)paragraph.Items[2]).Properties.Bookmark);
        Assert.AreEqual("P1/T1,-", ((Run)paragraph.Items[3]).Properties.Bookmark);
    }

    [TestMethod]
    public void Extension_ReadsALinkAsContentAndAFieldAsAnItem()
    {
        var extension = new RecordingExtension();
        using var fixture = new Fixture(extension: extension);

        Paragraph paragraph = fixture.ReadParagraph(
            "go <text:a xlink:href=\"http://h\"> here </text:a> now <text:page-number>3</text:page-number> .");

        Assert.AreEqual("[go ][here ][now ][7][ .]", Describe(paragraph));
        Assert.AreEqual("-/", ((Run)paragraph.Items[0]).Properties.Bookmark);
        Assert.AreEqual("link:http://h", ((Run)paragraph.Items[1]).Properties.Bookmark, "the decoration comes after the formatting");
        Assert.AreEqual("-/", ((Run)paragraph.Items[2]).Properties.Bookmark);
    }

    // ---- Empty paragraphs keep their end properties (FR-ODP-207) ----

    [TestMethod]
    public void EmptyParagraph_KeepsItsStyleAsEndProperties()
    {
        var extension = new RecordingExtension();
        using var fixture = new Fixture(extension: extension);

        TextBody body = fixture.Read("<text:p text:style-name=\"P4\"/><text:p text:style-name=\"P5\">   </text:p><text:p text:style-name=\"P6\">x</text:p>");

        Assert.AreEqual("P4/", body.Paragraphs[0].EndProperties.Bookmark);
        Assert.AreEqual("P5/", body.Paragraphs[1].EndProperties.Bookmark);
        Assert.IsNull(body.Paragraphs[2].EndProperties.Bookmark, "a paragraph with text declares no end properties");
    }

    [TestMethod]
    public void EmptyParagraph_WithAnEmptySpan_TakesTheSpanForItsEndProperties()
    {
        var extension = new RecordingExtension();
        using var fixture = new Fixture(extension: extension);

        Paragraph paragraph = fixture.ReadParagraph("<text:bookmark text:name=\"b\"/><text:span text:style-name=\"T9\"/>", " text:style-name=\"P1\"");

        Assert.AreEqual("{bookmark}", Describe(paragraph));
        Assert.AreEqual("P1/T9", paragraph.EndProperties.Bookmark);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph.EndProperties, OdfNamespace.Text, "style-name", out string name));
        Assert.AreEqual("T9", name);
    }

    [TestMethod]
    public void EmptyParagraph_WithoutAnExtension_StillRecordsTheNamesOfItsStyles()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph("<text:span text:style-name=\"T3\"> </text:span>", " text:style-name=\"P2\"");

        Assert.IsEmpty(paragraph.Items);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph, OdfNamespace.Text, "style-name", out string paragraphStyle));
        Assert.AreEqual("P2", paragraphStyle);
        Assert.IsTrue(StyleNameMemory.TryGet(paragraph.EndProperties, OdfNamespace.Text, "style-name", out string spanStyle));
        Assert.AreEqual("T3", spanStyle);
    }

    // ---- Lists (levels only; bullets belong to T23.08.02) ----

    [TestMethod]
    public void List_GivesTheNestingDepthAsTheLevel_AndSkipsSoftPageBreaks()
    {
        using var fixture = new Fixture();

        TextBody body = fixture.Read(
            "<text:list><text:list-header><text:p>h</text:p></text:list-header>"
            + "<text:list-item><text:p>a</text:p><text:list><text:list-item><text:p>b</text:p><text:soft-page-break/>"
            + "<text:list><text:list-item><text:p>c</text:p></text:list-item></text:list></text:list-item></text:list></text:list-item>"
            + "<text:list-item><text:p>d</text:p></text:list-item></text:list><text:p>e</text:p>");

        Assert.AreEqual("h a b c d e", string.Join(' ', body.Paragraphs.Select(static p => ((Run)p.Items[0]).Text)));
        Assert.AreEqual("0,0,1,2,0,0", string.Join(',', body.Paragraphs.Select(static p => p.Level)));
        Assert.IsEmpty(fixture.Codes);
    }

    [TestMethod]
    public void List_NestedTenDeep_ClampsTheLevelToTheLastOne_AndReportsOnce()
    {
        using var fixture = new Fixture();
        string xml = "<text:p>top</text:p>";
        for (int i = 0; i < 10; i++)
        {
            xml = "<text:list><text:list-item>" + (i == 0 ? "<text:p>deepest</text:p>" : xml) + "</text:list-item></text:list>";
        }

        TextBody body = fixture.Read(xml);

        Assert.HasCount(1, body.Paragraphs);
        Assert.AreEqual(8, body.Paragraphs[0].Level);
        Assert.AreEqual("PS2326", string.Join(',', fixture.Codes));
    }

    [TestMethod]
    public void List_NestedElevenDeep_FailsWithTheListDepthLimit()
    {
        using var fixture = new Fixture();
        string xml = "<text:p>x</text:p>";
        for (int i = 0; i < 11; i++)
        {
            xml = "<text:list><text:list-item>" + xml + "</text:list-item></text:list>";
        }

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.Read(xml));

        Assert.AreEqual("MaxListNestingDepth", exception.LimitId.Name);
    }

    // ---- Damaged input and limits ----

    [TestMethod]
    public void SpaceCount_ThatIsNotANumber_IsIgnored_AndReported()
    {
        using var fixture = new Fixture();

        Paragraph paragraph = fixture.ReadParagraph("a<text:s text:c=\"x\"/>b<text:s text:c=\"-2\"/>c");

        Assert.AreEqual("[a b c]", Describe(paragraph));
        Assert.AreEqual("PS2308", string.Join(',', fixture.Codes.Distinct()));
    }

    [TestMethod]
    public void SpaceCount_AboveTheTextLimit_FailsBeforeTheSpacesAreBuilt()
    {
        using var fixture = new Fixture(ResourceLimits.Server with { MaxTextLength = 1000 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.ReadParagraph("a<text:s text:c=\"99999999999\"/>"));

        Assert.AreEqual("MaxTextLength", exception.LimitId.Name);
    }

    [TestMethod]
    public void TextAboveTheLimit_OfOneBody_Fails()
    {
        using var fixture = new Fixture(ResourceLimits.Server with { MaxTextLength = 10 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => fixture.Read("<text:p>123456</text:p><text:p>789012</text:p>"));

        Assert.AreEqual("MaxTextLength", exception.LimitId.Name);
    }

    [TestMethod]
    public void TextLongerThanARun_IsSplitIntoRuns()
    {
        using var fixture = new Fixture();
        int max = 1_048_576;

        Paragraph paragraph = fixture.ReadParagraph(new string('a', max + 1));

        Assert.HasCount(2, paragraph.Items);
        Assert.AreEqual(max, ((Run)paragraph.Items[0]).Text.Length);
        Assert.AreEqual(1, ((Run)paragraph.Items[1]).Text.Length);
    }

    [TestMethod]
    public void ReadParagraph_RefusesAnElementThatIsNotAParagraph()
    {
        using var fixture = new Fixture();
        using XmlReader reader = fixture.Open("<text:p>a</text:p>");

        Assert.ThrowsExactly<ArgumentException>(() => fixture.Reader.ReadParagraph(reader));
    }
}
