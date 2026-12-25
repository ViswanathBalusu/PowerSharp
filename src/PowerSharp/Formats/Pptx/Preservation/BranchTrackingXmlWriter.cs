// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// The XML writer under a <see cref="PptxXmlWriter"/>: it passes everything on to the framework writer, and writes an <c>mc:AlternateContent</c> block and the content that the
/// mappers read from its selected branch once, wherever the block stood (spec 21 section 6.3 write steps 4, 6 and 7, open question 11, FR-PPTX-106, SR-PPTX-041).
/// </summary>
/// <remarks>
/// <para>
/// <b>The problem.</b> The reader of a part shows the selected branch in place of its block, so the mappers read its elements into the model, and the recorder keeps the whole block as a
/// payload. Written back as they are, the block and the elements would both be in the part, and once more after every further read and write. The shape list and the paragraph bind the
/// model nodes of a branch to its block (<see cref="AlternateContentPreserver"/>, <see cref="Text.TextPreservation"/>); everywhere else an element of a branch has no node of its own, so
/// this writer compares the XML instead, whatever mapper writes it.
/// </para>
/// <para>
/// <b>Unedited content.</b> <see cref="PreservedXmlEmitter"/> hands a block over where it stood, or in front of that in the same parent when a mapper does not know the place
/// (<see cref="WriteBlock"/>). Nothing is written then: from the next child on that has the name of the first element of the selected branch, as many elements as the branch has go to a
/// buffer. When they are the elements of the branch (<see cref="InPlaceBlock.IsContent"/>), the text of the block is written in their place. The processed view of the part is the same with
/// the block as with the elements, so this never loses an edit, whatever happened to the model.
/// </para>
/// <para>
/// <b>Edited content.</b> Otherwise the block no longer describes the content, and it is never written beside it. When an <c>mc:Choice</c> was selected and the content is certain to be
/// that of the branch, the block is written with that one choice, its original <c>Requires</c> and the new content. It is certain when the elements have the names of those of the branch
/// and the parent has as many more elements behind them as it had behind the block. In every other case the content is written without a block, because an element of the
/// parent must not move under a condition that it did not have. When nothing is left of the content, the block is gone too. A block that loses other branches this way is reported
/// with PS2112.
/// </para>
/// <para>
/// <b>Deeper places.</b> A block below the element of the recorder's frame (<see cref="PreservedPlacement.Path"/>) is handed over in front of the child that holds it. The writer
/// follows the path while the elements of that child are written and takes the block up in its parent, behind as many elements as it stood behind; the same goes for an element that markup
/// compatibility left out (<see cref="WriteElement"/>). When the place is not found, the block is left out, and an element that has no content in the model is written next to the child.
/// </para>
/// <para>
/// <b>Nesting.</b> A block in the selected branch of another is one element of that branch. The ignored and unknown elements of a branch are payloads of their own, which are written in
/// their order and compared like the rest.
/// </para>
/// <para>
/// <b>Attributes of deeper elements.</b> An attribute that a mapper did not read, on an element without a node of its own, is handed over in the start tag of the element of the node
/// (<see cref="PlaceAttribute"/>). It is written at the end of the start tag of the element at the same path: the one with the same position among those of its name at every step. When there is none, the
/// attribute is left out, because the model has no longer what carried it.
/// </para>
/// <para>
/// <b>Start tags.</b> The writer knows the attributes and declarations of the open start tag (<see cref="HasAttribute"/>), so that the emitter leaves out a preserved attribute that the element
/// already has.
/// </para>
/// <para>The writer belongs to one thread. Without a block or a placed element it adds only the bookkeeping of names.</para>
/// </remarks>
internal sealed class BranchTrackingXmlWriter : XmlWriter
{
    private const string XmlnsPrefix = "xmlns";
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string XmlPrefix = "xml";
    private const string XmlUri = "http://www.w3.org/XML/1998/namespace";
    private const string CaptureUri = "urn:powersharp:capture";

    private static readonly XName s_alternateContent = XName.Get(PptxNames.AlternateContent, PptxNames.MarkupCompatibility);

    private readonly XmlWriter _target;
    private readonly List<(string Prefix, string NamespaceUri)> _declarations = [];
    private readonly List<(string NamespaceUri, string LocalName)> _attributes = [];
    private readonly List<Capture> _captures = [];
    private readonly List<Placed> _placed = [];
    private Element[] _open = new Element[16];
    private int _depth;
    private XmlWriter _current;
    private StringBuilder? _declaredValue;
    private string _declaredPrefix = string.Empty;
    private bool _inAttribute;

