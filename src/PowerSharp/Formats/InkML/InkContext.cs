// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.InkML;

/// <summary>The data type of a channel (W3C InkML section 3.2.2.2, the attribute <c>type</c>); <see cref="Decimal"/> is the default.</summary>
internal enum InkChannelType
{
    /// <summary>A decimal number.</summary>
    Decimal = 0,

    /// <summary>An integer.</summary>
    Integer = 1,

    /// <summary>A double-precision number.</summary>
    Double = 2,

    /// <summary>A boolean (<c>T</c> or <c>F</c> in the trace data).</summary>
    Boolean = 3,
}

/// <summary>The direction in which a channel's values grow (the attribute <c>orientation</c>, <c>+ve</c> by default).</summary>
internal enum InkChannelOrientation
{
    /// <summary><c>+ve</c>.</summary>
    Positive = 0,

    /// <summary><c>-ve</c>.</summary>
    Negative = 1,
}

/// <summary>The kind of a trace (the attribute <c>type</c>); <see cref="PenDown"/> is the default.</summary>
internal enum InkTraceType
{
    /// <summary>The pen touched the surface.</summary>
    PenDown = 0,

    /// <summary>The pen hovered.</summary>
    PenUp = 1,

    /// <summary>The state is not known.</summary>
    Indeterminate = 2,
}

/// <summary>Where a trace stands in a stroke that is cut into several traces (the attribute <c>continuation</c>).</summary>
internal enum InkTraceContinuation
{
    /// <summary>The attribute is absent: the trace is a whole stroke.</summary>
    None = 0,

    /// <summary>The trace begins a stroke.</summary>
    Begin = 1,

    /// <summary>The trace continues the trace of <see cref="InkTraceElement.PriorRef"/> and is continued.</summary>
    Middle = 2,

    /// <summary>The trace ends a stroke.</summary>
    End = 3,
}

/// <summary>The kind of a mapping (the attribute <c>type</c> of <c>mapping</c>); <see cref="Unknown"/> is the default.</summary>
internal enum InkMappingType
{
    /// <summary>The kind is not stated.</summary>
    Unknown = 0,

    /// <summary>The identity.</summary>
    Identity = 1,

    /// <summary>A product of the mappings it contains.</summary>
    Product = 2,

    /// <summary>A lookup table.</summary>
    Table = 3,

    /// <summary>An affine map <c>v = M u + b</c>.</summary>
    Affine = 4,

    /// <summary>A MathML formula.</summary>
    MathMl = 5,
}

/// <summary>Whether an annotation is text (<c>annotation</c>) or XML (<c>annotationXML</c>).</summary>
internal enum InkAnnotationKind
{
    /// <summary>An <c>annotation</c> element with text content.</summary>
    Text = 0,

    /// <summary>An <c>annotationXML</c> element with XML content or an <c>href</c>.</summary>
    Xml = 1,
}

/// <summary>
/// A child of an InkML element as the reader found it, in document order (spec 15 SR-MED-071). Every element of the InkML vocabulary that the reader
/// understands is a node, and so is everything it does not: <see cref="InkUnknownElement"/> keeps such an element as written.
/// </summary>
internal abstract class InkNode
{
}

/// <summary>
/// An element the reader does not model: an element of another namespace (the Office <c>msink</c> and <c>emma</c> elements, for example), an unknown
/// element of the InkML namespace, or a child the content model of its parent does not allow. Kept so that it can be written back (SR-MED-071,
/// FR-MED-186).
/// </summary>
internal sealed class InkUnknownElement : InkNode
{
    /// <summary>Initializes an unknown element.</summary>
    /// <param name="namespaceUri">The namespace of the element; empty for none.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="xml">The element as written, with its content.</param>
    /// <param name="namespaces">The namespace declarations in scope where the element stood, without <c>xml</c>; the element's own are in <paramref name="xml"/>.</param>
    public InkUnknownElement(string namespaceUri, string localName, string xml, IReadOnlyList<PreservedNamespace> namespaces)
    {
        NamespaceUri = namespaceUri;
        LocalName = localName;
        Xml = xml;
        Namespaces = namespaces;
    }

