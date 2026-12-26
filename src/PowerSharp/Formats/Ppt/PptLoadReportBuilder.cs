// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt;

/// <summary>
/// The shadow types of the legacy Shadow Style property set of a PPT shape (spec 22 section 4.5, FR-PPT-143). Only the offset shadow has an
/// exact equivalent in the model; the others are approximated as outer shadows.
/// </summary>
internal enum PptLegacyShadowType
{
    /// <summary>A plain offset shadow: it maps to an outer shadow exactly and is not reported.</summary>
    Offset = 0,

    /// <summary>A double shadow.</summary>
    Double = 1,

    /// <summary>A rich shadow.</summary>
    Rich = 2,

    /// <summary>A shadow with a perspective matrix.</summary>
    Perspective = 3,

    /// <summary>An emboss shadow.</summary>
    Emboss = 4,
}

/// <summary>
/// Collects the approximations that the PPT reader applies while it maps the file to the model and builds the load-side
/// <see cref="ConversionReport"/> (spec 22 IR-PPT-004, FR-PPT-371): <c>text.emboss</c>, <c>effect.legacy3d</c>, <c>shadow.legacyType</c>,
/// <c>field.customDateFormat</c>, <c>diagram.legacy</c> and PICT pictures.
/// </summary>
/// <remarks>
/// <para>
/// The mappers of the reader call one collection point per feature at the place where they apply the approximation, with the ref of the element
/// that was approximated (or <see langword="null"/> when the element has no ref yet). The builder is a no-op when <c>ReportConversion</c> is not
/// set, so the mappers call it without a check and the load report is then empty (IR-PPT-004). The report names the PPT format as its source and
/// <see cref="DocumentFormat.Unknown"/> as its target, because the in-memory model has no document format.
/// </para>
/// <para>
/// The preserved values themselves (the emboss flag, the legacy 3D values, the date format string) are kept by the mappers as preserved PPT data
/// and never enter the report, which holds no document text (spec 22 section 3.3). The builder reports data only; it does not send diagnostics.
/// Features that the model holds exactly (an offset shadow, an ordinary date format) are not reported.
/// </para>
/// <para>
/// The codes are those of the closest entries of the code table of spec 22 section 8.2, because the table has no entry for a load-side
/// approximation: <c>PS2250</c> (text property approximated) for the emboss flag and the custom date format, <c>PS2241</c> (shape effect
/// approximated) for the legacy 3D and shadow types, <c>PS2205</c> (record preserved) for a legacy diagram and <c>PS2219</c> for a PICT picture.
/// The type is not thread-safe: one load is built by one thread.
/// </para>
/// </remarks>
internal sealed class PptLoadReportBuilder
{
    /// <summary>The feature key of the <c>emboss</c> character flag, which the model cannot hold (FR-PPT-100).</summary>
    internal const string EmbossFeature = "text.emboss";

    /// <summary>The feature key of 3D Object and 3D Style properties, approximated as 3D settings (FR-PPT-144).</summary>
    internal const string Legacy3DFeature = "effect.legacy3d";

    /// <summary>The feature key of the shadow types that are approximated as outer shadows (FR-PPT-143).</summary>
    internal const string LegacyShadowFeature = "shadow.legacyType";

    /// <summary>The feature key of a custom date format that maps to the nearest predefined format (FR-PPT-106).</summary>
    internal const string CustomDateFormatFeature = "field.customDateFormat";

    /// <summary>The feature key of a PowerPoint 2002 diagram or organization chart mapped to a group (FR-PPT-156).</summary>
    internal const string LegacyDiagramFeature = "diagram.legacy";

    /// <summary>The feature key of a PICT picture that is kept without decoding (FR-PPT-175).</summary>
    internal const string PictFeature = "picture.pict";

    private const string TextPropertyCode = "PS2250";
    private const string ShapeEffectCode = "PS2241";
    private const string PreservedRecordCode = "PS2205";
    private const string PictCode = "PS2219";

    private readonly ConversionReportBuilder _losses = new();
    private readonly List<(ModelNode Node, Action<PptLoadReportBuilder, ElementRef?> Report)> _later = [];
    private readonly Dictionary<ModelNode, ImmutableArray<string>> _approximated = new(ReferenceEqualityComparer.Instance);
    private ModelNode? _element;
    private readonly DocumentFormat _sourceFormat;

