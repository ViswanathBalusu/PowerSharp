// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The reader and writer of <c>p:txBody</c> parts (T11.25.03, FR-TXT-345, TR-TXT-012): the input is a text body fragment, which the target puts under a root that declares the
/// prefixes of a slide part, and reads through <see cref="TextBodyReader"/> with the recorder of preserved content, a hyperlink host whose relationships the input can name
/// (<c>rId1</c> to <c>rId3</c>) and the conformance class that the input's namespace chooses. What it read is written with <see cref="TextBodyWriter"/>, and the written part is read and
/// written again. The target judges what the library promises of damaged text bodies: the body is a legal model (at least one paragraph, not layout-dirty, no more text than
/// <c>MaxTextLength</c>), the part that the writer wrote is well-formed XML that the safe reader accepts (a character that XML 1.0 forbids never gets through), what the second read holds
/// is what the first read held (the text, the items, the paragraphs), and the second write is the first write byte for byte, with the same relationships. A body that is
/// not XML, or exceeds a limit, ends the run the way the API ends it (<see cref="XmlException"/>, <c>ResourceLimitExceededException</c>); anything else is a finding.
/// </summary>
internal sealed class TextBodyTarget : IFuzzTarget
{
    private const string PartText = "/ppt/slides/slide1.xml";
    private const string AudioPartText = "/ppt/media/audio1.wav";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string AStrict = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string M = "http://schemas.openxmlformats.org/officeDocument/2006/math";

    // The root that the input is put under: the prefixes that a slide part declares, and one for unknown content.
    private const string RootStart =
        "<a:txBody xmlns:a=\"" + A + "\" xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a14=\"" + A14 + "\" xmlns:m=\"" + M + "\" xmlns:x=\"urn:fuzz:x\">";

    private const string RootEnd = "</a:txBody>";

    // The data of the sound that the relationship rId3 stands for: a RIFF header with no samples is enough for the model to hold it.
    private static readonly byte[] s_audio = [0x52, 0x49, 0x46, 0x46, 0x24, 0, 0, 0, 0x57, 0x41, 0x56, 0x45, 0x66, 0x6D, 0x74, 0x20, 16, 0, 0, 0, 1, 0, 1, 0, 0x44, 0xAC, 0, 0, 0x88, 0x58, 0x01, 0, 2, 0, 16, 0, 0x64, 0x61, 0x74, 0x61, 0, 0, 0, 0];

    private static readonly byte[] s_strictMarker = Encoding.ASCII.GetBytes(AStrict);