    /// <summary>Gets the namespace of the element; empty for none.</summary>
    public string NamespaceUri { get; }

    /// <summary>Gets the local name.</summary>
    public string LocalName { get; }

    /// <summary>Gets the element as written, with its content.</summary>
    public string Xml { get; }

    /// <summary>Gets the namespace declarations that were in scope where the element stood, <c>xml</c> excluded.</summary>
    public IReadOnlyList<PreservedNamespace> Namespaces { get; }
}

/// <summary>An <c>annotation</c> or <c>annotationXML</c> element (W3C InkML sections 6.4 and 6.5; SR-MED-071).</summary>
internal sealed class InkAnnotation : InkNode
{
    /// <summary>Gets whether the annotation is text or XML.</summary>
    public InkAnnotationKind Kind { get; init; }

    /// <summary>Gets the <c>type</c> attribute, or <see langword="null"/>.</summary>
    public string? Type { get; init; }

    /// <summary>Gets the <c>encoding</c> attribute, or <see langword="null"/>.</summary>
    public string? Encoding { get; init; }

    /// <summary>Gets the <c>href</c> attribute of an <c>annotationXML</c>, or <see langword="null"/>.</summary>
    public string? Href { get; init; }

    /// <summary>Gets the text of an <c>annotation</c>, or the inner XML of an <c>annotationXML</c> as written; empty for none.</summary>
    public string Content { get; init; } = string.Empty;

    /// <summary>Gets the namespace declarations in scope where an <c>annotationXML</c> stood, which its <see cref="Content"/> may use; <c>xml</c> excluded.</summary>
    public IReadOnlyList<PreservedNamespace> Namespaces { get; init; } = [];
}

/// <summary>
/// A channel of a trace format (W3C InkML section 3.2.2.2, <c>channel</c>): one value of each point of a trace, such as X, Y, F (force) or T (time).
/// </summary>
/// <param name="Id">The <c>xml:id</c>, or <see langword="null"/>.</param>
/// <param name="Name">The channel name, case sensitive.</param>
/// <param name="Type">The data type.</param>
/// <param name="Default">The value of an intermittent channel that a point does not report (<c>default</c>; a boolean reads as 1 for <c>T</c> and 0 for <c>F</c>), or <see langword="null"/>.</param>
/// <param name="Min">The smallest value (<c>min</c>), or <see langword="null"/>.</param>
/// <param name="Max">The largest value (<c>max</c>), or <see langword="null"/>.</param>
/// <param name="Orientation">The direction in which values grow.</param>
/// <param name="RespectTo">The <c>respectTo</c> reference (the timestamp of a time channel), or <see langword="null"/>.</param>
/// <param name="Units">The <c>units</c> attribute, or <see langword="null"/>.</param>
/// <param name="IsIntermittent"><see langword="true"/> for a channel of <c>intermittentChannels</c>, which a point may leave out.</param>
/// <param name="Mapping">The <c>mapping</c> child, or <see langword="null"/>.</param>
internal sealed record InkChannel(
    string? Id,
    string Name,
    InkChannelType Type,
    double? Default,
    double? Min,
    double? Max,
    InkChannelOrientation Orientation,
    string? RespectTo,
    string? Units,
    bool IsIntermittent,
    InkMapping? Mapping);

/// <summary>A <c>channelProperty</c> of an ink source (W3C InkML section 3.2.4.3, SR-MED-071): the resolution of a channel, for example.</summary>
/// <param name="Channel">The name of the channel the property describes.</param>
/// <param name="Name">The property name (<c>resolution</c>, <c>threshold</c> and so on).</param>
/// <param name="Value">The value as written.</param>
/// <param name="NumericValue">The value as a number, or <see langword="null"/> when it is not one.</param>
/// <param name="Units">The <c>units</c> attribute (<c>1/cm</c> for a resolution), or <see langword="null"/>.</param>
internal sealed record InkChannelProperty(string Channel, string Name, string Value, double? NumericValue, string? Units);

