// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>What <see cref="BodyPropertiesReader.Read"/> read that <see cref="TextBodyProperties"/> cannot hold yet.</summary>
/// <param name="WarpGuides">
/// The adjustment guides of <c>a:prstTxWarp/a:avLst</c> in file order; empty when the element has none or the body declares no warp. The model has no slot for them until its
/// <c>TextWarp</c> exists (see the remarks of <see cref="TextBodyProperties"/>), so the caller that owns the body keeps them.
/// </param>
internal readonly record struct BodyPropertiesReadResult(IReadOnlyList<GeometryGuide> WarpGuides)
{
    /// <summary>Gets the result of a body without warp guides.</summary>
    public static BodyPropertiesReadResult None => new([]);
}

/// <summary>
/// Reads <c>a:bodyPr</c> (<c>CT_TextBodyProperties</c>) into a <see cref="TextBodyProperties"/> (spec 11 section 5.1, SR-TXT-001 to SR-TXT-017, SR-TXT-021 to SR-TXT-026,
/// SR-TXT-028, SR-TXT-162, SR-TXT-163, SR-TXT-164).
/// </summary>
/// <remarks>
/// <para>
/// <b>Position.</b> <see cref="Read"/> is called with the reader on the start tag of the <c>a:bodyPr</c> element, as the reader of a text body (T11.02.07) finds it as the
/// first child of <c>p:txBody</c> or <c>a:txBody</c>; it returns with the reader on the end tag of the element, or on its start tag when the element is empty. A text body
/// without <c>a:bodyPr</c> is repaired with empty properties by the caller, which reports it with <see cref="ReportMissing"/> (SR-TXT-001).
/// </para>
/// <para>
/// <b>Attributes.</b> The 19 attributes map as spec 11 section 5.1 says; an attribute that is not there stays undeclared (<see langword="null"/>), and a value that is not of its
/// type is reported by the value reader (PS0410, PS0414, PS0418) and left undeclared. A value outside the range of its type is clamped with PS1103: <c>numCol</c> into 1 to 16, <c>spcCol</c> to zero or
/// more, <c>fontScale</c> into 1 % to 100 % and <c>lnSpcReduction</c> into 0 % to 13200 % (SR-TXT-009, SR-TXT-162); the lexical value of the file is kept for the writer
/// (<see cref="TextValueForms"/>). A negative inset is kept (FR-TXT-021). A token that is not in the
/// schema is kept as an unknown member with its token and reported with PS1103 (SR-TXT-167). The percentages <c>fontScale</c> and <c>lnSpcReduction</c> are read as integers of 1/1,000
/// percent or as percent strings in either conformance class (SR-TXT-160).
/// </para>
/// <para>
/// <b>Children.</b> The autofit choice (<c>a:noAutofit</c>, <c>a:normAutofit</c> or <c>a:spAutoFit</c>) and the warp (<c>a:prstTxWarp</c>) are read; a second autofit choice or a second warp is
/// dropped with PS1103, the first stays (SR-TXT-024). <c>a:scene3d</c>, <c>a:sp3d</c>, <c>a:flatTx</c> and every other child, in any namespace, are kept as raw XML at the
/// position among the mapped children where they stood (FR-TXT-029, SR-TXT-164) until T11.28.04 maps the 3D elements; <c>a:extLst</c> is read by the extension list handler, which keeps
/// every extension at the extension-list anchor (SR-TXT-028). Unknown attributes, in any namespace, are kept at the attributes anchor (SR-TXT-163). Both need a recorder; without
/// one they are dropped.
/// </para>
/// <para>
/// <b>Warp.</b> <c>a:prstTxWarp@prst</c> becomes <see cref="TextBodyProperties.WarpPreset"/> (an unknown token is kept as <see cref="TextWarpPreset.Unknown"/> with its token, SR-TXT-025),
/// and the guides of <c>a:avLst</c> go to <see cref="BodyPropertiesReadResult.WarpGuides"/> with the formula text of the file kept (SR-TXT-026); a guide without a name or with a formula that does not
/// parse is dropped with PS1103, and more guides than <c>MaxGeometryGuides</c> fail the load with the limit failure of chapter 05. A <c>prstTxWarp</c> without <c>prst</c> is dropped with PS1103. Unknown attributes and children of the
/// autofit and warp elements are not kept: those elements are values of the model, not nodes that can hold payloads.
/// </para>
/// </remarks>
internal static class BodyPropertiesReader
{
    private const string BodyPr = "bodyPr";
    private const string PercentageFontScale = "ST_TextFontScalePercentOrPercentString";
    private const string PercentageSpacing = "ST_TextSpacingPercentOrPercentString";

