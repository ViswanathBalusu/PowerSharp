// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Writes a <see cref="RunProperties"/> as <c>a:rPr</c>, <c>a:defRPr</c> or <c>a:endParaRPr</c> (<c>CT_TextCharacterProperties</c>; spec 11 section 5.3, SR-TXT-080 to SR-TXT-094,
/// SR-TXT-096, SR-TXT-098 to SR-TXT-103, SR-TXT-162 to SR-TXT-164, SR-TXT-167), the inverse of <see cref="RunPropertiesReader"/>. One writer serves the three element names, as the one
/// model type does.
/// </summary>
/// <remarks>
/// <para>
/// <b>Element.</b> <see cref="Write"/> writes the element whatever its name; it is written empty (<c>&lt;a:rPr /&gt;</c>) when the properties declare nothing, unless the caller asks to
/// leave out an element that has nothing to say (<c>omitWhenEmpty</c>, which <see cref="CreateElementWriter"/> uses for <c>a:defRPr</c>, SR-TXT-055). Whether a run, field, line break
/// or paragraph gets an <c>a:rPr</c> or <c>a:endParaRPr</c> at all is the choice of the writer of the text body (SR-TXT-122).
/// </para>
/// <para>
/// <b>Attributes.</b> Only the declared attributes are written, in the order of the schema, whether or not they hold their default (SR-TXT-019): booleans as <c>1</c> and <c>0</c>
/// (SR-TXT-018), sizes, kerning and spacing as integer 1/100 point, the baseline as an integer of 1/1,000 percent in Transitional and as a percent string in Strict, tokens as the schema
/// token or, for an unknown member, the raw token that was read (SR-TXT-167). The proofing attributes <c>dirty</c>, <c>err</c>, <c>smtClean</c> and <c>smtId</c> are written only when
/// declared, never as their schema defaults (SR-TXT-092). <c>lang</c>, <c>altLang</c> and <c>bmk</c> are written as they are held (SR-TXT-081); a character that XML 1.0 forbids, which only
/// the public <see cref="RunProperties.Bookmark"/> setter can have let in, is replaced by U+FFFD because an <c>xsd:string</c> attribute has no escape for it. The values are those of the
/// model, which the reader clamped into the range of their type; while the model holds the value that the reader clamped, the lexical value of the file is written back instead
/// (SR-TXT-162, <see cref="TextValueForms"/>). Unknown
/// attributes that the reader kept are written after the known ones (SR-TXT-163).
/// </para>
/// <para>
/// <b>Children.</b> In the order of SR-TXT-094: <c>a:ln</c>, the fill choice, the effect choice, <c>a:highlight</c>, <c>a:uLnTx</c> or <c>a:uLn</c>, <c>a:uFillTx</c> or <c>a:uFill</c>,
/// <c>a:latin</c>, <c>a:ea</c>, <c>a:cs</c>, <c>a:sym</c>, <c>a:hlinkClick</c>, <c>a:hlinkMouseOver</c>, <c>a:rtl</c> and <c>a:extLst</c>. The outline, the fill, the effects and the
/// underline line and fill are written by <see cref="RunFormattingMapper"/>; other content that the reader kept is written back in the gaps where it stood (SR-TXT-164). A font is written with <c>typeface</c> and with <c>panose</c>, <c>pitchFamily</c> and <c>charset</c> only when declared; a
/// <c>pitchFamily</c> or <c>charset</c> above 127 is written as the value minus 256, as <c>xsd:byte</c> needs (SR-TXT-099). <c>a:rtl</c> is written with its <c>val</c>, <c>1</c> or <c>0</c>.
/// The extension list comes last, with the preserved extensions in their order (SR-TXT-103).
/// </para>
/// <para>
/// <b>Hyperlinks.</b> They are written by the hyperlink mapping of chapter 07 (SR-TXT-101), which uses the prefix <c>a</c> and needs the prefixes <c>r</c> (and <c>ahyp</c> for a link that
/// takes the colour of the text) declared on the root of the part; <see cref="RegisterNamespaces"/> declares them. The extensions of a hyperlink that the model does not hold come from
/// the caller, who got them from <see cref="RunPropertiesReadResult"/>.
/// </para>
/// <para>
/// <b>Preserved content.</b> It needs an emitter that has planned the payloads of <c>source</c> and written the root of the part; without one it is dropped, as the reader drops it without a
/// recorder.
/// </para>
/// </remarks>
internal static class RunPropertiesWriter
{
    // The attributes of CT_TextCharacterProperties in the order of the schema.
    private static readonly PptxAttributeOrder s_order = new(
        "kumimoji", "lang", "altLang", "sz", "b", "i", "u", "strike", "kern", "cap", "spc", "normalizeH", "baseline", "noProof", "dirty", "err", "smtClean", "smtId", "bmk");