/// <summary>A <c>traceFormat</c> element (W3C InkML section 3.2.2): the channels of the points of a trace, in the order of their values.</summary>
internal sealed class InkTraceFormat : InkNode
{
    private static readonly IReadOnlyList<InkChannel> s_defaultChannels =
    [
        new InkChannel(null, "X", InkChannelType.Decimal, null, null, null, InkChannelOrientation.Positive, null, null, false, null),
        new InkChannel(null, "Y", InkChannelType.Decimal, null, null, null, InkChannelOrientation.Positive, null, null, false, null),
    ];

    /// <summary>Gets the default trace format, <c>#DefaultTraceFormat</c>: the decimal channels X and Y.</summary>
    public static InkTraceFormat Default { get; } = new() { Id = "DefaultTraceFormat", Channels = s_defaultChannels };

    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the channels in order: the regular ones, then the intermittent ones (<see cref="InkChannel.IsIntermittent"/>).</summary>
    public IReadOnlyList<InkChannel> Channels { get; init; } = [];

    /// <summary>Finds a channel by its name (case sensitive).</summary>
    /// <param name="name">The channel name.</param>
    /// <returns>The first channel of the name, or <see langword="null"/>.</returns>
    public InkChannel? FindChannel(string name)
    {
        foreach (InkChannel channel in Channels)
        {
            if (string.Equals(channel.Name, name, StringComparison.Ordinal))
            {
                return channel;
            }
        }

        return null;
    }
}

/// <summary>A <c>bind</c> element of a mapping (W3C InkML section 3.2.6.2): ties a channel, a column or a formula variable to the mapping.</summary>
/// <param name="Source">The <c>source</c> attribute, or <see langword="null"/>.</param>
/// <param name="Target">The <c>target</c> attribute, or <see langword="null"/>.</param>
/// <param name="Column">The <c>column</c> attribute, or <see langword="null"/>.</param>
/// <param name="Variable">The <c>variable</c> attribute, or <see langword="null"/>.</param>
internal sealed record InkBind(string? Source, string? Target, int? Column, string? Variable);

/// <summary>The rows of a <c>table</c> or an <c>affine</c> element: numbers, or booleans (<c>T</c> as 1, <c>F</c> as 0), all rows of the same length.</summary>
/// <param name="Id">The <c>xml:id</c>, or <see langword="null"/>.</param>
/// <param name="Rows">The rows. For an affine map, m rows of n + 1 numbers: the matrix and, in the last column, the vector.</param>
/// <param name="IsBoolean"><see langword="true"/> when the entries are booleans.</param>
/// <param name="IsRelative"><see langword="true"/> for a table with <c>apply="relative"</c>.</param>
/// <param name="Interpolation">The <c>interpolation</c> attribute of a table, or <see langword="null"/> (linear).</param>
internal sealed record InkMatrix(string? Id, IReadOnlyList<IReadOnlyList<double>> Rows, bool IsBoolean, bool IsRelative, string? Interpolation);

/// <summary>A <c>mapping</c> element (W3C InkML section 3.2.6): how values convert from one space to another.</summary>
internal sealed class InkMapping : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the kind of mapping.</summary>
    public InkMappingType Type { get; init; }

    /// <summary>Gets the <c>mappingRef</c> attribute, or <see langword="null"/>.</summary>
    public string? MappingRef { get; init; }

    /// <summary>Gets the <c>bind</c> children.</summary>
    public IReadOnlyList<InkBind> Binds { get; init; } = [];

    /// <summary>Gets the <c>table</c> child, or <see langword="null"/> when there is none or it is malformed.</summary>
    public InkMatrix? Table { get; init; }

    /// <summary>Gets the <c>affine</c> child, or <see langword="null"/> when there is none or it is malformed.</summary>
    public InkMatrix? Affine { get; init; }

    /// <summary>Gets the MathML element of a formula as written, or <see langword="null"/>.</summary>
    public string? MathMl { get; init; }

    /// <summary>Gets the namespace declarations in scope where <see cref="MathMl"/> stood.</summary>
    public IReadOnlyList<PreservedNamespace> MathMlNamespaces { get; init; } = [];

    /// <summary>Gets the <c>mapping</c> children of a product.</summary>
    public IReadOnlyList<InkMapping> Children { get; init; } = [];
}

