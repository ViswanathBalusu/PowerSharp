// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Receives what the writers of the ODF parts cannot write as it is (spec 23 section 8.2, FR-ODP-400). By default a loss is reported as a diagnostic at once; while a
/// save is planned (<see cref="OdfConversionPlanner"/>) the losses are collected with the element they belong to.
/// </summary>
/// <remarks>An object belongs to one save and is not thread-safe.</remarks>
internal sealed class OdfSaveLosses
{
    private static readonly Dictionary<string, Rule> s_rules = new(StringComparer.Ordinal)
    {
        ["PS2305"] = new("odf.omitted", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2325"] = new("odf.text", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest form"),
        ["PS2326"] = new("text.list", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest bullet or numbering"),
        ["PS2334"] = new("signature", ConversionLossKind.Dropped, LossSeverity.Major, "omitted: the document is written anew"),
        ["PS2340"] = new("theme", ConversionLossKind.Flattened, LossSeverity.Info, "resolved to fixed colors and typefaces"),
        ["PS2341"] = new("layouts", ConversionLossKind.Flattened, LossSeverity.Info, "written as master pages"),
        ["PS2342"] = new("effect", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted, or written as the nearest shadow"),
        ["PS2343"] = new("fill.gradient", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest gradient"),
        ["PS2344"] = new("fill.pattern", ConversionLossKind.Approximated, LossSeverity.Info, "written as a bitmap fill"),
        ["PS2345"] = new("line", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest line"),
        ["PS2346"] = new("text", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest formatting"),
        ["PS2347"] = new("smartArt", ConversionLossKind.Flattened, LossSeverity.Major, "written as shapes or as a picture"),
        ["PS2348"] = new("chart", ConversionLossKind.Rasterized, LossSeverity.Major, "written as a picture"),
        ["PS2349"] = new("math", ConversionLossKind.Approximated, LossSeverity.Major, "written as text, a formula or a picture"),
        ["PS2350"] = new("media.options", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2351"] = new("table.style", ConversionLossKind.Flattened, LossSeverity.Info, "written as the formatting of the cells"),
        ["PS2352"] = new("sections", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2353"] = new("comment.reply", ConversionLossKind.Flattened, LossSeverity.Minor, "written as comments of their own"),
        ["PS2354"] = new("animation", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest animation, or left out"),
        ["PS2355"] = new("transition", ConversionLossKind.Approximated, LossSeverity.Minor, "mapped to the nearest transition, or left out"),
        ["PS2356"] = new("customXml", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2357"] = new("tags", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2358"] = new("vba", ConversionLossKind.Dropped, LossSeverity.Major, "omitted"),
        ["PS2359"] = new("graphicFrame", ConversionLossKind.Rasterized, LossSeverity.Major, "written as a picture"),
        ["PS2360"] = new("placeholder.type", ConversionLossKind.Approximated, LossSeverity.Minor, "written as the nearest placeholder class"),
        ["PS2361"] = new("action", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2362"] = new("font.embedded", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
        ["PS2363"] = new("signature", ConversionLossKind.Dropped, LossSeverity.Major, "omitted"),
        ["PS2364"] = new("sensitivityLabel", ConversionLossKind.Approximated, LossSeverity.Info, "kept as custom properties"),
        ["PS2365"] = new("chart.workbook", ConversionLossKind.Dropped, LossSeverity.Info, "omitted; the values are kept"),
        ["PS2366"] = new("flip", ConversionLossKind.Dropped, LossSeverity.Minor, "omitted"),
    };

    private readonly OperationScope _scope;
    private readonly bool _collects;
    private readonly List<Entry> _entries = [];
    private readonly Dictionary<Key, Entry> _byKey = [];
    private readonly HashSet<string> _codes = new(StringComparer.Ordinal);
    private ModelNode? _element;

    /// <summary>Initializes an object that reports every loss to the diagnostics at once.</summary>
    /// <param name="scope">The operation.</param>
    public OdfSaveLosses(OperationScope scope)
        : this(scope, collects: false)
    {
    }

    private OdfSaveLosses(OperationScope scope, bool collects)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _scope = scope;
        _collects = collects;
    }

    /// <summary>Gets the losses that were collected so far.</summary>
    public int Count => _entries.Count;

    /// <summary>Creates an object that collects the losses for a plan.</summary>
    /// <param name="scope">The operation, for the diagnostics that are not losses.</param>
    /// <returns>The object.</returns>
    public static OdfSaveLosses CreateCollector(OperationScope scope)
    {
        return new OdfSaveLosses(scope, collects: true);
    }

    /// <summary>Makes an element the one that the next losses belong to.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The element before it, to be given to <see cref="Leave"/>.</returns>
    public ModelNode? Enter(ModelNode? element)
    {
        ModelNode? before = _element;
        _element = element ?? before;
        return before;
    }

    /// <summary>Goes back to the element before.</summary>
    /// <param name="before">What <see cref="Enter"/> gave.</param>
    public void Leave(ModelNode? before)
    {
        _element = before;
    }

    /// <summary>Reports a loss.</summary>
    /// <param name="descriptor">The diagnostic of the loss.</param>
    /// <param name="deduplicationKey">What it is about; a diagnostic with the same key is delivered once.</param>
    public void Report(DiagnosticDescriptor descriptor, string? deduplicationKey = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (!_collects || !s_rules.TryGetValue(descriptor.Code.Value, out Rule? rule))
        {
            _scope.Diagnostics.Report(descriptor, deduplicationKey: deduplicationKey);
            return;
        }

        Add(descriptor.Code.Value, rule.Kind, rule.Severity, FeatureOf(rule, deduplicationKey), rule.Action);
    }

    /// <summary>Reports a loss whose handling is not the usual one of its code, for example a graphic frame that has no picture and is left out.</summary>
    /// <param name="descriptor">The diagnostic of the loss.</param>
    /// <param name="kind">What happens to the feature.</param>
    /// <param name="severity">How much of it is lost.</param>
    /// <param name="feature">The feature.</param>
    /// <param name="action">What was done.</param>
    public void Report(DiagnosticDescriptor descriptor, ConversionLossKind kind, LossSeverity severity, string feature, string action)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (_collects)
        {
            Add(descriptor.Code.Value, kind, severity, feature, action);
        }
        else
        {
            _scope.Diagnostics.Report(descriptor, deduplicationKey: feature);
        }
    }

    /// <summary>Makes the report of what was collected, with the omissions of the target profile.</summary>
    /// <param name="sourceFormat">The format that the presentation was read from.</param>
    /// <param name="profile">The profile that the parts were written with.</param>
    /// <returns>The report.</returns>
    public ConversionReport Build(DocumentFormat sourceFormat, OdfTargetProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var builder = new ConversionReportBuilder();
        foreach (ConversionLoss loss in List(profile))
        {
            builder.Add(loss);
        }

        return builder.Build(sourceFormat, profile.Format);
    }

    /// <summary>Lists what was collected, one loss for each element, code and feature, with the omissions of the target profile. The report merges the elements.</summary>
    /// <param name="profile">The profile that the parts were written with.</param>
    /// <returns>The losses in the order in which the writers met them.</returns>
    public IReadOnlyList<ConversionLoss> List(OdfTargetProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var losses = new List<ConversionLoss>(_entries.Count);
        foreach (Entry entry in _entries)
        {
            ElementRef? target = null;
            for (ModelNode? node = entry.Key.Element; node is not null && target is null; node = node.Parent)
            {
                target = ElementRef.TryOf(node, out ElementRef? found) ? found : null;
            }

            losses.Add(new ConversionLoss(entry.Key.Code, entry.Kind, entry.Severity, entry.Key.Feature, target, entry.Occurrences, entry.Action));
        }

        foreach (ConversionLoss omission in profile.GetOmissions())
        {
            // Animations, transitions and replies are counted by the profile too; the entries here know the slide.
            if (!(omission.Code is "PS2353" or "PS2354" or "PS2355" && _codes.Contains(omission.Code)))
            {
                losses.Add(omission);
            }
        }

        return losses;
    }

    // "odf.table.dash" is the feature "table.dash"; what follows a colon is the name of one thing in the presentation.
    private static string FeatureOf(Rule rule, string? key)
    {
        if (string.IsNullOrEmpty(key))
        {
            return rule.Feature;
        }

        int colon = key.IndexOf(':', StringComparison.Ordinal);
        string name = colon < 0 ? key : key[..colon];
        return name.StartsWith("odf.", StringComparison.Ordinal) && name.Length > 4 ? name[4..] : name;
    }

    private void Add(string code, ConversionLossKind kind, LossSeverity severity, string feature, string action)
    {
        var key = new Key(_element, code, feature);
        if (_byKey.TryGetValue(key, out Entry? entry))
        {
            entry.Occurrences += entry.Occurrences < int.MaxValue ? 1 : 0;
            return;
        }

        entry = new Entry(key, kind, severity, action);
        _byKey.Add(key, entry);
        _entries.Add(entry);
        _ = _codes.Add(code);
    }

    private readonly record struct Key(ModelNode? Element, string Code, string Feature);

    private sealed record Rule(string Feature, ConversionLossKind Kind, LossSeverity Severity, string Action);

    private sealed class Entry(Key key, ConversionLossKind kind, LossSeverity severity, string action)
    {
        public Key Key { get; } = key;

        public ConversionLossKind Kind { get; } = kind;

        public LossSeverity Severity { get; } = severity;

        public string Action { get; } = action;

        public int Occurrences { get; set; } = 1;
    }
}