    /// <summary>The slot of <c>a:normAutofit@fontScale</c> on the body properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    internal const string FontScaleSlot = "normAutofit@fontScale";

    /// <summary>The slot of <c>a:normAutofit@lnSpcReduction</c> on the body properties, for its lexical value (<see cref="TextValueForms"/>).</summary>
    internal const string LineSpacingReductionSlot = "normAutofit@lnSpcReduction";

    private static readonly FrozenSet<string> s_attributes = new[]
    {
        "rot", "spcFirstLastPara", "vertOverflow", "horzOverflow", "vert", "wrap", "lIns", "tIns", "rIns", "bIns", "numCol", "spcCol", "rtlCol",
        "fromWordArt", "anchor", "anchorCtr", "forceAA", "upright", "compatLnSpc",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Reports PS1101 for a text body that has no <c>a:bodyPr</c>, which the reader of the body repairs with empty properties (SR-TXT-001).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start or end tag of the text body.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    public static void ReportMissing(PptxReadContext context, PptxPartReader reader)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        context.Scope.Diagnostics.Report(
            DiagnosticDescriptors.TextBodyWithoutBodyPrOrWithout,
            reader.CurrentLocation(),
            default,
            string.Concat(reader.LocalName, ":", BodyPr));
    }

    /// <summary>Reads the <c>a:bodyPr</c> element that the reader is on into body properties.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag of the element. On return it is on the end tag of the element, or on its start tag when the element is empty.</param>
    /// <param name="target">The properties that receive the declared values; the members that the element does not declare keep their value.</param>
    /// <param name="recorder">The recorder of the part, which keeps what no mapper reads on <paramref name="target"/>, or <see langword="null"/> to drop it.</param>
    /// <returns>What the properties cannot hold yet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/>, <paramref name="reader"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The reader is not on the start tag of an element.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The warp has more guides than <c>MaxGeometryGuides</c>.</exception>
    public static BodyPropertiesReadResult Read(PptxReadContext context, PptxPartReader reader, TextBodyProperties target, PreservedXmlRecorder? recorder = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(target);
        _ = reader.MoveToElement();
        if (reader.NodeType != XmlNodeType.Element)
        {
            throw new ArgumentException("The reader must be on the start tag of a:bodyPr.", nameof(reader));
        }

        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        var parent = new TextReadSupport.ParentElement(reader.NamespaceURI, reader.LocalName);
        var values = new PptxValueReader(context, reader);
        ReadAttributes(context, reader, values, target);

        var tracker = new TextReadSupport.ChildTracker();
        using PreservedXmlRecorder.FrameScope frame = recorder is null ? default : recorder.Enter(target, tracker.Map);
        _ = recorder?.RecordUnknownAttributes(static (ns, local) => ns.Length == 0 && s_attributes.Contains(local));
        if (isEmpty)
        {
            return BodyPropertiesReadResult.None;
        }

        var guides = new List<GeometryGuide>();
        bool hasAutofit = false;
        bool hasWarp = false;
        int index = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            if (TextReadSupport.IsDrawingMl(reader, "prstTxWarp"))
            {
                if (hasWarp)
                {
                    TextReadSupport.ReportInvalidElement(context, reader, "duplicate");
                }
                else
                {
                    hasWarp = true;
                    if (ReadWarp(context, reader, target, guides))
                    {
                        tracker.Add(index);
                    }
                }
            }
            else if (IsAutofit(reader))
            {
                if (hasAutofit)
                {
                    TextReadSupport.ReportInvalidElement(context, reader, "duplicate");
                }
                else
                {
                    hasAutofit = true;
                    ReadAutofit(context, reader, values, target);
                    tracker.Add(index);
                }
            }
            else if (recorder is not null && TextReadSupport.IsDrawingMl(reader, PptxNames.ExtLst))
            {
                _ = ExtensionListHandler.Default.Read(context, reader, recorder, parent.Namespace, parent.LocalName, target);
            }
            else
            {
                TextReadSupport.Preserve(recorder, reader, parent, index);
            }

            TextReadSupport.FinishChild(reader, childDepth);
            index++;
        }