    private static readonly PptxAttributeOrder s_valOrder = new("val");

    /// <summary>
    /// Writes the properties as a run property element, as a child of the element that the writer has open.
    /// </summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="elementName">The local name of the element: <c>rPr</c>, <c>defRPr</c> or <c>endParaRPr</c>.</param>
    /// <param name="source">The properties to write.</param>
    /// <param name="hyperlinkHost">The part that is written, where the relationships of the hyperlinks are added.</param>
    /// <param name="emitter">The emitter of the part, which has planned the payloads of <paramref name="source"/> and written the root, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="hyperlinkExtensions">The extensions of the two hyperlinks as <see cref="RunPropertiesReader.Read"/> returned them, or default for none.</param>
    /// <param name="hyperlinkContainer">The model node that holds the hyperlink slots, which a save that drops macros needs to find the links it removes; required with <paramref name="macroCleanup"/>.</param>
    /// <param name="macroCleanup">The plan of a save that drops the VBA project, or <see langword="null"/> when the save keeps macros.</param>
    /// <param name="extensionLayout">The order of the extensions as read, or <see langword="null"/>.</param>
    /// <param name="omitWhenEmpty">
    /// <see langword="true"/> to write nothing when the properties declare nothing and, with an emitter, have no preserved content; <see langword="false"/> to write the empty element.
    /// </param>
    /// <param name="prefix">The prefix of the DrawingML namespace, which the root of the part declares.</param>
    /// <param name="images">The part that is written, where the relationships of the images of the fill and the effects are added, or <see langword="null"/> to leave out what has an image.</param>
    /// <returns><see langword="true"/> when the element was written; <see langword="false"/> when <paramref name="omitWhenEmpty"/> left it out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="elementName"/>, <paramref name="source"/>, <paramref name="hyperlinkHost"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The emitter has not written its root, or a payload was not planned.</exception>
    public static bool Write(
        PptxXmlWriter writer,
        string elementName,
        RunProperties source,
        IHyperlinkWriteHost hyperlinkHost,
        PreservedXmlEmitter? emitter = null,
        RunPropertiesReadResult hyperlinkExtensions = default,
        ModelNode? hyperlinkContainer = null,
        MacroHyperlinkCleanup? macroCleanup = null,
        ExtensionListLayout? extensionLayout = null,
        bool omitWhenEmpty = false,
        string prefix = DrawingColorWriter.DefaultPrefix,
        IBlipWriteHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(elementName);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(hyperlinkHost);
        ArgumentNullException.ThrowIfNull(prefix);
        return WriteCore(writer, elementName, source, hyperlinkHost, emitter, hyperlinkExtensions, hyperlinkContainer, macroCleanup, extensionLayout, omitWhenEmpty, prefix, images);
    }

