// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The markup compatibility reader (T06.13.03, FR-PKG-230 to FR-PKG-244, FR-PKG-281, TR-PKG-016): the input is read through
/// <see cref="MceXmlReader"/> over the safe XML reader, with a set of understood namespaces that the input chooses (the default set with some namespaces of a
/// pool taken away and others added), one of the two policies for unknown content that cannot be ignored and the recovery switch for
/// <c>mc:MustUnderstand</c>. The target judges two things. The processed view must be well-formed: elements nest and end where the depth says, the
/// attribute accessors agree with the attribute count, and no attribute of the markup compatibility namespace is shown. And what the reader hands to the
/// preservation sink must go back into a document: every ignored element, every <c>mc:AlternateContent</c> block and every wrapper start tag is
/// well-formed XML, a block is written back byte for byte by <see cref="MceWriter.WriteAlternateContent"/> and as edited content under the three write
/// policies, and an ignored attribute can be written on an element.
/// </summary>
internal sealed class MceTarget : IFuzzTarget
{
    private const string MceNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string PartText = "/ppt/slides/slide1.xml";

    // The namespaces that the input switches between understood and not understood: some that the default set holds, an extension that it does not, and
    // the namespaces that the seeds and the dictionary use as unknown content.
    private static readonly string[] s_pool =
    [
        "http://schemas.openxmlformats.org/presentationml/2006/main",
        "http://schemas.openxmlformats.org/drawingml/2006/main",
        "http://schemas.microsoft.com/office/powerpoint/2010/main",
        "http://schemas.microsoft.com/office/drawing/2010/main",
        "http://schemas.microsoft.com/office/drawing/2014/main",
        "urn:fuzz:a",
        "urn:fuzz:b",
        "urn:fuzz:c",
    ];

