// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts.Extensions;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>
/// Writes the elements of a chart part from the model and puts what the read kept back in its place (SR-CHM-132 to SR-CHM-135, SR-CHM-137). The counterpart of <see cref="ChartReadContext"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Two passes.</b> The callbacks that describe the elements run twice. In the first pass nothing is written: it plans the kept content, the formats and the texts, which the root element has to
/// declare namespaces for. The second pass writes. A callback therefore must not change anything, and must not use <see cref="Xml"/> outside of an action that it gives to
/// <see cref="ChartChildren.Add"/>.
/// </para>
/// <para><b>Refusals.</b> What has no writer yet is refused in the first pass (<see cref="ChartChildren.Refuse"/>), so that a save never loses it silently.</para>
/// </remarks>
internal sealed class ChartXmlWriter
{
    /// <summary>The prefix of the chart namespace.</summary>
    public const string Prefix = "c";

    private const string ExtendedPrefix = "cx";
    private const string Root = "chartSpace";

    private readonly PptxXmlWriter _xml;
    private readonly string _prefix;
    private readonly DiagramContentWriter _content;
    private readonly NamespaceOrder _namespaces;

    /// <summary>Initializes the writer of one part.</summary>
    /// <param name="xml">The writer of the part, before its root.</param>
    /// <param name="images">Makes the image relationships of the part.</param>
    /// <param name="hyperlinks">Makes the hyperlink relationships of the part.</param>
    /// <param name="mapRelationship">Gives the identifier to write for a relationship that kept content names, or <see langword="null"/> when they are those of the read.</param>
    /// <param name="isExtended">Whether the part is one of an extended chart.</param>
    public ChartXmlWriter(PptxXmlWriter xml, IBlipWriteHost images, IHyperlinkWriteHost hyperlinks, Func<string, string?>? mapRelationship = null, bool isExtended = false)
    {
        ArgumentNullException.ThrowIfNull(xml);
        _xml = xml;
        _prefix = isExtended ? ExtendedPrefix : Prefix;
        RootNamespace = isExtended ? ChartExNamespaces.Cx : ChartExNamespaces.C;
        _namespaces = new NamespaceOrder(_prefix, RootNamespace);
        _content = new DiagramContentWriter(xml, images, hyperlinks, _prefix, RootNamespace);
        _content.Emitter.MapRelationship = mapRelationship;
        _content.Emitter.DeclaresOnElements = true;
    }

    /// <summary>Gets the writer of the part.</summary>
    public PptxXmlWriter Xml => _xml;

    /// <summary>Gets the namespace of the part, whose elements have names without a prefix here.</summary>
    public string RootNamespace { get; }

    /// <summary>Gets a value indicating whether this is the pass that writes nothing.</summary>
    public bool IsPlanning { get; private set; } = true;

    /// <summary>Writes the root element.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="schema">The children of the element.</param>
    /// <param name="children">Gives the children.</param>
    public void WriteRoot(Chart chart, ChartSchema schema, Action<ChartChildren> children)
    {
        ArgumentNullException.ThrowIfNull(chart);
        WriteElement(Root, chart, chart, schema, children, null, isRoot: true);
        IsPlanning = false;
        WriteElement(Root, chart, chart, schema, children, null, isRoot: true);
    }

    /// <summary>Declares a prefix of the root element; only the first pass has an effect.</summary>
    /// <param name="prefix">One of the known prefixes.</param>
    public void Use(string prefix)
    {
        if (IsPlanning)
        {
            _ = _namespaces.UseKnown(prefix);
        }
    }

