// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes.Geometry;
using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Writes a <see cref="TextBodyProperties"/> as <c>a:bodyPr</c> (<c>CT_TextBodyProperties</c>; spec 11 section 5.1, SR-TXT-001, SR-TXT-018 to SR-TXT-020, SR-TXT-022, SR-TXT-025,
/// SR-TXT-026, SR-TXT-028, SR-TXT-162 to SR-TXT-164, SR-TXT-167), the inverse of <see cref="BodyPropertiesReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Element.</b> <see cref="Write"/> always writes the element, as <c>&lt;a:bodyPr /&gt;</c> when the properties declare nothing and have nothing preserved (SR-TXT-001); the
/// caller starts the text body that holds it and writes it first.
/// </para>
/// <para>
/// <b>Attributes.</b> Only the declared attributes are written, in the order of the schema, whether or not they hold their default (SR-TXT-019): booleans as <c>1</c> and <c>0</c>
/// (SR-TXT-018), lengths as integer EMU, the rotation as integer 1/60,000 degree, percentages as integers in Transitional and the first edition of ECMA-376 and as percent strings in Strict
/// (SR-TXT-160). A token that the model holds as an unknown member is written back as its raw token (SR-TXT-167). The values are those of the model, which the reader clamped into
/// the range of their type; while the model holds the value that the reader clamped, the lexical value of the file is written back instead (SR-TXT-162, <see cref="TextValueForms"/>).
/// Unknown attributes that the reader kept are written after the known ones, at the attributes anchor (SR-TXT-163).
/// </para>
/// <para>
/// <b>Children.</b> In the order of SR-TXT-020: the warp (<c>a:prstTxWarp</c>, with an <c>a:avLst</c> that holds the adjustments of <see cref="TextBodyProperties.Warp"/> in the order they were given, empty when there are none, as
/// PowerPoint writes it), the autofit choice (<c>a:normAutofit</c> with <c>fontScale</c> and <c>lnSpcReduction</c> only when declared), then the preserved content that sits there
/// (<c>a:scene3d</c>, then <c>a:sp3d</c> or <c>a:flatTx</c>, then unknown children; SR-TXT-164) and the extension list last (SR-TXT-028). The preset of an unknown token is written back as the raw token that was read (SR-TXT-025).
/// </para>
/// <para>
/// <b>Preserved content.</b> It needs an emitter that has planned the payloads of <c>source</c> and written the root of the part; without one it is dropped, as the reader drops it
/// without a recorder.
/// </para>
/// </remarks>
internal static class BodyPropertiesWriter
{
    private const string BodyPr = "bodyPr";
    private const string PrstTxWarp = "prstTxWarp";
    private const string AvLst = "avLst";

    private static readonly PptxAttributeOrder s_order = new(
        "rot", "spcFirstLastPara", "vertOverflow", "horzOverflow", "vert", "wrap", "lIns", "tIns", "rIns", "bIns", "numCol", "spcCol", "rtlCol",
        "fromWordArt", "anchor", "anchorCtr", "forceAA", "upright", "compatLnSpc");

    private static readonly PptxAttributeOrder s_warpOrder = new("prst");
    private static readonly PptxAttributeOrder s_guideOrder = new("name", "fmla");
    private static readonly PptxAttributeOrder s_autofitOrder = new("fontScale", "lnSpcReduction");

    /// <summary>Writes the properties as the <c>a:bodyPr</c> element, as a child of the element that the writer has open.</summary>
    /// <param name="writer">The part writer, with the text body element open.</param>
    /// <param name="source">The properties to write.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of <paramref name="source"/> and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="extensionLayout">The order of the extensions as read, or <see langword="null"/>.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="source"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static void Write(
        PptxXmlWriter writer,
        TextBodyProperties source,
        PreservedXmlEmitter? emitter = null,
        ExtensionListLayout? extensionLayout = null,
        string prefix = DrawingColorWriter.DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(prefix);

        writer.StartElement(prefix, BodyPr, s_order);
        WriteAttributes(writer, source);
        ValueElementContent.WriteOwnAttributes(writer, emitter, source);

        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source);
        if (WriteWarp(writer, prefix, source, gaps, emitter))
        {
            gaps.ChildWritten();
        }

        if (WriteAutofit(writer, prefix, source, gaps, emitter))
        {
            gaps.ChildWritten();
        }

        if (source.Scene3D is not null)
        {
            gaps.BeforeChild();
            _ = ThreeDWriter.WriteScene(writer, source.Scene3D, source.SceneDetails, prefix);
            gaps.ChildWritten();
        }

        if (WriteText3D(writer, prefix, source, gaps, emitter))
        {
            gaps.ChildWritten();
        }

        gaps.Finish();
        TextWriteSupport.WriteExtensions(writer, prefix, BodyPr, source, emitter, extensionLayout);
        writer.EndElement();
    }

    private static bool WriteText3D(PptxXmlWriter writer, string prefix, TextBodyProperties source, TextWriteSupport.ChildGaps gaps, PreservedXmlEmitter? emitter)
    {
        switch (source.Text3D)
        {
            case Text3DSpec.Extruded extruded:
                gaps.BeforeChild();
                _ = ThreeDWriter.WriteShape(writer, extruded.Shape, source.ShapeDetails, prefix);
                return true;
            case Text3DSpec.Flat flat:
                gaps.BeforeChild();
                writer.StartElement(prefix, BodyPropertiesReader.FlatText);
                if (flat.Z is { } z)
                {
                    writer.WriteCoordinate("z", z, CoordinateType.Coordinate);
                }

                ValueElementContent.WriteLeaf(writer, emitter, source, BodyPropertiesReader.FlatText);
                writer.EndElement();
                return true;
            default:
                return false;
        }
    }

    private static void WriteAttributes(PptxXmlWriter writer, TextBodyProperties source)
    {
        if (source.Rotation is { } rotation)
        {
            writer.WriteAngle("rot", rotation, AngleType.Angle);
        }

        WriteBoolean(writer, "spcFirstLastPara", source.SpaceFirstLastParagraph);
        TextWriteSupport.WriteToken(writer, "vertOverflow", TextTokens.VerticalOverflow, source.VerticalOverflow, source.VerticalOverflowRawToken);
        TextWriteSupport.WriteToken(writer, "horzOverflow", TextTokens.HorizontalOverflow, source.HorizontalOverflow, source.HorizontalOverflowRawToken);
        TextWriteSupport.WriteToken(writer, "vert", TextTokens.VerticalText, source.VerticalType, source.VerticalTypeRawToken);
        TextWriteSupport.WriteToken(writer, "wrap", TextTokens.Wrapping, source.Wrap, source.WrapRawToken);
        WriteInset(writer, "lIns", source.InsetLeft);
        WriteInset(writer, "tIns", source.InsetTop);
        WriteInset(writer, "rIns", source.InsetRight);
        WriteInset(writer, "bIns", source.InsetBottom);
        if (source.ColumnCount is { } columns)
        {
            TextValueForms.WriteInteger(writer, "numCol", columns, new(source, "numCol"));
        }

        if (source.ColumnSpacing is { } spacing)
        {
            TextValueForms.WriteLength(writer, "spcCol", spacing, CoordinateType.PositiveCoordinate32, new(source, "spcCol"));
        }

        WriteBoolean(writer, "rtlCol", source.RightToLeftColumns);
        WriteBoolean(writer, "fromWordArt", source.FromWordArt);
        TextWriteSupport.WriteToken(writer, "anchor", TextTokens.Anchor, source.Anchor, source.AnchorRawToken);
        WriteBoolean(writer, "anchorCtr", source.AnchorCenter);
        WriteBoolean(writer, "forceAA", source.ForceAntialias);
        WriteBoolean(writer, "upright", source.Upright);
        WriteBoolean(writer, "compatLnSpc", source.CompatibleLineSpacing);
    }

    private static void WriteBoolean(PptxXmlWriter writer, string attribute, bool? value)
    {
        if (value is { } declared)
        {
            writer.WriteBoolean(attribute, declared);
        }
    }

    // A negative inset is written as the file declares it (FR-TXT-021).
    private static void WriteInset(PptxXmlWriter writer, string attribute, Length? value)
    {
        if (value is { } inset)
        {
            writer.WriteCoordinate(attribute, inset, CoordinateType.Coordinate32);
        }
    }

    // Writes the warp when the properties declare one; returns whether it was written.
    private static bool WriteWarp(PptxXmlWriter writer, string prefix, TextBodyProperties source, TextWriteSupport.ChildGaps gaps, PreservedXmlEmitter? emitter)
    {
        if (source.Warp is not { } warp || TextWriteSupport.TokenOf(TextTokens.WarpPreset, warp.Preset, warp.RawToken) is not { } token)
        {
            return false;
        }

        gaps.BeforeChild();
        writer.StartElement(prefix, PrstTxWarp, s_warpOrder);
        writer.WriteAttribute("prst", token);
        ValueElementContent.WriteAttributes(writer, emitter, source, BodyPropertiesReader.WarpPath);
        ValueElementContent.WriteChildren(writer, emitter, source, BodyPropertiesReader.WarpPath, 0);
        writer.StartElement(prefix, AvLst);
        ValueElementContent.WriteAttributes(writer, emitter, source, BodyPropertiesReader.WarpListPath);
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        int count = 0;
        foreach (GeometryGuide guide in warp.Adjustments)
        {
            ValueElementContent.WriteChildren(writer, emitter, source, BodyPropertiesReader.WarpListPath, count++);
            writer.StartElement(prefix, "gd", s_guideOrder);
            writer.WriteAttribute("name", guide.Name);
            writer.WriteAttribute("fmla", guide.Formula.Text);
            ValueElementContent.WriteLeaf(writer, emitter, source, ValueElementContent.Key(BodyPropertiesReader.WarpGuidePath, guide.Name, seen));
            writer.EndElement();
        }

        ValueElementContent.WriteChildren(writer, emitter, source, BodyPropertiesReader.WarpListPath, count, isLast: true);
        writer.EndElement();
        ValueElementContent.WriteChildren(writer, emitter, source, BodyPropertiesReader.WarpPath, 1, isLast: true);
        writer.EndElement();
        return true;
    }

    // Writes the autofit choice when the properties declare one; returns whether it was written. fontScale and lnSpcReduction are written only when declared (SR-TXT-022).
    private static bool WriteAutofit(PptxXmlWriter writer, string prefix, TextBodyProperties source, TextWriteSupport.ChildGaps gaps, PreservedXmlEmitter? emitter)
    {
        if (source.Autofit is not { } autofit)
        {
            return false;
        }

        gaps.BeforeChild();
        string name;
        switch (autofit)
        {
            case Autofit.None:
                name = "noAutofit";
                writer.StartElement(prefix, name);
                break;
            case Autofit.Shape:
                name = "spAutoFit";
                writer.StartElement(prefix, name);
                break;
            case Autofit.Normal normal:
                name = "normAutofit";
                writer.StartElement(prefix, name, s_autofitOrder);
                if (normal.FontScale is { } fontScale)
                {
                    TextValueForms.WritePercentage(writer, "fontScale", fontScale, PercentageType.PositivePercentage, new(source, BodyPropertiesReader.FontScaleSlot));
                }

                if (normal.LineSpacingReduction is { } reduction)
                {
                    TextValueForms.WritePercentage(writer, "lnSpcReduction", reduction, PercentageType.PositivePercentage, new(source, BodyPropertiesReader.LineSpacingReductionSlot));
                }

                break;
            default:
                return false;
        }

        ValueElementContent.WriteLeaf(writer, emitter, source, name);
        writer.EndElement();
        return true;
    }
}