        return guides.Count == 0 ? BodyPropertiesReadResult.None : new BodyPropertiesReadResult(guides);
    }

    private static bool IsAutofit(PptxPartReader reader)
    {
        return TextReadSupport.IsDrawingMl(reader, "noAutofit")
            || TextReadSupport.IsDrawingMl(reader, "normAutofit")
            || TextReadSupport.IsDrawingMl(reader, "spAutoFit");
    }

    private static void ReadAttributes(PptxReadContext context, PptxPartReader reader, PptxValueReader values, TextBodyProperties target)
    {
        if (values.TryReadAngle("rot", AngleType.Angle, out Angle rotation))
        {
            target.Rotation = rotation;
        }

        if (values.TryReadBoolean("spcFirstLastPara", out bool spaceFirstLast))
        {
            target.SpaceFirstLastParagraph = spaceFirstLast;
        }

        if (TextReadSupport.ReadToken(context, reader, "vertOverflow") is { } vertOverflow)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "vertOverflow", TextTokens.VerticalOverflow, vertOverflow);
            target.SetVerticalOverflowToken(vertOverflow);
        }

        if (TextReadSupport.ReadToken(context, reader, "horzOverflow") is { } horzOverflow)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "horzOverflow", TextTokens.HorizontalOverflow, horzOverflow);
            target.SetHorizontalOverflowToken(horzOverflow);
        }

        if (TextReadSupport.ReadToken(context, reader, "vert") is { } vert)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "vert", TextTokens.VerticalText, vert);
            target.SetVerticalTypeToken(vert);
        }

        if (TextReadSupport.ReadToken(context, reader, "wrap") is { } wrap)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "wrap", TextTokens.Wrapping, wrap);
            target.SetWrapToken(wrap);
        }

        ReadInsets(values, target);

        if (TextValueForms.TryReadInteger(context, reader, values, "numCol", 1, 16, out long columns, new(target, "numCol")))
        {
            target.ColumnCount = (int)columns;
        }

        if (TextValueForms.TryReadLength(context, reader, values, "spcCol", 0, int.MaxValue, out Length spacing, new(target, "spcCol")))
        {
            target.ColumnSpacing = spacing;
        }

        if (values.TryReadBoolean("rtlCol", out bool rightToLeftColumns))
        {
            target.RightToLeftColumns = rightToLeftColumns;
        }

        if (values.TryReadBoolean("fromWordArt", out bool fromWordArt))
        {
            target.FromWordArt = fromWordArt;
        }

        if (TextReadSupport.ReadToken(context, reader, "anchor") is { } anchor)
        {
            TextReadSupport.NoteUnknownToken(context, reader, "anchor", TextTokens.Anchor, anchor);
            target.SetAnchorToken(anchor);
        }

        if (values.TryReadBoolean("anchorCtr", out bool anchorCenter))
        {
            target.AnchorCenter = anchorCenter;
        }

        if (values.TryReadBoolean("forceAA", out bool forceAntialias))
        {
            target.ForceAntialias = forceAntialias;
        }

        if (values.TryReadBoolean("upright", out bool upright))
        {
            target.Upright = upright;
        }

        if (values.TryReadBoolean("compatLnSpc", out bool compatibleLineSpacing))
        {
            target.CompatibleLineSpacing = compatibleLineSpacing;
        }
    }

    // The four insets are one mutation of the model; a negative inset is kept as the file declares it (FR-TXT-021).
    private static void ReadInsets(PptxValueReader values, TextBodyProperties target)
    {
        Length? left = target.InsetLeft;
        Length? top = target.InsetTop;
        Length? right = target.InsetRight;
        Length? bottom = target.InsetBottom;
        bool declared = false;
        if (values.TryReadCoordinate("lIns", CoordinateType.Coordinate32, out Length l))
        {
            left = l;
            declared = true;
        }

        if (values.TryReadCoordinate("tIns", CoordinateType.Coordinate32, out Length t))
        {
            top = t;
            declared = true;
        }

        if (values.TryReadCoordinate("rIns", CoordinateType.Coordinate32, out Length r))
        {
            right = r;
            declared = true;
        }

        if (values.TryReadCoordinate("bIns", CoordinateType.Coordinate32, out Length b))
        {
            bottom = b;
            declared = true;
        }

        if (declared)
        {
            target.LoadInsets(left, top, right, bottom);
        }
    }

    // The reader is on the autofit element. normAutofit declares fontScale and lnSpcReduction only when it has them (SR-TXT-022).
    private static void ReadAutofit(PptxReadContext context, PptxPartReader reader, PptxValueReader values, TextBodyProperties target)
    {
        if (TextReadSupport.IsDrawingMl(reader, "noAutofit"))
        {
            target.Autofit = new Autofit.None();
        }
        else if (TextReadSupport.IsDrawingMl(reader, "spAutoFit"))
        {
            target.Autofit = new Autofit.Shape();
        }
        else
        {
            Ratio? fontScale = null;
            Ratio? lineSpacingReduction = null;
            if (TextValueForms.TryReadPercentage(
                    context, reader, values, "fontScale", PercentageFontScale, TextValueChecks.MinFontScaleUnits, TextValueChecks.MaxFontScaleUnits, out Ratio scale, new(target, FontScaleSlot)))
            {
                fontScale = scale;
            }

            if (TextValueForms.TryReadPercentage(
                    context, reader, values, "lnSpcReduction", PercentageSpacing, 0, TextValueChecks.MaxSpacingPercentUnits, out Ratio reduction, new(target, LineSpacingReductionSlot)))
            {
                lineSpacingReduction = reduction;
            }

            target.Autofit = new Autofit.Normal(fontScale, lineSpacingReduction);
        }
    }

    // The reader is on a:prstTxWarp. Returns whether the warp was mapped; a warp without a preset is dropped.
    private static bool ReadWarp(PptxReadContext context, PptxPartReader reader, TextBodyProperties target, List<GeometryGuide> guides)
    {
        int depth = reader.Depth;
        bool isEmpty = reader.IsEmptyElement;
        string? preset = TextReadSupport.ReadToken(context, reader, "prst");
        if (preset is null)
        {
            if (reader.GetAttribute("prst") is null)
            {
                TextReadSupport.ReportInvalidValue(context, reader, "prst");
            }

            return false;
        }

        TextReadSupport.NoteUnknownToken(context, reader, "prst", TextTokens.WarpPreset, preset);
        target.SetWarpPresetToken(preset);
        if (isEmpty)
        {
            return true;
        }

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            if (TextReadSupport.IsDrawingMl(reader, "avLst"))
            {
                ReadGuides(context, reader, guides);
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }

        return true;
    }

    // The reader is on a:avLst: every a:gd child is a guide of the warp (SR-TXT-026), in file order. The guides count against MaxGeometryGuides before they are kept.
    private static void ReadGuides(PptxReadContext context, PptxPartReader reader, List<GeometryGuide> guides)
    {
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        long limit = context.Scope.Limits.MaxGeometryGuides;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                break;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            int childDepth = reader.Depth;
            if (TextReadSupport.IsDrawingMl(reader, "gd"))
            {
                if (guides.Count >= limit)
                {
                    context.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxGeometryGuides, limit, guides.Count + 1L, reader.CurrentLocation());
                }

                string? name = reader.GetAttribute("name");
                string? formula = reader.GetAttribute("fmla");
                if (name is null || formula is null || !GuideFormula.TryParse(formula, out GuideFormula? parsed))
                {
                    TextReadSupport.ReportInvalidElement(context, reader, "guide");
                }
                else
                {
                    guides.Add(new GeometryGuide(name, parsed));
                }
            }

            TextReadSupport.FinishChild(reader, childDepth);
        }
    }
}