    /// <summary>Initializes a builder for one load.</summary>
    /// <param name="sourceFormat"><see cref="DocumentFormat.Ppt"/>, <see cref="DocumentFormat.Pps"/> or <see cref="DocumentFormat.Pot"/>: the format of the file.</param>
    /// <param name="enabled">The <c>ReportConversion</c> option of the load; when <see langword="false"/> every collection point does nothing.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sourceFormat"/> is not a binary PowerPoint format.</exception>
    internal PptLoadReportBuilder(DocumentFormat sourceFormat, bool enabled)
    {
        if (sourceFormat is not (DocumentFormat.Ppt or DocumentFormat.Pps or DocumentFormat.Pot))
        {
            throw new ArgumentOutOfRangeException(nameof(sourceFormat), sourceFormat, "The source format of a PPT load report must be Ppt, Pps or Pot.");
        }

        _sourceFormat = sourceFormat;
        IsEnabled = enabled;
    }

    /// <summary>Gets a value indicating whether the builder collects losses (the <c>ReportConversion</c> option).</summary>
    internal bool IsEnabled { get; }

    /// <summary>Gets the number of collection calls recorded so far, before aggregation.</summary>
    internal int Count => _losses.Count;

    /// <summary>Creates a builder from the options of a load.</summary>
    /// <param name="sourceFormat">The format of the file.</param>
    /// <param name="options">The options of the load.</param>
    /// <returns>The builder; it collects when <see cref="PptLoadOptions.ReportConversion"/> is set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="sourceFormat"/> is not a binary PowerPoint format.</exception>
    internal static PptLoadReportBuilder For(DocumentFormat sourceFormat, PptLoadOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new PptLoadReportBuilder(sourceFormat, options.ReportConversion);
    }

    /// <summary>Records the <c>emboss</c> character flag of a run, which is preserved but not rendered (FR-PPT-100).</summary>
    /// <param name="target">The ref of the paragraph or shape that holds the run, or <see langword="null"/>.</param>
    /// <param name="occurrences">How many runs the call stands for; at least 1.</param>
    internal void Emboss(ElementRef? target, int occurrences = 1)
    {
        Add(
            TextPropertyCode,
            ConversionLossKind.Approximated,
            LossSeverity.Minor,
            EmbossFeature,
            target,
            "kept as a preserved attribute and drawn as plain text",
            occurrences);
    }

    /// <summary>
    /// Records 3D Object and 3D Style properties that were mapped to the nearest 3D settings, the original values being preserved
    /// (FR-PPT-144).
    /// </summary>
    /// <param name="target">The ref of the shape, or <see langword="null"/>.</param>
    /// <param name="occurrences">How many shapes the call stands for; at least 1.</param>
    internal void LegacyThreeD(ElementRef? target, int occurrences = 1)
    {
        Add(
            ShapeEffectCode,
            ConversionLossKind.Approximated,
            LossSeverity.Minor,
            Legacy3DFeature,
            target,
            "mapped to the nearest 3D settings; the original values are preserved",
            occurrences);
    }