    /// <summary>Writes an element.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="node">The node that keeps what the read has of the element, or <see langword="null"/> for none.</param>
    /// <param name="leaves">The node that keeps the rest of the children that have a value only.</param>
    /// <param name="schema">The children of the element.</param>
    /// <param name="children">Gives the children, or <see langword="null"/> for none.</param>
    /// <param name="attributes">Writes the attributes, or <see langword="null"/>; it is not called in the first pass.</param>
    /// <param name="isRoot">Whether this is the root element.</param>
    /// <param name="text">The text of an element that has text and no children, or <see langword="null"/>.</param>
    internal void WriteElement(string name, ChartElement? node, ChartElement? leaves, ChartSchema schema, Action<ChartChildren>? children, Action<PptxXmlWriter>? attributes, bool isRoot = false, string? text = null)
    {
        var list = new ChartChildren(this, node, leaves ?? node, schema);
        if (IsPlanning)
        {
            _content.Plan(node);
            if (name.StartsWith("a:", StringComparison.Ordinal))
            {
                Use("a");
            }

            children?.Invoke(list);
            list.Write([]);
            WriteExtensions(name, node, leaves, list, []);
            return;
        }

        if (isRoot)
        {
            _content.Emitter.StartRoot(_xml, name, _namespaces);
        }
        else
        {
            Start(name);
        }

        attributes?.Invoke(_xml);
        List<PreservedPayload> kept = node is null ? [] : _content.WriteAttributes(node);
        if (text is not null)
        {
            _xml.WriteText(text);
        }

        children?.Invoke(list);
        list.Write(kept);
        WriteExtensions(name, node, leaves, list, kept);
        _xml.EndElement();
    }

    /// <summary>Starts an element whose name has a prefix, or the one of the part.</summary>
    internal void Start(string name)
    {
        int colon = name.IndexOf(':', StringComparison.Ordinal);
        _xml.StartElement(colon < 0 ? _prefix : name[..colon], name[(colon + 1)..]);
    }

    // The extensions of the file keep their order; the new ones follow in the order of the registry (SR-CHM-080).
    private void WriteExtensions(string name, ChartElement? node, ChartElement? leaves, ChartChildren list, List<PreservedPayload> kept)
    {
        ImmutableArray<ChartExtension> extensions = RootNamespace == ChartExNamespaces.C ? ChartExtensionRegistry.GetExtensions(name) : [];
        PreservedPayload[] all = [.. kept.Where(static payload => payload.Kind == PreservedKind.Extension)];
        if (extensions.IsEmpty && all.Length == 0)
        {
            return;
        }

        ChartElement? owner = node is null or KeptChartContent ? leaves ?? node : node;
        var preserved = new Queue<PreservedPayload>(all);
        var filtered = new Queue<ChartSeries>(owner is ChartGroup group ? group.FilteredSeries : []);
        List<Action> writes = [];
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string uri in node?.ReadExtensions ?? [])
        {
            if (uri.Length == 0)
            {
                AddPreserved();
            }
            else if (extensions.FirstOrDefault(extension => extension.Uri == uri) is { } extension)
            {
                int occurrence = counts.GetValueOrDefault(uri);
                counts[uri] = occurrence + 1;
                AddExtension(extension, occurrence);
            }
        }

        while (preserved.Count > 0)
        {
            AddPreserved();
        }

        foreach (ChartExtension extension in extensions)
        {
            if (!counts.ContainsKey(extension.Uri))
            {
                AddExtension(extension, null);
            }

            while (extension.IsRepeatable && filtered.Count > 0)
            {
                AddExtension(extension, null);
            }
        }

        if (writes.Count == 0)
        {
            return;
        }

        if (!IsPlanning)
        {
            Start(PptxNames.ExtLst);
        }

        foreach (Action write in writes)
        {
            write();
        }

        if (!IsPlanning)
        {
            _xml.EndElement();
        }

        void AddPreserved()
        {
            if (preserved.TryDequeue(out PreservedPayload? payload) && !(owner is Chart chart && C16Extensions.ReadDisplay(payload) is { } display && display != chart.DisplayNotAvailableAsBlank))
            {
                writes.Add(() => WritePayload(payload));
            }
        }