    /// <summary>Writes the properties as <see cref="Write"/> does; without a host the hyperlinks of the model are left out.</summary>
    /// <param name="writer">The part writer, with the parent element open.</param>
    /// <param name="elementName">The local name of the element.</param>
    /// <param name="source">The properties to write.</param>
    /// <param name="hyperlinkHost">The part that is written, where the relationships of the hyperlinks are added, or <see langword="null"/>.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="hyperlinkExtensions">The extensions of the two hyperlinks, or default for none.</param>
    /// <param name="omitWhenEmpty"><see langword="true"/> to write nothing when the properties declare nothing and have no preserved content.</param>
    /// <param name="prefix">The prefix of the DrawingML namespace.</param>
    /// <param name="images">The part that is written, where the relationships of the images of the fill and the effects are added, or <see langword="null"/> to leave out what has an image.</param>
    /// <returns><see langword="true"/> when the element was written.</returns>
    internal static bool WriteOrSkipLinks(
        PptxXmlWriter writer,
        string elementName,
        RunProperties source,
        IHyperlinkWriteHost? hyperlinkHost,
        PreservedXmlEmitter? emitter,
        RunPropertiesReadResult hyperlinkExtensions,
        bool omitWhenEmpty,
        string prefix,
        IBlipWriteHost? images = null)
    {
        return WriteCore(writer, elementName, source, hyperlinkHost, emitter, hyperlinkExtensions, null, null, null, omitWhenEmpty, prefix, images);
    }

    private static bool WriteCore(
        PptxXmlWriter writer,
        string elementName,
        RunProperties source,
        IHyperlinkWriteHost? hyperlinkHost,
        PreservedXmlEmitter? emitter,
        RunPropertiesReadResult hyperlinkExtensions,
        ModelNode? hyperlinkContainer,
        MacroHyperlinkCleanup? macroCleanup,
        ExtensionListLayout? extensionLayout,
        bool omitWhenEmpty,
        string prefix,
        IBlipWriteHost? images)
    {
        if (omitWhenEmpty && !HasContent(source, emitter))
        {
            return false;
        }

        writer.StartElement(prefix, elementName, s_order);
        WriteAttributes(writer, source);
        _ = emitter?.WriteAttributes(writer.Writer, source);

        var gaps = new TextWriteSupport.ChildGaps(writer, emitter, source);
        RunFormattingMapper.Write(writer, prefix, source, RunFormattingSlot.Outline, images, gaps);
        RunFormattingMapper.Write(writer, prefix, source, RunFormattingSlot.Fill, images, gaps);
        RunFormattingMapper.Write(writer, prefix, source, RunFormattingSlot.Effects, images, gaps);
        WriteHighlight(writer, prefix, source.Highlight, gaps);
        RunFormattingMapper.Write(writer, prefix, source, RunFormattingSlot.UnderlineLine, images, gaps);
        RunFormattingMapper.Write(writer, prefix, source, RunFormattingSlot.UnderlineFill, images, gaps);
        WriteFont(writer, prefix, "latin", source.Latin, gaps);
        WriteFont(writer, prefix, "ea", source.EastAsian, gaps);
        WriteFont(writer, prefix, "cs", source.ComplexScript, gaps);
        WriteFont(writer, prefix, "sym", source.Symbol, gaps);
        WriteHyperlink(writer, source, hyperlinkHost, hyperlinkContainer, macroCleanup, HyperlinkTrigger.Click, DrawingML.RawXmlRelationships.RewriteExtensions(hyperlinkExtensions.ClickExtensions, emitter?.MapRelationship), gaps);
        WriteHyperlink(writer, source, hyperlinkHost, hyperlinkContainer, macroCleanup, HyperlinkTrigger.Hover, DrawingML.RawXmlRelationships.RewriteExtensions(hyperlinkExtensions.HoverExtensions, emitter?.MapRelationship), gaps);
        WriteRightToLeft(writer, prefix, source.RightToLeft, gaps);
        gaps.Finish();
        TextWriteSupport.WriteExtensions(writer, prefix, elementName, source, emitter, extensionLayout);
        writer.EndElement();
        return true;
    }

