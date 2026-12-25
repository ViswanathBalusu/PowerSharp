// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.InkML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Objects;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Pptx.Objects;

/// <summary>Opens the bytes of the part that a content part targets.</summary>
/// <param name="target">The target, as the relationship of the content part resolved it.</param>
/// <returns>The stream, which the mapping disposes, or <see langword="null"/> when the package has no such part.</returns>
internal delegate Stream? InkPartOpener(PartReference target);

/// <summary>What the InkML part of a recorded trace says about when it was drawn (spec 15 FR-MED-189): the references that slide recordings and ink replay rely on.</summary>
/// <param name="TraceId">The <c>xml:id</c> of the trace, or <see langword="null"/>.</param>
/// <param name="GroupId">The <c>xml:id</c> of the innermost trace group that holds the trace, or <see langword="null"/> when it has none or the group has no ID.</param>
/// <param name="TimeOffsetMilliseconds"><c>timeOffset</c> of the trace as written, in milliseconds, or <see langword="null"/>.</param>
/// <param name="DurationMilliseconds"><c>duration</c> of the trace as written, in milliseconds, or <see langword="null"/>.</param>
/// <param name="ContextRef"><c>contextRef</c> of the trace as written (<c>#ctx0</c>), or <see langword="null"/>: the context carries the timestamp that the time channel is relative to.</param>
internal sealed record InkRecordedTrace(string? TraceId, string? GroupId, double? TimeOffsetMilliseconds, double? DurationMilliseconds, string? ContextRef);

/// <summary>
/// What the read of one ink content part kept besides the model (spec 15 FR-MED-186, FR-MED-189, SR-MED-074): the annotations and Office metadata of the InkML part, the timing
/// references of its traces, and the element form of the content part. The model has no slot for it; the writer of the ink (T15.12.06) gives it back.
/// </summary>
internal sealed class InkPartPreservation
{
    /// <summary>Gets the annotations, Office elements and attributes of the InkML part, with where they stood.</summary>
    public InkPartMetadata Metadata { get; internal set; } = InkPartMetadata.Empty;

    /// <summary>
    /// Gets the timing references of the drawn traces in document order, parallel to <see cref="InkShape.Traces"/> of an ink shape; empty for ink actions, which have no traces.
    /// </summary>
    public IReadOnlyList<InkRecordedTrace> Timing { get; internal set; } = [];

    /// <summary>Gets a value indicating whether at least one trace carries <c>timeOffset</c> or <c>duration</c>: the ink is a recording.</summary>
    public bool IsRecorded { get; internal set; }

