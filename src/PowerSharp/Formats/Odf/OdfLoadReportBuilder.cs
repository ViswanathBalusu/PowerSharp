// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf;

/// <summary>
/// Collects what a load of an OpenDocument presentation approximated, with the element that it belongs to, into the report of
/// <see cref="Formats.Pptx.LoadReport.Conversion"/> (spec 23 FR-ODP-417, IR-ODP-004).
/// </summary>
/// <remarks>
/// <para>
/// The readers report through <see cref="Report"/>, which gives the diagnostic as before and records the loss. A diagnostic is given once for its key; the report
/// has an entry for every element, with the number of occurrences in it.
/// </para>
/// <para>
/// An element is read before its shape exists, and the shape is given its identifier when it is put on its page. So <see cref="Enter"/> opens a frame for the element,
/// <see cref="SetElement"/> names what the element became, and <see cref="Build"/> asks for the references when the presentation is complete. A loss of an
/// element that has no reference of its own, such as a cell, belongs to the nearest frame around it that has one.
/// </para>
/// </remarks>
internal sealed class OdfLoadReportBuilder
{
    private static readonly Dictionary<string, Rule> s_rules = new(StringComparer.Ordinal)
    {
        ["PS2313"] = new("shape.type", ConversionLossKind.Approximated, LossSeverity.Info, "read as the path that the file gives for the unknown shape type"),
        ["PS2312"] = new("shape.geometry", ConversionLossKind.Approximated, LossSeverity.Minor, "the invalid formula was replaced"),
        ["PS2314"] = new("fill.gradient", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest gradient stops"),
        ["PS2315"] = new("fill.hatch", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest preset pattern"),
        ["PS2316"] = new("line.marker", ConversionLossKind.Approximated, LossSeverity.Info, "mapped to the nearest line end"),
        ["PS2317"] = new("shape.skew", ConversionLossKind.Dropped, LossSeverity.Minor, "the skew was dropped; the box, the rotation and the flip were kept"),
        ["PS2318"] = new("chart", ConversionLossKind.Rasterized, LossSeverity.Major, "the replacement picture of the chart is shown"),
        ["PS2319"] = new("object.document", ConversionLossKind.Approximated, LossSeverity.Info, "kept as an embedded object with its replacement picture"),
        ["PS2320"] = new("picture.svm", ConversionLossKind.Approximated, LossSeverity.Info, "kept without decoding"),
        ["PS2321"] = new("timing.node", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest timing, or left out"),
        ["PS2322"] = new("timing.preset", ConversionLossKind.Approximated, LossSeverity.Info, "kept as a custom effect"),
        ["PS2323"] = new("transition", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest transition"),
        ["PS2324"] = new("notes.layout", ConversionLossKind.Flattened, LossSeverity.Minor, "merged into the one notes master"),
        ["PS2325"] = new("text", ConversionLossKind.Approximated, LossSeverity.Info, "mapped to the nearest setting, or kept as preserved content"),
        ["PS2326"] = new("text.list", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest list level"),
        ["PS2327"] = new("table.structure", ConversionLossKind.Approximated, LossSeverity.Minor, "the rows, columns and spans were made consistent"),
        ["PS2330"] = new("shape.scene3d", ConversionLossKind.Approximated, LossSeverity.Major, "shown as a placeholder; the scene is preserved"),
        ["PS2331"] = new("shape.measure", ConversionLossKind.Flattened, LossSeverity.Minor, "converted to lines and a text box"),
        ["PS2332"] = new("shape.control", ConversionLossKind.Approximated, LossSeverity.Minor, "shown as a placeholder; the element is preserved"),
        ["PS2338"] = new("slide.size", ConversionLossKind.Approximated, LossSeverity.Major, "the size of the first master page is used for all slides"),
        ["PS2339"] = new("shape.stretch", ConversionLossKind.Approximated, LossSeverity.Info, "the stretch points were left out"),
    };

    private readonly OperationScope _scope;
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<(Frame Frame, string Code, string Feature), Entry> _byKey = [];
    private readonly Dictionary<ModelNode, ModelNode> _replacements = new(ReferenceEqualityComparer.Instance);
    private readonly Frame _root = new(null);
    private Frame _current;

    /// <summary>Initializes the collection for one load.</summary>
    /// <param name="scope">The operation, which has the diagnostics.</param>
    /// <param name="enabled">Whether losses are collected (<see cref="OdpLoadOptions.ReportConversion"/>). The diagnostics are given in any case.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal OdfLoadReportBuilder(OperationScope scope, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        _current = _root;
        IsEnabled = enabled;
    }

    /// <summary>Gets a value indicating whether losses are collected.</summary>
    internal bool IsEnabled { get; }

    /// <summary>Gets the number of losses so far.</summary>
    internal int Count => _entries.Count;

    /// <summary>Opens a frame: what is reported until it is left belongs to one element of the file.</summary>
    /// <param name="element">The node of the element, when it is known already.</param>
    /// <returns>The frame before, for <see cref="Leave"/>.</returns>
    internal object Enter(ModelNode? element = null)
    {
        Frame before = _current;
        _current = new Frame(before) { Element = element };
        return before;
    }

    /// <summary>Closes the frame that was opened last.</summary>
    /// <param name="before">What <see cref="Enter"/> gave.</param>
    internal void Leave(object before)
    {
        _current = (Frame)before;
    }

    /// <summary>Names the node that the element of the current frame became. The first one counts: a measure or a caption becomes more than one.</summary>
    /// <param name="element">The node.</param>
    internal void SetElement(ModelNode element)
    {
        if (!ReferenceEquals(_current, _root))
        {
            _current.Element ??= element;
        }
    }

    /// <summary>Says which node stands for one that was only used while reading: a master page is read before its master or layout exists.</summary>
    /// <param name="element">The node that frames were opened with.</param>
    /// <param name="replacement">The node of the presentation.</param>
    internal void Replace(ModelNode element, ModelNode replacement)
    {
        _replacements[element] = replacement;
    }

    /// <summary>Reports a diagnostic and, when its code is one of an approximation, records the loss for the current element.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="location">Where it is.</param>
    /// <param name="deduplicationKey">The key under which the diagnostic is given once; its name says which feature it is.</param>
    internal void Report(DiagnosticDescriptor descriptor, DiagnosticLocation? location = null, string? deduplicationKey = null)
    {
        _scope.Diagnostics.Report(descriptor, location, deduplicationKey: deduplicationKey);
        if (!IsEnabled || !s_rules.TryGetValue(descriptor.Code.Value, out Rule? rule))
        {
            return;
        }

        string feature = FeatureOf(rule, deduplicationKey);
        (Frame, string, string) key = (_current, descriptor.Code.Value, feature);
        if (_byKey.TryGetValue(key, out Entry? entry))
        {
            entry.Occurrences += entry.Occurrences < int.MaxValue ? 1 : 0;
            return;
        }

        entry = new Entry(_current, descriptor.Code.Value, rule, feature);
        _byKey.Add(key, entry);
        _entries.Add(entry);
    }

    /// <summary>Makes the report. The presentation must be complete, so that every element has its reference.</summary>
    /// <param name="sourceFormat">The format of the file.</param>
    /// <returns>The report, whose target format is <see cref="DocumentFormat.Unknown"/>. It is empty when nothing is collected.</returns>
    internal ConversionReport Build(DocumentFormat sourceFormat)
    {
        var losses = new ConversionReportBuilder();
        foreach (Entry entry in _entries)
        {
            losses.Add(entry.Code, entry.Rule.Kind, entry.Rule.Severity, entry.Feature, TargetOf(entry.Frame), entry.Rule.Action, entry.Occurrences);
        }

        return losses.Build(sourceFormat, DocumentFormat.Unknown);
    }

    /// <summary>Lists the features that were approximated by the element they belong to, in the order in which they were found.</summary>
    /// <returns>The features; an element without a reference of its own counts for the nearest one around it that has one.</returns>
    internal IReadOnlyDictionary<ModelNode, ImmutableArray<string>> FeaturesByElement()
    {
        var features = new Dictionary<ModelNode, ImmutableArray<string>>(ReferenceEqualityComparer.Instance);
        foreach (Entry entry in _entries)
        {
            if (Find(entry.Frame) is not ({ } element, _))
            {
                continue;
            }

            ImmutableArray<string> known = features.GetValueOrDefault(element, []);
            if (!known.Contains(entry.Feature))
            {
                features[element] = known.Add(entry.Feature);
            }
        }

        return features;
    }

    // The code PS2325 stands for many features, whose names are in the keys: odf.field.dateFormat, odf.paragraph.tabChar. The names of things in the file, which
    // follow a colon, are not part of the feature.
    private static string FeatureOf(Rule rule, string? key)
    {
        if (rule.Feature == "shape.measure")
        {
            return key == "odf.caption" ? "shape.caption" : rule.Feature;
        }

        if (rule.Feature is not ("text" or "text.list") || key is null || !key.StartsWith("odf.", StringComparison.Ordinal))
        {
            return rule.Feature;
        }

        int end = key.IndexOf(':', StringComparison.Ordinal);
        string name = end < 0 ? key[4..] : key[4..end];
        return name.StartsWith("text", StringComparison.Ordinal) || rule.Feature == "text" ? name : "text." + name;
    }

    private ElementRef? TargetOf(Frame? frame)
    {
        return Find(frame)?.Reference;
    }

    private (ModelNode Element, ElementRef Reference)? Find(Frame? frame)
    {
        for (; frame is not null; frame = frame.Outer)
        {
            for (ModelNode? node = frame.Element is { } element ? _replacements.GetValueOrDefault(element, element) : null; node is not null; node = node.Parent)
            {
                if (ElementRef.TryOf(node, out ElementRef? reference))
                {
                    return (node, reference);
                }
            }
        }

        return null;
    }

    private sealed class Frame(Frame? outer)
    {
        public Frame? Outer { get; } = outer;

        public ModelNode? Element { get; set; }
    }

    private sealed record Rule(string Feature, ConversionLossKind Kind, LossSeverity Severity, string Action);

    private sealed class Entry(Frame frame, string code, Rule rule, string feature)
    {
        public Frame Frame { get; } = frame;

        public string Code { get; } = code;

        public Rule Rule { get; } = rule;

        public string Feature { get; } = feature;

        public int Occurrences { get; set; } = 1;
    }
}