    /// <summary>Gives the writer of <c>a:defRPr</c> for <see cref="ParagraphPropertiesWriter.Write"/>, over the hyperlink host of the part.</summary>
    /// <param name="hyperlinkHost">The part that is written, where the relationships of the hyperlinks are added.</param>
    /// <param name="hyperlinkExtensions">The extensions of the two hyperlinks, or default for none.</param>
    /// <param name="extensionLayout">The order of the extensions as read, or <see langword="null"/>.</param>
    /// <param name="images">The part that is written, where the relationships of the images of the fill and the effects are added, or <see langword="null"/> to leave out what has an image.</param>
    /// <returns>The writer, which leaves the element out when the default run properties declare nothing, have no preserved content and were not in the file (<see cref="RunPropertiesElementWriter"/>).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="hyperlinkHost"/> is <see langword="null"/>.</exception>
    public static RunPropertiesElementWriter CreateElementWriter(
        IHyperlinkWriteHost hyperlinkHost,
        RunPropertiesReadResult hyperlinkExtensions = default,
        ExtensionListLayout? extensionLayout = null,
        IBlipWriteHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(hyperlinkHost);
        return (writer, emitter, prefix, elementName, source) => Write(
            writer,
            elementName,
            source,
            hyperlinkHost,
            emitter,
            hyperlinkExtensions,
            extensionLayout: extensionLayout,
            omitWhenEmpty: !ListStyleMapper.WasRead(source),
            prefix: prefix,
            images: images);
    }

