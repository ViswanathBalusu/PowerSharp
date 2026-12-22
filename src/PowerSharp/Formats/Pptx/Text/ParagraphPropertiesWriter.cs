// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Writes the element that holds the default run properties of a paragraph property set (<c>a:defRPr</c>) from <paramref name="source"/>: the seam through which the writer of run
/// properties (T11.02.06) serves <see cref="ParagraphPropertiesWriter"/>, the counterpart of <see cref="RunPropertiesElementReader"/>.
/// </summary>
/// <param name="writer">The part writer, with the paragraph property element open and its attributes written.</param>
/// <param name="emitter">The emitter of the part, or <see langword="null"/> when preserved content is dropped.</param>
/// <param name="prefix">The prefix of the DrawingML namespace.</param>
/// <param name="elementName">The local name of the element to write, <c>defRPr</c>.</param>
/// <param name="source">The default run properties of the paragraph property set.</param>
/// <returns><see langword="true"/> when the element was written; <see langword="false"/> when the properties declare nothing, have nothing preserved and were not in the file, so that no element was written.</returns>
internal delegate bool RunPropertiesElementWriter(PptxXmlWriter writer, PreservedXmlEmitter? emitter, string prefix, string elementName, RunProperties source);

/// <summary>
/// Writes a <see cref="ParagraphProperties"/> as <c>a:pPr</c>, <c>a:defPPr</c> or <c>a:lvl1pPr</c> to <c>a:lvl9pPr</c> (<c>CT_TextParagraphProperties</c>; spec 11 section 5.2,
/// SR-TXT-040 to SR-TXT-043, SR-TXT-050 to SR-TXT-052, SR-TXT-054, SR-TXT-056 to SR-TXT-062, SR-TXT-162 to SR-TXT-164, SR-TXT-167), the inverse of
/// <see cref="ParagraphPropertiesReader"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Element.</b> <see cref="Write"/> writes the element whatever its name; it is written empty (<c>&lt;a:pPr /&gt;</c>) when the properties declare nothing. Whether a paragraph
/// without declarations gets an <c>a:pPr</c> at all is the choice of the writer of the paragraph (SR-TXT-122).
/// </para>
/// <para>
/// <b>Attributes.</b> Only the declared attributes are written, in the order of the schema, whether or not they hold their default (SR-TXT-019): booleans as <c>1</c> and <c>0</c>, lengths as
/// integer EMU, tokens as the schema token or, for an unknown member, the raw token that was read (SR-TXT-167). The values are those of the model, which the reader clamped into the
/// range of their type; while the model holds the value that the reader clamped, the lexical value of the file is written back instead (SR-TXT-162, <see cref="TextValueForms"/>). Unknown attributes that the reader kept are written
/// after the known ones (SR-TXT-163).
/// </para>
/// <para>
/// <b>Children.</b> In the order of SR-TXT-051: <c>a:lnSpc</c>, <c>a:spcBef</c>, <c>a:spcAft</c> (each in the form that was declared, <c>a:spcPct</c> with the percentage, <c>a:spcPts</c> with
/// 1/100 point), the bullet colour, size, typeface and kind, <c>a:tabLst</c>, <c>a:defRPr</c>, the preserved content in the gaps where it sat (an <c>a:buBlip</c> that the reader kept stays
/// where the kind group is, unless the properties declare a bullet, which replaces it so that no paragraph gets two bullets; SR-TXT-164) and the extension list last (SR-TXT-056). A <see cref="Bullet.Picture"/> is written as <c>a:buBlip</c> through the <see cref="IBlipWriteHost"/> that the caller passes (<see cref="PictureBulletMapping"/>); without a host, or when the save does not write its image, no kind element is written. An <c>a:buAutoNum</c> gets <c>startAt</c> only when it is not 1, because the model cannot tell an absent <c>startAt</c> from 1
/// (SR-TXT-061). Every tab is written with <c>pos</c> and <c>algn</c> (SR-TXT-052); of more than 32 tabs the first 32 are written and PS1104 is reported (SR-TXT-054).
/// </para>
/// <para>
/// <b>Default run properties.</b> <c>a:defRPr</c> is written by the <see cref="RunPropertiesElementWriter"/> that the caller passes; without one nothing is written for the
/// default run properties and only what the reader kept as raw XML is written back.
/// </para>
/// <para>
/// <b>Preserved content.</b> It needs an emitter that has planned the payloads of <c>source</c> and written the root of the part; without one it is dropped, as the reader drops it without a recorder.
/// </para>
/// </remarks>
internal static class ParagraphPropertiesWriter
{
    private const string TabLst = "tabLst";

