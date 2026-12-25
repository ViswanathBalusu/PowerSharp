// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// The canonical writer of the nodes that the <c>mc:AlternateContent</c> blocks of a page part produce (spec 21 section 6.3 steps 3 and 4, SR-PPTX-041, SR-SHP-071): each shape as the shape
/// writers of the save write it, with every member that they write, so that an edit of any of them changes the content hash of its block. The loader and the saver use it as
/// <see cref="PageReadOptions.Canonical"/> and <see cref="PageWriteOptions.Canonical"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>The same output for the same model.</b> Images are named by their content, links by their targets, and nothing comes from outside the page: a placeholder without a frame of its own is written
/// without one instead of with that of its layout. What the readers normalize is not an edit, because the read and the save hash what the same writers make of the same model. The order of the
/// extension lists as read is not part of the output, as the layout that holds it does not exist when the read asks for the hash.
/// </para>
/// <para>
/// <b>Cost.</b> The page is planned when the first node is asked for, so a page without blocks costs nothing. One instance serves one read or one save of one part: it must not live longer, because it
/// plans the preserved content that the page holds at that moment.
/// </para>
/// </remarks>
internal sealed class CanonicalNodeWriter : IDisposable
{
    private const string PartName = "/canonical.xml";

    private static readonly ConditionalWeakTable<Shape, byte[]> s_read = new();
    private static readonly string[] s_commonAttributes = ["name", "descr", "title", "hidden"];
    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, CheckCharacters = false };

    // XML has none of these characters, so that no name or value can stand for another.
    private const char ElementMark = '\u0001';
    private const char AttributeMark = '\u0002';
    private const char ValueMark = '\u0003';
    private const char EndMark = '\u0004';
    private const char OtherMark = '\u0005';

    private readonly StringBuilder _content = new();
    private readonly List<OpenElement> _open = [];
    private readonly char[] _chunk = new char[256];
    private readonly PageShapeReaders? _readers;
    private readonly OperationScope _owner;
    private readonly bool _isRead;
    private readonly PooledByteStream _output = new();
    private PptxXmlWriter? _writer;
    private OperationScope? _scope;
    private byte[]? _root;
    private PageWriteSession? _session;

    private static ReadOnlySpan<byte> RootEnd => "</p:spTree>"u8;

    private CanonicalNodeWriter(PageShapeReaders? readers, OperationScope owner, bool isRead)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _readers = readers;
        _owner = owner;
        _isRead = isRead;
    }

    /// <summary>Creates the canonical writer of the read of a page part.</summary>
    /// <param name="readers">The readers of the shapes of the part.</param>
    /// <param name="scope">The operation of the load, whose limits apply.</param>
    /// <returns>The writer, whose <see cref="Write"/> is <see cref="PageReadOptions.Canonical"/>.</returns>
    public static CanonicalNodeWriter ForRead(PageShapeReaders readers, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(readers);
        return new CanonicalNodeWriter(readers, scope, isRead: true);
    }

    /// <summary>Creates the canonical writer of the save of a page part.</summary>
    /// <param name="readers">The readers that read the part, or <see langword="null"/> for a page that was not loaded.</param>
    /// <param name="scope">The operation of the save, whose limits apply.</param>
    /// <returns>The writer, whose <see cref="Write"/> is <see cref="PageWriteOptions.Canonical"/>.</returns>
    public static CanonicalNodeWriter ForSave(PageShapeReaders? readers, OperationScope scope)
    {
        return new CanonicalNodeWriter(readers, scope, isRead: false);
    }

    /// <summary>Writes the canonical form of a node (<see cref="PptxNodeContentWriter"/>).</summary>
    /// <param name="writer">The writer of the hash.</param>
    /// <param name="node">The node.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer, ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(node);
        if (node is not Shape { Tree: { Parent: SlideBase page } tree } shape)
        {
            CommonSlideDataMapper.DefaultCanonical(writer, node);
            return;
        }

        ReadOnlySpan<byte> xml = Serialize(page, tree, shape);
        if (_isRead)
        {
            s_read.AddOrUpdate(shape, ContentHash(xml));
        }

        // The text goes into a hash, for which its own hash is as good; the text of a shape with equations is long.
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(xml, hash);
        writer.WriteElementString("node", Convert.ToHexString(hash));
    }

    /// <summary>
    /// Returns whether a shape differs from the shape that a block was read into, as the load left it, in more than what the save repeats in every branch of the block (SR-SHP-072) and what a clone has
    /// of its own: the identifiers of shapes, fields and connected shapes.
    /// </summary>
    /// <param name="read">The shape that the block was read into.</param>
    /// <param name="shape">The shape that is written with the block: the same one, or a clone.</param>
    /// <returns><see langword="true"/> when the other branches of the block no longer say what the shape says.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool HasContentEdits(Shape read, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(shape);
        return s_read.TryGetValue(read, out byte[]? hash)
            && shape.Tree is { Parent: SlideBase page } tree
            && !hash.AsSpan().SequenceEqual(ContentHash(Serialize(page, tree, shape)));
    }

    /// <summary>Gives a shape the hash that another one was read with, so that <see cref="HasContentEdits"/> compares with it in place of the other one.</summary>
    /// <param name="read">The shape that a block was read into.</param>
    /// <param name="standIn">The shape that takes its place.</param>
    internal static void CopyRead(Shape read, Shape standIn)
    {
        if (s_read.TryGetValue(read, out byte[]? hash))
        {
            s_read.AddOrUpdate(standIn, hash);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _writer?.Dispose();
        _scope?.Dispose();
        _output.Dispose();
    }

    private ReadOnlySpan<byte> Serialize(SlideBase page, ShapeTree tree, Shape shape)
    {
        PageWriteSession session = _session ?? Start(page, tree);
        XmlWriter output = _writer!.Writer;

        // The line ends the start tag of the root, or the node before, so that what follows is the node alone.
        output.WriteRaw("\n");
        output.Flush();
        int start = (int)_output.Length;
        _root ??= _output.Written[..start].ToArray();
        session.WriteNode(output, shape);
        output.Flush();
        return _output.Written[start..];
    }

    // The hash of the text of a node without the edits of SR-SHP-072 and the identifiers that differ between a shape and its clone. The names and values go into one buffer as
    // they are read, and what is left out is cut off its end again, so that no tree is built.
    private byte[] ContentHash(ReadOnlySpan<byte> xml)
    {
        _content.Clear();
        _open.Clear();

        // The node between the tags of the root, which has the declarations.
        int length = _root!.Length + xml.Length + RootEnd.Length;
        byte[] bytes = ArrayPool<byte>.Shared.Rent(length);
        _root.CopyTo(bytes, 0);
        xml.CopyTo(bytes.AsSpan(_root.Length));
        RootEnd.CopyTo(bytes.AsSpan(_root.Length + xml.Length));
        using (var stream = new MemoryStream(bytes, 0, length, writable: false))
        using (XmlReader reader = SafeXml.TryCreatePieceReader(bytes, length, s_settings) ?? XmlReader.Create(stream, s_settings))
        {
            bool isRead = reader.Read();
            while (isRead)
            {
                if (reader.NodeType == XmlNodeType.Element && IsLeftOut(reader))
                {
                    reader.Skip();
                    isRead = !reader.EOF;
                    continue;
                }

                AppendContent(reader);
                isRead = reader.Read();
            }
        }

        ArrayPool<byte>.Shared.Return(bytes);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (ReadOnlyMemory<char> chunk in _content.GetChunks())
        {
            hash.AppendData(MemoryMarshal.AsBytes(chunk.Span));
        }

        return hash.GetHashAndReset();
    }

    // The place of the shape itself, and the ends of a connector.
    private bool IsLeftOut(XmlReader reader)
    {
        return reader.LocalName switch
        {
            "xfrm" => reader.Depth == (_open.Count > 0 && _open[^1].Name is "spPr" or "grpSpPr" ? 3 : 2),
            "stCxn" or "endCxn" => true,
            _ => false,
        };
    }

    private void AppendContent(XmlReader reader)
    {
        switch (reader.NodeType)
        {
            case XmlNodeType.Element:
                AppendElement(reader);
                break;
            case XmlNodeType.EndElement:
                CloseElement();
                break;
            case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                _content.Append(ValueMark);
                AppendValue(reader);
                break;
            case XmlNodeType.Comment or XmlNodeType.ProcessingInstruction:
                _content.Append(OtherMark).Append(reader.Name).Append(ValueMark).Append(reader.Value);
                break;
            default:
                break;
        }
    }

    private void AppendElement(XmlReader reader)
    {
        string name = reader.LocalName;
        int depth = reader.Depth;

        // An extension with the identifier of the shape or its mark as decoration goes as a whole.
        if (name is "creationId" or "decorative" && _open.Count >= 2 && _open[^2].Name is PptxNames.ExtLst)
        {
            _open[^1] = _open[^1] with { IsLeftOut = true };
        }

        int start = _content.Length;
        AppendName(ElementMark, reader);
        while (reader.MoveToNextAttribute())
        {
            // What the root declares depends on the other shapes of the page.
            if (reader.Prefix is "xmlns" || (reader.Prefix.Length == 0 && reader.LocalName is "xmlns") || IsLeftOut(name, depth, reader))
            {
                continue;
            }

            AppendName(AttributeMark, reader);
            _content.Append(ValueMark);
            AppendValue(reader);
        }

        _ = reader.MoveToElement();
        _open.Add(new OpenElement(name, start, Children: 0, IsLeftOut: false, HasLess: false));
        if (reader.IsEmptyElement)
        {
            CloseElement();
        }
    }

    private static bool IsLeftOut(string element, int depth, XmlReader attribute)
    {
        if (attribute.NamespaceURI.Length != 0)
        {
            return false;
        }

        string name = attribute.LocalName;
        return element switch
        {
            "cNvPr" => name is "id" || (depth == 3 && s_commonAttributes.Contains(name)),
            "fld" => name is "id",
            _ => false,
        };
    }

    private void CloseElement()
    {
        OpenElement closed = _open[^1];
        _open.RemoveAt(_open.Count - 1);
        bool isLeftOut = closed.IsLeftOut || (closed.HasLess && closed.Children == 0);
        if (isLeftOut)
        {
            _content.Length = closed.Start;
        }
        else
        {
            _content.Append(EndMark);
        }

        if (_open.Count > 0)
        {
            // A list that has lost its last extension goes too.
            OpenElement parent = _open[^1];
            _open[^1] = isLeftOut ? parent with { HasLess = parent.HasLess || closed.IsLeftOut } : parent with { Children = parent.Children + 1 };
        }
    }

    private void AppendName(char mark, XmlReader reader)
    {
        string namespaceUri = reader.NamespaceURI;
        _content.Append(mark);
        if (PptxNameTable.GetCanonicalPrefix(namespaceUri) is { } prefix)
        {
            _content.Append(prefix).Append(':');
        }
        else if (namespaceUri.Length != 0)
        {
            _content.Append('{').Append(namespaceUri).Append('}');
        }

        _content.Append(reader.LocalName);
    }

    private void AppendValue(XmlReader reader)
    {
        while (reader.ReadValueChunk(_chunk, 0, _chunk.Length) is > 0 and int read)
        {
            _content.Append(_chunk, 0, read);
        }
    }

    private PageWriteSession Start(SlideBase page, ShapeTree tree)
    {
        if (_isRead)
        {
            // A table takes over what stands behind it in its frame; the hash is of the page as the load leaves it.
            _readers!.Complete(page);
        }

        OperationScope scope = _scope = new OperationScope(_owner.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var writers = new PageShapeWriters(ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, _readers, isCanonical: true);
        writers.Seams.CustomData = WriteCustomData;
        PageShapeTreeWriter shapes = writers.ShapeTree;
        _writer = new PptxXmlWriter(_output, scope, PartName);
        var emitter = new PreservedXmlEmitter(scope, readContext: null, PartName) { IsCanonical = true };
        _session = new PageWriteSession(
            _writer,
            emitter,
            AlternateContentLayout.Empty.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, PartName),
            ExtensionListHandler.Default,
            PagePartLayout.Empty,
            shapes);
        shapes.Plan(_session, tree);
        var namespaces = new NamespaceOrder("p", PptxNames.PresentationMl);
        _ = namespaces.UseKnown("a");
        _ = namespaces.UseKnown("r");
        shapes.RegisterNamespaces(namespaces, tree);
        emitter.StartRoot(_writer, PptxNames.SpTree, namespaces);
        return _session;
    }

    // The items and the tags themselves instead of relationships.
    internal static bool WriteCustomData(ShapeWriteServices services, Shape shape)
    {
        if (shape.ExistingCustomData is not { IsEmpty: false } data)
        {
            return false;
        }

        var links = new CustomerDataLinks(
            [.. data.Parts.Select(static part => part.ItemId.ToString("D"))],
            data.Tags.Count == 0 ? null : string.Concat(data.Tags.Select(static tag => FormattableString.Invariant($"{tag.Name.Length}:{tag.Name}{tag.Value.Length}:{tag.Value}"))));
        CustomerDataMapper.Write(services.Writer, links);
        return true;
    }

    // Names each relationship by what it leads to; nothing is added to a part.
    internal sealed class ImageHost : IBlipWriteHost
    {
        public static ImageHost Instance { get; } = new();

        public string? AddImageRelationship(ImageReference image, BlipImageRole role)
        {
            return string.Concat("i:", image.Id.ToString());
        }

        public string AddLinkRelationship(Uri link)
        {
            return string.Concat("l:", link.OriginalString);
        }

        // None is kept, as a clone on another page has none either: preserved content names every missing relationship the same (RawXmlRelationships.Carry).
        public string? KeepUnresolvedRelationship(string id)
        {
            return null;
        }

        public string? KeepOtherRelationship(Relationship relationship)
        {
            return string.Concat("t:", relationship.Target);
        }
    }

    // An element whose end was not read: where its text starts, how many child elements it keeps, whether it goes, and whether a child went.
    private readonly record struct OpenElement(string Name, int Start, int Children, bool IsLeftOut, bool HasLess);
}