    /// <summary>Gets a value indicating whether the content part was written <c>p14:contentPart</c> (the Office form); otherwise it was <c>p:contentPart</c>.</summary>
    public bool IsOfficeElement { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the content part had no <c>p14:nvContentPartPr</c>. The form of ECMA-376 is the <c>r:id</c> alone, and its schema allows no child, so the writer adds the container only
    /// when it has something to say.
    /// </summary>
    public bool LacksProperties { get; internal set; }

    /// <summary>Gets the prefix the element was written with, or <see langword="null"/> for the writer's choice.</summary>
    public string? ElementPrefix { get; internal set; }

    /// <summary>
    /// Gets the part that a clone was made from, or <see langword="null"/> for a shape that was read. The clone is written with it as long as the save writes no ink part of its own for it.
    /// </summary>
    public PartReference? SharedTarget { get; private init; }

    /// <summary>Gets the entry for a clone.</summary>
    /// <param name="target">The part of the original.</param>
    /// <returns>The entry.</returns>
    internal InkPartPreservation ForClone(PartReference target)
    {
        return new InkPartPreservation
        {
            Metadata = Metadata,
            Timing = Timing,
            IsRecorded = IsRecorded,
            IsOfficeElement = IsOfficeElement,
            LacksProperties = LacksProperties,
            ElementPrefix = ElementPrefix,
            SharedTarget = SharedTarget ?? target,
        };
    }
}

/// <summary>
/// Maps <c>p:contentPart</c> and <c>p14:contentPart</c> whose relationship leads to an InkML part (<c>application/inkml+xml</c>) to <see cref="InkShape"/> or <see cref="InkActionsShape"/>, and writes
/// them back (spec 15 section 4.12 and 5.5, FR-MED-180, FR-MED-186, FR-MED-189, SR-MED-070, SR-MED-071, SR-MED-074; T15.12.07). It is the factory of <see cref="ShapeTreeSeams.ContentPartFactory"/> and
/// the writer of ink for <see cref="ShapeTreeWriteSeams.Element"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Which class.</b> The part is read once with <see cref="InkMLReader"/> (the safe XML reader, the limits of the operation and of chapter 15 section 8). Without a drawn trace the content part is an
/// <see cref="InkActionsShape"/>, whose <see cref="InkActionsShape.Content"/> is the root element of the part as the safe reader gives it back; with traces it is an <see cref="InkShape"/> whose traces carry
/// the <c>xml:id</c>, <c>timeOffset</c> (as <see cref="InkTrace.Start"/>) and <c>duration</c> of the file (FR-MED-189) and whose points and brushes come from the decoder and the brush mapper.
/// </para>
/// <para>
/// <b>Points and brushes.</b> The points of a trace are decoded by <see cref="TraceDataDecoder.DecodeAll"/> (T15.12.03; one <see cref="InkTraceDataBudget"/> for the whole part, so the limits
/// <c>MaxInkPointsPerTrace</c> and <c>MaxInkPoints</c> hold across traces) and converted by <see cref="InkCoordinateMapper"/> (T15.12.04) to EMU in content-part local coordinates; the brushes come
/// from <see cref="BrushPropertyMapper"/> (T15.12.05). The local coordinates are not scaled to the frame when read, so that moving or resizing the frame never rewrites the traces (invariant 6 of
/// section 3.3); <see cref="TryGetFrameMapping"/> gives the scale and translation of section 6.11 step 2 that map the points onto the frame. A trace that is malformed keeps the points
/// before its fault (the first such trace of the part is reported with PS1509); a trace without any point is left out of the model, and out of <see cref="InkPartPreservation.Timing"/> with it, while
/// the part keeps it.
/// </para>
/// <para>
/// <b>What stays a verbatim content part.</b> The mapping declines, and the dispatcher keeps the element as an <see cref="UnknownContentPart"/> with its fallback and its part, in these cases: the
/// relationship does not lead to an InkML part; the part is missing, not well-formed InkML or over a limit of the reader or the decoder (PS1509, once, FR-MED-188); no trace of the part has a point
/// (PS1509).
/// </para>
/// <para>
/// <b>Children.</b> <c>p14:nvContentPartPr</c> is read by <see cref="NonVisualPropertiesReader"/> (the shape ID that a recording's <c>p:inkTgt</c> names is its <c>cNvPr@id</c>, FR-MED-189) and
/// <c>p14:xfrm</c> by the reader registered for the content part's <c>xfrm</c>; a child without a reader, a child in the PresentationML namespace instead of the Office one, and every other child
/// are kept verbatim.
/// </para>
/// <para>
/// <b>Preservation.</b> An InkML part is a part of the package and is written back as read while nothing changed: an ink shape holds its bytes (<see cref="InkPartSource"/>), and <see cref="InkMLWriter"/>
/// returns them, with edits spliced in. What the model does not hold of it is collected by <see cref="InkPartMetadata"/>:
/// annotations and <c>annotationXML</c> (the <c>emma</c> and <c>msink</c> markup of Office), elements of other namespaces, attributes of other namespaces and the declarations of the root, each with its
/// place (FR-MED-186). The mc:AlternateContent block of the shape is bound through <see cref="ShapeReadServices.Enter"/> as for every shape, so that the fallback picture stays with the shape: an
/// unchanged block is written from its record, and a changed one keeps its old fallback (SR-SHP-071, SR-SHP-072; no fallback generator is registered for ink, because no rendering service exists yet,
/// SR-MED-074). New ink gets a block of its own that requires <c>p14</c>, with an empty fallback. Unknown children of the element (<c>p14:extLst</c> and the like) and attributes (<c>p14:bwMode</c>) are kept at their anchors.
/// </para>
/// <para>
/// <b>Use.</b> <see cref="Register"/> sets the content-part factory of the seams; a mapping serves one part, on one thread. The relationship resolver also serves the dispatcher's own fallback, so that a content
/// part that is declined still becomes an <see cref="UnknownContentPart"/>.
/// </para>
/// </remarks>
internal sealed class InkContentPartMapping
{
    /// <summary>The content type of an InkML part.</summary>
    internal const string InkMlContentType = "application/inkml+xml";

