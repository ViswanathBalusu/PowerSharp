// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Xml;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Charts.Extensions;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// What the readers of the elements of a chart part share: the walk over the children of an element, the leaves with a <c>val</c> attribute, and the diagnostics. Whatever a reader does not take is kept on the node of the
/// element at its place (FR-CHM-410): a chart that is mapped in part loses nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Adding a mapper.</b> A child that has no reader yet is kept as a payload of its owner. To map it, add a case with its local name to the switch of its parent, and return <see langword="true"/>. The anchors
/// <see cref="PreservedAnchor.BeforeChild"/> of the payloads count the children that were read, whose names are <see cref="ChartElement.ReadChildren"/>.
/// </para>
/// <para>
/// <b>Blocks.</b> <c>mc:AlternateContent</c> is resolved below the walk: the children of the selected branch arrive as children of the element, and the block with all of its branches is a payload of the node (FR-CHM-413).
/// </para>
/// </remarks>
internal sealed class ChartReadContext
{
    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The children that an element can have more than once. A second one of the others is no valid content, and is kept.
    private static readonly HashSet<string> s_repeatable = new(StringComparer.Ordinal)
    {
        "pt", "lvl", "ser", "axId", "bandFmt", "secondPiePt", "valAx", "catAx", "dateAx", "serAx", "dPt", "trendline", "errBars", "legendEntry", "dLbl",
        "barChart", "bar3DChart", "lineChart", "line3DChart", "stockChart", "areaChart", "area3DChart", "pieChart", "pie3DChart", "doughnutChart", "ofPieChart", "radarChart", "scatterChart",
        "surfaceChart", "surface3DChart", "bubbleChart",
        "c15:dlblFTEntry", "data", "numDim", "strDim", "series", "axis", "dataPt", "dataLabel", "dataLabelHidden", "axisId",
    };

    private readonly List<ModelNode> _nodes = [];

    // Lists that no element fills any more, so that a cache does not grow one of its own.
    private readonly Stack<List<string>> _nameLists = [];
    private readonly ChartShapePropertiesReader _formats;
    private readonly ListStyleElementReader _listStyles;
    private long _pointsLeft;

    // The element that was read last has no value, so the model has nothing of it.
    private bool _hasNoValue;

    private int _seriesCount;

    /// <summary>Initializes the context of one part.</summary>
    /// <param name="context">The read context.</param>
    /// <param name="reader">The reader of the part.</param>
    /// <param name="parts">The part and its related parts.</param>
    /// <param name="images">The images of the part.</param>
    /// <param name="hyperlinks">The hyperlinks of the part.</param>
    /// <param name="absentBoolean">What a <c>CT_Boolean</c> without a value means (SR-CHM-130).</param>
    /// <param name="rootNamespace">The namespace of the part.</param>
    public ChartReadContext(PptxReadContext context, PptxPartReader reader, ChartPartSet parts, IBlipReadHost images, IHyperlinkReadHost hyperlinks, bool absentBoolean = true, string rootNamespace = ChartExNamespaces.C)
    {
        Context = context;
        Reader = reader;
        Parts = parts;
        Images = images;
        Hyperlinks = hyperlinks;
        AbsentBoolean = absentBoolean;
        RootNamespace = rootNamespace;
        Recorder = new PreservedXmlRecorder(reader, new KeptChartContent(), context.Scope);
        _formats = new ChartShapePropertiesReader(this);
        _listStyles = ListStyleMapper.CreateReader(hyperlinks, images);
        _pointsLeft = context.Scope.Limits.MaxChartDataPoints;
    }

    /// <summary>Reads a child element in the chart namespace.</summary>
    /// <param name="name">The local name, which for a child in the <c>c14</c> namespace starts with <c>c14:</c>.</param>
    /// <returns><see langword="false"/> when nothing read it, so that it is kept as it is.</returns>
    public delegate bool ChildReader(string name);