    private static readonly PptxAttributeOrder s_order = new(
        "marL", "marR", "lvl", "indent", "algn", "defTabSz", "rtl", "eaLnBrk", "fontAlgn", "latinLnBrk", "hangingPunct");

    private static readonly PptxAttributeOrder s_valOrder = new("val");
    private static readonly PptxAttributeOrder s_charOrder = new("char");
    private static readonly PptxAttributeOrder s_autoNumberOrder = new("type", "startAt");
    private static readonly PptxAttributeOrder s_tabOrder = new("pos", "algn");

    /// <summary>Writes the properties as a paragraph property element, as a child of the element that the writer has open.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="scope">The operation, which receives PS1104 when there are more than 32 tabs.</param>
    /// <param name="partName">The name of the part, for the diagnostics.</param>
    /// <param name="elementName">The local name of the element: <c>pPr</c>, <c>defPPr</c> or <c>lvl1pPr</c> to <c>lvl9pPr</c>.</param>
    /// <param name="source">The properties to write.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of <paramref name="source"/> and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="defaultRunProperties">The writer of <c>a:defRPr</c>, or <see langword="null"/> to write none.</param>
    /// <param name="extensionLayout">The order of the extensions as read, or <see langword="null"/>.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="images">The part that is written, for the image of a picture bullet, or <see langword="null"/> to write none.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="emitter"/>, <paramref name="defaultRunProperties"/>, <paramref name="extensionLayout"/> and <paramref name="images"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static void Write(
        PptxXmlWriter writer,
        OperationScope scope,
        string partName,
        string elementName,
        ParagraphProperties source,
        PreservedXmlEmitter? emitter = null,
        RunPropertiesElementWriter? defaultRunProperties = null,
        ExtensionListLayout? extensionLayout = null,
        string prefix = DrawingColorWriter.DefaultPrefix,
        IBlipWriteHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(elementName);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(prefix);

        writer.StartElement(prefix, elementName, s_order);
        WriteAttributes(writer, source);
        _ = emitter?.WriteAttributes(writer.Writer, source);