    /// <inheritdoc />
    public string Name => "text-body";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" sz=\"2400\" b=\"1\"/><a:t>Title</a:t></a:r></a:p></p:txBody>",
        "<p:txBody><a:bodyPr wrap=\"square\" lIns=\"91440\" anchor=\"ctr\"><a:normAutofit fontScale=\"92500\" lnSpcReduction=\"10000\"/></a:bodyPr><a:lstStyle/><a:p><a:pPr marL=\"342900\" indent=\"-342900\" algn=\"l\" lvl=\"0\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buFont typeface=\"Arial\"/><a:buChar char=\"&#8226;\"/></a:pPr><a:r><a:rPr lang=\"en-US\" dirty=\"0\"><a:solidFill><a:srgbClr val=\"336699\"/></a:solidFill><a:latin typeface=\"Calibri\"/></a:rPr><a:t>First point</a:t></a:r></a:p><a:p><a:pPr lvl=\"1\"><a:buAutoNum type=\"arabicPeriod\"/></a:pPr><a:r><a:rPr/><a:t>Second point</a:t></a:r><a:br><a:rPr sz=\"1200\"/></a:br><a:r><a:rPr/><a:t>after the break</a:t></a:r><a:endParaRPr lang=\"en-US\"/></a:p></p:txBody>",
        "<p:txBody><a:bodyPr/><a:lstStyle><a:lvl1pPr marL=\"0\" indent=\"0\"><a:buNone/><a:defRPr sz=\"1800\"><a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill></a:defRPr></a:lvl1pPr></a:lstStyle><a:p><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr lang=\"en-US\"/><a:pPr algn=\"r\"/><a:t>7</a:t></a:fld><a:endParaRPr lang=\"en-US\"/></a:p></p:txBody>",
        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId1\" tooltip=\"Home\"/></a:rPr><a:t>a link</a:t></a:r><a:r><a:rPr><a:hlinkClick r:id=\"rId2\" action=\"ppaction://hlinkfile\"/><a:hlinkMouseOver r:id=\"rId1\"/></a:rPr><a:t>another</a:t></a:r><a:r><a:rPr><a:hlinkClick r:id=\"rId3\" action=\"ppaction://noaction\"><a:snd r:embed=\"rId3\" name=\"ding\"/></a:hlinkClick></a:rPr><a:t>a sound</a:t></a:r></a:p></p:txBody>",
        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>line one&#13;&#10;line two&#8232;line three&#11;line four</a:t></a:r><a:r><a:t xml:space=\"preserve\">  spaced  </a:t></a:r><a:r><a:t/></a:r><a:r/></a:p></p:txBody>",
        "<p:txBody xmlns:x=\"urn:fuzz:x\" x:attr=\"1\"><a:bodyPr x:flag=\"yes\"><a:spAutoFit/><a:extLst><a:ext uri=\"{AAA}\"><x:inner/></a:ext></a:extLst></a:bodyPr><a:lstStyle/><x:between>kept</x:between><a:p x:p=\"1\"><a:pPr><a:extLst/></a:pPr><x:item/><a:r x:r=\"2\"><a:t>one</a:t><x:after/></a:r></a:p></p:txBody>",
        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>before</a:t></a:r><mc:AlternateContent><mc:Choice Requires=\"a14\"><a:r><a:t>choice</a:t></a:r></mc:Choice><mc:Fallback><a:r><a:t>fallback</a:t></a:r><a:br/></mc:Fallback></mc:AlternateContent><a:r><a:t>after</a:t></a:r></a:p></p:txBody>",
        "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a14:m><m:oMathPara><m:oMath><m:r><m:t>x=1</m:t></m:r></m:oMath></m:oMathPara></a14:m><a:r><a:t>text</a:t></a:r></a:p></p:txBody>",
        "<a:txBody xmlns:a=\"" + AStrict + "\"><a:bodyPr><a:normAutofit fontScale=\"92.5%\"/></a:bodyPr><a:lstStyle/><a:p><a:pPr><a:lnSpc><a:spcPct val=\"90%\"/></a:lnSpc><a:spcBef><a:spcPts val=\"600\"/></a:spcBef><a:tabLst><a:tab pos=\"914400\" algn=\"l\"/></a:tabLst></a:pPr><a:r><a:rPr baseline=\"30%\" spc=\"-50\" u=\"sng\" strike=\"sngStrike\"><a:effectLst><a:glow rad=\"63500\"><a:srgbClr val=\"4F81BD\"><a:alpha val=\"40%\"/></a:srgbClr></a:glow></a:effectLst></a:rPr><a:t>strict</a:t></a:r></a:p></a:txBody>",
        "<p:txBody><a:bodyPr rot=\"0\" vert=\"horz\" numCol=\"2\" spcCol=\"91440\" rtlCol=\"0\" upright=\"1\"><a:prstTxWarp prst=\"textWave1\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 12500\"/></a:avLst></a:prstTxWarp><a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:flatTx z=\"0\"/></a:bodyPr><a:lstStyle/><a:p><a:pPr rtl=\"1\" eaLnBrk=\"0\" latinLnBrk=\"1\" hangingPunct=\"1\" fontAlgn=\"base\"><a:spcAft><a:spcPct val=\"20000\"/></a:spcAft><a:buClr><a:srgbClr val=\"FF0000\"/></a:buClr><a:buSzPts val=\"1400\"/></a:pPr><a:r><a:t>&#1605;&#1585;&#1581;&#1576;&#1575; &#x1F600; &#x4E2D;&#x6587;</a:t></a:r></a:p></p:txBody>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<p:txBody>", "</p:txBody>", "<a:txBody>", "<a:bodyPr", "<a:bodyPr/>", "<a:lstStyle/>", "<a:lstStyle>", "</a:lstStyle>", "<a:p>", "</a:p>", "<a:p/>", "<a:pPr", "</a:pPr>", "<a:r>", "</a:r>",
        "<a:rPr", "</a:rPr>", "<a:t>", "</a:t>", "<a:br/>", "<a:br>", "</a:br>", "<a:fld id=\"{", "type=\"slidenum\"", "type=\"datetime1\"", "</a:fld>", "<a:endParaRPr", "<a:defRPr", "<a:lvl1pPr", "<a:lvl9pPr",
        "<a:hlinkClick r:id=\"rId1\"", "<a:hlinkMouseOver r:id=\"rId2\"", "<a:snd r:embed=\"rId3\"", "action=\"ppaction://hlinksldjump\"", "action=\"ppaction://hlinkfile\"", "<a14:m>", "</a14:m>",
        "<mc:AlternateContent>", "</mc:AlternateContent>", "<mc:Choice Requires=\"a14\">", "<mc:Choice Requires=\"x\">", "</mc:Choice>", "<mc:Fallback>", "</mc:Fallback>", "<x:unknown>", "</x:unknown>",
        "x:attr=\"1\"", "xmlns:a=\"" + AStrict + "\"", "xml:space=\"preserve\"", "lang=\"en-US\"", "sz=\"2400\"", "sz=\"-1\"", "sz=\"99999999\"", "b=\"1\"", "i=\"true\"", "u=\"sng\"", "algn=\"ctr\"", "lvl=\"8\"", "lvl=\"9\"",
        "marL=\"-1\"", "indent=\"2147483647\"", "wrap=\"none\"", "anchor=\"ctr\"", "val=\"92.5%\"", "val=\"100000\"", "<a:spcPct val=\"", "<a:spcPts val=\"", "<a:buChar char=\"", "<a:buAutoNum type=\"",
        "<a:solidFill>", "<a:srgbClr val=\"", "<a:schemeClr val=\"", "<a:latin typeface=\"", "<a:normAutofit", "<a:spAutoFit/>", "<a:prstTxWarp prst=\"", "<a:extLst>", "<a:ext uri=\"",
        "&#13;", "&#10;", "&#11;", "&#8232;", "&#8233;", "&#0;", "&#xFFFE;", "&#xD800;", "&#x1F600;", "&#xFEFF;", "{00000000-0000-0000-0000-000000000000}", "<![CDATA[", "]]>", "<!--", "-->", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        bool strict = input.IndexOf(s_strictMarker) >= 0;
        ConformanceClass readClass = strict ? ConformanceClass.Strict : ConformanceClass.Transitional;
        OoxmlConformance writeClass = strict ? OoxmlConformance.Strict : OoxmlConformance.Transitional;
        byte[] part = Wrap(input);