/// <summary>A <c>canvas</c> element (W3C InkML section 3.2.1): the coordinate space the traces are drawn in.</summary>
internal sealed class InkCanvas : InkNode
{
    /// <summary>Gets the default canvas, <c>#DefaultCanvas</c>: decimal X and Y, unbounded, in <c>em</c>.</summary>
    public static InkCanvas Default { get; } = CreateDefault();

    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>traceFormatRef</c> attribute, or <see langword="null"/>.</summary>
    public string? TraceFormatRef { get; init; }

    /// <summary>Gets the <c>traceFormat</c> child, or <see langword="null"/>.</summary>
    public InkTraceFormat? TraceFormat { get; init; }

    /// <summary>Gets the trace format of the canvas: the child, else the one the reference names, else the default. Set when the document is resolved.</summary>
    public InkTraceFormat EffectiveTraceFormat { get; internal set; } = InkTraceFormat.Default;

    private static InkCanvas CreateDefault()
    {
        var format = new InkTraceFormat
        {
            Id = "DefaultCanvasTraceFormat",
            Channels =
            [
                new InkChannel(null, "X", InkChannelType.Decimal, null, null, null, InkChannelOrientation.Positive, null, "em", false, null),
                new InkChannel(null, "Y", InkChannelType.Decimal, null, null, null, InkChannelOrientation.Positive, null, "em", false, null),
            ],
        };
        return new InkCanvas { Id = "DefaultCanvas", TraceFormat = format, EffectiveTraceFormat = format };
    }
}

/// <summary>A <c>canvasTransform</c> element (W3C InkML section 3.2.3): converts the coordinates of the trace format to those of the canvas.</summary>
internal sealed class InkCanvasTransform : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>invertible</c> attribute (false by default).</summary>
    public bool Invertible { get; init; }

    /// <summary>Gets the mappings: the forward one, and when there are two, the inverse one.</summary>
    public IReadOnlyList<InkMapping> Mappings { get; init; } = [];

    /// <summary>Gets the forward mapping, or <see langword="null"/>.</summary>
    public InkMapping? Forward => Mappings.Count > 0 ? Mappings[0] : null;

    /// <summary>Gets the inverse mapping, or <see langword="null"/>.</summary>
    public InkMapping? Inverse => Mappings.Count > 1 ? Mappings[1] : null;
}

/// <summary>An <c>inkSource</c> element (W3C InkML section 3.2.4): the device, its trace format and the properties of its channels.</summary>
internal sealed class InkSource : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>manufacturer</c> attribute, or <see langword="null"/>.</summary>
    public string? Manufacturer { get; init; }

    /// <summary>Gets the <c>model</c> attribute, or <see langword="null"/>.</summary>
    public string? Model { get; init; }

    /// <summary>Gets the <c>serialNo</c> attribute, or <see langword="null"/>.</summary>
    public string? SerialNo { get; init; }

    /// <summary>Gets the <c>specificationRef</c> attribute, or <see langword="null"/>.</summary>
    public string? SpecificationRef { get; init; }

    /// <summary>Gets the <c>description</c> attribute, or <see langword="null"/>.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the trace format of the device, or <see langword="null"/>.</summary>
    public InkTraceFormat? TraceFormat { get; init; }

    /// <summary>Gets the channel properties in order.</summary>
    public IReadOnlyList<InkChannelProperty> ChannelProperties { get; init; } = [];

    /// <summary>Gets the other children (<c>sampleRate</c>, <c>latency</c>, <c>activeArea</c>, <c>sourceProperty</c> and unknown ones) as written.</summary>
    public IReadOnlyList<InkUnknownElement> Other { get; init; } = [];

    /// <summary>Finds a property of a channel.</summary>
    /// <param name="channel">The channel name.</param>
    /// <param name="name">The property name.</param>
    /// <returns>The first matching property, or <see langword="null"/>.</returns>
    public InkChannelProperty? FindChannelProperty(string channel, string name)
    {
        foreach (InkChannelProperty property in ChannelProperties)
        {
            if (string.Equals(property.Channel, channel, StringComparison.Ordinal) && string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property;
            }
        }

        return null;
    }
}