        void AddExtension(ChartExtension extension, int? occurrence)
        {
            KeptChartContent[] siblings = node is null ? [] : [.. ChartExtensionRegistry.GetKept(node, extension.Uri)];
            KeptChartContent? own = occurrence is { } index && index < siblings.Length ? siblings[index] : null;
            bool takesSeries = extension.IsRepeatable && (own is null || !own.ReadChildren.IsEmpty);
            var target = new ChartExtensionTarget(this, owner, list.ReferenceFormula, takesSeries && filtered.TryDequeue(out ChartSeries? series) ? series : null, all);
            var content = new ChartChildren(this, own, own, extension.Schema);
            Fill(content);
            if (content.IsEmpty && own is not { HasPreserved: true } && own is not { ReadChildren.IsEmpty: true })
            {
                return;
            }

            writes.Add(() => WriteElement(PptxNames.Ext, own, own, extension.Schema, Fill, xml =>
            {
                xml.WriteAttribute("uri", extension.Uri);
                if (xml.Writer.LookupPrefix(extension.NamespaceUri) != extension.Prefix)
                {
                    xml.Writer.WriteAttributeString("xmlns", extension.Prefix, null, extension.NamespaceUri);
                }
            }));

            // A child stays in the extension that had it, and a new one goes into the first.
            void Fill(ChartChildren children)
            {
                extension.Write(children, target);
                if (!extension.IsRepeatable && siblings.Length > 1)
                {
                    children.Remove(child => !children.WasRead(child) && (own != siblings[0] || Array.Exists(siblings, other => other.WasRead(child))));
                }
            }
        }
    }

    /// <summary>Writes an element whose content is the attribute <c>val</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    /// <param name="kept">The rest of the element as it was read, or <see langword="null"/>.</param>
    internal void WriteLeaf(string name, string value, KeptChartContent? kept)
    {
        WriteElement(name, kept, null, ChartSchema.Empty, null, xml => xml.WriteAttribute("val", value));
    }

    /// <summary>Writes a format as an element of the type <c>a:CT_ShapeProperties</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="format">The format.</param>
    internal void WriteFormat(string name, ChartElementFormat format)
    {
        if (!IsPlanning)
        {
            _content.WriteShapeProperties(name, format);
            return;
        }

        if (!format.Shape.IsEmpty)
        {
            Use("a");
        }

        _ = _content.PrepareFormat(_namespaces, format, format.Shape);
    }

    /// <summary>Writes a text as an element of the type <c>a:CT_TextBody</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="text">The text, the same object in both passes.</param>
    /// <param name="details">What its read kept, or <see langword="null"/>.</param>
    internal void WriteText(string name, TextBody text, TextBodyReadResult? details)
    {
        if (IsPlanning)
        {
            Use("a");
            _content.PrepareText(_namespaces, text);
        }
        else
        {
            _content.WriteText(name, text, details);
        }
    }

    /// <summary>Writes kept content.</summary>
    /// <param name="payload">The content.</param>
    internal void WritePayload(PreservedPayload payload)
    {
        _content.WritePayload(_xml, payload);
    }

    /// <summary>Refuses the save, before anything is written.</summary>
    /// <param name="what">What cannot be written.</param>
    /// <param name="task">The task that brings it.</param>
    /// <exception cref="FeatureNotSupportedException">Always.</exception>
    [DoesNotReturn]
    internal void ThrowNotSupported(string what, string task)
    {
        string message = FormattableString.Invariant($"Writing {what} of a new or edited chart is not implemented yet (spec 16, {task}). Nothing was written.");
        _xml.Scope.Diagnostics.ReportAndThrow(
            new Diagnostic
            {
                Code = FormatErrorCodes.Write,
                Severity = DiagnosticSeverity.Error,
                Category = DiagnosticCategory.Compatibility,
                Message = message,
                Location = new DiagnosticLocation(PartName: _xml.PartName),
            },
            new FeatureNotSupportedException(FormatErrorCodes.Write, message));
    }
}

/// <summary>The children of an element in schema order. The names of a choice, such as the four kinds of axes, have one place.</summary>
internal sealed class ChartSchema
{
    private readonly FrozenDictionary<string, int> _ranks;

    /// <summary>Initializes the order.</summary>
    /// <param name="places">The local names; <c>|</c> separates those of one place, and <c>c14:</c> marks one of the Office 2010 namespace. <c>extLst</c> is left out: it is always last.</param>
    public ChartSchema(params ReadOnlySpan<string> places)
    {
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < places.Length; i++)
        {
            foreach (string name in places[i].Split('|'))
            {
                ranks.Add(name, i);
            }
        }