    // The attributes that wait for the end of the open start tag.
    private List<Action<XmlWriter>>? _waiting;

    /// <summary>Initializes a writer.</summary>
    /// <param name="target">The framework writer of the part, which this writer disposes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    public BranchTrackingXmlWriter(XmlWriter target)
    {
        ArgumentNullException.ThrowIfNull(target);
        _target = target;
        _current = target;
    }

    private enum PlacedState
    {
        // Waits for the next element on the path to the parent.
        Searching,

        // The parent is open, and the payload waits for its turn among the children.
        InParent,

        // An element on the path ended without the next one in it.
        Lost,

        // Written, or given up.
        Done,
    }

    /// <inheritdoc />
    public override XmlWriterSettings? Settings => _target.Settings;

    /// <inheritdoc />
    public override WriteState WriteState => _current.WriteState;

    /// <inheritdoc />
    public override string? XmlLang => _current.XmlLang;

    /// <inheritdoc />
    public override XmlSpace XmlSpace => _current.XmlSpace;

    /// <summary>
    /// Gets or initializes a value indicating whether kept XML is written without the declarations that it inherits where it is written (<see cref="InheritedDeclarations"/>), so that a part that is read
    /// and written again has the same bytes. Without it, kept XML is written as the reader gave it.
    /// </summary>
    public bool OmitsInheritedDeclarations { get; init; }

    /// <summary>Gets or initializes the stream that the framework writer writes to in UTF-8, for <see cref="WriteRawAscii"/>; <see langword="null"/> when it is not known.</summary>
    public Stream? Output { get; init; }

    /// <summary>Gets a value indicating whether a block is being compared or a payload waits for its place, so that the elements of what is written are counted.</summary>
    public bool IsCounting => _captures.Count > 0 || _placed.Count > 0;

    /// <summary>Tells whether the open start tag has an attribute; a declaration is an attribute of the <c>xmlns</c> namespace with the prefix as its name.</summary>
    /// <param name="namespaceUri">The namespace of the attribute, empty for none.</param>
    /// <param name="localName">The local name of the attribute.</param>
    /// <returns><see langword="true"/> when the attribute was written.</returns>
    public bool HasAttribute(string namespaceUri, string localName)
    {
        return _attributes.Contains((namespaceUri, localName));
    }

    /// <summary>Keeps an attribute for an element below the open one.</summary>
    /// <param name="placement">Where the attribute stood; its path ends with the element that carried it.</param>
    /// <param name="write">Writes the attribute into the start tag that is open.</param>
    /// <returns><see langword="false"/> when the open element is the one that carried the attribute, or is not on the path.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool PlaceAttribute(PreservedPlacement placement, Action<XmlWriter> write)
    {
        ArgumentNullException.ThrowIfNull(placement);
        ArgumentNullException.ThrowIfNull(write);
        ImmutableArray<ElementStep> steps = StepsFromHere(placement);
        if (steps.IsEmpty)
        {
            return false;
        }

        AttributePlace place = _open[_depth - 1].Attributes ??= new AttributePlace();
        foreach (ElementStep step in steps)
        {
            place = place.Step(step);
        }

        place.Attributes.Add(write);
        return true;
    }

    /// <summary>Writes a block and the content of its selected branch, which the mappers write next, once; see the remarks of the class.</summary>
    /// <param name="block">The block.</param>
    /// <param name="placement">Where the block stood, or <see langword="null"/> when the reader did not keep it.</param>
    /// <param name="isAhead">
    /// <see langword="true"/> when the writer is at the start of the parent rather than where the block stood, so that a block without content waits for its position.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="block"/> is <see langword="null"/>.</exception>
    public void WriteBlock(InPlaceBlock block, PreservedPlacement? placement, bool isAhead = false)
    {
        ArgumentNullException.ThrowIfNull(block);
        WriteWaiting();
        Take(null);
        ImmutableArray<ElementStep> steps = StepsFromHere(placement);
        if (steps.IsEmpty && _depth > 0 && placement is not null && (block.FirstElement is not null || (isAhead && _open[_depth - 1].Weight < placement.ChildIndex)))
        {
            _placed.Add(new Placed(block, block.Text, 0, placement, steps, _depth) { State = PlacedState.InParent });
        }
        else if (steps.IsEmpty)
        {
            Take(s_alternateContent);
            Begin(block, placement);
        }
        else
        {
            _placed.Add(new Placed(block, block.Text, 0, placement!, steps, _depth));
        }
    }