/// <summary>A <c>timestamp</c> element (W3C InkML section 3.2.5): a moment, the origin of the time channel of the traces that use it.</summary>
internal sealed class InkTimestamp : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>time</c> attribute (milliseconds since 1970-01-01 UTC), or <see langword="null"/>.</summary>
    public double? Time { get; init; }

    /// <summary>Gets the <c>timeString</c> attribute as written, or <see langword="null"/>.</summary>
    public string? TimeString { get; init; }

    /// <summary>Gets the <c>timestampRef</c> attribute, or <see langword="null"/>.</summary>
    public string? TimestampRef { get; init; }

    /// <summary>Gets the <c>timeOffset</c> attribute in milliseconds (0 by default).</summary>
    public double TimeOffset { get; init; }
}

/// <summary>A <c>brushProperty</c> of a brush (W3C InkML section 3.4.2): <c>width</c>, <c>color</c>, <c>transparency</c> and so on, or an Office effect.</summary>
/// <param name="Name">The property name, case sensitive.</param>
/// <param name="Value">The value as written.</param>
/// <param name="NumericValue">The value as a number, or <see langword="null"/> when it is not one.</param>
/// <param name="Units">The <c>units</c> attribute (<c>cm</c>, <c>%</c>), or <see langword="null"/>.</param>
/// <param name="Annotations">The annotations of the property.</param>
internal sealed record InkBrushProperty(string Name, string Value, double? NumericValue, string? Units, IReadOnlyList<InkAnnotation> Annotations);

/// <summary>A <c>brush</c> element (W3C InkML section 3.4): how traces are drawn. The mapping to <c>InkBrush</c> belongs to the brush mapper.</summary>
internal sealed class InkBrushDefinition : InkNode
{
    /// <summary>Gets the default brush, <c>#DefaultBrush</c>, which has no properties.</summary>
    public static InkBrushDefinition Default { get; } = new() { Id = "DefaultBrush", ResolveState = 2 };

    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>brushRef</c> attribute, the brush this one refines, or <see langword="null"/>.</summary>
    public string? BrushRef { get; init; }

    /// <summary>Gets the properties of this brush in order.</summary>
    public IReadOnlyList<InkBrushProperty> Properties { get; init; } = [];

    /// <summary>Gets the annotations of the brush.</summary>
    public IReadOnlyList<InkAnnotation> Annotations { get; init; } = [];

    /// <summary>Gets the other children of the brush as written.</summary>
    public IReadOnlyList<InkUnknownElement> Other { get; init; } = [];

    /// <summary>
    /// Gets the properties with those of the brush it refines: the referenced brush's first, in its order, and a property of the same name in this
    /// brush replaces it in place. Set when the document is resolved.
    /// </summary>
    public IReadOnlyList<InkBrushProperty> EffectiveProperties { get; internal set; } = [];

    /// <summary>Gets or sets the progress of resolution: 0 not started, 1 in progress, 2 done.</summary>
    internal int ResolveState { get; set; }

    /// <summary>Finds an effective property by name.</summary>
    /// <param name="name">The property name, case sensitive.</param>
    /// <returns>The property, or <see langword="null"/>.</returns>
    public InkBrushProperty? FindProperty(string name)
    {
        foreach (InkBrushProperty property in EffectiveProperties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property;
            }
        }