        // A bullet that the properties declare replaces the a:buBlip that the reader kept: a paragraph is never written with two bullets.
        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source, source.Bullet is null ? null : static payload => IsKeptPictureBullet(payload));
        WriteSpacing(writer, prefix, "lnSpc", source.LineSpacing, source, gaps);
        WriteSpacing(writer, prefix, "spcBef", source.SpaceBefore, source, gaps);
        WriteSpacing(writer, prefix, "spcAft", source.SpaceAfter, source, gaps);
        WriteBulletColor(writer, prefix, source.BulletColor, gaps);
        WriteBulletSize(writer, prefix, source.BulletSize, source, gaps);
        WriteBulletFont(writer, prefix, source.BulletFont, gaps);
        WriteBullet(writer, prefix, source.Bullet, source, gaps, images);
        WriteTabs(writer, scope, partName, prefix, elementName, source.TabStops, gaps);
        if (defaultRunProperties is not null)
        {
            gaps.BeforeChild();
            // Without the object nothing was declared and no element was in the file; reading the getter would create it.
            if (source.DefaultRunPropertiesOrNull is { } run && defaultRunProperties(writer, emitter, prefix, "defRPr", run))
            {
                gaps.ChildWritten();
            }
        }

        gaps.Finish();
        TextWriteSupport.WriteExtensions(writer, prefix, elementName, source, emitter, extensionLayout);
        writer.EndElement();
    }

    private static void WriteAttributes(PptxXmlWriter writer, ParagraphProperties source)
    {
        WriteCoordinate(writer, "marL", source.MarginLeft, source);
        WriteCoordinate(writer, "marR", source.MarginRight, source);
        if (source.Level is { } level)
        {
            TextValueForms.WriteInteger(writer, "lvl", level, new(source, "lvl"));
        }

        WriteCoordinate(writer, "indent", source.Indent, source);
        TextWriteSupport.WriteToken(writer, "algn", TextTokens.Alignment, source.Alignment, source.AlignmentRawToken);

        // A negative default tab size, which the reader keeps (FR-TXT-047), is written as declared.
        WriteCoordinate(writer, "defTabSz", source.DefaultTabSize);
        WriteBoolean(writer, "rtl", source.RightToLeft);
        WriteBoolean(writer, "eaLnBrk", source.EastAsianLineBreak);
        TextWriteSupport.WriteToken(writer, "fontAlgn", TextTokens.FontAlign, source.FontAlignment, source.FontAlignmentRawToken);
        WriteBoolean(writer, "latinLnBrk", source.LatinLineBreak);
        WriteBoolean(writer, "hangingPunct", source.HangingPunctuation);
    }

    private static void WriteBoolean(PptxXmlWriter writer, string attribute, bool? value)
    {
        if (value is { } declared)
        {
            writer.WriteBoolean(attribute, declared);
        }
    }

    // A coordinate attribute; with the node that holds it, the lexical value of a clamped coordinate is written back while unedited (SR-TXT-162).
    private static void WriteCoordinate(PptxXmlWriter writer, string attribute, Length? value, ParagraphProperties? source = null)
    {
        if (value is { } length)
        {
            TextValueForms.WriteLength(writer, attribute, length, CoordinateType.Coordinate32, new(source, attribute));
        }
    }

    // a:lnSpc, a:spcBef and a:spcAft hold one a:spcPct or one a:spcPts, the form that was declared (SR-TXT-050).
    private static void WriteSpacing(PptxXmlWriter writer, string prefix, string element, TextSpacing? value, ParagraphProperties source, TextWriteSupport.ChildGaps gaps)
    {
        if (value is not { } spacing)
        {
            return;
        }

        gaps.BeforeChild();
        writer.StartElement(prefix, element);
        if (spacing.Unit == TextSpacingUnit.Points)
        {
            writer.StartElement(prefix, "spcPts", s_valOrder);
            TextValueForms.WriteInteger(writer, "val", spacing.Points.ToCentipoints(), new(source, ParagraphPropertiesReader.SpacingSlot(element, TextSpacingUnit.Points)));
        }
        else
        {
            writer.StartElement(prefix, "spcPct", s_valOrder);
            TextValueForms.WritePercentage(writer, "val", spacing.Percent, PercentageType.PositivePercentage, new(source, ParagraphPropertiesReader.SpacingSlot(element, TextSpacingUnit.Percent)));
        }

        writer.EndElement();
        writer.EndElement();
        gaps.ChildWritten();
    }

    private static void WriteBulletColor(PptxXmlWriter writer, string prefix, BulletColor? value, TextWriteSupport.ChildGaps gaps)
    {
        if (value is null)
        {
            return;
        }

        gaps.BeforeChild();
        switch (value)
        {
            case BulletColor.Explicit explicitColor:
                writer.StartElement(prefix, "buClr");
                DrawingColorWriter.WriteChoice(writer, explicitColor.Color, prefix);
                writer.EndElement();
                break;
            default:
                writer.StartElement(prefix, "buClrTx");
                writer.EndElement();
                break;
        }

        gaps.ChildWritten();
    }

    private static void WriteBulletSize(PptxXmlWriter writer, string prefix, BulletSize? value, ParagraphProperties source, TextWriteSupport.ChildGaps gaps)
    {
        if (value is null)
        {
            return;
        }

        gaps.BeforeChild();
        switch (value)
        {
            case BulletSize.Percent percent:
                writer.StartElement(prefix, "buSzPct", s_valOrder);
                TextValueForms.WritePercentage(writer, "val", percent.Value, PercentageType.PositivePercentage, new(source, ParagraphPropertiesReader.BulletSizePercentSlot));
                break;
            case BulletSize.Points points:
                writer.StartElement(prefix, "buSzPts", s_valOrder);
                TextValueForms.WriteInteger(writer, "val", points.Value.ToCentipoints(), new(source, ParagraphPropertiesReader.BulletSizePointsSlot));
                break;
            default:
                writer.StartElement(prefix, "buSzTx");
                break;
        }

        writer.EndElement();
        gaps.ChildWritten();
    }

    private static void WriteBulletFont(PptxXmlWriter writer, string prefix, BulletTypeface? value, TextWriteSupport.ChildGaps gaps)
    {
        if (value is null)
        {
            return;
        }

        gaps.BeforeChild();
        if (value is BulletTypeface.Explicit explicitFont)
        {
            TextWriteSupport.WriteFont(writer, prefix, "buFont", explicitFont.Font);
        }
        else
        {
            writer.StartElement(prefix, "buFontTx");
            writer.EndElement();
        }

        gaps.ChildWritten();
    }

    // The a:buBlip that the reader kept as raw XML, because it had no host for the images or the image led nowhere.
    private static bool IsKeptPictureBullet(PreservedPayload payload)
    {
        return payload.Kind == PreservedKind.Element
            && string.Equals(payload.LocalName, "buBlip", StringComparison.Ordinal)
            && (string.Equals(payload.NamespaceUri, OoxmlNamespaces.DrawingMlTransitional, StringComparison.Ordinal)
                || string.Equals(payload.NamespaceUri, OoxmlNamespaces.DrawingMlStrict, StringComparison.Ordinal));
    }

    private static void WriteBullet(PptxXmlWriter writer, string prefix, Bullet? value, ParagraphProperties source, TextWriteSupport.ChildGaps gaps, IBlipWriteHost? images)
    {
        if (value is null)
        {
            return;
        }

        gaps.BeforeChild();
        if (value is Bullet.Picture picture)
        {
            if (PictureBulletMapping.Write(writer, prefix, picture, images))
            {
                gaps.ChildWritten();
            }

            return;
        }

        switch (value)
        {
            case Bullet.Character character:
                writer.StartElement(prefix, "buChar", s_charOrder);
                writer.WriteAttribute("char", character.Char);
                break;
            case Bullet.AutoNumber number:
                writer.StartElement(prefix, "buAutoNum", s_autoNumberOrder);
                writer.WriteAttribute("type", TextWriteSupport.TokenOf(TextTokens.AutoNumber, number.Scheme, number.RawToken) ?? string.Empty);

                // The model cannot tell an absent startAt from 1, so 1 is not written (SR-TXT-061), unless it is the clamp of a value of the file, whose lexical value is written (SR-TXT-162).
                TextValueForms.WriteInteger(writer, "startAt", number.StartAt, new(source, ParagraphPropertiesReader.StartAtSlot), omitWhen: TextValueChecks.MinStartAt);
                break;
            default:
                writer.StartElement(prefix, "buNone");
                break;
        }

        writer.EndElement();
        gaps.ChildWritten();
    }

    // A declared list is written, empty for a declared empty list; no list is written for null (SR-TXT-053).
    private static void WriteTabs(
        PptxXmlWriter writer,
        OperationScope scope,
        string partName,
        string prefix,
        string elementName,
        IReadOnlyList<TabStop>? tabs,
        TextWriteSupport.ChildGaps gaps)
    {
        if (tabs is null)
        {
            return;
        }

        gaps.BeforeChild();
        writer.StartElement(prefix, TabLst);
        int count = Math.Min(tabs.Count, TabStopList.MaxCount);
        for (int i = 0; i < count; i++)
        {
            TabStop tab = tabs[i];
            writer.StartElement(prefix, "tab", s_tabOrder);
            writer.WriteCoordinate("pos", tab.Position, CoordinateType.Coordinate32);
            writer.WriteAttribute("algn", TextWriteSupport.TokenOf(TextTokens.TabAlign, tab.Alignment, tab.RawToken) ?? string.Empty);
            writer.EndElement();
        }

        writer.EndElement();
        if (tabs.Count > TabStopList.MaxCount)
        {
            scope.Diagnostics.Report(
                DiagnosticDescriptors.MoreThan32TabStops,
                new DiagnosticLocation(PartName: partName, XmlPath: string.Concat(elementName, "/", prefix, ":", TabLst)),
                default,
                string.Concat(elementName, ":", TabLst));
        }

        gaps.ChildWritten();
    }
}