    public PptxReadContext Context { get; }

    public PptxPartReader Reader { get; }

    public ChartPartSet Parts { get; }

    public IBlipReadHost Images { get; }

    public IHyperlinkReadHost Hyperlinks { get; }

    public PreservedXmlRecorder Recorder { get; }

    /// <summary>Gets what a <c>CT_Boolean</c> without a value means.</summary>
    public bool AbsentBoolean { get; }

    /// <summary>Gets a value indicating whether the chart is over one of its limits (FR-CHM-900). What was read is incomplete then, so the caller keeps the part and drops the model.</summary>
    public bool IsLimitExceeded { get; private set; }

    /// <summary>Gets the namespace of the part, whose elements have names without a prefix here.</summary>
    public string RootNamespace { get; }

    /// <summary>Gets or sets the chart that is read.</summary>
    public Chart? Chart { get; set; }

    /// <summary>Gets or sets the kind of the chart group that is read, or <see langword="null"/> outside of one.</summary>
    public ChartGroupKind? GroupKind { get; set; }

    /// <summary>Gets the nodes that were read and hold preserved content.</summary>
    public ImmutableArray<ModelNode> PreservedHolders => [.. _nodes.FindAll(static node => node.HasPreserved)];

    /// <summary>Reads the element that the reader is on, with its children; what nobody reads stays on the node.</summary>
    /// <param name="node">The node of the element.</param>
    /// <param name="readChild">Reads a child element.</param>
    /// <param name="isKnownAttribute">Tells the attributes that were read, or <see langword="null"/> when there are none.</param>
    public void ReadElement(ChartElement node, ChildReader readChild, Func<string, string, bool>? isKnownAttribute = null)
    {
        _ = ReadElement(node, readChild, isKnownAttribute, isAlwaysKept: true);
    }

    // Tells whether the node has something to keep. Only then does it get the names of its children, which a cache has thousands of.
    private bool ReadElement(ChartElement node, ChildReader readChild, Func<string, string, bool>? isKnownAttribute, bool isAlwaysKept)
    {
        isKnownAttribute ??= static (_, _) => false;
        node.ReadAttributes = GetReadAttributes(isKnownAttribute);
        if (Reader.IsEmptyElement && Recorder.HasNothingToKeep(isKnownAttribute))
        {
            return isAlwaysKept;
        }

        string parent = Reader.LocalName;
        List<string> names = _nameLists.Count > 0 ? _nameLists.Pop() : [];

        // The names that may be read once. They are few, unlike the names of all children, which a cache with many points has very many of.
        var once = new List<string>();
        ReadChildren(node, isKnownAttribute, (namespaceUri, localName) =>
        {
            if (ChartExNamespaces.GetName(RootNamespace, namespaceUri, localName) is not { } name)
            {
                return ChildResult.Unread;
            }

            if (name == PptxNames.ExtLst)
            {
                ReadExtensions(node, parent);
                return ChildResult.Uncounted;
            }

            bool isOnce = !s_repeatable.Contains(name) && !(name == "idx" && parent == "subtotals");
            if (isOnce && once.Contains(name))
            {
                return ChildResult.Unread;
            }

            _hasNoValue = false;
            bool isRead = readChild(name);
            bool isTaken = !_hasNoValue;
            _hasNoValue = false;
            if (!isRead)
            {
                return ChildResult.Unread;
            }

            // An element without a value that can be read is not written again. One behind it takes its place now, because it would when the written file is read.
            if (isOnce && isTaken)
            {
                once.Add(name);
            }

            names.Add(name);
            return ChildResult.Read;
        });
        bool isKept = isAlwaysKept || node.HasPreserved || node.KeptChildren.Count > 0;
        if (isKept)
        {
            node.ReadChildren = [.. names];
        }

        names.Clear();
        _nameLists.Push(names);
        return isKept;
    }

