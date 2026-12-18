// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// Records what the PPTX reader of one XML part keeps without modelling it as <see cref="PreservedPayload"/>s of the model nodes it reads (spec 21
/// sections 4.4 and 6.2, FR-PPTX-030, FR-PPTX-100, FR-PPTX-101, FR-ARC-020): the children that the element hand-off table has no handler for, the
/// attributes of known elements that no mapper reads, and, as the markup-compatibility sink of the part, the content that markup compatibility
/// leaves out and every <c>mc:AlternateContent</c> block. Each payload carries its anchor, the namespace declarations it needs from outside its
/// text, the markup-compatibility context where it goes back and its relationship references.
/// </summary>
/// <remarks>
/// <para>
/// <b>Wiring.</b> One recorder serves one part. It attaches itself to the part's <see cref="MceXmlReader"/> as the preservation sink when it is
/// created, and hands what the reader leaves out to a <see cref="McePreservationAdapter"/> over the same target, so that every payload of the part
/// counts against one <c>MaxPreservedBytesPerPart</c>. <see cref="UnhandledChild"/> is the callback that
/// <see cref="PptxElementHandlerTable.ReadChildren"/> takes for the children without a registered handler (spec 21 section 6.2). Call
/// <see cref="Complete"/> after the last node of the part.
/// </para>
/// <para>
/// <b>Targets and frames.</b> Payloads go to the model node of the current frame. The part reader enters a frame (<see cref="Enter"/>) for each
/// container whose children it dispatches and for each model node that owns an element, while the reader is on the start tag of that element,
/// and ends the frame when it leaves the element; the frame before it is current again. The recorder starts with one frame, for the node given to
/// the constructor.
/// </para>
/// <para>
/// <b>Unknown children.</b> A child that reaches <see cref="OnUnhandledChild"/> is read as the raw XML of the input
/// (<see cref="PptxPartReader.ReadRawElement"/>), with every attribute, the markup-compatibility attributes and ignored ones included, and its
/// content unprocessed: unknown descendants, ignored content and <c>mc:AlternateContent</c> blocks inside it stay in its text and are not recorded
/// again. It becomes an <see cref="PreservedKind.Element"/> at <c>BeforeChild(k)</c>, where k counts the children of the container in front of it
/// that the recorder did not take, which are the children that mappers read: the payload stays in front of the next known child, and a child behind
/// the last known one stays at the end (<c>BeforeChild</c> of the child count). Its MCE context is the scope of the container, with the child's own
/// <c>mc:MustUnderstand</c>. Content that markup compatibility leaves out of the container counts its position the same way, so ignored content, wrappers
/// and blocks share the anchors of the unknown children around them. A frame entered with a child-index map gives both their anchors through the
/// map instead: it maps the position among the elements of the processed view to the position among the known children.
/// </para>
/// <para>
/// <b>Unknown attributes.</b> A mapper of a known element calls <see cref="RecordUnknownAttributes"/> (or <see cref="RecordAttribute"/> on one
/// attribute); every attribute it does not read becomes an <see cref="PreservedKind.Attribute"/> at <see cref="PreservedAnchor.Attributes"/> of the
/// current target, with the declaration of its prefix and the MCE context of the element. Namespace declarations are not content: the writer
/// declares what payloads need. The markup-compatibility attributes of a known element are not shown by the processed view; their tokens are in
/// the MCE context of the element's payloads, which the writer puts back on the root (spec 06 section 6.7, SR-PPTX-040).
/// </para>
/// <para>
/// <b>Attributes in ignored namespaces.</b> The markup-compatibility reader gives them to the sink while it moves to their element, before anyone
/// knows which node owns the element. The recorder holds them until the next event: when the element turns out to be an unknown child they are
/// in its raw XML and are dropped; when a frame is entered on the element they go to its node; otherwise they go to the current target.
/// </para>
/// <para>
/// <b>Other anchors.</b> <see cref="RecordElement"/> keeps an element at an anchor its mapper chooses (an <c>AfterChild</c> or a
/// <see cref="PreservedAnchor.PartLevel"/> payload, for example), and <see cref="RecordExtension"/> keeps an <c>ext</c> element of an extension list
/// at <see cref="PreservedAnchor.ExtensionList"/> with its URI (FR-PPTX-102).
/// </para>
/// <para>
/// Content in a namespace that is neither understood nor ignorable is recorded like any other unknown content. The recorder is for one reader on
/// one thread.
/// </para>
/// </remarks>
internal sealed class PreservedXmlRecorder : IMcePreservationSink
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";

    private readonly PptxPartReader _reader;
    private readonly McePreservationAdapter _adapter;
    private readonly LoadReportBuilder? _report;
    private readonly List<Frame> _frames = [];

    // The attributes in ignored namespaces of the element the reader moved to last, and the number of nodes read when they arrived.
    private readonly List<PendingAttribute> _pending = [];
    private long _pendingStamp = -1;
    private bool _completed;

    /// <summary>Initializes a recorder for one part and attaches it to the part's markup-compatibility reader as the preservation sink.</summary>
    /// <param name="reader">The reader of the part, before its first node or on the start tag of its root.</param>
    /// <param name="target">The model node that receives payloads until a frame is entered, usually the node of the part's root element.</param>
    /// <param name="scope">The operation, which gives the limit and the diagnostics.</param>
    /// <param name="report">The report of the load, which counts what is preserved, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/>, <paramref name="target"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    public PreservedXmlRecorder(PptxPartReader reader, ModelNode target, OperationScope scope, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(scope);
        _reader = reader;
        _report = report;
        _adapter = new McePreservationAdapter(reader.Mce, target, scope, reader.PartName);
        var frame = new Frame(target, null);
        _frames.Add(frame);
        _adapter.SetTarget(target, frame.MapDelivery);
        UnhandledChild = OnUnhandledChild;
        reader.Mce.SetPreservationSink(this);
    }

    /// <summary>Gets the model node that receives payloads: the target of the current frame.</summary>
    public ModelNode Target => Current.Target;

    /// <summary>Gets the UTF-8 size of the payloads of the part so far, which counts against <c>MaxPreservedBytesPerPart</c>.</summary>
    public long PreservedBytes => _adapter.PreservedBytes;

    /// <summary>Gets <see cref="OnUnhandledChild"/> as the callback that <see cref="PptxElementHandlerTable.ReadChildren"/> takes; the same instance every time.</summary>
    public PptxUnhandledChildHandler UnhandledChild { get; }

    private Frame Current => _frames[^1];

    /// <summary>
    /// Makes <paramref name="target"/> the node that receives payloads until the returned frame ends: call it on the start tag of the container whose
    /// children are dispatched, or of the element that the node represents, and end the frame when the reader leaves that element.
    /// </summary>
    /// <param name="target">The model node.</param>
    /// <param name="childIndexMap">
    /// Maps the position of a child among the elements of the container in the processed view to its position among the known children of
    /// <paramref name="target"/>, for the anchors of unknown children and of what markup compatibility leaves out; <see langword="null"/> to count the
    /// children that the recorder did not take.
    /// </param>
    /// <returns>The frame; dispose it to make the previous frame current again.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public FrameScope Enter(ModelNode target, Func<int, int>? childIndexMap = null)
    {
        ArgumentNullException.ThrowIfNull(target);
        ThrowIfCompleted();

        // Held attributes of an earlier element go to the node that owned it; those of the element the reader is on go to the new target.
        bool forNewTarget = PendingBelongToCurrentElement();
        if (!forNewTarget)
        {
            FlushPending();
        }

        var frame = new Frame(target, childIndexMap);
        _frames.Add(frame);
        _adapter.SetTarget(target, frame.MapDelivery);
        if (forNewTarget)
        {
            FlushPending();
        }

        return new FrameScope(this, _frames.Count - 1);
    }

    /// <summary>
    /// Keeps a child that the element hand-off table has no handler for (FR-PPTX-030, FR-PPTX-100): reads it as raw XML and adds it to the current
    /// target at <c>BeforeChild</c> of the known children in front of it. This is the method of <see cref="UnhandledChild"/>.
    /// </summary>
    /// <param name="child">Where the child stands, as the table gives it.</param>
    /// <param name="reader">The reader of the part, on the start tag of the child; it ends on the end of the child.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="reader"/> is not the reader of the recorder, or is not on an element.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public void OnUnhandledChild(in PptxUnhandledChild child, PptxPartReader reader)
    {
        CheckOnElement(reader);
        int containerDepth = _reader.Depth - 1;
        var anchor = PreservedAnchor.BeforeChild(Current.RecordChild(child.ChildIndex, containerDepth));
        _ = RecordRaw(PreservedKind.Element, anchor, extensionUri: null);
    }

    /// <summary>Keeps the element the reader is on, with its content, as raw XML at an anchor the caller chooses.</summary>
    /// <param name="anchor">A child-relative anchor, or <see cref="PreservedAnchor.PartLevel"/>.</param>
    /// <returns>The payload, which was added to the current target.</returns>
    /// <remarks>The reader ends on the end of the element. The element does not count as a recorded child for the anchors of the frame; a mapper that places children itself gives its frame a child-index map.</remarks>
    /// <exception cref="ArgumentException"><paramref name="anchor"/> is <see cref="PreservedAnchor.Attributes"/> or <see cref="PreservedAnchor.ExtensionList"/>, or the reader is not on an element.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public PreservedPayload RecordElement(PreservedAnchor anchor)
    {
        if (anchor.Kind is PreservedAnchorKind.Attributes or PreservedAnchorKind.ExtensionList)
        {
            throw new ArgumentException("An element is kept before or after a child or at part level; use RecordAttribute or RecordExtension for the other anchors.", nameof(anchor));
        }

        CheckOnElement(_reader);
        return RecordRaw(PreservedKind.Element, anchor, extensionUri: null);
    }

    /// <summary>
    /// Keeps the <c>ext</c> element the reader is on, an extension that no owner takes, at <see cref="PreservedAnchor.ExtensionList"/> with the URI of its
    /// <c>uri</c> attribute as written (FR-PPTX-102).
    /// </summary>
    /// <returns>The payload, which was added to the current target.</returns>
    /// <exception cref="ArgumentException">The reader is not on an element.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public PreservedPayload RecordExtension()
    {
        CheckOnElement(_reader);
        string? uri = _reader.GetAttribute("uri");
        return RecordRaw(PreservedKind.Extension, PreservedAnchor.ExtensionList, uri);
    }

    /// <summary>Keeps the attribute the reader is on at <see cref="PreservedAnchor.Attributes"/> of the current target (FR-PPTX-101).</summary>
    /// <returns>The payload, which was added to the current target.</returns>
    /// <exception cref="InvalidOperationException">The reader is not on an attribute, or is on a namespace declaration, or the recorder is complete.</exception>
    public PreservedPayload RecordAttribute()
    {
        ThrowIfCompleted();
        if (_reader.NodeType != XmlNodeType.Attribute || string.Equals(_reader.NamespaceURI, XmlnsUri, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("The reader must be on an attribute that is not a namespace declaration.");
        }

        FlushPending();
        return AddAttribute(_reader.Mce.GetPreservationScope());
    }

    /// <summary>
    /// Keeps every attribute of the element the reader is on that <paramref name="isKnown"/> does not claim, at <see cref="PreservedAnchor.Attributes"/>
    /// of the current target, in document order (FR-PPTX-101). Namespace declarations are skipped.
    /// </summary>
    /// <param name="isKnown">Tells, from the namespace URI (empty for none) and the local name, whether the mapper reads the attribute.</param>
    /// <returns>The number of attributes kept.</returns>
    /// <remarks>The reader ends on the element.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="isKnown"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element or one of its attributes.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public int RecordUnknownAttributes(Func<string, string, bool> isKnown)
    {
        ArgumentNullException.ThrowIfNull(isKnown);
        CheckOnElement(_reader);
        FlushPending();
        int count = 0;
        if (!_reader.MoveToFirstAttribute())
        {
            return 0;
        }

        MceScope? scope = null;
        do
        {
            string namespaceUri = _reader.NamespaceURI;
            if (string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal) || isKnown(namespaceUri, _reader.LocalName))
            {
                continue;
            }

            scope ??= _reader.Mce.GetPreservationScope();
            _ = AddAttribute(scope);
            count++;
        }
        while (_reader.MoveToNextAttribute());

        _ = _reader.MoveToElement();
        return count;
    }

    /// <summary>Gives the held attributes of the last element to the current target and detaches the recorder from the reader. Call it after the last node of the part.</summary>
    public void Complete()
    {
        if (_completed)
        {
            return;
        }

        FlushPending();
        _reader.Mce.SetPreservationSink(null);
        _completed = true;
    }

    /// <inheritdoc />
    public void OnIgnoredElement(string rawXml, int childIndex)
    {
        FlushPending();
        _adapter.OnIgnoredElement(rawXml, childIndex);
        _report?.AddPreserved(PreservedContentKind.Element);
    }

    /// <inheritdoc />
    /// <remarks>The attribute is held until the next event of the recorder; see the remarks of the class.</remarks>
    public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(value);

        // The reader calls the sink inside the read that moves to the element, before it counts that node.
        long stamp = _reader.NodesRead;
        if (_pending.Count > 0 && _pendingStamp != stamp)
        {
            FlushPending();
        }

        _pending.Add(new PendingAttribute(namespaceUri, localName, prefix, value, _reader.Mce.GetPreservationScope()));
        _pendingStamp = stamp;
    }

    /// <inheritdoc />
    public void OnAlternateContent(AlternateContentRecord record, int childIndex)
    {
        FlushPending();
        _adapter.OnAlternateContent(record, childIndex);
        _report?.AddPreserved(PreservedContentKind.AlternateContent);
    }

    /// <inheritdoc />
    public void OnProcessContentWrapper(string rawStartTag, int childIndex)
    {
        FlushPending();
        _adapter.OnProcessContentWrapper(rawStartTag, childIndex);
        _report?.AddPreserved(PreservedContentKind.Element);
    }

    // Ends the frame at the depth, and any frame entered after it that was not ended; the frame before it is current again.
    private void Exit(int depth)
    {
        if (depth <= 0 || depth >= _frames.Count)
        {
            return;
        }

        // Attributes held for the element the reader is on arrived after the frame was entered: they belong to an element after the one the
        // frame was for, which is in the frame that becomes current.
        if (!PendingBelongToCurrentElement())
        {
            FlushPending();
        }

        _frames.RemoveRange(depth, _frames.Count - depth);
        Frame current = Current;
        _adapter.SetTarget(current.Target, current.MapDelivery);
    }

    private bool PendingBelongToCurrentElement()
    {
        return _pending.Count > 0 && _pendingStamp == _reader.NodesRead - 1;
    }

    // Reads the element the reader is on as raw XML and adds it. Held attributes of the element are in its text, so they are dropped.
    private PreservedPayload RecordRaw(PreservedKind kind, PreservedAnchor anchor, string? extensionUri)
    {
        if (PendingBelongToCurrentElement())
        {
            _pending.Clear();
        }
        else
        {
            FlushPending();
        }

        string rawXml = _reader.ReadRawElement(out MceScope scope);
        PreservedPayload payload = _adapter.AddElement(kind, anchor, rawXml, scope, extensionUri);
        _report?.AddPreserved(kind == PreservedKind.Extension ? PreservedContentKind.Extension : PreservedContentKind.Element);
        return payload;
    }

    // Adds the attribute the reader is on.
    private PreservedPayload AddAttribute(MceScope scope)
    {
        PreservedPayload payload = _adapter.AddAttribute(_reader.NamespaceURI, _reader.LocalName, _reader.Prefix, _reader.Value, scope);
        _report?.AddPreserved(PreservedContentKind.Attribute);
        return payload;
    }

    // Gives the held attributes to the current target, in the order they arrived.
    private void FlushPending()
    {
        if (_pending.Count == 0)
        {
            return;
        }

        foreach (PendingAttribute attribute in _pending)
        {
            _ = _adapter.AddAttribute(attribute.NamespaceUri, attribute.LocalName, attribute.Prefix, attribute.Value, attribute.Scope);
            _report?.AddPreserved(PreservedContentKind.Attribute);
        }

        _pending.Clear();
    }

    private void CheckOnElement(PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ThrowIfCompleted();
        if (!ReferenceEquals(reader, _reader))
        {
            throw new ArgumentException("The reader is not the one the recorder was created for.", nameof(reader));
        }

        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of an element.", nameof(reader));
        }
    }

    private void ThrowIfCompleted()
    {
        if (_completed)
        {
            throw new InvalidOperationException("The recorder is complete: the part has been read.");
        }
    }

    /// <summary>A frame of a <see cref="PreservedXmlRecorder"/>; disposing it makes the frame before it current again.</summary>
    internal readonly struct FrameScope : IDisposable
    {
        private readonly PreservedXmlRecorder? _recorder;
        private readonly int _depth;

        internal FrameScope(PreservedXmlRecorder recorder, int depth)
        {
            _recorder = recorder;
            _depth = depth;
        }

        /// <summary>Ends the frame, and every frame entered after it that is still open. Ending a frame twice does nothing.</summary>
        public void Dispose()
        {
            _recorder?.Exit(_depth);
        }
    }

    // An attribute in an ignored namespace that waits for the node of its element, with the markup-compatibility scope of the element.
    private readonly record struct PendingAttribute(string NamespaceUri, string LocalName, string Prefix, string Value, MceScope Scope);

    // A target with the positions of the children of its container that the recorder took, which do not count as known children.
    private sealed class Frame
    {
        private readonly Func<int, int>? _map;
        private readonly List<int> _recorded = [];
        private int _containerDepth = -1;

        public Frame(ModelNode target, Func<int, int>? map)
        {
            Target = target;
            _map = map;
            MapDelivery = MapIndex;
        }

        public ModelNode Target { get; }

        // The map that the adapter applies to the child index of what markup compatibility leaves out.
        public Func<int, int> MapDelivery { get; }

        // Records an unknown child and returns its anchor position. A child of another container than the last one starts the count again: its
        // depth differs, or its position does not follow the last child recorded.
        public int RecordChild(int childIndex, int containerDepth)
        {
            if (containerDepth != _containerDepth || (_recorded.Count > 0 && childIndex <= _recorded[^1]))
            {
                _recorded.Clear();
                _containerDepth = containerDepth;
            }

            int position = _map is null ? childIndex - _recorded.Count : _map(childIndex);
            _recorded.Add(childIndex);
            return position;
        }

        // The position among the known children of a child index of the processed view: through the map, or less the unknown children in front.
        private int MapIndex(int childIndex)
        {
            if (_map is not null)
            {
                return _map(childIndex);
            }

            int before = 0;
            while (before < _recorded.Count && _recorded[before] < childIndex)
            {
                before++;
            }

            return childIndex - before;
        }
    }
}