    /// <summary>
    /// Records the shadow type of a shape. An offset shadow maps exactly and is not recorded; the other types are approximated as outer shadows
    /// (FR-PPT-143).
    /// </summary>
    /// <param name="type">The shadow type that the file declares.</param>
    /// <param name="target">The ref of the shape, or <see langword="null"/>.</param>
    /// <param name="occurrences">How many shapes the call stands for; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> is not a defined value.</exception>
    internal void LegacyShadow(PptLegacyShadowType type, ElementRef? target, int occurrences = 1)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The shadow type is not a defined value.");
        }

        if (type == PptLegacyShadowType.Offset)
        {
            return;
        }

        Add(
            ShapeEffectCode,
            ConversionLossKind.Approximated,
            LossSeverity.Minor,
            LegacyShadowFeature,
            target,
            "approximated as an outer shadow",
            occurrences);
    }

    /// <summary>
    /// Records a date-time field whose custom format string (<c>RTFDateTimeMCAtom</c>) was mapped to the nearest predefined format; the string
    /// is preserved (FR-PPT-106).
    /// </summary>
    /// <param name="target">The ref of the paragraph that holds the field, or <see langword="null"/>.</param>
    /// <param name="occurrences">How many fields the call stands for; at least 1.</param>
    internal void CustomDateFormat(ElementRef? target, int occurrences = 1)
    {
        Add(
            TextPropertyCode,
            ConversionLossKind.Approximated,
            LossSeverity.Minor,
            CustomDateFormatFeature,
            target,
            "mapped to the nearest predefined date format; the format string is preserved",
            occurrences);
    }

    /// <summary>
    /// Records a group that carries the Diagram property set (a PowerPoint 2002 diagram or organization chart) and was mapped to a group
    /// shape with the diagram properties preserved (FR-PPT-156).
    /// </summary>
    /// <param name="target">The ref of the group, or <see langword="null"/>.</param>
    /// <param name="occurrences">How many groups the call stands for; at least 1.</param>
    internal void LegacyDiagram(ElementRef? target, int occurrences = 1)
    {
        Add(
            PreservedRecordCode,
            ConversionLossKind.Flattened,
            LossSeverity.Major,
            LegacyDiagramFeature,
            target,
            "mapped to a group shape; the diagram properties are preserved",
            occurrences);
    }

    /// <summary>Records a PICT picture that is kept unchanged with its metafile header and not decoded (FR-PPT-175).</summary>
    /// <param name="target">The ref of the picture, or <see langword="null"/> for a blip that no shape uses.</param>
    /// <param name="occurrences">How many pictures the call stands for; at least 1.</param>
    internal void PictPicture(ElementRef? target, int occurrences = 1)
    {
        Add(
            PictCode,
            ConversionLossKind.Approximated,
            LossSeverity.Info,
            PictFeature,
            target,
            "kept without decoding; the shape preview is rendered",
            occurrences);
    }

    /// <summary>
    /// Reports a loss once the model is built: while a shape is read it is on no slide yet, so that it has no ref.
    /// </summary>
    /// <param name="node">The shape, or a node in it.</param>
    /// <param name="report">Reports the loss for the ref of the shape, which is <see langword="null"/> when the node was not kept.</param>
    internal void Later(ModelNode node, Action<PptLoadReportBuilder, ElementRef?> report)
    {
        if (IsEnabled)
        {
            _later.Add((node, report));
        }
    }

    /// <summary>Gets the shapes and slides with a loss that was reported with <see cref="Later"/>, and the feature keys of each in the order of the report. It is complete after <see cref="Build"/>.</summary>
    internal IReadOnlyDictionary<ModelNode, ImmutableArray<string>> Approximated => _approximated;

    /// <summary>Builds the load report of the losses collected so far (IR-PPT-004).</summary>
    /// <returns>
    /// The aggregated report with the PPT format as its source and <see cref="DocumentFormat.Unknown"/> as its target; an empty report when the
    /// builder is disabled or nothing was collected.
    /// </returns>
    internal ConversionReport Build()
    {
        foreach ((ModelNode node, Action<PptLoadReportBuilder, ElementRef?> report) in _later)
        {
            _element = ElementOf(node);
            report(this, _element is not null && ElementRef.TryOf(_element, out ElementRef? target) ? target : null);
        }

        _element = null;
        _later.Clear();
        return _losses.Build(_sourceFormat, DocumentFormat.Unknown);
    }

    private void Add(string code, ConversionLossKind kind, LossSeverity severity, string feature, ElementRef? target, string action, int occurrences)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(occurrences, 1);
        if (!IsEnabled)
        {
            return;
        }

        _losses.Add(code, kind, severity, feature, target, action, occurrences);
        if (_element is { } element)
        {
            ImmutableArray<string> known = _approximated.GetValueOrDefault(element, []);
            if (!known.Contains(feature))
            {
                _approximated[element] = known.Add(feature);
            }
        }
    }

    // The shape or slide that a node belongs to. A node that was read and not kept, such as binary text whose DrawingML counts instead, belongs to none.
    private static ModelNode? ElementOf(ModelNode node)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (current is Shape or Slide)
            {
                return current;
            }
        }

        return null;
    }
}