    /// <summary>Reads the children of an element of any vocabulary.</summary>
    /// <param name="node">The node that keeps what is not read.</param>
    /// <param name="isKnownAttribute">Tells the attributes that were read.</param>
    /// <param name="readChild">Reads a child element.</param>
    public void ReadChildren(ModelNode node, Func<string, string, bool> isKnownAttribute, Func<string, string, ChildResult> readChild)
    {
        _nodes.Add(node);
        var tracker = new ShapeChildTracker();
        using (Recorder.Enter(node, tracker.KnownBefore))
        {
            _ = Recorder.RecordUnknownAttributes(isKnownAttribute);
            _ = s_noRows.ReadChildren(Context, Reader, PartKind.Unknown, node, (in child, reader) =>
            {
                ChildResult result = readChild(child.Namespace, child.LocalName);
                if (result == ChildResult.Unread)
                {
                    Recorder.OnUnhandledChild(in child, reader);
                }

                tracker.Add(result == ChildResult.Read);
            });
        }
    }

    /// <summary>Reads an element whose values belong to its owner. What else it has is kept there (<see cref="ChartElement.KeptChildren"/>).</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <param name="readChild">Reads a child element, or <see langword="null"/> when the model has none.</param>
    /// <param name="isKnownAttribute">Tells the attributes that were read, or <see langword="null"/> when there are none.</param>
    /// <param name="isAlwaysKept">Whether the owner needs the names of the children of the element.</param>
    /// <param name="key">The name that the rest is kept by, or <see langword="null"/> for the local name of the element.</param>
    public void ReadInto(ChartElement owner, ChildReader? readChild = null, Func<string, string, bool>? isKnownAttribute = null, bool isAlwaysKept = false, string? key = null)
    {
        string name = key ?? CurrentName;
        isAlwaysKept |= isKnownAttribute is not null && !GetReadAttributes(isKnownAttribute).IsEmpty;
        if (!isAlwaysKept && Reader.IsEmptyElement && Recorder.HasNothingToKeep(isKnownAttribute ?? (static (_, _) => false)))
        {
            return;
        }

        var kept = new KeptChartContent();
        if (ReadElement(kept, readChild ?? (static _ => false), isKnownAttribute, isAlwaysKept))
        {
            owner.KeepChild(name, kept);
        }
    }

    /// <summary>Reads a <c>CT_Boolean</c>.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value.</returns>
    public bool ReadBoolean(ChartElement owner)
    {
        bool value = AbsentBoolean;
        if (GetValue() is { } text)
        {
            if (ChartSimpleTypes.ParseBoolean(text) is { } parsed)
            {
                value = parsed;
            }
            else
            {
                Report(ChartDiagnostics.InvalidChartValue);
            }
        }

        ReadLeaf(owner);
        return value;
    }

    /// <summary>Reads a leaf with an integer.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <param name="absent">The value without <c>val</c>, and for text that is no number.</param>
    /// <param name="minimum">The lowest value; a lower one is replaced by it with PS1602.</param>
    /// <param name="maximum">The highest value; a higher one is replaced by it with PS1602.</param>
    /// <param name="allowsPercent">Whether the percentage form is allowed (SR-CHM-032).</param>
    /// <returns>The value.</returns>
    public int ReadInteger(ChartElement owner, int absent, int minimum, int maximum, bool allowsPercent = false)
    {
        int value = absent;
        if (GetValue() is { } text)
        {
            long? parsed = ChartSimpleTypes.ParseInteger(text, allowsPercent);
            if (parsed is not { } number || number < minimum || number > maximum)
            {
                Report(ChartDiagnostics.InvalidChartValue);
            }

            value = parsed is null ? absent : (int)Math.Clamp(parsed.Value, minimum, maximum);
        }

        ReadLeaf(owner);
        return value;
    }