        return null;
    }
}

/// <summary>
/// A <c>context</c> element (W3C InkML section 3.3), or the context a top-level <c>brush</c>, <c>canvas</c> or similar element sets for the traces that
/// follow it. The members that are not <c>Effective</c> are what the element says; the <c>Effective</c> ones are what a trace that uses the context sees:
/// the element's own children, then its references, then the context it names with <c>contextRef</c>, then the current context where it was defined.
/// </summary>
internal sealed class InkContext : InkNode
{
    /// <summary>Gets the default context, <c>#DefaultContext</c>: the default canvas, no canvas transform, the default trace format, the default brush.</summary>
    public static InkContext Default { get; } = CreateDefault();

    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>contextRef</c> attribute, or <see langword="null"/>.</summary>
    public string? ContextRef { get; init; }

    /// <summary>Gets the <c>canvasRef</c> attribute, or <see langword="null"/>.</summary>
    public string? CanvasRef { get; init; }

    /// <summary>Gets the <c>canvasTransformRef</c> attribute, or <see langword="null"/>.</summary>
    public string? CanvasTransformRef { get; init; }

    /// <summary>Gets the <c>traceFormatRef</c> attribute, or <see langword="null"/>.</summary>
    public string? TraceFormatRef { get; init; }

    /// <summary>Gets the <c>inkSourceRef</c> attribute, or <see langword="null"/>.</summary>
    public string? InkSourceRef { get; init; }

    /// <summary>Gets the <c>brushRef</c> attribute, or <see langword="null"/>.</summary>
    public string? BrushRef { get; init; }

    /// <summary>Gets the <c>timestampRef</c> attribute, or <see langword="null"/>.</summary>
    public string? TimestampRef { get; init; }

    /// <summary>Gets the <c>canvas</c> child, or <see langword="null"/>.</summary>
    public InkCanvas? Canvas { get; init; }

    /// <summary>Gets the <c>canvasTransform</c> child, or <see langword="null"/>.</summary>
    public InkCanvasTransform? CanvasTransform { get; init; }

    /// <summary>Gets the <c>traceFormat</c> child, or <see langword="null"/>.</summary>
    public InkTraceFormat? TraceFormat { get; init; }

    /// <summary>Gets the <c>inkSource</c> child, or <see langword="null"/>.</summary>
    public InkSource? InkSource { get; init; }

    /// <summary>Gets the <c>brush</c> child, or <see langword="null"/>.</summary>
    public InkBrushDefinition? Brush { get; init; }

    /// <summary>Gets the <c>timestamp</c> child, or <see langword="null"/>.</summary>
    public InkTimestamp? Timestamp { get; init; }

    /// <summary>Gets the other children as written.</summary>
    public IReadOnlyList<InkUnknownElement> Other { get; init; } = [];

    /// <summary>Gets the effective canvas. Set when the document is resolved.</summary>
    public InkCanvas EffectiveCanvas { get; internal set; } = InkCanvas.Default;

    /// <summary>Gets the effective canvas transform, or <see langword="null"/> for the identity. Set when the document is resolved.</summary>
    public InkCanvasTransform? EffectiveCanvasTransform { get; internal set; }

    /// <summary>Gets the effective trace format. Set when the document is resolved.</summary>
    public InkTraceFormat EffectiveTraceFormat { get; internal set; } = InkTraceFormat.Default;

    /// <summary>Gets the effective ink source, or <see langword="null"/> for the default capture device. Set when the document is resolved.</summary>
    public InkSource? EffectiveInkSource { get; internal set; }

    /// <summary>Gets the effective brush. Set when the document is resolved.</summary>
    public InkBrushDefinition EffectiveBrush { get; internal set; } = InkBrushDefinition.Default;

    /// <summary>Gets the effective timestamp, or <see langword="null"/> for none. Set when the document is resolved.</summary>
    public InkTimestamp? EffectiveTimestamp { get; internal set; }