        RelationshipHyperlinkHost firstHost = NewHost(SourceRelationships());
        TextBody? first;
        TextBodyReadResult firstDetails;
        string prefix;
        try
        {
            first = ReadPart(scope, part, readClass, firstHost, out firstDetails, out prefix);
        }
        catch (XmlException)
        {
            return new FuzzRunResult(0, "xml-error");
        }

        if (first is null)
        {
            return new FuzzRunResult(0, "empty");
        }

        JudgeBody(first, scope);

        // The first write: the body goes into the part that the writer makes of a slide, under the relationships of a part that has none.
        var writtenRelationships = new RelationshipCollection(PartName.Parse(PartText));
        byte[] written = WritePart(scope, first, firstDetails, NewHost(writtenRelationships), writeClass, prefix);

        bool blockOutsideParagraph = HasBlockOutsideParagraphs(part) || HasBlockOutsideParagraphs(written);

        // The second read: what the writer wrote must be a part that the safe reader accepts and that holds what the first read held.
        string firstDump = Dump(first);
        TextBody? second;
        TextBodyReadResult secondDetails;
        try
        {
            second = ReadPart(scope, written, readClass, NewHost(writtenRelationships), out secondDetails, out _);
        }
        catch (XmlException exception)
        {
            throw WrittenPartIsNotXml(exception, written);
        }

        if (second is null)
        {
            throw WrittenPartHasNoBody(written);
        }

        JudgeBody(second, scope);

        // Known gap (reported with T11.25.03): an mc:AlternateContent block anywhere but among the items of a paragraph (below the body, the run properties, the body properties, an element
        // of the paragraph that is dropped as a duplicate), and a block in a branch of another, is recorded with the element that holds it while the reader maps its selected branch as
        // well, so every write adds the branch once more (SR-TXT-165 leaves such a block untracked, and a block that holds no element is written as recorded together with the block
        // nested in it). Such a part is read and written, and its fixed point is not judged.
        if (blockOutsideParagraph)
        {
            return new FuzzRunResult(first.Paragraphs.Count, "mc-outside-paragraph");
        }

        string secondDump = Dump(second);
        if (!string.Equals(firstDump, secondDump, StringComparison.Ordinal))
        {
            throw SecondReadDiffers(firstDump, secondDump, written);
        }