    private const string P = PptxNames.PresentationMl;
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string MceUri = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string BwMode = "bwMode";
    private const string NvContentPartPr = "nvContentPartPr";
    private const string Xfrm = "xfrm";

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    private static readonly PptxAttributeOrder s_elementAttributes = new(BwMode, "r:id");

    // The Office form of the children comes first. A file that wrote them in the PresentationML namespace has them kept verbatim; they are recognized, so that the writer does not add a second one.
    private static readonly (string, string)[] s_slots = [(P14, NvContentPartPr), (P14, Xfrm), (P, NvContentPartPr), (P, Xfrm)];

    // bwMode of the element and the r:id that the target holds are known; every other attribute is kept.
    private static readonly Func<string, string, bool> s_isKnownAttribute =
        static (namespaceUri, name) => (namespaceUri.Length == 0 && string.Equals(name, BwMode, StringComparison.Ordinal))
            || (string.Equals(namespaceUri, PptxNames.Relationships, StringComparison.Ordinal) && string.Equals(name, "id", StringComparison.Ordinal));

    private readonly NonVisualPropertiesReader _nonVisual;
    private readonly ContentPartResolver _resolver;
    private readonly InkPartOpener _opener;
    private readonly Dictionary<Shape, InkPartPreservation> _preservation = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, string> _written = new(ReferenceEqualityComparer.Instance);
    private ShapeTreeSeams? _seams;
    private bool _isCanonical;

    /// <summary>Initializes the mapping for the content parts of one part.</summary>
    /// <param name="nonVisual">The reader of the non-visual properties of the part's shapes; the same one is registered with the shape-tree seams.</param>
    /// <param name="resolver">Resolves the <c>r:id</c> of a content part to the part it targets (what the dispatcher uses for <see cref="ShapeTreeSeams.ContentPartResolver"/>).</param>
    /// <param name="opener">Opens the bytes of a target part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public InkContentPartMapping(NonVisualPropertiesReader nonVisual, ContentPartResolver resolver, InkPartOpener opener)
    {
        ArgumentNullException.ThrowIfNull(nonVisual);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(opener);
        _nonVisual = nonVisual;
        _resolver = resolver;
        _opener = opener;
    }

    /// <summary>Gets or sets the limits of the trace data decoder, or <see langword="null"/> for <see cref="InkTraceDataLimits.Default"/>.</summary>
    internal InkTraceDataLimits? DataLimits { get; set; }

    /// <summary>Gets or sets the limits of the InkML reader, or <see langword="null"/> for <see cref="InkMLLimits.Default"/>.</summary>
    internal InkMLLimits? Limits { get; set; }

    /// <summary>Sets the content-part factory of the seams to this mapping and, when there is none, the resolver.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A content-part factory is registered already.</exception>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (seams.ContentPartFactory is not null)
        {
            throw new InvalidOperationException("A reader for p:contentPart is registered already.");
        }

        _seams = seams;
        seams.ContentPartFactory = Read;
        seams.ContentPartResolver ??= _resolver;
    }