    /// <summary>Gets or sets the context that was current where this one was defined, or <see langword="null"/> for the default context.</summary>
    internal InkContext? Fallback { get; set; }

    /// <summary>Gets or sets the progress of resolution: 0 not started, 1 in progress, 2 done.</summary>
    internal int ResolveState { get; set; }

    private static InkContext CreateDefault()
    {
        return new InkContext { Id = "DefaultContext", ResolveState = 2 };
    }
}

/// <summary>A <c>definitions</c> element (W3C InkML section 3.1.2): declarations that take effect only where something refers to them.</summary>
internal sealed class InkDefinitions : InkNode
{
    /// <summary>Gets the content in document order.</summary>
    public IReadOnlyList<InkNode> Items { get; init; } = [];
}

/// <summary>
/// A <c>trace</c> element (W3C InkML section 3.1.4): one pen stroke. The point data is kept as the text it was written as; decoding it belongs to the
/// trace data decoder (FR-MED-182).
/// </summary>
internal sealed class InkTraceElement : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>type</c> attribute (<see cref="InkTraceType.PenDown"/> by default).</summary>
    public InkTraceType Type { get; init; }

    /// <summary>Gets the <c>continuation</c> attribute.</summary>
    public InkTraceContinuation Continuation { get; init; }

    /// <summary>Gets the <c>priorRef</c> attribute, or <see langword="null"/>.</summary>
    public string? PriorRef { get; init; }

    /// <summary>Gets the <c>contextRef</c> attribute, or <see langword="null"/>.</summary>
    public string? ContextRef { get; init; }

    /// <summary>Gets the <c>brushRef</c> attribute, or <see langword="null"/>.</summary>
    public string? BrushRef { get; init; }

    /// <summary>Gets the <c>timeOffset</c> attribute in milliseconds, or <see langword="null"/>.</summary>
    public double? TimeOffset { get; init; }

    /// <summary>Gets the <c>duration</c> attribute in milliseconds, or <see langword="null"/>.</summary>
    public double? Duration { get; init; }

    /// <summary>Gets the point data as written (text and CDATA of the element), or an empty string.</summary>
    public string Data { get; init; } = string.Empty;

    /// <summary>Gets the context of the trace: the one <see cref="ContextRef"/> names, else that of the enclosing group, else the current one. Set when the document is resolved.</summary>
    public InkContext Context { get; internal set; } = InkContext.Default;

    /// <summary>Gets the brush of the trace: the one <see cref="BrushRef"/> names, else that of the enclosing group, else that of the context. Set when the document is resolved.</summary>
    public InkBrushDefinition Brush { get; internal set; } = InkBrushDefinition.Default;

    /// <summary>Gets or sets the context that was current where the trace stood at the top level, or <see langword="null"/>.</summary>
    internal InkContext? Inherited { get; set; }
}

/// <summary>A <c>traceGroup</c> element (W3C InkML section 3.1.5): traces, groups and views that share a context and a brush, with annotations.</summary>
internal sealed class InkTraceGroup : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>contextRef</c> attribute, or <see langword="null"/>.</summary>
    public string? ContextRef { get; init; }

    /// <summary>Gets the <c>brushRef</c> attribute, or <see langword="null"/>.</summary>
    public string? BrushRef { get; init; }

    /// <summary>Gets the content in document order: traces, groups, views, annotations and unknown elements.</summary>
    public IReadOnlyList<InkNode> Items { get; internal set; } = [];

    /// <summary>Gets the context of the group: the one <see cref="ContextRef"/> names, else that of the enclosing group, else the current one. Set when the document is resolved.</summary>
    public InkContext Context { get; internal set; } = InkContext.Default;

    /// <summary>Gets the brush the group gives its traces: the one <see cref="BrushRef"/> names, else that of the enclosing group, else that of its context. Set when the document is resolved.</summary>
    public InkBrushDefinition Brush { get; internal set; } = InkBrushDefinition.Default;

    /// <summary>Gets or sets the brush that <see cref="BrushRef"/> or an enclosing group names, or <see langword="null"/> when none does.</summary>
    internal InkBrushDefinition? ExplicitBrush { get; set; }

    /// <summary>Gets or sets the context that was current where the group stood at the top level, or <see langword="null"/>.</summary>
    internal InkContext? Inherited { get; set; }
}

