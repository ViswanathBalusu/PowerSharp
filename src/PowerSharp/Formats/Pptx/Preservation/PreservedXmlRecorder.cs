// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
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
/// (<see cref="PptxPartReader.ReadRawElement(out PowerSharp.Packaging.Mce.MceScope)"/>), with every attribute, the markup-compatibility attributes and ignored ones included, and its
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
/// in its raw XML and are dropped; when a frame is entered on the element they go to its node; otherwise they go to the current target, with the
/// path to their element when a mapper reads it without a frame of its own (<see cref="PreservedPlacement"/>), such as the color of a fill.
/// </para>
/// <para>
/// <b>Other anchors.</b> <see cref="RecordElement"/> keeps an element at an anchor its mapper chooses (an <c>AfterChild</c> or a
/// <see cref="PreservedAnchor.PartLevel"/> payload, for example), and <see cref="RecordExtension"/> keeps an <c>ext</c> element of an extension list
/// at <see cref="PreservedAnchor.ExtensionList"/> with its URI (FR-PPTX-102).
/// </para>
/// <para>
/// <b><c>mc:MustUnderstand</c> of known elements.</b> <see cref="RecordUnknownAttributes"/> also keeps the element's own <c>mc:MustUnderstand</c>,
/// which the processed view hides, as an attribute payload in the MCE namespace with the prefix <c>mc</c>, so that the writer puts it back on the
/// element that carried it (SR-PPTX-042, spec 21 open question 11). An unknown element keeps its own in its raw XML.
/// </para>
/// <para>
/// <b>Content that is neither understood nor ignorable (FR-PPTX-107).</b> It is recorded like any other unknown content, and reported with PS2110:
/// an attribute of a known element in a namespace that the part's <see cref="MceOptions.Understood"/> set does not hold (the processed view hides the
/// ignorable ones), and an unknown element whose raw XML has an element or attribute in such a namespace that no <c>mc:Ignorable</c> in scope names.
/// The raw XML is looked at as the markup-compatibility reader would process it: ignorable content and the content of <c>mc:AlternateContent</c>
/// blocks and extension lists do not count, and neither does an extension kept by <see cref="RecordExtension"/>. With a load report, every
/// occurrence counts in its <see cref="RepairLog"/>, which raises PS2110 once for the part and, under <see cref="RepairPolicy.Strict"/>, makes the
/// load fail with <see cref="Primitives.Diagnostics.CorruptDocumentException"/> (spec 21 section 6.10); without one, the recorder reports PS2110 once
/// through the reader. The markup-compatibility reader reports PS0653 for the same content in the processed view.
/// </para>
/// <para>The recorder is for one reader on one thread.</para>
/// </remarks>
internal sealed class PreservedXmlRecorder : IMcePreservationSink
{
    private const string XmlnsUri = "http://www.w3.org/2000/xmlns/";
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string MceConventionalPrefix = "mc";
    private const string MustUnderstandName = "MustUnderstand";
    private const string IgnorableName = "Ignorable";
    private const string ProcessContentName = "ProcessContent";
    private const string AlternateContentName = "AlternateContent";
    private const string ExtensionListName = "extLst";
    private const string Wildcard = "*";

    private static readonly char[] s_whiteSpace = [' ', '\t', '\r', '\n'];

    // An attribute has no position among siblings.
    private static readonly ElementTally s_noSiblings = new();