    /// <summary>Registers this mapping as the writer of ink shapes: the element writer of the seams answers for <see cref="InkShape"/> and <see cref="InkActionsShape"/>.</summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <param name="isCanonical">Whether the output is hashed, so that ink is written alone, without a block around it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">An element writer is registered already.</exception>
    public void RegisterWriter(ShapeTreeWriteSeams seams, bool isCanonical = false)
    {
        ArgumentNullException.ThrowIfNull(seams);
        if (seams.Element is not null)
        {
            throw new InvalidOperationException("A writer for whole shape elements is registered already.");
        }

        _isCanonical = isCanonical;
        seams.Element = TryWrite;
    }

    /// <summary>Gets the namespaces that the mapping reads.</summary>
    public static ImmutableArray<string> Namespaces { get; } = [P14];

    /// <summary>Sets the relationship of the part that this save writes for an ink shape.</summary>
    /// <param name="ink">The ink.</param>
    /// <param name="relationshipId">The relationship in the part that is written.</param>
    internal void SetWrittenPart(InkShape ink, string relationshipId)
    {
        _written[ink] = relationshipId;
    }

    /// <summary>Gets what the read of an ink content part kept besides its values.</summary>
    /// <param name="shape">The ink shape or ink-actions shape.</param>
    /// <param name="preservation">The parts, or <see langword="null"/> when the shape was not read by this mapping.</param>
    /// <returns><see langword="true"/> when the shape was read by this mapping.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="shape"/> is <see langword="null"/>.</exception>
    public bool TryGetPreservation(Shape shape, [NotNullWhen(true)] out InkPartPreservation? preservation)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return _preservation.TryGetValue(shape, out preservation);
    }

    /// <summary>Gets the relationship that leads to the InkML part of a shape, or that of the shape it was cloned from.</summary>
    /// <param name="part">The ink.</param>
    /// <returns>The identifier in the part that the shape was read from.</returns>
    internal string GetRelationshipId(ContentPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return (_preservation.GetValueOrDefault(part)?.SharedTarget ?? part.Target).RelationshipId;
    }

    /// <summary>Gets the part that a clone shows as long as neither it nor another shape of that part is edited.</summary>
    /// <param name="ink">The clone.</param>
    /// <returns>The name of the part, or <see langword="null"/> for ink that was not made from ink of a file.</returns>
    internal string? GetSharedPartName(InkShape ink)
    {
        return _preservation.GetValueOrDefault(ink)?.SharedTarget?.PartName;
    }

    /// <summary>Copies what was kept for an ink shape to another one, in this mapping or in that of another write.</summary>
    /// <param name="from">The shape that was read.</param>
    /// <param name="to">The same shape, or its clone; nothing changes when <paramref name="from"/> has no entry.</param>
    /// <param name="target">The mapping that gets the entry.</param>
    internal void CopyPreservation(Shape from, Shape to, InkContentPartMapping target)
    {
        if (_preservation.TryGetValue(from, out InkPartPreservation? kept))
        {
            target._preservation[to] = ReferenceEquals(from, to) || from is not InkShape ink ? kept : kept.ForClone(ink.Target);
        }
    }

    /// <summary>Reads the <c>p:contentPart</c> or <c>p14:contentPart</c> that the reader is on.</summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when it is empty.</param>
    /// <returns>The shape, or <see langword="null"/>, before anything of the element was read, when the element is not an ink content part this mapping can model (see the remarks of the class).</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public Shape? Read(ShapeReadServices services, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of p:contentPart.", nameof(reader));
        }

        string? relationshipId = reader.GetAttribute("id", PptxNames.Relationships);
        if (relationshipId is null
            || _resolver(relationshipId) is not { } target
            || !string.Equals(target.ContentType, InkMlContentType, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        OperationScope scope = services.Context.Scope;
        byte[]? content = Load(target, scope);
        if (content is null)
        {
            return null;
        }

        InkDocument? document;
        InkPartMetadata metadata;
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            document = InkMLReader.Read(stream, scope, target.PartName, Limits);
            if (document is null)
            {
                return null;
            }

            metadata = InkPartMetadata.Collect(content, scope, target.PartName);
        }
        catch (ResourceLimitExceededException)
        {
            ReportInvalid(scope, target);
            return null;
        }

        ContentPart? part = CreateShape(document, target, content, scope, out IReadOnlyList<InkTraceElement> drawn);
        if (part is null)
        {
            return null;
        }

        var preservation = new InkPartPreservation
        {
            Metadata = metadata,
            IsOfficeElement = string.Equals(OoxmlNamespaces.ToTransitional(reader.NamespaceURI), P14, StringComparison.Ordinal),
            ElementPrefix = reader.Prefix.Length == 0 ? null : reader.Prefix,
        };
        FillTiming(document, drawn, preservation);
        preservation.LacksProperties = !ReadElement(services, reader, part);
        _preservation[part] = preservation;
        return part;
    }

    private ContentPart? CreateShape(InkDocument document, PartReference target, byte[] content, OperationScope scope, out IReadOnlyList<InkTraceElement> drawn)
    {
        drawn = [];
        if (document.Traces.Count == 0)
        {
            PreservedPayload? payload = CreateActionsContent(content, scope, target);
            return payload is null ? null : new InkActionsShape(target, payload);
        }

        // One budget for the whole part is inside DecodeAll; a part over a limit is reported there, once, and not decoded.
        IReadOnlyList<InkTraceData>? decoded = TraceDataDecoder.DecodeAll(document, scope, target.PartName, DataLimits);
        if (decoded is null)
        {
            return null;
        }

        bool reported = false;
        foreach (InkTraceData data in decoded)
        {
            reported |= data.Status == InkTraceDataStatus.Malformed;
        }

        IReadOnlyList<InkMappedTrace> mapped = InkCoordinateMapper.MapAll(decoded, document);
        var brushes = new List<InkBrush>(document.Brushes.Count);
        var mappedBrushes = new Dictionary<InkBrushDefinition, InkBrush>(ReferenceEqualityComparer.Instance);
        foreach (InkBrushDefinition definition in document.Brushes)
        {
            brushes.Add(MapBrush(mappedBrushes, definition));
        }

        var traces = new List<InkTrace>(document.Traces.Count);
        var kept = new List<InkTraceElement>(document.Traces.Count);
        for (int i = 0; i < document.Traces.Count; i++)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            InkTraceElement element = document.Traces[i];
            IReadOnlyList<InkPoint> points = mapped[i].Points;
            if (points.Count == 0)
            {
                continue;
            }

            try
            {
                traces.Add(new InkTrace(element.Id, MapBrush(mappedBrushes, element.Brush), points, ToTime(element.TimeOffset), ToDuration(element.Duration)));
                kept.Add(element);
            }
            catch (ArgumentException)
            {
                // The mapper hands over valid points only; a trace that still is not valid ink is left out like an empty one.
                continue;
            }
        }

        if (traces.Count == 0)
        {
            if (!reported)
            {
                ReportInvalid(scope, target);
            }

            return null;
        }

        // The elements of the traces that are in the model, not all of the part: a trace without points has no model trace, and the writer leaves it alone.
        drawn = kept;
        var ink = new InkShape(target, traces, brushes);
        ink.SetSource(new InkPartSource(content, document, kept));
        return ink;
    }

    private static InkBrush MapBrush(Dictionary<InkBrushDefinition, InkBrush> mapped, InkBrushDefinition definition)
    {
        if (!mapped.TryGetValue(definition, out InkBrush? brush))
        {
            brush = BrushPropertyMapper.Map(definition).Brush;
            mapped[definition] = brush;
        }

        return brush;
    }

    /// <summary>
    /// Gets the scale and translation that map the points of an ink shape onto its frame (spec 15 section 6.11 step 2, with the rule of <see cref="InkFrameMapping"/>): that of the shape&apos;s
    /// transform, which follows the points when the ink is edited (<see cref="Shape.DeclaredTransform"/>). The traces themselves stay in local coordinates.
    /// </summary>
    /// <param name="ink">The ink shape.</param>
    /// <param name="mapping">The mapping from local coordinates to the top left corner of the frame, in EMU.</param>
    /// <returns><see langword="false"/> when the shape has no point or no transform with an extent; <paramref name="mapping"/> is then the identity.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ink"/> is <see langword="null"/>.</exception>
    internal static bool TryGetFrameMapping(InkShape ink, out InkFrameMapping mapping)
    {
        ArgumentNullException.ThrowIfNull(ink);
        mapping = new InkFrameMapping(0, 0, 1, 1, 0, 0);
        if (ink.DeclaredTransform?.Extent is not { } extent || ink.GetFrameMapping(extent) is not { } found)
        {
            return false;
        }

        mapping = found;
        return true;
    }

    // The root element of the part as the safe reader gives it back: the content of an ink-actions shape.
    private static PreservedPayload? CreateActionsContent(byte[] content, OperationScope scope, PartReference target)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, target.PartName);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return null;
            }

            string prefix = reader.Prefix;
            string localName = reader.LocalName;
            string namespaceUri = reader.NamespaceURI;
            string text = reader.ReadOuterXml();
            return PreservedPayload.CreateXml(
                PreservedFormat.Ooxml,
                PreservedKind.Element,
                PreservedAnchor.BeforeChild(0),
                namespaceUri,
                localName,
                text,
                prefix.Length == 0 ? null : prefix);
        }
        catch (XmlException)
        {
            ReportInvalid(scope, target);
            return null;
        }
    }

    // The part is copied once, bounded by the limit of an XML part, so that the InkML reader and the metadata collector read the same bytes.
    private byte[]? Load(PartReference target, OperationScope scope)
    {
        try
        {
            using Stream? stream = _opener(target);
            if (stream is null)
            {
                ReportInvalid(scope, target);
                return null;
            }

            long limit = scope.Limits.MaxXmlPartBytes;
            using var buffer = new MemoryStream(stream.CanSeek && stream.Length <= limit ? (int)Math.Min(stream.Length, int.MaxValue) : 0);
            byte[] chunk = new byte[8192];
            int read;
            while ((read = stream.Read(chunk, 0, chunk.Length)) > 0)
            {
                if (buffer.Length + read > limit)
                {
                    scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, limit, buffer.Length + read, new DiagnosticLocation(PartName: target.PartName));
                }

                buffer.Write(chunk, 0, read);
                scope.Cancellation.ThrowIfCancellationRequested();
            }

            return buffer.ToArray();
        }
        catch (ResourceLimitExceededException)
        {
            ReportInvalid(scope, target);
            return null;
        }
    }

    private static void ReportInvalid(OperationScope scope, PartReference target)
    {
        scope.Diagnostics.Report(DiagnosticDescriptors.InkMLInvalidOrOverLimits, new DiagnosticLocation(PartName: target.PartName));
    }

    // The timing references of the drawn traces, with the group that holds each.
    private static void FillTiming(InkDocument document, IReadOnlyList<InkTraceElement> drawn, InkPartPreservation preservation)
    {
        var groups = new Dictionary<InkTraceElement, string?>(ReferenceEqualityComparer.Instance);
        FindGroups(document.Nodes, null, groups);
        var timing = new List<InkRecordedTrace>(drawn.Count);
        bool recorded = false;
        foreach (InkTraceElement trace in drawn)
        {
            recorded |= trace.TimeOffset is not null || trace.Duration is not null;
            _ = groups.TryGetValue(trace, out string? groupId);
            timing.Add(new InkRecordedTrace(trace.Id, groupId, trace.TimeOffset, trace.Duration, trace.ContextRef));
        }

        preservation.Timing = timing;
        preservation.IsRecorded = recorded;
    }

    private static void FindGroups(IReadOnlyList<InkNode> nodes, string? groupId, Dictionary<InkTraceElement, string?> groups)
    {
        foreach (InkNode node in nodes)
        {
            switch (node)
            {
                case InkTraceElement trace:
                    groups[trace] = groupId;
                    break;
                case InkTraceGroup group:
                    FindGroups(group.Items, group.Id ?? groupId, groups);
                    break;
                default:
                    break;
            }
        }
    }

    // timeOffset in milliseconds; a value that does not fit a time span is absent.
    private static TimeSpan? ToTime(double? milliseconds)
    {
        if (milliseconds is not { } value || !double.IsFinite(value))
        {
            return null;
        }

        double ticks = Math.Round(value * TimeSpan.TicksPerMillisecond, MidpointRounding.AwayFromZero);
        return ticks is > -9.2e18 and < 9.2e18 ? TimeSpan.FromTicks((long)ticks) : null;
    }

    // A trace has no negative duration (InkTrace); a negative value in the file is absent.
    private static TimeSpan? ToDuration(double? milliseconds)
    {
        return ToTime(milliseconds) is { } time && time >= TimeSpan.Zero ? time : null;
    }

    // The attributes and children of the element, with the model holding the non-visual container and the transform. Gives whether the element had the container.
    private bool ReadElement(ShapeReadServices services, PptxPartReader reader, ContentPart part)
    {
        var tracker = new ShapeChildTracker();
        using (services.Enter(part, tracker))
        {
            if (reader.GetAttribute(BwMode) is { } token)
            {
                part.SetBlackWhiteModeFromToken(token);
            }

            _ = services.Recorder.RecordUnknownAttributes(s_isKnownAttribute);
            var walk = new Walk(this, services, part, tracker);
            _ = s_noRows.ReadChildren(services.Context, reader, PartKind.Unknown, part, walk.OnChild);
            return walk.HasProperties;
        }
    }

    // ---- write ----

    /// <summary>
    /// Writes the element of an ink shape or ink-actions shape where the writer is: <c>p:contentPart</c> (or the element form the file had) with <c>bwMode</c> and <c>r:id</c>, the non-visual container, the
    /// transform and what the read kept (SR-MED-070). Any other shape is left to the shape-tree writer.
    /// </summary>
    /// <param name="services">The services of the write.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape was an ink shape and was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool TryWrite(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not (InkShape or InkActionsShape))
        {
            return false;
        }

        bool isNew = !_isCanonical && shape.AlternateContent is null && !_preservation.ContainsKey(shape);
        if (!isNew)
        {
            WriteElement(services, (ContentPart)shape);
            return true;
        }

        // SR-MED-074: no rendering service can draw the fallback, so the branch for readers without p14 is empty; it holds no invented picture.
        XmlWriter xml = services.Writer.Writer;
        xml.WriteStartElement("mc", "AlternateContent", MceUri);
        xml.WriteStartElement("mc", "Choice", MceUri);
        xml.WriteAttributeString("xmlns", "p14", XNamespace.Xmlns.NamespaceName, P14);
        xml.WriteAttributeString("Requires", "p14");
        WriteElement(services, (ContentPart)shape);
        xml.WriteEndElement();
        xml.WriteStartElement("mc", "Fallback", MceUri);
        xml.WriteEndElement();
        xml.WriteEndElement();
        return true;
    }

    private void WriteElement(ShapeWriteServices services, ContentPart shape)
    {
        ContentPart part = shape;
        _ = _preservation.TryGetValue(shape, out InkPartPreservation? kept);
        PptxXmlWriter writer = services.Writer;
        List<PreservedPayload> own = ShapeTreeWriter.GetOwnPayloads(services, shape);
        if (kept is { IsOfficeElement: true })
        {
            writer.StartElement(kept.ElementPrefix ?? "p14", PptxNames.ContentPart, s_elementAttributes);
        }
        else
        {
            writer.StartElement(kept?.ElementPrefix ?? "p", PptxNames.ContentPart, s_elementAttributes);
        }

        if (shape.BlackWhiteModeToken is { } token)
        {
            writer.WriteAttribute(BwMode, token);
        }

        writer.WriteAttribute("r:id", _written.TryGetValue(shape, out string? written) ? written : services.MapRelationship((kept?.SharedTarget ?? part.Target).RelationshipId));
        services.WriteAttributes(own);
        var children = new PreservedChildWriter(services, own, s_slots);
        if (!children.Contains(0) && !children.Contains(2) && (kept is not { LacksProperties: true } || HasProperties(shape)))
        {
            children.Before(0, counting: true);
            NonVisualPropertiesWriter.Write(services, ShapeElementKind.ContentPart, shape);
            children.After(counting: true);
        }

        if (!children.Contains(1) && !children.Contains(3))
        {
            children.Before(1, counting: true);
            WriteTransform(services, shape);
            children.After(counting: true);
        }

        children.Finish();
        writer.EndElement();
    }

    // Whether the container of the non-visual properties is needed. On a page with a timing an effect may name the ID of the shape, which only the container holds.
    private static bool HasProperties(Shape shape)
    {
        return shape.Name.Length > 0 || shape.AltText is not null || shape.AltTextTitle is not null || shape.IsHidden || shape.IsDecorative || shape.ClickAction is not null || shape.HoverAction is not null
            || shape.Locks != ShapeLockFlags.None || shape.CreationId is not null || shape.Placeholder is not null || shape.IsPhoto || shape.IsUserDrawn || shape.CustomData.Parts.Count > 0 || shape.CustomData.Tags.Count > 0
            || shape.FindAncestor<SlideBase>() is Slide { Timing: not null } or SlideLayout { Timing: not null } or SlideMaster { Timing: not null };
    }

    // p14:xfrm of ink: the declared transform, which followed the strokes when they were edited. Of ink actions: a registered writer of the content part, or the declared transform. A shape without a
    // transform has none.
    private static void WriteTransform(ShapeWriteServices services, Shape shape)
    {
        if (shape is not InkShape
            && services.Seams.TryGetChild(ShapeElementKind.ContentPart, Xfrm, out ShapeChildWriter? registered)
            && registered(services, shape))
        {
            return;
        }

        if (shape.DeclaredTransform is { } transform)
        {
            TransformWriter.Write(services, "p14", Xfrm, shape, transform);
        }
    }

    // The children of the element.
    private sealed class Walk
    {
        private readonly InkContentPartMapping _owner;
        private readonly ShapeReadServices _services;
        private readonly ContentPart _part;
        private readonly ShapeChildTracker _tracker;
        private bool _nonVisualSeen;
        private bool _transformSeen;

        public Walk(InkContentPartMapping owner, ShapeReadServices services, ContentPart part, ShapeChildTracker tracker)
        {
            _owner = owner;
            _services = services;
            _part = part;
            _tracker = tracker;
        }

        /// <summary>Gets a value indicating whether the element had a container of the non-visual properties, in either namespace.</summary>
        public bool HasProperties { get; private set; }

        public void OnChild(in PptxUnhandledChild child, PptxPartReader reader)
        {
            bool known = false;
            bool handled = false;
            HasProperties |= string.Equals(child.LocalName, NvContentPartPr, StringComparison.Ordinal);
            if (string.Equals(child.Namespace, P14, StringComparison.Ordinal))
            {
                if (string.Equals(child.LocalName, NvContentPartPr, StringComparison.Ordinal) && !_nonVisualSeen)
                {
                    _nonVisualSeen = true;
                    known = _owner._nonVisual.Read(ShapeElementKind.ContentPart, _services, reader, _part);
                    handled = known;
                }
                else if (string.Equals(child.LocalName, Xfrm, StringComparison.Ordinal) && !_transformSeen)
                {
                    _transformSeen = true;
                    if (_owner._seams is { } seams && seams.TryGetChild(ShapeElementKind.ContentPart, Xfrm, out ShapeChildReader? read) && read(_services, reader, _part))
                    {
                        known = true;
                        handled = true;
                    }
                }
            }

            if (!handled)
            {
                _services.Unhandled(in child, reader);
            }

            _tracker.Add(known);
        }
    }
}