/// <summary>A <c>traceView</c> element (W3C InkML section 3.1.6): a range of the points of another trace or group.</summary>
internal sealed class InkTraceView : InkNode
{
    /// <summary>Gets the <c>xml:id</c>, or <see langword="null"/>.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the <c>traceDataRef</c> attribute, or <see langword="null"/>.</summary>
    public string? TraceDataRef { get; init; }

    /// <summary>Gets the <c>from</c> attribute as written, or <see langword="null"/>.</summary>
    public string? From { get; init; }

    /// <summary>Gets the <c>to</c> attribute as written, or <see langword="null"/>.</summary>
    public string? To { get; init; }
}

/// <summary>
/// The definitions and traces of one InkML part as <see cref="InkMLReader"/> read them (spec 15 FR-MED-181, SR-MED-071). References are resolved:
/// each trace knows its context and brush.
/// </summary>
internal sealed class InkDocument
{
    private readonly IReadOnlyDictionary<string, InkNode> _byId;

    /// <summary>Initializes a document.</summary>
    /// <param name="documentId">The <c>documentID</c> attribute of the root, or <see langword="null"/>.</param>
    /// <param name="nodes">The children of the root in document order.</param>
    /// <param name="traces">The traces that are drawn, in document order: those outside <c>definitions</c>, groups included.</param>
    /// <param name="brushes">Every brush of the document in document order, those inside contexts included.</param>
    /// <param name="contexts">Every context element in document order.</param>
    /// <param name="byId">The elements that have an <c>xml:id</c>.</param>
    /// <param name="unresolvedReferences">The number of references that name nothing, or that make a cycle; each one fell back to the default.</param>
    public InkDocument(
        string? documentId,
        IReadOnlyList<InkNode> nodes,
        IReadOnlyList<InkTraceElement> traces,
        IReadOnlyList<InkBrushDefinition> brushes,
        IReadOnlyList<InkContext> contexts,
        IReadOnlyDictionary<string, InkNode> byId,
        int unresolvedReferences)
    {
        DocumentId = documentId;
        Nodes = nodes;
        Traces = traces;
        Brushes = brushes;
        Contexts = contexts;
        _byId = byId;
        UnresolvedReferences = unresolvedReferences;
    }

    /// <summary>Gets the <c>documentID</c> attribute of the <c>ink</c> element, or <see langword="null"/>.</summary>
    public string? DocumentId { get; }

    /// <summary>Gets the children of the <c>ink</c> element in document order.</summary>
    public IReadOnlyList<InkNode> Nodes { get; }

    /// <summary>Gets the traces that are drawn, in document order. A trace inside <c>definitions</c> is not one of them; it can be reached with <see cref="Find{T}"/>.</summary>
    public IReadOnlyList<InkTraceElement> Traces { get; }

    /// <summary>Gets every brush of the document in document order.</summary>
    public IReadOnlyList<InkBrushDefinition> Brushes { get; }

    /// <summary>Gets every context element of the document in document order.</summary>
    public IReadOnlyList<InkContext> Contexts { get; }

    /// <summary>Gets the number of references that named nothing or made a cycle. Each fell back to the default, as the reader is lenient with references.</summary>
    public int UnresolvedReferences { get; }

    /// <summary>Finds an element by its <c>xml:id</c>.</summary>
    /// <typeparam name="T">The kind of element.</typeparam>
    /// <param name="id">The identifier, without a <c>#</c>.</param>
    /// <returns>The element, or <see langword="null"/> when there is none of that identifier and kind.</returns>
    public T? Find<T>(string id)
        where T : InkNode
    {
        return _byId.TryGetValue(id, out InkNode? node) ? node as T : null;
    }
}