        _ranks = ranks.ToFrozenDictionary(StringComparer.Ordinal);
    }

    /// <summary>Gets the order of an element without children.</summary>
    public static ChartSchema Empty { get; } = new();

    /// <summary>Gets the place of a child.</summary>
    /// <param name="name">The local name.</param>
    /// <returns>The place, or -1 for a child that the element does not have.</returns>
    public int GetRank(string name)
    {
        return _ranks.GetValueOrDefault(name, -1);
    }
}

/// <summary>Collects the children that the model has for one element, and writes them in schema order together with the children that the read kept.</summary>
/// <remarks>
/// <para>
/// <b>Kept children.</b> The anchors count the children that were read into the model (<see cref="ChartElement.ReadChildren"/>), so the order of the file is known again. A kept child that the
/// schema knows goes to its place in the schema; any other one stays behind the child that it followed; an <c>mc:AlternateContent</c> block stays in front of the child that it holds.
/// </para>
/// <para><b>Replaced children.</b> When the model has a child now that the reader left to the kept content, the one of the model takes its place.</para>
/// </remarks>
internal sealed class ChartChildren
{
    private readonly ChartXmlWriter _writer;
    private readonly ChartElement? _node;
    private readonly ChartElement? _leaves;
    private readonly ChartSchema _schema;
    private readonly List<(int Rank, string Name, Action Write)> _items = [];

    internal ChartChildren(ChartXmlWriter writer, ChartElement? node, ChartElement? leaves, ChartSchema schema)
    {
        _writer = writer;
        _node = node;
        _leaves = leaves;
        _schema = schema;
    }

    /// <summary>Gets the writer of the part.</summary>
    public ChartXmlWriter Writer => _writer;

    /// <summary>Gets a value indicating whether no child was added.</summary>
    public bool IsEmpty => _items.Count == 0;

    /// <summary>Gets or sets the formula of a reference that its extension holds, or <see langword="null"/>.</summary>
    public string? ReferenceFormula { get; set; }

    /// <summary>Tells whether the read put a child into the model.</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> when the file had the child.</returns>
    public bool WasRead(string name)
    {
        return _node?.WasRead(name) == true;
    }

    /// <summary>Tells whether the read kept something of an element whose values the owner has (<see cref="ChartReadContext.ReadInto"/>).</summary>
    /// <param name="name">The local name.</param>
    /// <returns><see langword="true"/> when there is kept content.</returns>
    public bool HasKept(string name)
    {
        return FindKept(name) is not null;
    }

    /// <summary>Adds a child.</summary>
    /// <param name="name">The local name, which the schema of the element has.</param>
    /// <param name="write">Writes the child in both passes.</param>
    /// <exception cref="InvalidOperationException">The element has no such child.</exception>
    public void Add(string name, Action write)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(write);
        int rank = _schema.GetRank(name);
        if (rank < 0)
        {
            throw new InvalidOperationException("The element has no child " + name + " in the schema.");
        }