    /// <summary>Writes a preserved element, or a block that is written as recorded whatever follows it.</summary>
    /// <param name="text">The element as XML.</param>
    /// <param name="weight">The number of elements of the processed view that the text stands for: 0 for an element that markup compatibility leaves out.</param>
    /// <param name="placement">Where the element stood, or <see langword="null"/> to write it here.</param>
    /// <param name="isAhead">
    /// <see langword="true"/> when the writer is at the start of the parent rather than where the element stood, so that the element waits for its position.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public void WriteElement(string text, int weight, PreservedPlacement? placement, bool isAhead = false)
    {
        ArgumentNullException.ThrowIfNull(text);
        WriteWaiting();
        ImmutableArray<ElementStep> steps = StepsFromHere(placement);
        if (isAhead && steps.IsEmpty && _depth > 0 && placement is not null && _open[_depth - 1].Weight < placement.ChildIndex)
        {
            _placed.Add(new Placed(null, text, weight, placement, steps, _depth) { State = PlacedState.InParent });
            return;
        }

        XName? name = null;
        if (steps.IsEmpty && _placed.Count > 0)
        {
            _ = CountElements(text, out name);
        }

        Take(name);
        if (steps.IsEmpty)
        {
            WriteText(text, weight);
        }
        else
        {
            _placed.Add(new Placed(null, text, weight, placement!, steps, _depth));
        }
    }

    /// <inheritdoc />
    public override void WriteStartElement(string? prefix, string localName, string? ns)
    {
        string namespaceUri = ns ?? LookupNamespace(prefix ?? string.Empty) ?? string.Empty;
        WriteWaiting();
        if (_placed.Count > 0)
        {
            Take(XName.Get(localName, namespaceUri));
            Enter(namespaceUri, localName);
        }

        _attributes.Clear();
        _current.WriteStartElement(prefix, localName, ns);
        if (_depth == _open.Length)
        {
            Array.Resize(ref _open, _depth * 2);
        }

        AttributePlace? place = _depth == 0 ? null : _open[_depth - 1].Attributes?.Enter(namespaceUri, localName);
        _open[_depth++] = new Element(namespaceUri, localName, _declarations.Count) { Attributes = place };
        _waiting = place is { Attributes.Count: > 0 } ? place.Attributes : null;
        if (ns is not null)
        {
            DeclareImplicitly(prefix, ns);
        }
    }

    /// <inheritdoc />
    public override void WriteEndElement()
    {
        EndElement(full: false);
    }

    /// <inheritdoc />
    public override void WriteFullEndElement()
    {
        EndElement(full: true);
    }

    /// <inheritdoc />
    public override void WriteStartAttribute(string? prefix, string localName, string? ns)
    {
        _current.WriteStartAttribute(prefix, localName, ns);
        _inAttribute = true;
        bool isDefault = string.IsNullOrEmpty(prefix) && string.Equals(localName, XmlnsPrefix, StringComparison.Ordinal);
        if (isDefault || string.Equals(prefix, XmlnsPrefix, StringComparison.Ordinal))
        {
            _declaredPrefix = isDefault ? string.Empty : localName;
            _declaredValue = new StringBuilder();
            _attributes.Add((XmlnsUri, _declaredPrefix));
            return;
        }

        string namespaceUri = ns ?? (string.IsNullOrEmpty(prefix) ? string.Empty : LookupNamespace(prefix) ?? string.Empty);
        _attributes.Add((namespaceUri, localName));
        if (namespaceUri.Length != 0)
        {
            DeclareImplicitly(string.IsNullOrEmpty(prefix) ? _current.LookupPrefix(namespaceUri) : prefix, namespaceUri);
        }
    }

    /// <inheritdoc />
    public override void WriteEndAttribute()
    {
        _current.WriteEndAttribute();
        _inAttribute = false;
        if (_declaredValue is not null)
        {
            _declarations.Add((_declaredPrefix, _declaredValue.ToString()));
            _declaredValue = null;
        }
    }

    /// <inheritdoc />
    public override void WriteString(string? text)
    {
        BeforeText();
        _ = _declaredValue?.Append(text);
        _current.WriteString(text);
    }

    /// <inheritdoc />
    public override void WriteChars(char[] buffer, int index, int count)
    {
        BeforeText();
        _ = _declaredValue?.Append(buffer, index, count);
        _current.WriteChars(buffer, index, count);
    }