    /// <summary>Reads a leaf with an <c>xsd:unsignedInt</c>.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or no such number, which is reported.</returns>
    public uint? ReadUnsigned(ChartElement owner)
    {
        uint? value = GetValue() is { } text && ChartSimpleTypes.ParseInteger(text) is >= 0 and <= uint.MaxValue and { } number ? (uint)number : null;
        if (value is null)
        {
            Report(ChartDiagnostics.InvalidChartValue);
        }

        ReadLeaf(owner);
        _hasNoValue = value is null;
        return value;
    }

    /// <summary>Reads a leaf with an index: an <c>xsd:unsignedInt</c> that fits the model.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or no such number, which is reported.</returns>
    public int? ReadIndex(ChartElement owner)
    {
        int? value = GetValue() is { } text && ChartSimpleTypes.ParseInteger(text) is >= 0 and <= int.MaxValue and { } number ? (int)number : null;
        if (value is null)
        {
            Report(ChartDiagnostics.InvalidChartValue);
        }

        ReadLeaf(owner);
        return value;
    }

    /// <summary>Reads a leaf with a finite number.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or no such number, which is reported.</returns>
    public double? ReadDouble(ChartElement owner)
    {
        double? value = GetValue() is { } text ? ChartSimpleTypes.ParseDouble(text) : null;
        if (value is null)
        {
            Report(ChartDiagnostics.InvalidChartValue);
        }

        ReadLeaf(owner);
        _hasNoValue = value is null;
        return value;
    }

    /// <summary>Tells that the element that was just read has no value, so that one of the same name behind it is read in its place.</summary>
    public void SkipValue()
    {
        _hasNoValue = true;
    }

    /// <summary>Reads a leaf with a number that cannot be negative.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value, or 0 for a negative number and for one that is missing or no number, which is reported.</returns>
    public double ReadAmount(ChartElement owner)
    {
        if (PeekDouble() is < 0)
        {
            Report(ChartDiagnostics.InvalidChartValue);
        }

        return ReadDouble(owner) is >= 0 and { } amount ? amount : 0;
    }

    /// <summary>Reads a leaf with a token.</summary>
    /// <typeparam name="T">The type of the enumeration.</typeparam>
    /// <param name="owner">The node of the parent element.</param>
    /// <param name="tokens">The tokens.</param>
    /// <param name="absent">The value without <c>val</c>, and for an unknown token, which is reported.</param>
    /// <returns>The value.</returns>
    public T ReadToken<T>(ChartElement owner, ImmutableArray<(string Token, T Value)> tokens, T absent)
        where T : struct, Enum
    {
        T value = absent;
        if (GetValue() is { } text)
        {
            if (ChartSimpleTypes.ParseToken(text, tokens) is { } found)
            {
                value = found;
            }
            else
            {
                Report(ChartDiagnostics.InvalidChartValue);
            }
        }

        ReadLeaf(owner);
        return value;
    }

    /// <summary>Reads a leaf with text.</summary>
    /// <param name="owner">The node of the parent element.</param>
    /// <returns>The value as written, or <see langword="null"/>.</returns>
    public string? ReadText(ChartElement owner)
    {
        string? value = GetValue();
        ReadLeaf(owner);
        return value;
    }

    /// <summary>Reads the content of an element that has only text.</summary>
    /// <param name="owner">The node that keeps what else the element has.</param>
    /// <returns>The text with all of its white space.</returns>
    public string ReadString(ChartElement owner)
    {
        if (Recorder.HasNothingToKeep(static (_, _) => false))
        {
            return ReadData();
        }

        string name = CurrentName;
        var kept = new KeptChartContent();
        _nodes.Add(kept);
        owner.KeepChild(name, kept);
        using (Recorder.Enter(kept))
        {
            _ = Recorder.RecordUnknownAttributes(static (_, _) => false);
            return ReadData();
        }
    }