        _items.Add((rank, name, write));
    }

    /// <summary>Adds an element with a node of its own.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="node">The node, which keeps what the read has of the element, or <see langword="null"/>.</param>
    /// <param name="schema">The children of the element.</param>
    /// <param name="children">Gives the children.</param>
    /// <param name="attributes">Writes the attributes, or <see langword="null"/>.</param>
    public void Element(string name, ChartElement? node, ChartSchema schema, Action<ChartChildren>? children, Action<PptxXmlWriter>? attributes = null)
    {
        Add(name, () => _writer.WriteElement(name, node, null, schema, children, attributes));
    }

    /// <summary>Adds an element whose content is in the node of this one, as the reader reads it with <see cref="ChartReadContext.ReadInto"/>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="schema">The children of the element.</param>
    /// <param name="children">Gives the children, or <see langword="null"/> for none.</param>
    /// <param name="attributes">Writes the attributes, or <see langword="null"/>.</param>
    public void Inline(string name, ChartSchema schema, Action<ChartChildren>? children, Action<PptxXmlWriter>? attributes = null)
    {
        Add(name, () => _writer.WriteElement(name, FindKept(name), _leaves, schema, children, attributes));
    }

    /// <summary>Adds a child whose content is the attribute <c>val</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    public void Text(string name, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        Add(name, () => _writer.WriteLeaf(name, value, FindKept(name)));
    }

    /// <summary>Adds a child whose content is text, such as <c>c:f</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="text">The text, in the form that the file has.</param>
    public void Content(string name, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Add(name, () =>
        {
            if (FindKept(name) is { } kept)
            {
                _writer.WriteElement(name, kept, null, ChartSchema.Empty, null, null, text: text);
            }
            else if (!_writer.IsPlanning)
            {
                _writer.Start(name);
                _writer.Xml.WriteText(text);
                _writer.Xml.EndElement();
            }
        });
    }

    /// <summary>Adds a boolean child; its value is always written.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    public void Boolean(string name, bool value)
    {
        Text(name, ChartValueFormatter.Format(value));
    }

    /// <summary>Adds an integer child.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    public void Integer(string name, long value)
    {
        Text(name, ChartValueFormatter.Format(value));
    }

    /// <summary>Adds an integer child when the file had it or it is not the default (SR-CHM-131).</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    /// <param name="absent">What the child means when it is absent.</param>
    public void DeclaredInteger(string name, long value, long absent)
    {
        if (value != absent || WasRead(name))
        {
            Integer(name, value);
        }
    }

    /// <summary>Adds a boolean child when the file had it or it is not the default (SR-CHM-131).</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    /// <param name="absent">What the child means when it is absent.</param>
    public void DeclaredBoolean(string name, bool value, bool absent)
    {
        if (value != absent || WasRead(name))
        {
            Boolean(name, value);
        }
    }

    /// <summary>Adds a child with a number.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="value">The number, which must be finite.</param>
    public void Double(string name, double value)
    {
        Text(name, ChartValueFormatter.Format(value));
    }

    /// <summary>Adds a child with a member of an enumeration.</summary>
    /// <typeparam name="T">The type of the enumeration.</typeparam>
    /// <param name="name">The local name.</param>
    /// <param name="value">The value.</param>
    /// <param name="tokens">The tokens of the enumeration.</param>
    public void Token<T>(string name, T value, ImmutableArray<(string Token, T Value)> tokens)
        where T : struct, Enum
    {
        Text(name, ChartValueFormatter.Format(value, tokens));
    }

    /// <summary>Adds the <c>c:spPr</c> of an element, when its format is declared.</summary>
    /// <param name="format">The format.</param>
    public void Format(ChartElementFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        if (format.IsDeclared)
        {
            Add("spPr", () => _writer.WriteFormat("spPr", format));
        }
    }

    /// <summary>Adds a text of the type <c>a:CT_TextBody</c>, such as <c>c:rich</c>.</summary>
    /// <param name="name">The local name.</param>
    /// <param name="text">The text, which must be the same object in both passes.</param>
    /// <param name="details">What its read kept, or <see langword="null"/>.</param>
    public void RichText(string name, TextBody text, TextBodyReadResult? details = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        Add(name, () => _writer.WriteText(name, text, details));
    }

    /// <summary>Refuses the save when the model has a child that has no writer yet. A child that the reader does not read stays in the kept content and is written from there.</summary>
    /// <param name="name">The local name of the child.</param>
    /// <param name="isSet">Whether the model has something to write for it.</param>
    /// <param name="task">The task that brings the writer.</param>
    /// <exception cref="FeatureNotSupportedException">The child is in the model.</exception>
    public void Refuse(string name, bool isSet, string task)
    {
        if (isSet || WasRead(name))
        {
            _writer.ThrowNotSupported("c:" + name, task);
        }
    }

    // Writes the children of the model and the kept ones; in the first pass the kept ones are planned already.
    internal void Write(List<PreservedPayload> kept)
    {
        List<Kept> payloads = _writer.IsPlanning ? [] : Place(kept);
        (int Rank, string Name, Action Write)[] items = [.. _items.OrderBy(static item => item.Rank)];
        int next = 0;
        int rank = -1;
        int count = 0;
        foreach ((int itemRank, _, Action write) in items)
        {
            count = itemRank == rank ? count : 0;
            rank = itemRank;
            while (next < payloads.Count && (payloads[next].Rank < rank || (payloads[next].Rank == rank && payloads[next].Before <= count)))
            {
                _writer.WritePayload(payloads[next++].Payload);
            }

            write();
            count++;
        }

        for (; next < payloads.Count; next++)
        {
            _writer.WritePayload(payloads[next].Payload);
        }
    }

    /// <summary>Takes back the children whose names a function selects.</summary>
    internal void Remove(Func<string, bool> selects)
    {
        _ = _items.RemoveAll(item => selects(item.Name));
    }

    /// <summary>Gets what the read kept of a child that has no node of its own.</summary>
    internal KeptChartContent? FindKept(string name)
    {
        return _leaves?.KeptChildren.GetValueOrDefault(name);
    }

    // Goes through the kept children in the order of the file and gives each the place that it has now.
    private List<Kept> Place(List<PreservedPayload> kept)
    {
        ImmutableArray<string> read = _node?.ReadChildren ?? [];
        (int Gap, int Side, PreservedPayload Payload)[] ordered =
        [
            .. kept.Where(static payload => payload.Kind is not (PreservedKind.Attribute or PreservedKind.Extension))
                .Select(static payload => payload.Anchor.Kind switch
                {
                    PreservedAnchorKind.BeforeChild => (Gap: payload.Anchor.ChildIndex, Side: 1, payload),
                    PreservedAnchorKind.AfterChild => (Gap: payload.Anchor.ChildIndex + 1, Side: 0, payload),
                    _ => (Gap: int.MaxValue, Side: 0, payload),
                })
                .OrderBy(static entry => entry.Gap).ThenBy(static entry => entry.Side),
        ];
        var result = new List<Kept>(ordered.Length);
        var counts = new Dictionary<int, int>();
        int child = 0;
        int behind = -1;

        // A block stays in front of what followed it, which is the content of its branch: a child of the model, or other kept content.
        int blocks = 0;
        int blockGap = -1;
        foreach ((int gap, _, PreservedPayload payload) in ordered)
        {
            blocks = gap == blockGap ? blocks : 0;
            blockGap = gap;
            for (; child < read.Length && child < gap; child++)
            {
                // The other kind of a category axis has children that this one does not have.
                if (_schema.GetRank(read[child]) is >= 0 and var place)
                {
                    behind = place;
                    counts[behind] = counts.GetValueOrDefault(behind) + 1;
                }
            }

            if (payload.Kind == PreservedKind.AlternateContent)
            {
                Add(payload, child < read.Length ? _schema.GetRank(read[child]) : behind);
                blocks++;
                continue;
            }

            string? name = GetName(payload);
            int known = name is null ? -1 : _schema.GetRank(name);
            bool isReplaced = known >= 0 && _items.Exists(item => item.Name == name) && !WasRead(name!);
            int rank = known >= 0 ? known : behind;
            for (; blocks > 0; blocks--)
            {
                result[^blocks] = result[^blocks] with { Rank = rank, Before = counts.GetValueOrDefault(rank) };
            }

            if (isReplaced)
            {
                continue;
            }

            behind = rank;

            Add(payload, rank);
        }

        // The sort of a list is not stable; the last member is the order of the file.
        result.Sort(static (x, y) => (x.Rank, x.Before, x.Order).CompareTo((y.Rank, y.Before, y.Order)));
        return result;

        void Add(PreservedPayload payload, int rank)
        {
            result.Add(new Kept(payload, rank, counts.GetValueOrDefault(rank), result.Count));
        }
    }

    private string? GetName(PreservedPayload payload)
    {
        return ChartExNamespaces.GetName(_writer.RootNamespace, payload.NamespaceUri ?? string.Empty, payload.LocalName ?? string.Empty);
    }

    // Before is how many children of the same place come in front of the content.
    private readonly record struct Kept(PreservedPayload Payload, int Rank, int Before, int Order);
}