    /// <inheritdoc />
    /// <remarks>The elements of the text count as children of the open element while a block is compared or a payload waits for its place.</remarks>
    public override void WriteRaw(string data)
    {
        BeforeText();
        _ = _declaredValue?.Append(data);
        XName? first = null;
        int elements = !_inAttribute && data is not null && IsCounting ? CountElements(data, out first) : 0;
        if (elements > 0)
        {
            Take(first);
        }

        _current.WriteRaw(data!);
        if (elements > 0)
        {
            Written(elements, elements);
        }
    }

    /// <inheritdoc />
    public override void WriteRaw(char[] buffer, int index, int count)
    {
        if (_declaredValue is null && (_inAttribute || !IsCounting))
        {
            BeforeText();
            _current.WriteRaw(buffer, index, count);
            return;
        }

        WriteRaw(new string(buffer, index, count));
    }

    /// <summary>Writes whole elements as <see cref="WriteRaw(string)"/> does, without a look at each character on the way.</summary>
    /// <param name="xml">The elements in ASCII without control characters.</param>
    public void WriteRawAscii(ReadOnlySpan<byte> xml)
    {
        if (Output is null || _inAttribute || IsCounting || !ReferenceEquals(_current, _target))
        {
            WriteRaw(Encoding.ASCII.GetString(xml));
            return;
        }

        // The raw text, empty as it is, closes an open start tag. After the flush the framework writer has nothing that belongs in front of the bytes.
        BeforeText();
        _target.WriteRaw(string.Empty);
        _target.Flush();
        Output.Write(xml);
    }

    /// <inheritdoc />
    public override void WriteCData(string? text)
    {
        BeforeText();
        _current.WriteCData(text);
    }

    /// <inheritdoc />
    public override void WriteComment(string? text)
    {
        BeforeText();
        _current.WriteComment(text);
    }

    /// <inheritdoc />
    public override void WriteProcessingInstruction(string name, string? text)
    {
        BeforeText();
        _current.WriteProcessingInstruction(name, text);
    }

    /// <inheritdoc />
    public override void WriteWhitespace(string? ws)
    {
        BeforeText();
        _current.WriteWhitespace(ws);
    }

    /// <inheritdoc />
    public override void WriteCharEntity(char ch)
    {
        BeforeText();
        _current.WriteCharEntity(ch);
    }

    /// <inheritdoc />
    public override void WriteSurrogateCharEntity(char lowChar, char highChar)
    {
        BeforeText();
        _current.WriteSurrogateCharEntity(lowChar, highChar);
    }

    /// <inheritdoc />
    public override void WriteEntityRef(string name)
    {
        BeforeText();
        _current.WriteEntityRef(name);
    }

    /// <inheritdoc />
    public override void WriteBase64(byte[] buffer, int index, int count)
    {
        BeforeText();
        _current.WriteBase64(buffer, index, count);
    }

    /// <inheritdoc />
    public override void WriteStartDocument()
    {
        _current.WriteStartDocument();
    }

    /// <inheritdoc />
    public override void WriteStartDocument(bool standalone)
    {
        _current.WriteStartDocument(standalone);
    }

    /// <inheritdoc />
    public override void WriteEndDocument()
    {
        while (_depth > 0)
        {
            WriteEndElement();
        }

        _current.WriteEndDocument();
    }

    /// <inheritdoc />
    public override void WriteDocType(string name, string? pubid, string? sysid, string? subset)
    {
        _current.WriteDocType(name, pubid, sysid, subset);
    }

    /// <inheritdoc />
    public override string? LookupPrefix(string ns)
    {
        return _current.LookupPrefix(ns);
    }