    /// <summary>Reads a <c>c:pt</c>. A chart can have very many, so one costs no node unless it has something that the model does not take.</summary>
    /// <param name="owner">The node that keeps what else the point has, by the name that <see cref="GetPointKey"/> gives.</param>
    /// <param name="level">The level of the point.</param>
    /// <returns>The point. Its index is <see langword="null"/> when the file has none that the model can hold, and its text when it has no <c>c:v</c>.</returns>
    public CachePoint ReadPoint(ChartElement owner, int level = 0)
    {
        int? index = Reader.GetAttribute("idx") is { } text && ChartSimpleTypes.ParseInteger(text) is >= 0 and < int.MaxValue and { } number ? (int)number : null;
        string? formatCode = Reader.GetAttribute("formatCode");
        string? value;
        KeptChartContent? kept = null;
        if (Recorder.HasNothingToKeep(IsPointAttribute))
        {
            // Nearly every point is one text in a c:v.
            value = Reader.TryReadTextOfOnlyChild("v", ChartExNamespaces.C, Context.Scope.Limits.MaxChartCacheTextLength) ?? ReadPointContent(ref kept);
        }
        else
        {
            kept = new KeptChartContent();
            value = ReadPointWithAttributes(kept);
        }

        if (kept is { HasPreserved: true } && index is { } position)
        {
            kept.ReadChildren = value is null ? [] : ["v"];
            owner.KeepChild(GetPointKey(position, level), kept);
        }

        return new CachePoint(index, formatCode, value);
    }

    private static bool IsPointAttribute(string namespaceUri, string name)
    {
        return namespaceUri.Length == 0 && name is ("idx" or "formatCode");
    }

    private static bool IsPointValue(string namespaceUri, string name)
    {
        return name == "v" && namespaceUri == ChartExNamespaces.C;
    }

    // The c:v of a point that has attributes to keep.
    private string? ReadPointWithAttributes(KeptChartContent kept)
    {
        string? value = null;
        ReadChildren(kept, IsPointAttribute, (namespaceUri, name) =>
        {
            if (value is not null || !IsPointValue(namespaceUri, name))
            {
                return ChildResult.Unread;
            }

            value = ReadData();
            return ChildResult.Read;
        });
        return value;
    }