    /// <inheritdoc />
    public string Name => "mce";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" mc:Ignorable=\"p14\"><p:cSld><p:spTree><mc:AlternateContent><mc:Choice Requires=\"p14\"><p14:media r:embed=\"x\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"/></mc:Choice><mc:Fallback><a:t>fallback</a:t></mc:Fallback></mc:AlternateContent></p:spTree></p:cSld></p:sld>",
        "<p:sld xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:u=\"urn:fuzz:b\" mc:Ignorable=\"u\" u:flag=\"1\"><u:note a=\"1\"><u:inner/>text</u:note><p:cSld u:x=\"2\"/></p:sld>",
        "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:u=\"urn:fuzz:a\" mc:Ignorable=\"u\" mc:ProcessContent=\"u:wrap\"><u:wrap k=\"v\"><a:t>one</a:t><u:wrap><a:t>two</a:t></u:wrap></u:wrap><a:t>three</a:t></root>",
        "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:u=\"urn:fuzz:c\" xmlns:v=\"urn:fuzz:b\"><u:needed mc:MustUnderstand=\"v\"/><v:other/></root>",
        "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:u=\"urn:fuzz:a\" xmlns:v=\"urn:fuzz:b\" mc:Ignorable=\"u v\" mc:PreserveElements=\"u:keep\" mc:PreserveAttributes=\"v:attr\"><u:keep><u:inner/></u:keep><u:drop/><x v:attr=\"1\" u:gone=\"2\"/></root>",
        "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:u=\"urn:fuzz:a\" xmlns:v=\"urn:fuzz:b\"><mc:AlternateContent><mc:Choice Requires=\"u\"><mc:AlternateContent><mc:Choice Requires=\"v\"><v:deep/></mc:Choice><mc:Fallback><deep-fallback/></mc:Fallback></mc:AlternateContent></mc:Choice><mc:Choice Requires=\"v\"><second/></mc:Choice><mc:Fallback><outer-fallback/></mc:Fallback></mc:AlternateContent></root>",
        "<root xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" mc:Ignorable=\"undeclared u:nope 1bad\"><mc:Choice Requires=\"\"/><mc:AlternateContent><mc:Fallback/><mc:Fallback/><mc:Choice/></mc:AlternateContent><mc:Unknown/></root>",
        "<root><plain a=\"1\">text<!-- comment --><![CDATA[x < y]]></plain></root>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"", "mc:Ignorable=\"", "mc:ProcessContent=\"", "mc:MustUnderstand=\"",
        "mc:PreserveElements=\"", "mc:PreserveAttributes=\"", "<mc:AlternateContent>", "</mc:AlternateContent>", "<mc:Choice Requires=\"", "</mc:Choice>",
        "<mc:Fallback>", "</mc:Fallback>", "xmlns:u=\"urn:fuzz:a\"", "xmlns:v=\"urn:fuzz:b\"", "xmlns:w=\"urn:fuzz:c\"", "u:", "v:", "u:*", " u v", "xmlns=\"",
        "xml:space=\"preserve\"", "xml:lang=\"en\"", "xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"", "/>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        uint choice = ZipFuzz.Fnv(input);
        bool control = HasControlCharacter(input);
        MceOptions options = ChooseOptions(choice);
        var sink = new RecordingSink();
        var view = new StringBuilder();
        int nodes = 0;
        string outcome = TextInput.Ok;
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        MceXmlReader? reader = null;
        try
        {
            reader = new MceXmlReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope), options, sink, scope, PartText);
            nodes = ReadView(reader, view, !control);
        }
        catch (XmlException)
        {
            outcome = "xml-error";
        }
        catch (ArgumentException exception) when (ZipFuzz.IsReservedPrefixDefect(exception))
        {
            outcome = ZipFuzz.KnownDefect;
        }
        catch (InvalidOperationException) when (control)
        {
            // The reader of the invalid character recovery of SafeXml replays a node after it recovered (the sequence EndElement, EndElement, EndElement,
            // Text, EndElement for </r></r>U+000C</r>), which the context stack of MceXmlReader refuses with an InvalidOperationException.
            outcome = ZipFuzz.KnownDefect;
        }

        try
        {
            // What the sink received before a failure must go back into a document as well.
            string preserved = sink.Judge(choice, new MceWriter(scope, reader?.PartContext, PartText));
            if (reader is not null)
            {
                McePartContext context = reader.PartContext;
                _ = view.Append(CultureInfo.InvariantCulture, $"context|{context.IsEmpty}|{context.Ignorable.Count}|{context.ProcessContent.Count}|{context.MustUnderstand.Count}|{context.PreserveElements.Count}|{context.PreserveAttributes.Count}\n");
            }

            _ = view.Append(preserved);
        }
        finally
        {
            reader?.Dispose();
        }

        return new FuzzRunResult(nodes, outcome, outcome == TextInput.Ok ? ZipFuzz.HashOf(view.ToString()) : null);
    }

    private static MceOptions ChooseOptions(uint choice)
    {
        UnderstoodNamespaces understood = UnderstoodNamespaces.Default;
        for (int i = 0; i < s_pool.Length; i++)
        {
            understood = ((choice >> (4 + i)) & 1) == 0 ? understood.Without(s_pool[i]) : understood.With(s_pool[i]);
        }

        return new MceOptions
        {
            Understood = understood,
            NonIgnorableUnknown = (choice & 1) == 0 ? NonIgnorableUnknownPolicy.PreserveWithWarning : NonIgnorableUnknownPolicy.Error,
            TreatMustUnderstandAsIgnorable = (choice & 2) != 0,
        };
    }

    // Reads the processed view to its end and checks that it is well-formed: the depth of every node is the number of elements that are open around
    // it, the elements end in the order in which they started, the attributes that the accessors give are the ones that the count says, and none of
    // them is in the markup compatibility namespace. Returns the number of nodes; the view receives a canonical text of them.
    // The reader that MceXmlReader wraps (SafeXml with the recovery of invalid characters) reports a sequence of nodes that does not nest for some inputs
    // with a control character such as U+000C in the content, before and without the processing of markup compatibility: it replays an end element after it
    // recovered. The nesting of the processed view is judged only for inputs without such a character, and a run of such an input that the context stack
    // refuses ends as a known defect.
    private static bool HasControlCharacter(ReadOnlySpan<byte> input)
    {
        foreach (byte value in input)
        {
            if (value < 0x20 && value is not (0x09 or 0x0A or 0x0D))
            {
                return true;
            }
        }

        return false;
    }

    private static int ReadView(MceXmlReader reader, StringBuilder view, bool trustStructure)
    {
        var open = new Stack<string>();
        int nodes = 0;
        while (reader.Read())
        {
            nodes++;
            XmlNodeType type = reader.NodeType;
            if (type == XmlNodeType.EndElement)
            {
                if (trustStructure && (open.Count == 0 || !string.Equals(open.Pop(), reader.Name, StringComparison.Ordinal)))
                {
                    throw new InvalidOperationException(ZipFuzz.Invariant($"The end element '{reader.Name}' of the processed view closes nothing that is open."));
                }
            }

            if (trustStructure && reader.Depth != open.Count)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The {type} node '{reader.Name}' of the processed view has the depth {reader.Depth}, with {open.Count} elements open."));
            }

            _ = view.Append(CultureInfo.InvariantCulture, $"{(int)type}|{reader.Depth}|{reader.NamespaceURI}|{reader.LocalName}|{reader.Prefix}|{reader.IsEmptyElement}");
            if (type == XmlNodeType.Element)
            {
                JudgeAttributes(reader, view);
                if (!reader.IsEmptyElement)
                {
                    open.Push(reader.Name);
                }
            }
            else if (reader.HasValue)
            {
                _ = view.Append('|').Append(ZipFuzz.HashOf(reader.Value));
            }

            _ = view.Append('\n');
        }

        if (trustStructure && open.Count != 0)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"The processed view ended with {open.Count} elements open."));
        }

        return nodes;
    }

    private static void JudgeAttributes(MceXmlReader reader, StringBuilder view)
    {
        int count = reader.AttributeCount;
        int seen = 0;
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (string.Equals(reader.NamespaceURI, MceNamespace, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(ZipFuzz.Invariant($"The processed view shows the attribute '{reader.Name}' of the markup compatibility namespace."));
                }

                if (!string.Equals(reader.GetAttribute(seen), reader.Value, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(ZipFuzz.Invariant($"GetAttribute({seen}) and the value of the attribute '{reader.Name}' differ."));
                }

                _ = view.Append(CultureInfo.InvariantCulture, $"|@{reader.NamespaceURI}:{reader.LocalName}={ZipFuzz.HashOf(reader.Value)}");
                seen++;
            }
            while (reader.MoveToNextAttribute());
            _ = reader.MoveToElement();
        }

        if (seen != count)
        {
            throw new InvalidOperationException(ZipFuzz.Invariant($"AttributeCount is {count} but {seen} attributes can be visited."));
        }
    }

    // What the reader handed to the sink, in document order.
    private sealed class RecordingSink : IMcePreservationSink
    {
        private readonly List<(string Kind, string Text, int Index, AlternateContentRecord? Record, string[]? Attribute)> _items = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            _items.Add(("element", rawXml, childIndex, null, null));
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            _items.Add(("attribute", localName, -1, null, [namespaceUri, localName, prefix, value]));
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            _items.Add(("block", record.RawXml, childIndex, record, null));
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            _items.Add(("wrapper", rawStartTag, childIndex, null, null));
        }

        public string Judge(uint choice, MceWriter mceWriter)
        {
            var digest = new StringBuilder();
            foreach ((string kind, string text, int index, AlternateContentRecord? record, string[]? attribute) in _items)
            {
                _ = digest.Append(CultureInfo.InvariantCulture, $"{kind}|{index}|{ZipFuzz.HashOf(text)}\n");
                switch (kind)
                {
                    case "element":
                        RequireChildIndex(kind, index);
                        RequireWellFormed(text, kind);
                        break;
                    case "wrapper":
                        RequireChildIndex(kind, index);
                        RequireWellFormed(CloseStartTag(text), kind);
                        break;
                    case "block":
                        RequireChildIndex(kind, index);
                        JudgeBlock(record!, choice, mceWriter);
                        break;
                    default:
                        JudgeAttribute(attribute!);
                        break;
                }
            }

            return digest.ToString();
        }

        private static void RequireChildIndex(string kind, int index)
        {
            if (index < 0)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The sink got the {kind} at the child index {index}."));
            }
        }

        // A start tag that the reader hands over is the whole of a wrapper's markup; closing it gives an element that reads on its own.
        private static string CloseStartTag(string startTag)
        {
            if (startTag.EndsWith("/>", StringComparison.Ordinal))
            {
                return startTag;
            }

            int end = 1;
            while (end < startTag.Length && startTag[end] is not (' ' or '\t' or '\r' or '\n' or '>' or '/'))
            {
                end++;
            }

            return string.Concat(startTag, "</", startTag.AsSpan(1, Math.Max(0, end - 1)), ">");
        }

        private static void RequireWellFormed(string xml, string kind)
        {
            try
            {
                using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                while (reader.Read())
                {
                }
            }
            catch (XmlException exception)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The raw XML of an ignored {kind} does not read on its own ({exception.Message}): {Clip(xml)}"));
            }
        }

        private static string Clip(string text)
        {
            return text.Length <= 200 ? text : string.Concat(text.AsSpan(0, 200), "...");
        }

        private static void JudgeBlock(AlternateContentRecord record, uint choice, MceWriter mceWriter)
        {
            (string rootNamespace, string rootName, int choices, bool fallback) = ReadBlock(record.RawXml);
            if (!string.Equals(rootName, "AlternateContent", StringComparison.Ordinal) || !string.Equals(rootNamespace, MceNamespace, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The raw XML of a block is a {rootNamespace}:{rootName} element: {Clip(record.RawXml)}"));
            }

            if (record.SelectedChoice < -2 || record.SelectedChoice >= choices || (record.SelectedChoice == -1 && !fallback))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The block selected {record.SelectedChoice} among {choices} choices and fallback {fallback}: {Clip(record.RawXml)}"));
            }
            string[] prefixes = [.. record.NamespaceContext.Select(static pair => pair.Key)];
            if (!prefixes.SequenceEqual(prefixes.Order(StringComparer.Ordinal), StringComparer.Ordinal) || prefixes.Distinct(StringComparer.Ordinal).Count() != prefixes.Length)
            {
                throw new InvalidOperationException("The namespace context of a block is not in ordinal order by prefix.");
            }

            // The block is written back as it was read.
            string written = Write(writer => MceWriter.WriteAlternateContent(writer, record));
            if (!string.Equals(written, record.RawXml, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The block was written as another text than it was read: {Clip(written)}"));
            }

            // And as edited content: the policy decides what happens to the other branches.
            if (record.SelectedChoice >= -1)
            {
                var policy = (AlternateContentWritePolicy)(int)(choice % 3);
                string edited = Write(writer => mceWriter.WriteEditedAlternateContent(
                    writer,
                    record,
                    policy,
                    static content => content.WriteElementString("edited", "content"),
                    static fallbackWriter => fallbackWriter.WriteElementString("edited-fallback", "content")));
                RequireWellFormed(edited, "edited block");
            }
        }

        // The root of the raw XML of a block, and what stands directly below it: the choices and whether there is a fallback.
        private static (string Namespace, string Name, int Choices, bool Fallback) ReadBlock(string xml)
        {
            try
            {
                using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
                string rootNamespace = string.Empty;
                string rootName = string.Empty;
                int choices = 0;
                bool fallback = false;
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        continue;
                    }

                    if (reader.Depth == 0)
                    {
                        rootNamespace = reader.NamespaceURI;
                        rootName = reader.LocalName;
                    }
                    else if (reader.Depth == 1 && string.Equals(reader.NamespaceURI, MceNamespace, StringComparison.Ordinal))
                    {
                        choices += string.Equals(reader.LocalName, "Choice", StringComparison.Ordinal) ? 1 : 0;
                        fallback |= string.Equals(reader.LocalName, "Fallback", StringComparison.Ordinal);
                    }
                }

                return (rootNamespace, rootName, choices, fallback);
            }
            catch (XmlException exception)
            {
                throw new InvalidOperationException(ZipFuzz.Invariant($"The raw XML of a block does not read on its own ({exception.Message}): {Clip(xml)}"));
            }
        }
        private static void JudgeAttribute(string[] attribute)
        {
            string namespaceUri = attribute[0];
            string localName = attribute[1];
            string prefix = attribute[2];
            string value = attribute[3];
            if (namespaceUri.Length == 0 || localName.Length == 0)
            {
                throw new InvalidOperationException("The sink got an ignored attribute without a namespace or a name.");
            }

            string element = Write(writer =>
            {
                writer.WriteStartElement("e");
                writer.WriteAttributeString(prefix.Length == 0 ? null : prefix, localName, namespaceUri, value);
                writer.WriteEndElement();
            });
            RequireWellFormed(element, "attribute");
        }

        private static string Write(Action<XmlWriter> action)
        {
            var text = new StringBuilder();
            var settings = new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, OmitXmlDeclaration = true, CheckCharacters = false, NewLineHandling = NewLineHandling.None };
            using (var writer = XmlWriter.Create(text, settings))
            {
                action(writer);
            }

            return text.ToString();
        }
    }
}