    // The raw XML of a payload is well-formed and has no document type declaration; it is read again only to look at its names.
    private static readonly XmlReaderSettings s_rawSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
        IgnoreWhitespace = true,
    };

    private readonly PptxPartReader _reader;
    private readonly McePreservationAdapter _adapter;
    private readonly Func<string, bool> _isUnderstood;
    private readonly LoadReportBuilder? _report;
    private readonly Action _keepPath;
    private readonly List<Frame> _frames = [];

    // The frames that ended, for the next ones: a mapper enters one for every shape, paragraph and run (NFR of chapter 21, memory of a load).
    private readonly Stack<Frame> _free = new();

    // The attributes in ignored namespaces of the element the reader moved to last, and the number of nodes read when they arrived.
    private readonly List<PendingAttribute> _pending = [];
    private long _pendingStamp = -1;

    // The path of their element from the root, known once the reader has opened it.
    private ImmutableArray<ElementStep> _pendingPath = [];
    private bool _completed;
    private bool _nonIgnorableReported;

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
        _isUnderstood = IsUnderstood;
        _keepPath = () => _pendingPath = _reader.Path.GetSteps(1);
        _adapter = new McePreservationAdapter(reader.Mce, target, scope, reader.PartName);
        Frame frame = Rent(target, null, 1);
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

    /// <summary>
    /// Gets or sets a value indicating whether the reader is in the text of an element, such as <c>a:t</c>. The text of the selected branch of an <c>mc:AlternateContent</c> block there is text of the
    /// element, so the block is not kept: written as well, it would add its text again at every load.
    /// </summary>
    internal bool IsInText { get; set; }

    /// <summary>Gets or sets a value indicating whether a block was left out since the caller reset it (<see cref="IsInText"/>).</summary>
    internal bool HasLeftOutBlock { get; set; }

    /// <summary>Gets the last <c>p:timing</c> of the part and the payload that it became, or <see langword="null"/>; the element is valid while the reader is open.</summary>
    internal (PlainXmlElement Element, PreservedPayload Payload)? Timing { get; private set; }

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
    /// <param name="isForParent">
    /// <see langword="true"/> when the node stands for the parent of the element the reader is on, which a mapper reads child by child: the writer hands the payloads over in the content of that parent, so
    /// their places (<see cref="PreservedPlacement.Path"/>) start there.
    /// </param>
    /// <returns>The frame; dispose it to make the previous frame current again.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public FrameScope Enter(ModelNode target, Func<int, int>? childIndexMap = null, bool isForParent = false)
    {
        ArgumentNullException.ThrowIfNull(target);
        ThrowIfCompleted();

        // Held attributes of an earlier element go to the node that owned it; those of the element the reader is on go to the new target.
        bool forNewTarget = PendingBelongToCurrentElement();
        if (!forNewTarget)
        {
            FlushPending();
        }

        Frame frame = Rent(target, childIndexMap, Math.Max(1, isForParent ? _reader.Path.Depth - 1 : _reader.Path.Depth));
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
    /// of the current target, in document order (FR-PPTX-101), followed by the element's own <c>mc:MustUnderstand</c> (SR-PPTX-042). Namespace
    /// declarations are skipped.
    /// </summary>
    /// <param name="isKnown">Tells, from the namespace URI (empty for none) and the local name, whether the mapper reads the attribute.</param>
    /// <returns>The number of attributes kept, <c>mc:MustUnderstand</c> included.</returns>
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
        MceScope scope = _reader.Mce.GetPreservationScope();
        if (_reader.MoveToFirstAttribute())
        {
            do
            {
                string namespaceUri = _reader.NamespaceURI;
                if (string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal) || isKnown(namespaceUri, _reader.LocalName))
                {
                    continue;
                }

                _ = AddAttribute(scope);
                count++;
            }
            while (_reader.MoveToNextAttribute());

            _ = _reader.MoveToElement();
        }

        // The element's own mc:MustUnderstand, which the processed view hides, goes back on the element (SR-PPTX-042).
        if (scope.MustUnderstand.Count > 0)
        {
            var tokens = new List<string>(scope.MustUnderstand.Count);
            foreach (KeyValuePair<string, string> token in scope.MustUnderstand)
            {
                tokens.Add(token.Key);
            }

            _ = _adapter.AddAttribute(MceUri, MustUnderstandName, MceConventionalPrefix, string.Join(' ', tokens), scope);
            _report?.AddPreserved(PreservedContentKind.Attribute);
            count++;
        }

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
        _adapter.AddIgnoredElement(rawXml, AnchorIndex(childIndex), CreatePlacement(isIgnored: true));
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

        if (_pending.Count == 0)
        {
            _pendingPath = [];
            _reader.ElementOpened = _keepPath;
        }

        _pending.Add(new PendingAttribute(namespaceUri, localName, prefix, value, _reader.Mce.GetPreservationScope()));
        _pendingStamp = stamp;
    }

    /// <inheritdoc />
    public void OnAlternateContent(AlternateContentRecord record, int childIndex)
    {
        FlushPending();
        if (IsInText)
        {
            HasLeftOutBlock = true;
            return;
        }

        _adapter.AddAlternateContent(record, AnchorIndex(childIndex), CreatePlacement(isIgnored: false));
        _report?.AddPreserved(PreservedContentKind.AlternateContent);
    }

    /// <inheritdoc />
    public void OnProcessContentWrapper(string rawStartTag, int childIndex)
    {
        FlushPending();
        _adapter.OnProcessContentWrapper(rawStartTag, childIndex);
        _report?.AddPreserved(PreservedContentKind.Element);
    }

    // The child index that the anchor of what markup compatibility leaves out counts: the position in the element of the frame. Below a child of that element, which a mapper reads
    // without a frame of its own, it is the position of that child, so that the payload is written in front of it and placed inside it (PreservedPlacement).
    private int AnchorIndex(int childIndex)
    {
        int level = Current.Level;
        return _reader.Path.Depth > level ? _reader.Path.GetChildCount(level) - 1 : childIndex;
    }

    // Where the reader delivers content that markup compatibility leaves out: inside the innermost open element, behind the children it has had so far. The reader calls the sink inside
    // the read that moves past the content, after the end of the element before it has left the path.
    private PreservedPlacement? CreatePlacement(bool isIgnored)
    {
        ElementPath path = _reader.Path;
        if (path.Depth == 0)
        {
            return null;
        }

        return new PreservedPlacement
        {
            Path = path.GetSteps(Math.Min(Current.Level, path.Depth)),
            ChildIndex = path.GetChildCount(path.Depth),
            Siblings = path.TallyChildren(),
            IsIgnored = isIgnored,
        };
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

        for (int i = _frames.Count - 1; i >= depth; i--)
        {
            _free.Push(_frames[i]);
        }

        _frames.RemoveRange(depth, _frames.Count - depth);
        Frame current = Current;
        _adapter.SetTarget(current.Target, current.MapDelivery);
    }

    private Frame Rent(ModelNode target, Func<int, int>? map, int level)
    {
        Frame frame = _free.TryPop(out Frame? ended) ? ended : new Frame();
        frame.Start(target, map, level);
        return frame;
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

        bool inExtension = _reader.Mce.IsInExtensionElement;
        string rawXml;
        MceScope scope;
        if (kind == PreservedKind.Element && _reader.LocalName == PptxNames.Timing)
        {
            // A timing has thousands of elements, so it does not become a string when there is no need.
            using var bytes = new PooledByteStream();
            PlainXmlElement? element = _reader.Mce.TryGetPlainElement();
            _reader.ReadRawElement(bytes, out scope);
            if (_adapter.TryAddPlainElement(anchor, bytes.Written, scope, out string? startTag) is { } plain)
            {
                Timing = element is null ? null : (element, plain);
                _report?.AddPreserved(PreservedContentKind.Element);
                if (!inExtension && !RawXmlScan.DeclaresOnly(startTag!, _isUnderstood) && HasNonIgnorableUnknown(plain, scope))
                {
                    ReportNonIgnorable();
                }

                return plain;
            }

            rawXml = Encoding.UTF8.GetString(bytes.Written);
        }
        else
        {
            rawXml = _reader.ReadRawElement(out scope);
        }

        PreservedPayload payload = _adapter.AddElement(kind, anchor, rawXml, scope, extensionUri, isFromReader: true);
        _report?.AddPreserved(kind == PreservedKind.Extension ? PreservedContentKind.Extension : PreservedContentKind.Element);

        // The content of an extension is extensible by its extension list, which consumers skip when they do not know its URI.
        if (kind == PreservedKind.Element && !inExtension && !RawXmlScan.DeclaresOnly(rawXml, _isUnderstood) && HasNonIgnorableUnknown(payload, scope))
        {
            ReportNonIgnorable();
        }

        return payload;
    }

    // Adds the attribute the reader is on. One in the processed view whose namespace is not understood is not ignorable either: the reader hides those.
    private PreservedPayload AddAttribute(MceScope scope)
    {
        string namespaceUri = _reader.NamespaceURI;
        ElementPath path = _reader.Path;
        PreservedPlacement? placement = path.Depth > Current.Level ? new PreservedPlacement { Path = path.GetSteps(Current.Level), ChildIndex = 0, Siblings = s_noSiblings } : null;
        PreservedPayload payload = _adapter.AddAttribute(namespaceUri, _reader.LocalName, _reader.Prefix, _reader.Value, scope, placement);
        _report?.AddPreserved(PreservedContentKind.Attribute);
        if (!IsUnderstood(namespaceUri) && !_reader.Mce.IsInExtensionElement)
        {
            ReportNonIgnorable();
        }

        return payload;
    }

    // Reports PS2110 for preserved content in a namespace that is neither understood nor ignorable (FR-PPTX-107): through the repair log of the load,
    // which counts every occurrence, raises the diagnostic once for the part and makes a load under RepairPolicy.Strict fail with
    // CorruptDocumentException; without a load report, once for the part through the reader.
    private void ReportNonIgnorable()
    {
        if (_report is not null)
        {
            _ = _report.Repairs.Report(DiagnosticDescriptors.NonIgnorableUnknownContent, _reader.PartName ?? string.Empty);
            return;
        }

        if (!_nonIgnorableReported)
        {
            _nonIgnorableReported = true;
            _reader.Report(DiagnosticDescriptors.NonIgnorableUnknownContent, deduplicationKey: DiagnosticDescriptors.NonIgnorableUnknownContent.Code.Value);
        }
    }

    // A namespace whose content PowerSharp understands: none (an attribute without a prefix), the XML, namespace-declaration and MCE namespaces, and
    // the understood set of the part's markup-compatibility reader.
    private bool IsUnderstood(string namespaceUri)
    {
        return namespaceUri.Length == 0
            || string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal)
            || _reader.Mce.Options.Understood.IsUnderstood(namespaceUri);
    }

    // Whether the raw XML of an element, read where scope applies, has an element or attribute in a namespace that is neither understood nor
    // ignorable (FR-PPTX-107). The raw XML is unprocessed, so this applies markup compatibility as the reader does: mc:Ignorable and
    // mc:ProcessContent in it extend those in scope; content of an ignorable, not understood element is skipped unless mc:ProcessContent names
    // the element; an mc:AlternateContent block is skipped, because its branches are selected by what is understood (section 6.3); and so is an
    // extension list, whose extensions consumers skip by their URI. The prefixes of markup-compatibility values that the text does not declare
    // resolve with the declarations the payload needs from outside.
    private bool HasNonIgnorableUnknown(PreservedPayload payload, MceScope scope)
    {
        var ignorable = new HashSet<string>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> token in scope.Ignorable)
        {
            _ = ignorable.Add(token.Value);
        }

        var processContent = new HashSet<(string NamespaceUri, string LocalName)>();
        foreach (KeyValuePair<string, string> token in scope.ProcessContent)
        {
            _ = processContent.Add((token.Value, LocalPart(token.Key)));
        }

        // What each open element added to the two sets, removed again at its end.
        var added = new List<Added?>();
        using var reader = XmlReader.Create(new StringReader(payload.Text!), s_rawSettings, CreateParserContext(payload));
        _ = reader.Read();
        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                Remove(added, ignorable, processContent);
            }
            else if (reader.NodeType == XmlNodeType.Element)
            {
                bool empty = reader.IsEmptyElement;
                Added? own = AddScope(reader, ignorable, processContent);
                string namespaceUri = reader.NamespaceURI;
                bool understood = IsUnderstood(namespaceUri);
                bool skip = (string.Equals(namespaceUri, MceUri, StringComparison.Ordinal) && string.Equals(reader.LocalName, AlternateContentName, StringComparison.Ordinal))
                    || (understood && string.Equals(reader.LocalName, ExtensionListName, StringComparison.Ordinal))
                    || (!understood && ignorable.Contains(namespaceUri)
                        && !processContent.Contains((namespaceUri, reader.LocalName)) && !processContent.Contains((namespaceUri, Wildcard)));
                if (skip)
                {
                    added.Add(own);
                    Remove(added, ignorable, processContent);
                    reader.Skip();
                    continue;
                }

                if (!understood && !ignorable.Contains(namespaceUri))
                {
                    return true;
                }

                if (reader.MoveToFirstAttribute())
                {
                    do
                    {
                        string attributeNamespace = reader.NamespaceURI;
                        if (!IsUnderstood(attributeNamespace) && !ignorable.Contains(attributeNamespace))
                        {
                            return true;
                        }
                    }
                    while (reader.MoveToNextAttribute());
                    _ = reader.MoveToElement();
                }

                added.Add(own);
                if (empty)
                {
                    Remove(added, ignorable, processContent);
                }
            }

            _ = reader.Read();
        }

        return false;
    }

    // A parser context in which the declarations of the payload's Namespaces are in scope (those of the reserved prefixes are never listed there).
    private static XmlParserContext CreateParserContext(PreservedPayload payload)
    {
        var names = new NameTable();
        var manager = new XmlNamespaceManager(names);
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length != 0)
            {
                manager.AddNamespace(declaration.Prefix, declaration.NamespaceUri);
            }
        }

        return new XmlParserContext(names, manager, null, XmlSpace.None);
    }

    // Adds the namespaces of the mc:Ignorable and the names of the mc:ProcessContent of the element the reader is on to the sets, resolved with the
    // declarations in scope; returns what was new, or null.
    private static Added? AddScope(XmlReader reader, HashSet<string> ignorable, HashSet<(string NamespaceUri, string LocalName)> processContent)
    {
        List<string>? newIgnorable = null;
        List<(string, string)>? newProcessContent = null;
        if (reader.GetAttribute(IgnorableName, MceUri) is { } ignorableValue)
        {
            foreach (string prefix in ignorableValue.Split(s_whiteSpace, StringSplitOptions.RemoveEmptyEntries))
            {
                if (reader.LookupNamespace(prefix) is { Length: > 0 } namespaceUri && ignorable.Add(namespaceUri))
                {
                    (newIgnorable ??= []).Add(namespaceUri);
                }
            }
        }

        if (reader.GetAttribute(ProcessContentName, MceUri) is { } processValue)
        {
            foreach (string name in processValue.Split(s_whiteSpace, StringSplitOptions.RemoveEmptyEntries))
            {
                int colon = name.IndexOf(':', StringComparison.Ordinal);
                string? namespaceUri = reader.LookupNamespace(colon < 0 ? string.Empty : name[..colon]);
                if (namespaceUri is { Length: > 0 } && processContent.Add((namespaceUri, LocalPart(name))))
                {
                    (newProcessContent ??= []).Add((namespaceUri, LocalPart(name)));
                }
            }
        }

        return newIgnorable is null && newProcessContent is null ? null : new Added(newIgnorable, newProcessContent);
    }

    // Takes away what the innermost open element added.
    private static void Remove(List<Added?> added, HashSet<string> ignorable, HashSet<(string NamespaceUri, string LocalName)> processContent)
    {
        if (added.Count == 0)
        {
            return;
        }

        Added? own = added[^1];
        added.RemoveAt(added.Count - 1);
        if (own is null)
        {
            return;
        }

        foreach (string namespaceUri in own.Ignorable ?? [])
        {
            _ = ignorable.Remove(namespaceUri);
        }

        foreach ((string, string) name in own.ProcessContent ?? [])
        {
            _ = processContent.Remove(name);
        }
    }

    private static string LocalPart(string qualifiedName)
    {
        int colon = qualifiedName.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? qualifiedName : qualifiedName[(colon + 1)..];
    }

    /// <summary>
    /// Tells whether <see cref="Enter"/> and <see cref="RecordUnknownAttributes"/> would keep nothing of the element the reader is on, attributes that the processed view hides included,
    /// so that the reader of an element without children can leave both out.
    /// </summary>
    /// <param name="isKnown">Tells, from the namespace URI (empty for none) and the local name, whether the mapper reads the attribute.</param>
    /// <returns><see langword="true"/> when there is nothing to keep.</returns>
    /// <remarks>The reader ends on the element.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="isKnown"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on an element or one of its attributes.</exception>
    /// <exception cref="InvalidOperationException">The recorder is complete.</exception>
    public bool HasNothingToKeep(Func<string, string, bool> isKnown)
    {
        ArgumentNullException.ThrowIfNull(isKnown);
        CheckOnElement(_reader);
        if (_pending.Count > 0 || _reader.Mce.GetPreservationScope().MustUnderstand.Count > 0)
        {
            return false;
        }

        bool isKept = false;
        while (!isKept && _reader.MoveToNextAttribute())
        {
            string namespaceUri = _reader.NamespaceURI;
            isKept = !string.Equals(namespaceUri, XmlnsUri, StringComparison.Ordinal) && !isKnown(namespaceUri, _reader.LocalName);
        }

        _ = _reader.MoveToElement();
        return !isKept;
    }

    // Gives the held attributes to the current target, in the order they arrived.
    private void FlushPending()
    {
        if (_pending.Count == 0)
        {
            return;
        }

        PreservedPlacement? placement = _pendingPath.Length > Current.Level
            ? new PreservedPlacement { Path = _pendingPath[(Current.Level - 1)..], ChildIndex = 0, Siblings = s_noSiblings }
            : null;
        foreach (PendingAttribute attribute in _pending)
        {
            _ = _adapter.AddAttribute(attribute.NamespaceUri, attribute.LocalName, attribute.Prefix, attribute.Value, attribute.Scope, placement);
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

    // What one element of raw XML added to the ignorable namespaces and the mc:ProcessContent names in scope.
    private sealed record Added(List<string>? Ignorable, List<(string NamespaceUri, string LocalName)>? ProcessContent);

    // An attribute in an ignored namespace that waits for the node of its element, with the markup-compatibility scope of the element.
    private readonly record struct PendingAttribute(string NamespaceUri, string LocalName, string Prefix, string Value, MceScope Scope);

    // A target with the positions of the children of its container that the recorder took, which do not count as known children.
    private sealed class Frame
    {
        private readonly List<int> _recorded = [];
        private Func<int, int>? _map;
        private int _containerDepth = -1;

        public Frame()
        {
            MapDelivery = MapIndex;
        }

        public ModelNode Target { get; private set; } = null!;

        // The level of the element that the frame was entered for in the path of the reader, 1 for the root.
        public int Level { get; private set; }

        // The map that the adapter applies to the child index of what markup compatibility leaves out.
        public Func<int, int> MapDelivery { get; }

        public void Start(ModelNode target, Func<int, int>? map, int level)
        {
            Target = target;
            Level = level;
            _map = map;
            _recorded.Clear();
            _containerDepth = -1;
        }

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