    // The c:v of any other point. This is the walk of PptxElementHandlerTable.ReadChildren without its callback, whose closures cost more than the point.
    private string? ReadPointContent(ref KeptChartContent? kept)
    {
        PptxPartReader reader = Reader;
        if (reader.IsEmptyElement)
        {
            return null;
        }

        string parentNamespace = reader.NamespaceURI;
        string parentName = reader.LocalName;
        int depth = reader.Depth;
        string? value = null;
        int valueIndex = int.MaxValue;
        int index = 0;
        bool isOnNextChild = false;
        while (isOnNextChild || reader.Read())
        {
            isOnNextChild = false;
            XmlNodeType type = reader.NodeType;
            if (type == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (type != XmlNodeType.Element)
            {
                continue;
            }

            string childNamespace = reader.NamespaceURI;
            string childName = reader.LocalName;
            long nodesBefore = reader.NodesRead;
            if (value is null && IsPointValue(childNamespace, childName))
            {
                valueIndex = index;
                value = ReadData();
            }
            else
            {
                KeepPointChild(ref kept, new PptxUnhandledChild(PartKind.Unknown, parentNamespace, parentName, childNamespace, childName, index, 0), valueIndex);
            }

            index++;
            PptxElementHandlerTable.ChildEnd end = PptxElementHandlerTable.FinishChild(reader, depth + 1, nodesBefore);
            if (end == PptxElementHandlerTable.ChildEnd.Outside)
            {
                break;
            }

            isOnNextChild = end == PptxElementHandlerTable.ChildEnd.OnNextChild;
        }

        return value;
    }

    private void KeepPointChild(ref KeptChartContent? kept, in PptxUnhandledChild child, int valueIndex)
    {
        if (kept is null)
        {
            kept = new KeptChartContent();
            _nodes.Add(kept);
        }

        using (Recorder.Enter(kept, childIndex => childIndex > valueIndex ? 1 : 0, isForParent: true))
        {
            Recorder.OnUnhandledChild(in child, Reader);
        }
    }

    /// <summary>Reads a <c>cx:pt</c>, whose value is its text.</summary>
    /// <param name="owner">The node that keeps what else the point has, by the name that <see cref="GetPointKey"/> gives.</param>
    /// <param name="level">The level of the point.</param>
    /// <returns>The point. Its index is <see langword="null"/> when the file has none that the model can hold.</returns>
    public CachePoint ReadTextPoint(ChartElement owner, int level)
    {
        int? index = Reader.GetAttribute("idx") is { } text && ChartSimpleTypes.ParseInteger(text) is >= 0 and < int.MaxValue and { } number ? (int)number : null;
        if (Recorder.HasNothingToKeep(IsPointAttribute))
        {
            return new CachePoint(index, null, ReadData());
        }

        var kept = new KeptChartContent();
        _nodes.Add(kept);
        using (Recorder.Enter(kept))
        {
            _ = Recorder.RecordUnknownAttributes(IsPointAttribute);
            if (index is { } position)
            {
                owner.KeepChild(GetPointKey(position, level), kept);
            }

            return new CachePoint(index, null, ReadData());
        }

        static bool IsPointAttribute(string namespaceUri, string name)
        {
            return namespaceUri.Length == 0 && name == "idx";
        }
    }

    /// <summary>Gets the name that <see cref="ChartElement.KeptChildren"/> has the rest of a point by.</summary>
    /// <param name="index">The index of the point.</param>
    /// <param name="level">The level of the point.</param>
    /// <returns>The name.</returns>
    public static string GetPointKey(int index, int level)
    {
        return string.Create(CultureInfo.InvariantCulture, $"pt:{level}:{index}");
    }

    /// <summary>Checks that the points of a cache fit into what the series before it left of <see cref="ResourceLimits.MaxChartDataPoints"/>. Call it before there is memory for them.</summary>
    /// <param name="count">The number of points of all levels.</param>
    /// <returns><see langword="false"/> when they do not, which ends the reading of the values of the chart and is reported once.</returns>
    public bool CheckPoints(long count)
    {
        return Check(count <= _pointsLeft, nameof(ResourceLimits.MaxChartDataPoints), Context.Scope.Limits.MaxChartDataPoints);
    }

    /// <summary>Checks the points of one dimension, or of one level of its categories, against <see cref="ResourceLimits.MaxChartDimensionPoints"/>. Call it before there is memory for them.</summary>
    /// <param name="count">The number of points.</param>
    /// <returns><see langword="false"/> when a limit is exceeded.</returns>
    public bool CheckDimension(long count)
    {
        return Check(count <= Context.Scope.Limits.MaxChartDimensionPoints, nameof(ResourceLimits.MaxChartDimensionPoints), Context.Scope.Limits.MaxChartDimensionPoints);
    }

    /// <summary>Checks the number of category levels of an extended chart against <see cref="ResourceLimits.MaxChartHierarchyLevels"/>.</summary>
    /// <param name="count">The number of levels.</param>
    /// <returns><see langword="false"/> when the limit is exceeded.</returns>
    public bool CheckLevels(int count)
    {
        return Check(count <= Context.Scope.Limits.MaxChartHierarchyLevels, nameof(ResourceLimits.MaxChartHierarchyLevels), Context.Scope.Limits.MaxChartHierarchyLevels);
    }

    /// <summary>Checks the number of user shapes against <see cref="ResourceLimits.MaxChartUserShapes"/>. Call it before they are read.</summary>
    /// <param name="count">The number of shapes, those in groups included.</param>
    /// <returns><see langword="false"/> when a limit is exceeded.</returns>
    public bool CheckUserShapes(int count)
    {
        return Check(count <= Context.Scope.Limits.MaxChartUserShapes, nameof(ResourceLimits.MaxChartUserShapes), Context.Scope.Limits.MaxChartUserShapes);
    }

    /// <summary>Counts a series before it is read, against <see cref="ResourceLimits.MaxChartSeries"/>.</summary>
    /// <returns><see langword="false"/> when a limit is exceeded, so that the series need not be read.</returns>
    public bool AddSeries()
    {
        return Check(++_seriesCount <= Context.Scope.Limits.MaxChartSeries, nameof(ResourceLimits.MaxChartSeries), Context.Scope.Limits.MaxChartSeries);
    }

    /// <summary>Counts the points of a series: those of its longest dimension.</summary>
    /// <param name="count">The number of points of all levels.</param>
    public void UsePoints(long count)
    {
        if (CheckPoints(count))
        {
            _pointsLeft -= count;
        }
    }

    /// <summary>Reads the number of the current element without leaving its start tag, for a reader that keeps an element whose value it cannot take.</summary>
    /// <returns>The number, or <see langword="null"/> when there is no finite one.</returns>
    public double? PeekDouble()
    {
        return GetValue() is { } text ? ChartSimpleTypes.ParseDouble(text) : null;
    }

    /// <summary>Reads an element of the type <c>a:CT_TextBody</c>.</summary>
    /// <returns>The body. What its read kept beside it is in <see cref="CellTextBodyMapping"/>, for the writer.</returns>
    public TextBody ReadBody()
    {
        TextBody text = TextBodyReader.Read(Context, Reader, Hyperlinks, out TextBodyReadResult details, Recorder, _listStyles, Images);
        CellTextBodyMapping.SetDetails(text, details);
        return text;
    }

    /// <summary>Reads <c>c:spPr</c>.</summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/>, for the switch of a child reader.</returns>
    public bool ReadFormat(ChartElementFormat format)
    {
        _formats.Read(format);
        return true;
    }

    /// <summary>Reads a <c>CT_ChartLines</c>.</summary>
    /// <returns>The lines.</returns>
    public ChartLines ReadLines()
    {
        var lines = new ChartLines();
        ReadElement(lines, name => name == "spPr" && ReadFormat(lines.Format));
        return lines;
    }

    /// <summary>Reports a problem of the element that the reader is on, once for each element.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    public void Report(DiagnosticDescriptor descriptor)
    {
        Reader.Report(descriptor, deduplicationKey: Reader.Path.ToString());
    }

    /// <summary>Reports a problem that the read finds behind the element.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="path">The path of the element below the chart space.</param>
    public void Report(DiagnosticDescriptor descriptor, string path)
    {
        ChartDiagnostics.Report(Context.Scope.Diagnostics, descriptor, Parts.Chart.Name.Value, path);
    }

    /// <summary>Keeps the extension list that the reader is on, on the node being read.</summary>
    /// <param name="owner">The node.</param>
    /// <param name="parent">The local name of its element.</param>
    // Goes through the list in the order of the file. What the registry has no mapping for is kept as it is.
    private void ReadExtensions(ChartElement owner, string parent)
    {
        List<string> order = [.. owner.ReadExtensions];
        _ = s_noRows.ReadChildren(Context, Reader, PartKind.Unknown, owner, (in child, reader) =>
        {
            if (child.Namespace != RootNamespace || child.LocalName != PptxNames.Ext)
            {
                return;
            }

            ChartExtension? extension = RootNamespace == ChartExNamespaces.C ? ChartExtensionRegistry.Find(parent, reader.GetAttribute("uri")) : null;
            if (extension is null || extension.NamespaceUri == ChartExNamespaces.C16R3)
            {
                PreservedPayload payload = Recorder.RecordExtension();
                order.Add(string.Empty);
                if (extension is not null && Chart is { } chart && C16Extensions.ReadDisplay(payload) is { } display)
                {
                    chart.DisplayNotAvailableAsBlank = display;
                }

                return;
            }

            var kept = new KeptChartContent();
            KeptChartContent[] earlier = [.. ChartExtensionRegistry.GetKept(owner, extension.Uri)];
            ReadElement(kept, name => (extension.IsRepeatable || !Array.Exists(earlier, other => other.WasRead(name))) && extension.Read(this, owner, kept, name), static (namespaceUri, name) => namespaceUri.Length == 0 && name == "uri");
            owner.KeepChild(ChartExtensionRegistry.GetKey(extension.Uri, earlier.Length), kept);
            order.Add(extension.Uri);
        });
        owner.ReadExtensions = [.. order];
    }

    /// <summary>Reads an element whose content is only kept.</summary>
    /// <param name="owner">The node that keeps the content.</param>
    /// <returns><see langword="true"/>.</returns>
    public bool ReadEmpty(ChartElement owner)
    {
        ReadInto(owner);
        return true;
    }

    // The text of a point, a name, a formula or a number format.
    private string ReadData()
    {
        string text = DocPropertiesXml.ReadText(Reader);
        int limit = Context.Scope.Limits.MaxChartCacheTextLength;
        return Check(text.Length <= limit, nameof(ResourceLimits.MaxChartCacheTextLength), limit) ? text : string.Empty;
    }

    // One limit is reported for a chart: the first, since nothing behind it is used.
    private bool Check(bool isWithin, string limit, long value)
    {
        if (!isWithin && !IsLimitExceeded)
        {
            IsLimitExceeded = true;
            Reader.Report(
                ChartDiagnostics.ChartLimitExceeded,
                [new KeyValuePair<string, string>("limit", limit), new KeyValuePair<string, string>("value", value.ToString(CultureInfo.InvariantCulture))],
                "limit:" + Parts.Chart.Name.Value);
        }

        return !IsLimitExceeded;
    }

    private void ReadLeaf(ChartElement owner)
    {
        ReadInto(owner, isKnownAttribute: static (namespaceUri, name) => namespaceUri.Length == 0 && name == "val");
    }

    // Only the elements of an extended chart have their values in attributes that can be absent.
    private ImmutableArray<string> GetReadAttributes(Func<string, string, bool> isKnownAttribute)
    {
        if (RootNamespace != ChartExNamespaces.Cx || !Reader.MoveToFirstAttribute())
        {
            return [];
        }

        ImmutableArray<string>.Builder names = ImmutableArray.CreateBuilder<string>();
        do
        {
            if (isKnownAttribute(Reader.NamespaceURI, Reader.LocalName))
            {
                names.Add(Reader.LocalName);
            }
        }
        while (Reader.MoveToNextAttribute());
        _ = Reader.MoveToElement();
        return names.ToImmutable();
    }

    private string CurrentName => ChartExNamespaces.GetName(RootNamespace, Reader.NamespaceURI, Reader.LocalName) ?? Reader.LocalName;

    private string? GetValue()
    {
        return Reader.GetAttribute("val");
    }
}

/// <summary>A point of a cache as the file has it.</summary>
/// <param name="Index">The index, or <see langword="null"/>.</param>
/// <param name="FormatCode">The number format, or <see langword="null"/>.</param>
/// <param name="Text">The text of <c>c:v</c>, or <see langword="null"/>.</param>
internal readonly record struct CachePoint(int? Index, string? FormatCode, string? Text);

/// <summary>What became of a child element.</summary>
internal enum ChildResult
{
    /// <summary>Nothing read it, so it is kept as it is.</summary>
    Unread,

    /// <summary>It was read, and the anchors of kept content count it.</summary>
    Read,

    /// <summary>It was read, and the anchors of kept content do not count it.</summary>
    Uncounted,
}