    /// <inheritdoc />
    public override void Flush()
    {
        _target.Flush();
    }

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // A write that failed half way leaves comparisons open; what they hold is not written.
            _captures.Clear();
            _current = _target;
            _target.Dispose();
        }

        base.Dispose(disposing);
    }

    // ---- elements and names ------------------------------------------------------------------------------------------------------------

    private void BeforeText()
    {
        if (!_inAttribute)
        {
            WriteWaiting();
            _attributes.Clear();
        }
    }

    // The open start tag gets no more attributes from the mappers: those that wait for the element are written.
    private void WriteWaiting()
    {
        if (_waiting is { } waiting)
        {
            _waiting = null;
            foreach (Action<XmlWriter> write in waiting)
            {
                write(this);
            }
        }
    }

    private void EndElement(bool full)
    {
        WriteWaiting();
        if (_depth > 0)
        {
            TakeAtEnd();
            while (_captures.Count > 0 && _captures[^1].Depth == _depth)
            {
                Finish(_captures[^1]);
            }
        }

        _attributes.Clear();
        if (full)
        {
            _current.WriteFullEndElement();
        }
        else
        {
            _current.WriteEndElement();
        }

        if (_depth == 0)
        {
            return;
        }

        _depth--;
        int first = _open[_depth].FirstDeclaration;
        _declarations.RemoveRange(first, _declarations.Count - first);
        Written(1, 1);
        Leave();
    }

    // What a name in a namespace declares when no declaration for it is in scope, as the framework writer adds it.
    private void DeclareImplicitly(string? prefix, string namespaceUri)
    {
        prefix ??= string.Empty;
        if (prefix is not (XmlPrefix or XmlnsPrefix) && !string.Equals(LookupNamespace(prefix) ?? string.Empty, namespaceUri, StringComparison.Ordinal))
        {
            _declarations.Add((prefix, namespaceUri));
        }
    }

    private string? LookupNamespace(string prefix)
    {
        if (string.Equals(prefix, XmlPrefix, StringComparison.Ordinal))
        {
            return XmlUri;
        }

        for (int i = _declarations.Count - 1; i >= 0; i--)
        {
            if (string.Equals(_declarations[i].Prefix, prefix, StringComparison.Ordinal))
            {
                return _declarations[i].NamespaceUri;
            }
        }

        return null;
    }

    // The declarations in scope, each prefix once, in the order in which the prefixes were declared first.
    private List<(string Prefix, string NamespaceUri)> InScope()
    {
        var scope = new List<(string Prefix, string NamespaceUri)>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string prefix, _) in _declarations)
        {
            if (prefix is not (XmlPrefix or XmlnsPrefix) && seen.Add(prefix) && LookupNamespace(prefix) is { Length: > 0 } namespaceUri)
            {
                scope.Add((prefix, namespaceUri));
            }
        }

        return scope;
    }

    // The elements at the top of a text that a mapper writes itself, and the name of the first.
    private int CountElements(string xml, out XName? first)
    {
        first = null;
        if (!xml.Contains('<', StringComparison.Ordinal))
        {
            return 0;
        }

        var names = new NameTable();
        var manager = new XmlNamespaceManager(names);
        foreach ((string prefix, string namespaceUri) in InScope())
        {
            manager.AddNamespace(prefix, namespaceUri);
        }

        int count = 0;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), InPlaceBlock.ReaderSettings, new XmlParserContext(names, manager, null, XmlSpace.None));
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.Depth == 0)
                {
                    first ??= XName.Get(reader.LocalName, reader.NamespaceURI);
                    count++;
                }
            }
        }
        catch (XmlException)
        {
            // A mapper wrote a piece that is not whole elements: what was seen of it counts, and a comparison with the content of a branch then fails, which is the safe outcome.
        }

        return count;
    }

    private void WriteText(string text, int weight)
    {
        _attributes.Clear();
        WriteKept(text);
        Written(1, weight);
    }

    private void WriteKept(string text)
    {
        _current.WriteRaw(OmitsInheritedDeclarations ? InheritedDeclarations.Remove(text, LookupNamespace) : text);
    }

    // Counts what was written into the open element.
    private void Written(int elements, int weight)
    {
        if (_depth > 0)
        {
            _open[_depth - 1].Weight += weight;
            AddElements(elements);
        }
    }

    // Counts elements for the innermost comparison and decides it when it has as many as its branch. What is written in place of the block counts for the comparison around it.
    private void AddElements(int elements)
    {
        while (_captures.Count > 0 && _captures[^1] is { IsTrailing: false } capture && capture.Depth == _depth)
        {
            capture.Elements += elements;
            if (capture.Elements < capture.Block.ElementCount || Decide(capture, atEnd: false) is not { } written)
            {
                return;
            }

            elements = written;
        }
    }

    // ---- blocks ------------------------------------------------------------------------------------------------------------------------

    private void Begin(InPlaceBlock block, PreservedPlacement? placement)
    {
        if (block.ElementCount == 0)
        {
            WriteText(block.Text, 0);
            return;
        }

        int weight = _depth == 0 ? 0 : _open[_depth - 1].Weight;
        var capture = new Capture(block, placement, _depth, weight, _current, InScope(), _target.Settings!);
        _captures.Add(capture);
        _current = capture.Writer;
    }

    // Compares what was captured with the branch. Returns the number of elements written in place of the block and its content, or null when the decision waits for the end of the parent.
    private int? Decide(Capture capture, bool atEnd)
    {
        string text = capture.GetText(out List<XElement> elements);
        if (capture.Block.IsContent(elements))
        {
            return Close(capture, capture.Block.Text, 1);
        }

        if (!atEnd
            && capture.Block.SelectedChoice >= 0
            && capture.Placement is not null
            && capture.Block.HasNamesOfContent(elements)
            && capture.Block.KeepsPrefixes(LookupNamespace))
        {
            capture.BeginTrailing(text.Length);
            return null;
        }

        capture.Block.ReportDropped();
        return Close(capture, text, elements.Count);
    }

    // The parent ends. A comparison without all its elements is decided with those it has. A block whose content was edited is written around the content when the parent has as many more
    // elements as it had behind the block.
    private void Finish(Capture capture)
    {
        if (!capture.IsTrailing)
        {
            AddElements(Decide(capture, atEnd: true) ?? 0);
            return;
        }

        string text = capture.GetText(out List<XElement> elements);
        PreservedPlacement placement = capture.Placement!;
        if (_open[_depth - 1].Weight - capture.Weight != placement.Siblings.Count - placement.ChildIndex)
        {
            capture.Block.ReportDropped();
            AddElements(Close(capture, text, elements.Count));
            return;
        }

        _ = Close(capture, string.Empty, 0);
        if (OmitsInheritedDeclarations)
        {
            var block = new StringBuilder();
            using (var writer = XmlWriter.Create(block, new XmlWriterSettings { ConformanceLevel = ConformanceLevel.Fragment, OmitXmlDeclaration = true, CheckCharacters = false }))
            {
                capture.Block.Regenerate(writer, text[..capture.ContentLength]);
            }

            WriteKept(block.ToString());
        }
        else
        {
            capture.Block.Regenerate(_current, text[..capture.ContentLength]);
        }

        if (capture.ContentLength < text.Length)
        {
            WriteKept(text[capture.ContentLength..]);
        }

        AddElements(elements.Count - capture.Block.ElementCount + 1);
    }

    private int Close(Capture capture, string text, int elements)
    {
        _captures.RemoveAt(_captures.Count - 1);
        _current = capture.Outer;
        if (text.Length != 0)
        {
            _attributes.Clear();
            WriteKept(text);
        }

        return elements;
    }

    // ---- placed payloads --------------------------------------------------------------------------------------------------------------

    // The elements from the open one to the parent of a payload, without the open one; empty when the open element is the parent or is not on the path.
    private ImmutableArray<ElementStep> StepsFromHere(PreservedPlacement? placement)
    {
        if (placement is null || _depth == 0)
        {
            return [];
        }

        Element open = _open[_depth - 1];
        for (int i = placement.Path.Length - 1; i >= 0; i--)
        {
            if (placement.Path[i].Is(open.NamespaceUri, open.LocalName))
            {
                return placement.Path[(i + 1)..];
            }
        }

        return [];
    }

    // The open element gets another child, whose name is null when it is not written yet: the payloads whose turn has come are written in front of it. A block that was handed over in its
    // parent waits for the first element of its branch, one that was placed from further out for its position, because the element in front of which it stood may not have been the only one
    // of its name.
    private void Take(XName? name)
    {
        for (int i = 0; i < _placed.Count; i++)
        {
            Placed placed = _placed[i];
            if (placed.State != PlacedState.InParent || placed.ParentDepth != _depth)
            {
                continue;
            }

            if (placed.AwaitedName is not { } awaited)
            {
                if (_open[_depth - 1].Weight >= placed.Placement.ChildIndex)
                {
                    Write(placed);
                }
            }
            else if (name is not null && IsStart(i, name))
            {
                Write(placed);

                // One block starts with the child, and the blocks that its branch starts with.
                if (awaited != s_alternateContent)
                {
                    name = null;
                }
            }
        }
    }

    // Whether a child of the open element is the first element of the branch of a waiting block, or that of a block that the branch starts with, which waits behind it.
    private bool IsStart(int index, XName name)
    {
        Placed placed = _placed[index];
        if (placed.AwaitedName == name)
        {
            return true;
        }

        if (placed.AwaitedName != s_alternateContent)
        {
            return false;
        }

        for (int i = index + 1; i < _placed.Count; i++)
        {
            Placed next = _placed[i];
            if (next.State == PlacedState.InParent && next.ParentDepth == _depth && next.AwaitedName is not null && next.Placement.ChildIndex == placed.Placement.ChildIndex)
            {
                return IsStart(i, name);
            }
        }

        return false;
    }

    // The open element ends: the payloads that stood behind its last child are written, and those that stood behind more children than it has now.
    private void TakeAtEnd()
    {
        for (int i = 0; i < _placed.Count; i++)
        {
            Placed placed = _placed[i];
            if (placed.State == PlacedState.InParent && placed.ParentDepth == _depth && placed.AwaitedName is null)
            {
                Write(placed);
            }
            else if ((placed.State == PlacedState.InParent && placed.ParentDepth == _depth) || (placed.State == PlacedState.Searching && placed.Depth == _depth))
            {
                GiveUp(placed);
            }
        }
    }

    // A child of the open element is started: the payloads whose path goes through it follow it, and those that waited for another child in its place are given up.
    private void Enter(string namespaceUri, string localName)
    {
        for (int i = 0; i < _placed.Count; i++)
        {
            Placed placed = _placed[i];
            if (placed.State != PlacedState.Searching || placed.Depth + placed.Matched != _depth)
            {
                continue;
            }

            ElementStep step = placed.Steps[placed.Matched];
            if (!step.Is(namespaceUri, localName))
            {
                // The payload was handed over in front of the child that holds it, or with the payloads of an earlier child. One that stood in a later child of its name is not followed past
                // another child, because the writer does not know which of them it is.
                if (placed.Matched == 0 && step.Index != 1)
                {
                    GiveUp(placed);
                }

                continue;
            }

            // Below the child that holds the payload, the element on the path is the one at the position of the read among those of its name.
            if (placed.Matched > 0 && ++placed.SameName != step.Index)
            {
                continue;
            }

            placed.SameName = 0;
            placed.Matched++;
            if (placed.Matched == placed.Steps.Length)
            {
                placed.State = PlacedState.InParent;
            }
        }
    }

    // An element ended: a payload whose path went through it is lost, and given up when the writer is back where the payload was handed over.
    private void Leave()
    {
        if (_placed.Count == 0)
        {
            return;
        }

        for (int i = 0; i < _placed.Count; i++)
        {
            Placed placed = _placed[i];
            if (placed.State == PlacedState.Searching && placed.Depth + placed.Matched > _depth)
            {
                placed.State = PlacedState.Lost;
            }

            if (placed.State == PlacedState.Lost && placed.Depth == _depth)
            {
                GiveUp(placed);
            }
        }

        _ = _placed.RemoveAll(static placed => placed.State == PlacedState.Done);
    }

    private void Write(Placed placed)
    {
        placed.State = PlacedState.Done;
        if (placed.Block is { } block)
        {
            Begin(block, placed.Placement);
        }
        else
        {
            WriteText(placed.Text, placed.Weight);
        }
    }

    // The place of a payload is gone. The content of a block is written by the mappers as far as the model still has it; an element that the processed view does not show, and a block that
    // shows nothing, are kept where the writer is.
    private void GiveUp(Placed placed)
    {
        placed.State = PlacedState.Done;
        if (placed.Block is { ElementCount: > 0 } block)
        {
            block.ReportDropped();
        }
        else
        {
            WriteText(placed.Text, placed.Weight);
        }
    }

    // An open element: its name, where its declarations start, and the elements of the processed view written into it so far.
    private struct Element(string namespaceUri, string localName, int firstDeclaration)
    {
        public readonly string NamespaceUri = namespaceUri;
        public readonly string LocalName = localName;
        public readonly int FirstDeclaration = firstDeclaration;
        public int Weight;

        // The attributes that wait for elements below this one.
        public AttributePlace? Attributes;
    }

    // An element that an attribute waits for or that is on the way to one, by its name and its position among the siblings of its name.
    private sealed class AttributePlace
    {
        private readonly Dictionary<ElementStep, AttributePlace> _children = [];
        private readonly Dictionary<(string NamespaceUri, string LocalName), int> _seen = [];

        public List<Action<XmlWriter>> Attributes { get; } = [];

        public AttributePlace Step(ElementStep step)
        {
            if (!_children.TryGetValue(step, out AttributePlace? child))
            {
                child = new AttributePlace();
                _children.Add(step, child);
                _ = _seen.TryAdd((step.NamespaceUri, step.LocalName), 0);
            }

            return child;
        }

        public AttributePlace? Enter(string namespaceUri, string localName)
        {
            // Only the names that something waits for are counted.
            if (!_seen.TryGetValue((namespaceUri, localName), out int seen))
            {
                return null;
            }

            _seen[(namespaceUri, localName)] = ++seen;
            return _children.GetValueOrDefault(new ElementStep(namespaceUri, localName, seen));
        }
    }

    // A payload that waits for the element it stood in.
    private sealed class Placed(InPlaceBlock? block, string text, int weight, PreservedPlacement placement, ImmutableArray<ElementStep> steps, int depth)
    {
        public InPlaceBlock? Block { get; } = block;

        public string Text { get; } = text;

        // The elements of the processed view that the text stands for.
        public int Weight { get; } = weight;

        public PreservedPlacement Placement { get; } = placement;

        // The elements from the child of the one that was open when the payload was handed over, at Depth, to its parent.
        public ImmutableArray<ElementStep> Steps { get; } = steps;

        public int Depth { get; } = depth;

        public int ParentDepth => Depth + Steps.Length;

        // The name of the child that a block handed over in its parent starts with; null for what waits for its position.
        public XName? AwaitedName { get; } = steps.IsEmpty ? block?.FirstElement : null;

        // The number of steps whose elements are open, and the children with the name of the next step seen in the last of them.
        public int Matched { get; set; }

        public int SameName { get; set; }

        public PlacedState State { get; set; }
    }

    // The elements written behind a block, held back until they can be compared with its branch. They go through a framework writer with the settings of the part into an element that
    // declares what is in scope, so that the text can be put into the part as it is.
    private sealed class Capture
    {
        private readonly StringBuilder _builder = new();
        private readonly string _endTag;
        private readonly int _start;

        public Capture(
            InPlaceBlock block,
            PreservedPlacement? placement,
            int depth,
            int weight,
            XmlWriter outer,
            List<(string Prefix, string NamespaceUri)> scope,
            XmlWriterSettings settings)
        {
            Block = block;
            Placement = placement;
            Depth = depth;
            Weight = weight;
            Outer = outer;

            string prefix = "q";
            for (int number = 0; scope.Exists(declaration => string.Equals(declaration.Prefix, prefix, StringComparison.Ordinal)); number++)
            {
                prefix = "q" + number.ToString(CultureInfo.InvariantCulture);
            }

            XmlWriterSettings captured = settings.Clone();
            captured.OmitXmlDeclaration = true;
            Writer = XmlWriter.Create(new StringWriter(_builder, CultureInfo.InvariantCulture), captured);
            Writer.WriteStartElement(prefix, "r", CaptureUri);
            foreach ((string name, string namespaceUri) in scope)
            {
                if (name.Length == 0)
                {
                    Writer.WriteAttributeString(XmlnsPrefix, namespaceUri);
                }
                else
                {
                    Writer.WriteAttributeString(XmlnsPrefix, name, XmlnsUri, namespaceUri);
                }
            }

            // Text ends the start tag, so that everything behind this position is the content.
            Writer.WriteRaw(" ");
            Writer.Flush();
            _endTag = "</" + prefix + ":r>";
            _start = _builder.Length;
        }

        public InPlaceBlock Block { get; }

        public PreservedPlacement? Placement { get; }

        // The number of open elements where the block stands, and the elements of the processed view in front of it.
        public int Depth { get; }

        public int Weight { get; }

        public XmlWriter Outer { get; }

        public XmlWriter Writer { get; }

        // The elements captured so far.
        public int Elements { get; set; }

        // Set when the content of a selected mc:Choice was edited: the rest of the parent is held back too, and the content is the text up to ContentLength.
        public bool IsTrailing { get; private set; }

        public int ContentLength { get; private set; }

        public void BeginTrailing(int contentLength)
        {
            IsTrailing = true;
            ContentLength = contentLength;
        }

        // The text captured so far, and its elements.
        public string GetText(out List<XElement> elements)
        {
            Writer.Flush();
            string text = _builder.ToString();
            using var reader = XmlReader.Create(new StringReader(text + _endTag), InPlaceBlock.ReaderSettings);
            _ = reader.MoveToContent();
            elements = [.. ((XElement)XNode.ReadFrom(reader)).Elements()];
            return text[_start..];
        }
    }
}