    /// <summary>Registers the namespaces that <see cref="Write"/> uses for the hyperlinks and the formatting of the properties on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="source">The properties that the part holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="namespaces"/> or <paramref name="source"/> is <see langword="null"/>.</exception>
    public static void RegisterNamespaces(NamespaceOrder namespaces, RunProperties source)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(source);
        HyperlinkMapper.RegisterNamespaces(namespaces, source.ClickHyperlink);
        HyperlinkMapper.RegisterNamespaces(namespaces, source.HoverHyperlink);
        RunFormattingMapper.RegisterNamespaces(namespaces, source);
    }

    private static void WriteAttributes(PptxXmlWriter writer, RunProperties source)
    {
        WriteBoolean(writer, "kumimoji", source.Kumimoji);
        WriteString(writer, "lang", source.Language);
        WriteString(writer, "altLang", source.AlternateLanguage);
        WriteCentipoints(writer, "sz", source.Size, source);
        WriteBoolean(writer, "b", source.Bold);
        WriteBoolean(writer, "i", source.Italic);
        TextWriteSupport.WriteToken(writer, "u", TextTokens.Underline, source.Underline, source.UnderlineRawToken);
        TextWriteSupport.WriteToken(writer, "strike", TextTokens.Strike, source.Strike, source.StrikeRawToken);
        WriteCentipoints(writer, "kern", source.KerningMinSize, source);
        TextWriteSupport.WriteToken(writer, "cap", TextTokens.Caps, source.Caps, source.CapsRawToken);
        WriteCentipoints(writer, "spc", source.Spacing, source);
        WriteBoolean(writer, "normalizeH", source.NormalizeHeight);
        if (source.Baseline is { } baseline)
        {
            TextValueForms.WritePercentage(writer, "baseline", baseline, PercentageType.Percentage);
        }

        WriteBoolean(writer, "noProof", source.NoProof);

        // The proofing attributes are written only when declared: their schema defaults are not declarations (SR-TXT-092).
        WriteBoolean(writer, "dirty", source.Dirty);
        WriteBoolean(writer, "err", source.SpellingError);
        WriteBoolean(writer, "smtClean", source.SmartTagClean);
        if (source.SmartTagId is { } smartTagId)
        {
            TextValueForms.WriteInteger(writer, "smtId", smartTagId, new(source, "smtId"));
        }

        WriteString(writer, "bmk", source.Bookmark);
    }

    private static void WriteBoolean(PptxXmlWriter writer, string attribute, bool? value)
    {
        if (value is { } declared)
        {
            writer.WriteBoolean(attribute, declared);
        }
    }

    private static void WriteCentipoints(PptxXmlWriter writer, string attribute, Length? value, RunProperties source)
    {
        if (value is { } length)
        {
            TextValueForms.WriteInteger(writer, attribute, length.ToCentipoints(), new(source, attribute));
        }
    }

    private static void WriteString(PptxXmlWriter writer, string attribute, string? value)
    {
        if (value is not null)
        {
            writer.WriteAttribute(attribute, HyperlinkMapper.XmlSafe(value));
        }
    }

    private static void WriteHighlight(PptxXmlWriter writer, string prefix, ColorSpec? color, TextWriteSupport.ChildGaps gaps)
    {
        if (color is null)
        {
            return;
        }

        gaps.BeforeChild();
        writer.StartElement(prefix, "highlight");
        DrawingColorWriter.WriteChoice(writer, color, prefix);
        writer.EndElement();
        gaps.ChildWritten();
    }

    private static void WriteFont(PptxXmlWriter writer, string prefix, string element, TextFont? font, TextWriteSupport.ChildGaps gaps)
    {
        if (font is null)
        {
            return;
        }

        gaps.BeforeChild();
        TextWriteSupport.WriteFont(writer, prefix, element, font);
        gaps.ChildWritten();
    }

    private static void WriteHyperlink(
        PptxXmlWriter writer,
        RunProperties source,
        IHyperlinkWriteHost? host,
        ModelNode? container,
        MacroHyperlinkCleanup? cleanup,
        HyperlinkTrigger trigger,
        ImmutableArray<string> extensions,
        TextWriteSupport.ChildGaps gaps)
    {
        Hyperlink? link = trigger == HyperlinkTrigger.Click ? source.ClickHyperlink : source.HoverHyperlink;
        if (link is null || host is null)
        {
            return;
        }

        gaps.BeforeChild();

        // A link that the model holds counts as a child even when the mapping writes nothing for it (a link that does nothing, SR-DOM-084): the reader counted it, so the
        // preserved content behind it keeps its place.
        _ = HyperlinkMapper.Write(writer, link, container, trigger, HyperlinkOwnerKind.Text, host, cleanup, extensions);
        gaps.ChildWritten();
    }

    // CT_Boolean: written with its val, 1 or 0 (SR-TXT-018), so that the value does not rest on the default of an absent val.
    private static void WriteRightToLeft(PptxXmlWriter writer, string prefix, bool? value, TextWriteSupport.ChildGaps gaps)
    {
        if (value is not { } rightToLeft)
        {
            return;
        }

        gaps.BeforeChild();
        writer.StartElement(prefix, "rtl", s_valOrder);
        writer.WriteBoolean("val", rightToLeft);
        writer.EndElement();
        gaps.ChildWritten();
    }

    /// <summary>Tells whether the properties declare anything, or hold preserved content that the emitter writes.</summary>
    /// <param name="source">The properties.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> when preserved content is dropped.</param>
    /// <returns><see langword="true"/> when <see cref="Write"/> has something to write.</returns>
    internal static bool HasContent(RunProperties source, PreservedXmlEmitter? emitter)
    {
        return source.Kumimoji is not null
            || source.Language is not null
            || source.AlternateLanguage is not null
            || source.Size is not null
            || source.Bold is not null
            || source.Italic is not null
            || source.Underline is not null
            || source.Strike is not null
            || source.KerningMinSize is not null
            || source.Caps is not null
            || source.Spacing is not null
            || source.NormalizeHeight is not null
            || source.Baseline is not null
            || source.NoProof is not null
            || source.Dirty is not null
            || source.SpellingError is not null
            || source.SmartTagClean is not null
            || source.SmartTagId is not null
            || source.Bookmark is not null
            || source.Latin is not null
            || source.EastAsian is not null
            || source.ComplexScript is not null
            || source.Symbol is not null
            || source.Highlight is not null
            || source.Fill is not null
            || source.Outline is not null
            || source.Effects is not null
            || source.UnderlineLine is not null
            || source.UnderlineFill is not null
            || source.ClickHyperlink is not null
            || source.HoverHyperlink is not null
            || source.RightToLeft is not null
            || (emitter is not null && source.HasPreserved);
    }
}
