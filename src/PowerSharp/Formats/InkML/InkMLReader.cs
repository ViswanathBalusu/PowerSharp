// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.InkML;

/// <summary>
/// The limits that <see cref="InkMLReader"/> applies on top of those of the operation (spec 15 section 8). A part over a limit is not read: the
/// reader reports PS1509 and the caller keeps the part and renders the fallback picture.
/// </summary>
internal sealed record InkMLLimits
{
    /// <summary>The default of <see cref="MaxTraces"/> (spec 15 section 8, <c>MaxInkTraces</c>).</summary>
    internal const int DefaultMaxTraces = global::PowerSharp.Media.MediaLimits.MaxInkTraces;

    /// <summary>The default of <see cref="MaxNodes"/>.</summary>
    internal const int DefaultMaxNodes = 1_000_000;

    /// <summary>The default of <see cref="MaxChannelsPerTraceFormat"/>.</summary>
    internal const int DefaultMaxChannelsPerTraceFormat = 256;

    /// <summary>The default of <see cref="MaxMappingValues"/>.</summary>
    internal const int DefaultMaxMappingValues = 1_000_000;

    /// <summary>Gets the default limits.</summary>
    internal static InkMLLimits Default { get; } = new();

    /// <summary>Gets the most <c>trace</c> elements of a part (default 100,000, <c>MaxInkTraces</c>).</summary>
    internal int MaxTraces { get; init; } = DefaultMaxTraces;

    /// <summary>
    /// Gets the most elements of a part that the reader makes a node of: definitions, traces, groups, annotations, brush properties and unknown elements
    /// (default 1,000,000; a team limit, since chapter 15 gives none for definitions).
    /// </summary>
    internal int MaxNodes { get; init; } = DefaultMaxNodes;

    /// <summary>Gets the most channels of one trace format (default 256; a team limit).</summary>
    internal int MaxChannelsPerTraceFormat { get; init; } = DefaultMaxChannelsPerTraceFormat;

    /// <summary>Gets the most numbers of all <c>table</c> and <c>affine</c> elements of a part together (default 1,000,000; a team limit).</summary>
    internal int MaxMappingValues { get; init; } = DefaultMaxMappingValues;
}

/// <summary>
/// Reads the definitions of an InkML part (W3C InkML Recommendation; spec 15 FR-MED-181, SR-MED-071): contexts, canvases, canvas transforms, trace
/// formats with their channels, channel properties of ink sources, timestamps, brushes with their properties, traces, trace groups, trace views and
/// annotations, in document order, and resolves what refers to what.
/// </summary>
/// <remarks>
/// <para>
/// <b>Reading.</b> The part is read as a stream of nodes with the safe XML reader (<see cref="SafeXml"/>): no document type declaration, no resolver, the
/// XML limits of the operation. The reader is lenient about values. An attribute value that is not a number is read as absent, and one that is not a
/// member of its enumeration is read as the default of the attribute. A <c>table</c> or <c>affine</c> element with rows of different lengths or with
/// entries that are not numbers is read as absent. An element that the content model of its parent does not allow, an element of another namespace and
/// an unknown element of the InkML namespace become an <see cref="InkUnknownElement"/> in document order, kept as written (SR-MED-071). Attributes
/// that the reader does not know are not kept; the part itself is preserved as a whole (FR-MED-180), and the writer rebuilds only what it edits.
/// </para>
/// <para>
/// <b>Point data is not decoded.</b> A <c>trace</c> keeps its text. Decoding the values, the differences and the missing values belongs to the trace data
/// decoder (FR-MED-182), and the limits <c>MaxInkPointsPerTrace</c> and <c>MaxInkPoints</c> of chapter 15 apply there.
/// </para>
/// <para>
/// <b>Contexts.</b> The context of a trace is, in order of precedence, the one its <c>contextRef</c> names, the one of its enclosing group, and the
/// context current at that place. Elements of <c>definitions</c> see the default context as the current one. A top-level <c>context</c> becomes the
/// current context for what follows it; a top-level <c>brush</c>, <c>canvas</c>, <c>canvasTransform</c>, <c>traceFormat</c>, <c>inkSource</c> or
/// <c>timestamp</c> replaces that member of the current context (Office writes a context and a brush at the top level). Within a context a child element
/// has precedence over the specific reference attribute, which has precedence over <c>contextRef</c>, which has precedence over the current context
/// where the context was defined. A context that has no trace format of its own but has an ink source (a child or <c>inkSourceRef</c>) uses the
/// trace format of that ink source, as Microsoft 365 writes its files; chapter 15 and the Recommendation do not say it, and the choice is open question
/// 12 of chapter 15. References are written <c>#id</c>; the reserved <c>#DefaultContext</c>, <c>#DefaultCanvas</c>,
/// <c>#DefaultTraceFormat</c> and <c>#DefaultBrush</c> name the defaults. A reference may name an element that stands later in the part. A reference
/// that names nothing, names an element of another kind, is not of the form <c>#id</c>, or closes a cycle falls back to the next source and is counted
/// in <see cref="InkDocument.UnresolvedReferences"/>; the first of two elements with the same <c>xml:id</c> is the one a reference names.
/// </para>
/// <para>
/// <b>Failure.</b> A part that is not well-formed XML, whose root is not <c>ink</c> of the InkML namespace, or that is over a limit (the XML limits of
/// the operation, <see cref="InkMLLimits"/>) is not read: the reader reports PS1509 with the part name and, for malformed XML, the position, and returns
/// <see langword="null"/>. The part is preserved by the caller and its fallback picture is rendered (FR-MED-188).
/// </para>
/// </remarks>
internal sealed class InkMLReader
{
    /// <summary>The InkML namespace.</summary>
    internal const string Namespace = "http://www.w3.org/2003/InkML";

    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string MathMlNamespace = "http://www.w3.org/1998/Math/MathML";
    private const int MaxReferenceDepth = 64;