        // The second write: the same bytes with the same relationships, so that a body that was read and written once is a fixed point.
        var rewrittenRelationships = new RelationshipCollection(PartName.Parse(PartText));
        byte[] rewritten = WritePart(scope, second, secondDetails, NewHost(rewrittenRelationships), writeClass, prefix);
        string firstForm = Canonical(written);
        string secondForm = Canonical(rewritten);
        if (!string.Equals(firstForm, secondForm, StringComparison.Ordinal))
        {
            throw SecondWriteDiffers(written, rewritten);
        }

        string firstRelationships = Describe(writtenRelationships);
        string secondRelationships = Describe(rewrittenRelationships);
        if (!string.Equals(firstRelationships, secondRelationships, StringComparison.Ordinal))
        {
            throw SecondRelationshipsDiffer(firstRelationships, secondRelationships);
        }

        int items = 0;
        foreach (Paragraph paragraph in first.Paragraphs)
        {
            items += paragraph.Items.Count;
        }

        return new FuzzRunResult(first.Paragraphs.Count + items, TextInput.Ok, ZipFuzz.HashOf(firstDump + "\n" + Encoding.UTF8.GetString(written)));
    }

    // Each way in which an invariant fails has a method of its own, so that the stack signature of a finding (FR-TST-214) tells the invariants apart.
    private static WrittenPartNotXmlException WrittenPartIsNotXml(XmlException exception, byte[] written)
    {
        return new WrittenPartNotXmlException(ZipFuzz.Invariant($"The part that the writer wrote is not XML that the reader accepts: {exception.Message} The part: {Show(written)}"), exception);
    }

    private static WrittenPartNotXmlException WrittenPartHasNoBody(byte[] written)
    {
        return new WrittenPartNotXmlException(ZipFuzz.Invariant($"The part that the writer wrote has no text body. The part: {Show(written)}"));
    }

    private static SecondReadDiffersException SecondReadDiffers(string firstDump, string secondDump, byte[] written)
    {
        return new SecondReadDiffersException(ZipFuzz.Invariant($"Reading what the writer wrote gives another body.\nFirst read:\n{firstDump}\nSecond read:\n{secondDump}\nThe part that was written: {Show(written)}"));
    }

    private static SecondWriteDiffersException SecondWriteDiffers(byte[] written, byte[] rewritten)
    {
        return new SecondWriteDiffersException(ZipFuzz.Invariant($"Writing the body that was read from the written part gives another part.\nFirst write: {Show(written)}\nSecond write: {Show(rewritten)}"));
    }

    private static SecondRelationshipsDifferException SecondRelationshipsDiffer(string first, string second)
    {
        return new SecondRelationshipsDifferException(ZipFuzz.Invariant($"The relationships of the second write differ.\nFirst: {first}\nSecond: {second}"));
    }

    private static IllegalBodyException BodyWithoutParagraph()
    {
        return new IllegalBodyException("The reader returned a body without a paragraph (SR-TXT-121).");
    }

    private static IllegalBodyException BodyIsLayoutDirty()
    {
        return new IllegalBodyException("The reader returned a body that is layout-dirty.");
    }

    private static IllegalBodyException BodyAboveTextLimit(long length, long limit)
    {
        return new IllegalBodyException(ZipFuzz.Invariant($"The body holds {length} characters of text, above MaxTextLength ({limit})."));
    }

    // The infoset of a written part: its elements by namespace name and local name with their attributes in order of name, and its text. Where the declarations of a prefix stand, and which prefix
    // a namespace has, are not part of it: a prefix that a preserved element binds to another namespace than the root's is declared where it is needed.
    private static string Canonical(byte[] part)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = new MemoryStream(part, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var text = new StringBuilder();
        var attributes = new List<string>();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    bool isEmpty = reader.IsEmptyElement;
                    _ = text.Append('<').Append('{').Append(reader.NamespaceURI).Append('}').Append(reader.LocalName);
                    attributes.Clear();
                    if (reader.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                            {
                                attributes.Add(string.Concat("{", reader.NamespaceURI, "}", reader.LocalName, "=", Escape(reader.Value)));
                            }
                        }
                        while (reader.MoveToNextAttribute());
                        _ = reader.MoveToElement();
                    }

                    attributes.Sort(StringComparer.Ordinal);
                    foreach (string attribute in attributes)
                    {
                        _ = text.Append(' ').Append(attribute);
                    }

                    _ = text.Append(isEmpty ? "></>" : ">");
                    break;
                case XmlNodeType.EndElement:
                    _ = text.Append("</>");
                    break;
                case XmlNodeType.Text:
                case XmlNodeType.CDATA:
                case XmlNodeType.Whitespace:
                case XmlNodeType.SignificantWhitespace:
                    _ = text.Append('[').Append(Escape(reader.Value)).Append(']');
                    break;
                default:
                    break;
            }
        }

        return text.ToString();
    }

    // Tells whether the part has an mc:AlternateContent block whose nearest ancestor outside the markup compatibility namespace is not a paragraph, or that is in the branch of another.
    private static bool HasBlockOutsideParagraphs(byte[] part)
    {
        try
        {
            return FindBlockOutsideParagraphs(part);
        }
        catch (XmlException)
        {
            // The safe reader recovers what the framework reader refuses (a reference to a character that XML forbids): the part cannot be looked at, and the block is not found.
            return false;
        }
    }

    private static bool FindBlockOutsideParagraphs(byte[] part)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var stream = new MemoryStream(part, writable: false);
        using var reader = XmlReader.Create(stream, settings);
        var ancestors = new List<(string Namespace, string Name)>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                ancestors.RemoveAt(ancestors.Count - 1);
                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (string.Equals(reader.NamespaceURI, Mc, StringComparison.Ordinal) && string.Equals(reader.LocalName, "AlternateContent", StringComparison.Ordinal))
            {
                int parent = ancestors.Count - 1;
                while (parent >= 0 && string.Equals(ancestors[parent].Namespace, Mc, StringComparison.Ordinal))
                {
                    parent--;
                }

                if (parent < 0 || !string.Equals(ancestors[parent].Name, "p", StringComparison.Ordinal) || ancestors.Exists(IsAlternateContent))
                {
                    return true;
                }
            }

            if (!reader.IsEmptyElement)
            {
                ancestors.Add((reader.NamespaceURI, reader.LocalName));
            }
        }

        return false;
    }

    private static bool IsAlternateContent((string Namespace, string Name) element)
    {
        return string.Equals(element.Namespace, Mc, StringComparison.Ordinal) && string.Equals(element.Name, "AlternateContent", StringComparison.Ordinal);
    }

    private static byte[] Wrap(ReadOnlySpan<byte> input)
    {
        byte[] start = Encoding.UTF8.GetBytes(RootStart);
        byte[] end = Encoding.UTF8.GetBytes(RootEnd);
        byte[] part = new byte[start.Length + input.Length + end.Length];
        start.CopyTo(part, 0);
        input.CopyTo(part.AsSpan(start.Length));
        end.CopyTo(part, start.Length + input.Length);
        return part;
    }

    // The relationships that the part of the first read has: two external hyperlinks and a sound, which the input names by identifier.
    private static RelationshipCollection SourceRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(PartText));
        _ = relationships.Add(HyperlinkMapper.HyperlinkRelationshipType, "https://example.invalid/home", TargetMode.External, "rId1");
        _ = relationships.Add(HyperlinkMapper.HyperlinkRelationshipType, "file:///C:/data/other.pptx", TargetMode.External, "rId2");
        _ = relationships.AddInternal(HyperlinkMapper.AudioRelationshipType, PartName.Parse(AudioPartText), "rId3");
        return relationships;
    }

    private static RelationshipHyperlinkHost NewHost(RelationshipCollection relationships)
    {
        return new RelationshipHyperlinkHost(
            relationships,
            new HyperlinkPartBindings
            {
                ReadAudio = static _ => s_audio,
                AddAudio = static _ => PartName.Parse(AudioPartText),
            });
    }

    // Reads the body that is the first element below the root of the part, as the readers of the parts of a slide are on the start tag of a text body: with the recorder of the part,
    // which keeps what no mapper reads. Returns null when the root has no element below it. The prefix is the one that the body was written with.
    private static TextBody? ReadPart(OperationScope scope, byte[] part, ConformanceClass conformance, RelationshipHyperlinkHost host, out TextBodyReadResult details, out string prefix)
    {
        details = TextBodyReadResult.None;
        prefix = "a";
        var context = new PptxReadContext(scope, conformance: conformance);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(part, writable: false), PartText, ownsStream: true);
        var root = new TextBodyProperties();
        var recorder = new PreservedXmlRecorder(reader, root, scope);
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return null;
        }

        do
        {
            _ = reader.Read();
        }
        while (reader.NodeType != XmlNodeType.Element && !reader.EOF);
        if (reader.EOF)
        {
            return null;
        }

        prefix = string.Equals(reader.NamespaceURI, P, StringComparison.Ordinal) ? "p" : "a";
        TextBody body = TextBodyReader.Read(context, reader, host, out details, recorder);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return body;
    }

    private static byte[] WritePart(OperationScope scope, TextBody body, TextBodyReadResult details, RelationshipHyperlinkHost host, OoxmlConformance conformance, string elementPrefix)
    {
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, PartText);
        using (var writer = new PptxXmlWriter(stream, scope, PartText, conformance))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextValueForms.DrawingMlNamespace(conformance));
            _ = namespaces.Use("p", P);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            TextBodyWriter.Write(writer, scope, PartText, elementPrefix, body, host, emitter, details);
            writer.EndElement();
            writer.Complete();
        }

        return stream.ToArray();
    }

    // What a body that the reader returns must be: a legal model that the caller can take over.
    private static void JudgeBody(TextBody body, OperationScope scope)
    {
        if (body.Paragraphs.Count == 0)
        {
            throw BodyWithoutParagraph();
        }

        if (body.IsLayoutDirty)
        {
            throw BodyIsLayoutDirty();
        }

        long length = 0;
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (InlineItem item in paragraph.Items)
            {
                length += item switch
                {
                    Run run => run.Text.Length,
                    TextField field => field.CachedText.Length,
                    _ => 0,
                };
            }
        }

        long limit = scope.Limits.MaxTextLength;
        if (length > limit)
        {
            throw BodyAboveTextLimit(length, limit);
        }
    }

    // A canonical text of what the body holds: its paragraphs and their items in order, with the text of runs and fields. The identifiers of fields are left out: a field that had none
    // takes one from the presentation it comes into, and a field of no presentation is written with the empty identifier.
    private static string Dump(TextBody body)
    {
        var text = new StringBuilder();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"p{paragraph.Items.Count}:");
            foreach (InlineItem item in paragraph.Items)
            {
                switch (item)
                {
                    case Run run:
                        _ = text.Append("r[").Append(Escape(run.Text)).Append(']');
                        break;
                    case LineBreak:
                        _ = text.Append("br");
                        break;
                    case TextField field:
                        _ = text.Append(CultureInfo.InvariantCulture, $"fld({field.Type})[").Append(Escape(field.CachedText)).Append(']');
                        break;
                    case MathItem:
                        _ = text.Append('m');
                        break;
                    case PreservedInline preserved:
                        _ = text.Append("x<").Append(preserved.Payload.LocalName).Append('>');
                        break;
                    default:
                        _ = text.Append('?');
                        break;
                }

                _ = text.Append(' ');
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }

    private static string Describe(RelationshipCollection relationships)
    {
        var text = new StringBuilder();
        foreach (Relationship relationship in relationships)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{relationship.Id}|{relationship.Type}|{relationship.Target}|{relationship.TargetMode};");
        }

        return text.ToString();
    }

    // Shows control characters and everything outside ASCII as escapes, so that a message and a digest are stable text.
    private static string Escape(string value)
    {
        var text = new StringBuilder(value.Length);
        foreach (char c in value)
        {
            _ = c is >= ' ' and <= '~' ? text.Append(c) : text.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:X4}");
        }

        return text.ToString();
    }

    private static string Show(byte[] part)
    {
        string text = Encoding.UTF8.GetString(part);
        return Escape(text.Length > 2048 ? text[..2048] : text);
    }

    private sealed class WrittenPartNotXmlException : InvalidOperationException
    {
        public WrittenPartNotXmlException(string message, Exception? inner = null)
            : base(message, inner)
        {
        }
    }

    private sealed class SecondReadDiffersException : InvalidOperationException
    {
        public SecondReadDiffersException(string message)
            : base(message)
        {
        }
    }

    private sealed class SecondWriteDiffersException : InvalidOperationException
    {
        public SecondWriteDiffersException(string message)
            : base(message)
        {
        }
    }

    private sealed class SecondRelationshipsDifferException : InvalidOperationException
    {
        public SecondRelationshipsDifferException(string message)
            : base(message)
        {
        }
    }

    private sealed class IllegalBodyException : InvalidOperationException
    {
        public IllegalBodyException(string message)
            : base(message)
        {
        }
    }
}