    private static readonly SafeXmlReaderOptions s_xmlOptions = SafeXmlReaderOptions.Default;

    private readonly XmlReader _reader;
    private readonly InkMLLimits _limits;
    private readonly Dictionary<string, InkNode> _byId = new(StringComparer.Ordinal);
    private readonly List<InkBrushDefinition> _brushes = [];
    private readonly List<InkContext> _contexts = [];
    private readonly List<InkCanvas> _canvases = [];
    private readonly List<InkTraceElement> _traces = [];
    private InkContext? _current;
    private int _nodeCount;
    private int _traceCount;
    private int _valueCount;
    private int _unresolved;
    private bool _failed;

    private InkMLReader(XmlReader reader, InkMLLimits limits)
    {
        _reader = reader;
        _limits = limits;
        _byId["DefaultContext"] = InkContext.Default;
        _byId["DefaultCanvas"] = InkCanvas.Default;
        _byId["DefaultTraceFormat"] = InkTraceFormat.Default;
        _byId["DefaultBrush"] = InkBrushDefinition.Default;
    }

    /// <summary>Reads the definitions and traces of an InkML part.</summary>
    /// <param name="input">The part's bytes. The method does not close the stream.</param>
    /// <param name="scope">The operation, which gives the XML limits, the diagnostics and the cancellation.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <param name="limits">The limits of the reader, or <see langword="null"/> for <see cref="InkMLLimits.Default"/>.</param>
    /// <returns>The document, or <see langword="null"/> when the part is not valid InkML or is over a limit; PS1509 was reported then.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static InkDocument? Read(Stream input, OperationScope scope, string? partName = null, InkMLLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(scope);
        XmlReader? reader = null;
        try
        {
            reader = SafeXml.CreateReader(input, s_xmlOptions, scope, partName);
            var session = new InkMLReader(reader, limits ?? InkMLLimits.Default);
            InkDocument? document = session.ReadDocument();
            if (document is null)
            {
                ReportInvalid(scope, partName, reader as IXmlLineInfo);
            }

            return document;
        }
        catch (XmlException exception)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.InkMLInvalidOrOverLimits,
                new DiagnosticLocation(PartName: partName, Line: exception.LineNumber, Column: exception.LinePosition));
            return null;
        }
        catch (ResourceLimitExceededException)
        {
            // The safe reader reported PS0511 for the limit; the part is preserved and the fallback picture is rendered.
            ReportInvalid(scope, partName, null);
            return null;
        }
        catch (CorruptDocumentException)
        {
            ReportInvalid(scope, partName, null);
            return null;
        }
        finally
        {
            reader?.Dispose();
        }
    }

    private static void ReportInvalid(OperationScope scope, string? partName, IXmlLineInfo? lineInfo)
    {
        DiagnosticLocation? location = partName is null && lineInfo is null
            ? null
            : new DiagnosticLocation(PartName: partName, Line: lineInfo?.LineNumber, Column: lineInfo?.LinePosition);
        scope.Diagnostics.Report(DiagnosticDescriptors.InkMLInvalidOrOverLimits, location);
    }

    // ---- document ---------------------------------------------------------------------------------------------------------------------

    private InkDocument? ReadDocument()
    {
        if (_reader.MoveToContent() != XmlNodeType.Element
            || !IsInkMl("ink"))
        {
            return null;
        }

        string? documentId = Attribute("documentID");
        var nodes = new List<InkNode>();
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            ReadNode(Scope.Ink, nodes);
        }

        if (_failed)
        {
            return null;
        }

        Resolve(nodes);
        return new InkDocument(documentId, nodes, _traces, _brushes, _contexts, _byId, _unresolved);
    }

    private enum Scope
    {
        Ink,
        Definitions,
        Group,
    }

    // Reads the element the reader is on into nodes; the reader ends after the element.
    private void ReadNode(Scope scope, List<InkNode> nodes)
    {
        if (!string.Equals(_reader.NamespaceURI, Namespace, StringComparison.Ordinal))
        {
            nodes.Add(ReadUnknown());
            return;
        }

        bool definitionsAllowed = scope != Scope.Group;
        switch (_reader.LocalName)
        {
            case "definitions" when scope == Scope.Ink:
                nodes.Add(ReadDefinitions());
                break;
            case "context" when definitionsAllowed:
                nodes.Add(TopLevel(scope, ReadContext()));
                break;
            case "brush" when definitionsAllowed:
                InkBrushDefinition brush = ReadBrush();
                nodes.Add(brush);
                SetCurrent(scope, new InkContext { Brush = brush });
                break;
            case "canvas" when definitionsAllowed:
                InkCanvas canvas = ReadCanvas();
                nodes.Add(canvas);
                SetCurrent(scope, new InkContext { Canvas = canvas });
                break;
            case "canvasTransform" when definitionsAllowed:
                InkCanvasTransform transform = ReadCanvasTransform();
                nodes.Add(transform);
                SetCurrent(scope, new InkContext { CanvasTransform = transform });
                break;
            case "traceFormat" when definitionsAllowed:
                InkTraceFormat format = ReadTraceFormat();
                nodes.Add(format);
                SetCurrent(scope, new InkContext { TraceFormat = format });
                break;
            case "inkSource" when definitionsAllowed:
                InkSource source = ReadInkSource();
                nodes.Add(source);
                SetCurrent(scope, new InkContext { InkSource = source });
                break;
            case "timestamp" when definitionsAllowed:
                InkTimestamp timestamp = ReadTimestamp();
                nodes.Add(timestamp);
                SetCurrent(scope, new InkContext { Timestamp = timestamp });
                break;
            case "mapping" when definitionsAllowed:
                nodes.Add(ReadMapping());
                break;
            case "trace":
                nodes.Add(ReadTrace(scope));
                break;
            case "traceGroup":
                nodes.Add(ReadTraceGroup(scope));
                break;
            case "traceView":
                nodes.Add(ReadTraceView());
                break;
            case "annotation":
                nodes.Add(ReadAnnotation(InkAnnotationKind.Text));
                break;
            case "annotationXML":
                nodes.Add(ReadAnnotation(InkAnnotationKind.Xml));
                break;
            default:
                nodes.Add(ReadUnknown());
                break;
        }
    }

    // A top-level context becomes the current context for the traces that follow; one in definitions does not.
    private InkContext TopLevel(Scope scope, InkContext context)
    {
        if (scope == Scope.Ink)
        {
            context.Fallback = _current;
            _current = context;
        }

        return context;
    }

    // A top-level brush, canvas and so on replaces that member of the current context: a context of its own that falls back on the current one.
    private void SetCurrent(Scope scope, InkContext replacement)
    {
        if (scope != Scope.Ink)
        {
            return;
        }

        replacement.Fallback = _current;
        _contexts.Add(replacement);
        _current = replacement;
    }

    private InkDefinitions ReadDefinitions()
    {
        Count();
        var items = new List<InkNode>();
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            ReadNode(Scope.Definitions, items);
        }

        return new InkDefinitions { Items = items };
    }

    // ---- contexts, canvases, formats --------------------------------------------------------------------------------------------------

    private InkContext ReadContext()
    {
        Count();
        string? id = Id();
        string? contextRef = Attribute("contextRef");
        string? canvasRef = Attribute("canvasRef");
        string? canvasTransformRef = Attribute("canvasTransformRef");
        string? traceFormatRef = Attribute("traceFormatRef");
        string? inkSourceRef = Attribute("inkSourceRef");
        string? brushRef = Attribute("brushRef");
        string? timestampRef = Attribute("timestampRef");
        InkCanvas? canvas = null;
        InkCanvasTransform? canvasTransform = null;
        InkTraceFormat? traceFormat = null;
        InkSource? inkSource = null;
        InkBrushDefinition? brush = null;
        InkTimestamp? timestamp = null;
        List<InkUnknownElement>? other = null;
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (!string.Equals(_reader.NamespaceURI, Namespace, StringComparison.Ordinal))
            {
                (other ??= []).Add(ReadUnknown());
                continue;
            }

            // A second element of a kind the context already has is kept as an unknown element.
            switch (_reader.LocalName)
            {
                case "canvas" when canvas is null:
                    canvas = ReadCanvas();
                    break;
                case "canvasTransform" when canvasTransform is null:
                    canvasTransform = ReadCanvasTransform();
                    break;
                case "traceFormat" when traceFormat is null:
                    traceFormat = ReadTraceFormat();
                    break;
                case "inkSource" when inkSource is null:
                    inkSource = ReadInkSource();
                    break;
                case "brush" when brush is null:
                    brush = ReadBrush();
                    break;
                case "timestamp" when timestamp is null:
                    timestamp = ReadTimestamp();
                    break;
                default:
                    (other ??= []).Add(ReadUnknown());
                    break;
            }
        }

        var context = new InkContext
        {
            Id = id,
            ContextRef = contextRef,
            CanvasRef = canvasRef,
            CanvasTransformRef = canvasTransformRef,
            TraceFormatRef = traceFormatRef,
            InkSourceRef = inkSourceRef,
            BrushRef = brushRef,
            TimestampRef = timestampRef,
            Canvas = canvas,
            CanvasTransform = canvasTransform,
            TraceFormat = traceFormat,
            InkSource = inkSource,
            Brush = brush,
            Timestamp = timestamp,
            Other = other ?? [],
        };
        Register(id, context);
        _contexts.Add(context);
        return context;
    }

    private InkCanvas ReadCanvas()
    {
        Count();
        string? id = Id();
        string? traceFormatRef = Attribute("traceFormatRef");
        InkTraceFormat? format = null;
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("traceFormat") && format is null)
            {
                format = ReadTraceFormat();
            }
            else
            {
                _reader.Skip();
            }
        }

        var canvas = new InkCanvas { Id = id, TraceFormatRef = traceFormatRef, TraceFormat = format };
        Register(id, canvas);
        _canvases.Add(canvas);
        return canvas;
    }

    private InkTraceFormat ReadTraceFormat()
    {
        Count();
        string? id = Id();
        var channels = new List<InkChannel>();
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("channel"))
            {
                AddChannel(channels, false);
            }
            else if (IsInkMl("intermittentChannels"))
            {
                int inner = BeginChildren();
                while (NextChild(inner))
                {
                    if (IsInkMl("channel"))
                    {
                        AddChannel(channels, true);
                    }
                    else
                    {
                        _reader.Skip();
                    }
                }
            }
            else
            {
                _reader.Skip();
            }
        }

        var format = new InkTraceFormat { Id = id, Channels = channels };
        Register(id, format);
        return format;
    }

    private void AddChannel(List<InkChannel> channels, bool intermittent)
    {
        Count();
        if (channels.Count >= _limits.MaxChannelsPerTraceFormat)
        {
            _failed = true;
            _reader.Skip();
            return;
        }

        string? id = Id();
        string name = Attribute("name") ?? string.Empty;
        InkChannelType type = Attribute("type") switch
        {
            "integer" => InkChannelType.Integer,
            "double" => InkChannelType.Double,
            "boolean" => InkChannelType.Boolean,
            _ => InkChannelType.Decimal,
        };
        string? defaultText = Attribute("default");
        double? defaultValue = type == InkChannelType.Boolean ? ParseBooleanNumber(defaultText) ?? ParseNumber(defaultText) : ParseNumber(defaultText);
        double? min = ParseNumber(Attribute("min"));
        double? max = ParseNumber(Attribute("max"));
        InkChannelOrientation orientation = string.Equals(Attribute("orientation"), "-ve", StringComparison.Ordinal) ? InkChannelOrientation.Negative : InkChannelOrientation.Positive;
        string? respectTo = Attribute("respectTo");
        string? units = Attribute("units");
        InkMapping? mapping = null;
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("mapping") && mapping is null)
            {
                mapping = ReadMapping();
            }
            else
            {
                _reader.Skip();
            }
        }

        channels.Add(new InkChannel(id, name, type, defaultValue, min, max, orientation, respectTo, units, intermittent, mapping));
    }

    private InkCanvasTransform ReadCanvasTransform()
    {
        Count();
        string? id = Id();
        bool invertible = ParseBoolean(Attribute("invertible"));
        var mappings = new List<InkMapping>(2);
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("mapping") && mappings.Count < 2)
            {
                mappings.Add(ReadMapping());
            }
            else
            {
                _reader.Skip();
            }
        }

        var transform = new InkCanvasTransform { Id = id, Invertible = invertible, Mappings = mappings };
        Register(id, transform);
        return transform;
    }

    private InkMapping ReadMapping()
    {
        Count();
        string? id = Id();
        InkMappingType type = Attribute("type") switch
        {
            "identity" => InkMappingType.Identity,
            "product" => InkMappingType.Product,
            "table" => InkMappingType.Table,
            "affine" => InkMappingType.Affine,
            "mathml" => InkMappingType.MathMl,
            _ => InkMappingType.Unknown,
        };
        string? mappingRef = Attribute("mappingRef");
        List<InkBind>? binds = null;
        List<InkMapping>? children = null;
        InkMatrix? table = null;
        InkMatrix? affine = null;
        string? mathMl = null;
        IReadOnlyList<PreservedNamespace> mathMlNamespaces = [];
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("bind"))
            {
                (binds ??= []).Add(new InkBind(Attribute("source"), Attribute("target"), ParseInteger(Attribute("column")), Attribute("variable")));
                _reader.Skip();
            }
            else if (IsInkMl("mapping"))
            {
                (children ??= []).Add(ReadMapping());
            }
            else if (IsInkMl("table") && table is null)
            {
                table = ReadMatrix(isTable: true);
            }
            else if (IsInkMl("affine") && affine is null)
            {
                affine = ReadMatrix(isTable: false);
            }
            else if (string.Equals(_reader.NamespaceURI, MathMlNamespace, StringComparison.Ordinal) && mathMl is null)
            {
                mathMlNamespaces = NamespacesInScope();
                mathMl = _reader.ReadOuterXml();
            }
            else
            {
                _reader.Skip();
            }
        }

        var mapping = new InkMapping
        {
            Id = id,
            Type = type,
            MappingRef = mappingRef,
            Binds = binds ?? [],
            Children = children ?? [],
            Table = table,
            Affine = affine,
            MathMl = mathMl,
            MathMlNamespaces = mathMlNamespaces,
        };
        Register(id, mapping);
        return mapping;
    }

    // Reads a table or an affine element: rows separated by commas, entries by white space. Malformed content gives null.
    private InkMatrix? ReadMatrix(bool isTable)
    {
        string? id = Id();
        bool relative = isTable && string.Equals(Attribute("apply"), "relative", StringComparison.Ordinal);
        string? interpolation = isTable ? Attribute("interpolation") : null;
        string text = ReadText();
        var rows = new List<IReadOnlyList<double>>();
        bool boolean = false;
        bool numeric = false;
        int width = -1;
        foreach (Range rowRange in SplitRows(text))
        {
            ReadOnlySpan<char> row = text.AsSpan(rowRange);
            var values = new List<double>();
            foreach (Range tokenRange in SplitTokens(row))
            {
                ReadOnlySpan<char> token = row[tokenRange];
                if (token is "T")
                {
                    boolean = true;
                    values.Add(1);
                }
                else if (token is "F")
                {
                    boolean = true;
                    values.Add(0);
                }
                else if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value))
                {
                    numeric = true;
                    values.Add(value);
                }
                else
                {
                    return null;
                }

                if (++_valueCount > _limits.MaxMappingValues)
                {
                    _failed = true;
                    return null;
                }
            }

            if (values.Count == 0)
            {
                continue;
            }

            if (width >= 0 && values.Count != width)
            {
                return null;
            }

            width = values.Count;
            rows.Add(values);
        }

        if (rows.Count == 0 || (boolean && numeric))
        {
            return null;
        }

        return new InkMatrix(id, rows, boolean, relative, interpolation);
    }

    private static List<Range> SplitRows(string text)
    {
        var ranges = new List<Range>();
        int start = 0;
        for (int i = 0; i <= text.Length; i++)
        {
            if (i == text.Length || text[i] == ',')
            {
                ranges.Add(start..i);
                start = i + 1;
            }
        }

        return ranges;
    }

    private static List<Range> SplitTokens(ReadOnlySpan<char> row)
    {
        var ranges = new List<Range>();
        int start = -1;
        for (int i = 0; i <= row.Length; i++)
        {
            bool space = i == row.Length || row[i] is ' ' or '\t' or '\r' or '\n';
            if (space)
            {
                if (start >= 0)
                {
                    ranges.Add(start..i);
                    start = -1;
                }
            }
            else if (start < 0)
            {
                start = i;
            }
        }

        return ranges;
    }

    private InkSource ReadInkSource()
    {
        Count();
        string? id = Id();
        string? manufacturer = Attribute("manufacturer");
        string? model = Attribute("model");
        string? serialNo = Attribute("serialNo");
        string? specificationRef = Attribute("specificationRef");
        string? description = Attribute("description");
        InkTraceFormat? format = null;
        var properties = new List<InkChannelProperty>();
        List<InkUnknownElement>? other = null;
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("traceFormat") && format is null)
            {
                format = ReadTraceFormat();
            }
            else if (IsInkMl("channelProperties"))
            {
                int inner = BeginChildren();
                while (NextChild(inner))
                {
                    if (IsInkMl("channelProperty"))
                    {
                        Count();
                        string value = Attribute("value") ?? string.Empty;
                        properties.Add(new InkChannelProperty(Attribute("channel") ?? string.Empty, Attribute("name") ?? string.Empty, value, ParseNumber(value), Attribute("units")));
                        _reader.Skip();
                    }
                    else
                    {
                        _reader.Skip();
                    }
                }
            }
            else
            {
                (other ??= []).Add(ReadUnknown());
            }
        }

        var source = new InkSource
        {
            Id = id,
            Manufacturer = manufacturer,
            Model = model,
            SerialNo = serialNo,
            SpecificationRef = specificationRef,
            Description = description,
            TraceFormat = format,
            ChannelProperties = properties,
            Other = other ?? [],
        };
        Register(id, source);
        return source;
    }

    private InkTimestamp ReadTimestamp()
    {
        Count();
        string? id = Id();
        var timestamp = new InkTimestamp
        {
            Id = id,
            Time = ParseNumber(Attribute("time")),
            TimeString = Attribute("timeString"),
            TimestampRef = Attribute("timestampRef"),
            TimeOffset = ParseNumber(Attribute("timeOffset")) ?? 0,
        };
        _reader.Skip();
        Register(id, timestamp);
        return timestamp;
    }

    // ---- brushes ----------------------------------------------------------------------------------------------------------------------

    private InkBrushDefinition ReadBrush()
    {
        Count();
        string? id = Id();
        string? brushRef = Attribute("brushRef");
        var properties = new List<InkBrushProperty>();
        var annotations = new List<InkAnnotation>();
        List<InkUnknownElement>? other = null;
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("brushProperty"))
            {
                properties.Add(ReadBrushProperty());
            }
            else if (IsInkMl("annotation"))
            {
                annotations.Add(ReadAnnotation(InkAnnotationKind.Text));
            }
            else if (IsInkMl("annotationXML"))
            {
                annotations.Add(ReadAnnotation(InkAnnotationKind.Xml));
            }
            else
            {
                (other ??= []).Add(ReadUnknown());
            }
        }

        var brush = new InkBrushDefinition { Id = id, BrushRef = brushRef, Properties = properties, Annotations = annotations, Other = other ?? [] };
        Register(id, brush);
        _brushes.Add(brush);
        return brush;
    }

    private InkBrushProperty ReadBrushProperty()
    {
        Count();
        string name = Attribute("name") ?? string.Empty;
        string value = Attribute("value") ?? string.Empty;
        string? units = Attribute("units");
        var annotations = new List<InkAnnotation>();
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            if (IsInkMl("annotation"))
            {
                annotations.Add(ReadAnnotation(InkAnnotationKind.Text));
            }
            else if (IsInkMl("annotationXML"))
            {
                annotations.Add(ReadAnnotation(InkAnnotationKind.Xml));
            }
            else
            {
                _reader.Skip();
            }
        }

        return new InkBrushProperty(name, value, ParseNumber(value), units, annotations);
    }

    // ---- traces -----------------------------------------------------------------------------------------------------------------------

    private InkTraceElement ReadTrace(Scope scope)
    {
        Count();
        if (++_traceCount > _limits.MaxTraces)
        {
            _failed = true;
        }

        string? id = Id();
        InkTraceType type = Attribute("type") switch
        {
            "penUp" => InkTraceType.PenUp,
            "indeterminate" => InkTraceType.Indeterminate,
            _ => InkTraceType.PenDown,
        };
        InkTraceContinuation continuation = Attribute("continuation") switch
        {
            "begin" => InkTraceContinuation.Begin,
            "middle" => InkTraceContinuation.Middle,
            "end" => InkTraceContinuation.End,
            _ => InkTraceContinuation.None,
        };
        string? priorRef = Attribute("priorRef");
        string? contextRef = Attribute("contextRef");
        string? brushRef = Attribute("brushRef");
        double? timeOffset = ParseNumber(Attribute("timeOffset"));
        double? duration = ParseNumber(Attribute("duration"));
        string data = ReadText();
        var trace = new InkTraceElement
        {
            Id = id,
            Type = type,
            Continuation = continuation,
            PriorRef = priorRef,
            ContextRef = contextRef,
            BrushRef = brushRef,
            TimeOffset = timeOffset,
            Duration = duration,
            Data = data,
            Inherited = scope == Scope.Ink ? _current : null,
        };
        Register(id, trace);
        return trace;
    }

    private InkTraceGroup ReadTraceGroup(Scope scope)
    {
        Count();
        string? id = Id();
        string? contextRef = Attribute("contextRef");
        string? brushRef = Attribute("brushRef");
        InkContext? inherited = scope == Scope.Ink ? _current : null;
        var items = new List<InkNode>();
        int depth = BeginChildren();
        while (NextChild(depth))
        {
            ReadNode(Scope.Group, items);
        }

        var group = new InkTraceGroup { Id = id, ContextRef = contextRef, BrushRef = brushRef, Items = items, Inherited = inherited };
        Register(id, group);
        return group;
    }

    private InkTraceView ReadTraceView()
    {
        Count();
        string? id = Id();
        var view = new InkTraceView { Id = id, TraceDataRef = Attribute("traceDataRef"), From = Attribute("from"), To = Attribute("to") };
        _reader.Skip();
        Register(id, view);
        return view;
    }

    private InkAnnotation ReadAnnotation(InkAnnotationKind kind)
    {
        Count();
        string? type = Attribute("type");
        string? encoding = Attribute("encoding");
        string? href = kind == InkAnnotationKind.Xml ? Attribute("href") : null;
        if (kind == InkAnnotationKind.Text)
        {
            return new InkAnnotation { Kind = kind, Type = type, Encoding = encoding, Content = ReadText() };
        }

        IReadOnlyList<PreservedNamespace> namespaces = NamespacesInScope();
        bool empty = _reader.IsEmptyElement;
        string inner = empty ? string.Empty : _reader.ReadInnerXml();
        if (empty)
        {
            _reader.Skip();
        }

        return new InkAnnotation { Kind = kind, Type = type, Encoding = encoding, Href = href, Content = inner, Namespaces = namespaces };
    }

    private InkUnknownElement ReadUnknown()
    {
        Count();
        string namespaceUri = _reader.NamespaceURI;
        string localName = _reader.LocalName;
        IReadOnlyList<PreservedNamespace> namespaces = NamespacesInScope();
        string xml = _reader.ReadOuterXml();
        return new InkUnknownElement(namespaceUri, localName, xml, namespaces);
    }

    // ---- resolution -------------------------------------------------------------------------------------------------------------------

    private void Resolve(List<InkNode> nodes)
    {
        foreach (InkCanvas canvas in _canvases)
        {
            canvas.EffectiveTraceFormat = canvas.TraceFormat ?? Find<InkTraceFormat>(canvas.TraceFormatRef) ?? InkTraceFormat.Default;
        }

        foreach (InkBrushDefinition brush in _brushes)
        {
            ResolveBrush(brush, 0);
        }

        foreach (InkContext context in _contexts)
        {
            ResolveContext(context, 0);
        }

        ResolveNodes(nodes, null, drawn: true);
    }

    private void ResolveBrush(InkBrushDefinition brush, int depth)
    {
        if (brush.ResolveState == 2)
        {
            return;
        }

        if (brush.ResolveState == 1 || depth > MaxReferenceDepth)
        {
            _unresolved++;
            return;
        }

        brush.ResolveState = 1;
        var effective = new List<InkBrushProperty>();
        if (brush.BrushRef is not null)
        {
            InkBrushDefinition? parent = Find<InkBrushDefinition>(brush.BrushRef);
            if (parent is not null)
            {
                ResolveBrush(parent, depth + 1);
                if (parent.ResolveState == 2)
                {
                    effective.AddRange(parent.EffectiveProperties);
                }
            }
        }

        foreach (InkBrushProperty property in brush.Properties)
        {
            int index = effective.FindIndex(existing => string.Equals(existing.Name, property.Name, StringComparison.Ordinal));
            if (index >= 0)
            {
                effective[index] = property;
            }
            else
            {
                effective.Add(property);
            }
        }

        brush.EffectiveProperties = effective;
        brush.ResolveState = 2;
    }

    private void ResolveContext(InkContext context, int depth)
    {
        if (context.ResolveState == 2)
        {
            return;
        }

        if (context.ResolveState == 1 || depth > MaxReferenceDepth)
        {
            _unresolved++;
            return;
        }

        context.ResolveState = 1;
        InkContext fallback = context.Fallback ?? InkContext.Default;
        ResolveContext(fallback, depth + 1);
        InkContext basis = fallback.ResolveState == 2 ? fallback : InkContext.Default;
        if (context.ContextRef is not null)
        {
            InkContext? named = Find<InkContext>(context.ContextRef);
            if (named is not null)
            {
                ResolveContext(named, depth + 1);
                if (named.ResolveState == 2)
                {
                    basis = named;
                }
            }
        }

        InkCanvas? canvas = context.Canvas ?? Find<InkCanvas>(context.CanvasRef);
        context.EffectiveCanvas = canvas ?? basis.EffectiveCanvas;
        context.EffectiveCanvasTransform = context.CanvasTransform ?? Find<InkCanvasTransform>(context.CanvasTransformRef) ?? basis.EffectiveCanvasTransform;
        InkSource? ownSource = context.InkSource ?? Find<InkSource>(context.InkSourceRef);
        context.EffectiveTraceFormat = context.TraceFormat ?? Find<InkTraceFormat>(context.TraceFormatRef) ?? ownSource?.TraceFormat ?? basis.EffectiveTraceFormat;
        context.EffectiveInkSource = ownSource ?? basis.EffectiveInkSource;
        InkBrushDefinition? brush = context.Brush ?? Find<InkBrushDefinition>(context.BrushRef);
        context.EffectiveBrush = brush ?? basis.EffectiveBrush;
        context.EffectiveTimestamp = context.Timestamp ?? Find<InkTimestamp>(context.TimestampRef) ?? basis.EffectiveTimestamp;
        context.ResolveState = 2;
    }

    // Resolves the traces and groups of a list. A trace outside definitions is drawn and joins the document's traces.
    private void ResolveNodes(IReadOnlyList<InkNode> nodes, InkTraceGroup? parent, bool drawn)
    {
        foreach (InkNode node in nodes)
        {
            switch (node)
            {
                case InkDefinitions definitions:
                    ResolveNodes(definitions.Items, null, drawn: false);
                    break;
                case InkTraceGroup group:
                    ResolveGroup(group, parent);
                    ResolveNodes(group.Items, group, drawn);
                    break;
                case InkTraceElement trace:
                    ResolveTrace(trace, parent);
                    if (drawn)
                    {
                        _traces.Add(trace);
                    }

                    break;
                default:
                    break;
            }
        }
    }

    private void ResolveGroup(InkTraceGroup group, InkTraceGroup? parent)
    {
        InkContext context = Find<InkContext>(group.ContextRef) ?? parent?.Context ?? ResolvedInherited(group.Inherited);
        group.Context = context;
        InkBrushDefinition? named = Find<InkBrushDefinition>(group.BrushRef);
        group.ExplicitBrush = named ?? parent?.ExplicitBrush;
        group.Brush = group.ExplicitBrush ?? context.EffectiveBrush;
    }

    private void ResolveTrace(InkTraceElement trace, InkTraceGroup? parent)
    {
        InkContext context = Find<InkContext>(trace.ContextRef) ?? parent?.Context ?? ResolvedInherited(trace.Inherited);
        trace.Context = context;
        trace.Brush = Find<InkBrushDefinition>(trace.BrushRef) ?? parent?.ExplicitBrush ?? context.EffectiveBrush;
    }

    private static InkContext ResolvedInherited(InkContext? inherited)
    {
        return inherited is { ResolveState: 2 } ? inherited : InkContext.Default;
    }

    // Finds the element a reference of the form #id names, of the kind T. A reference that names nothing of the kind is counted and gives null.
    private T? Find<T>(string? reference)
        where T : InkNode
    {
        if (reference is null)
        {
            return null;
        }

        if (reference.Length > 1 && reference[0] == '#' && _byId.TryGetValue(reference[1..], out InkNode? node) && node is T found)
        {
            return found;
        }

        _unresolved++;
        return null;
    }

    private void Register(string? id, InkNode node)
    {
        if (id is { Length: > 0 })
        {
            _ = _byId.TryAdd(id, node);
        }
    }

    // ---- reading helpers --------------------------------------------------------------------------------------------------------------

    private void Count()
    {
        if (++_nodeCount > _limits.MaxNodes)
        {
            _failed = true;
        }
    }

    private bool IsInkMl(string localName)
    {
        return string.Equals(_reader.LocalName, localName, StringComparison.Ordinal) && string.Equals(_reader.NamespaceURI, Namespace, StringComparison.Ordinal);
    }

    private string? Attribute(string name)
    {
        return _reader.GetAttribute(name);
    }

    private string? Id()
    {
        return _reader.GetAttribute("id", XmlNamespace);
    }

    // Enters the element the reader is on after its attributes were read. Returns the depth of the element, or -1 for an empty element, which is left behind.
    private int BeginChildren()
    {
        if (_reader.IsEmptyElement)
        {
            _ = _reader.Read();
            return -1;
        }

        int depth = _reader.Depth;
        _ = _reader.Read();
        return depth;
    }

    // Moves to the next child element and returns true; at the end of the parent consumes its end tag and returns false. The child must be consumed whole.
    private bool NextChild(int depth)
    {
        if (depth < 0 || _failed)
        {
            return false;
        }

        while (!_reader.EOF)
        {
            if (_reader.NodeType == XmlNodeType.EndElement && _reader.Depth == depth)
            {
                _ = _reader.Read();
                return false;
            }

            if (_reader.NodeType == XmlNodeType.Element)
            {
                return true;
            }

            _ = _reader.Read();
        }

        return false;
    }

    // The text of the element the reader is on (text, CDATA and white space of its direct content); child elements are skipped. Ends after the element.
    private string ReadText()
    {
        if (_reader.IsEmptyElement)
        {
            _ = _reader.Read();
            return string.Empty;
        }

        int depth = _reader.Depth;
        _ = _reader.Read();
        string? first = null;
        StringBuilder? builder = null;
        while (!_reader.EOF)
        {
            if (_reader.NodeType == XmlNodeType.EndElement && _reader.Depth == depth)
            {
                _ = _reader.Read();
                break;
            }

            switch (_reader.NodeType)
            {
                case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace:
                    if (first is null)
                    {
                        first = _reader.Value;
                    }
                    else
                    {
                        builder ??= new StringBuilder(first);
                        _ = builder.Append(_reader.Value);
                    }

                    _ = _reader.Read();
                    break;
                case XmlNodeType.Element:
                    _reader.Skip();
                    break;
                default:
                    _ = _reader.Read();
                    break;
            }
        }

        return builder?.ToString() ?? first ?? string.Empty;
    }

    private List<PreservedNamespace> NamespacesInScope()
    {
        if (_reader is not IXmlNamespaceResolver resolver)
        {
            return [];
        }

        IDictionary<string, string> scope = resolver.GetNamespacesInScope(XmlNamespaceScope.ExcludeXml);
        if (scope.Count == 0)
        {
            return [];
        }

        var list = new List<PreservedNamespace>(scope.Count);
        foreach (KeyValuePair<string, string> pair in scope)
        {
            list.Add(new PreservedNamespace(pair.Key, pair.Value));
        }

        list.Sort(static (a, b) => string.CompareOrdinal(a.Prefix, b.Prefix));
        return list;
    }

    private static double? ParseNumber(string? text)
    {
        return text is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
    }

    private static int? ParseInteger(string? text)
    {
        return text is not null && int.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private static double? ParseBooleanNumber(string? text)
    {
        return text?.Trim() switch
        {
            "T" => 1,
            "F" => 0,
            _ => null,
        };
    }

    private static bool ParseBoolean(string? text)
    {
        return text?.Trim() is "true" or "1";
    }
}
