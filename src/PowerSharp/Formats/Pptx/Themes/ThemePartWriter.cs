// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// Writes a <see cref="Theme"/> as a theme part (<c>a:theme</c>, ECMA-376 Part 1 section 20.1.6.9) and a <see cref="ThemeOverride"/> as a theme override part
/// (<c>a:themeOverride</c>, section 20.1.6.10), the inverse of <see cref="ThemePartReader"/> (spec 08 sections 5.1 and 5.2, SR-THM-001 to SR-THM-009, SR-THM-020).
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> Every element is written in the order of the schema: <c>a:theme</c> holds <c>a:themeElements</c> (<c>a:clrScheme</c>, <c>a:fontScheme</c>, <c>a:fmtScheme</c>),
/// <c>a:objectDefaults</c>, <c>a:extraClrSchemeLst</c>, <c>a:custClrLst</c> and <c>a:extLst</c>. <c>a:objectDefaults</c> and <c>a:extraClrSchemeLst</c> are always written, empty when the
/// theme has no content for them, as PowerPoint writes them (SR-THM-001); <c>a:custClrLst</c> is written when the theme has custom colors or content preserved in the list. The twelve
/// slots of a color scheme are each written with their color choice through the color writer of chapter 04 (<see cref="DrawingColorWriter"/>), the font collections with
/// <c>a:latin</c>, <c>a:ea</c> and <c>a:cs</c> (an empty typeface when the model has none, as the schema requires the elements) and the script fonts in model order, and the four style
/// lists of a format scheme with their entries as the XML that the model holds (FR-THM-064), also when a list has fewer than three entries (FR-THM-061). <c>pitchFamily</c> and
/// <c>charset</c>, held as the unsigned byte with the bits of the <c>xsd:byte</c>, are written signed (134 is <c>-122</c>). A theme override writes the schemes it has, in the order
/// <c>a:clrScheme</c>, <c>a:fontScheme</c>, <c>a:fmtScheme</c>; whether an empty override gets a part at all is the caller's decision (T08.01.07).
/// </para>
/// <para>
/// <b>Preserved content (SR-THM-009, FR-THM-004).</b> The payloads are written back at the anchors that the reader gave them, with the slot numbers of the reader
/// (<see cref="ThemePartReader"/>, whose remarks list them): the gap in front of a known child with slot <c>s</c> holds the payloads at <c>BeforeChild(s)</c>. Where a list
/// of the model may now hold fewer items than were read (variants, custom colors, script fonts, style entries), the gaps of the slots behind the last item are written after
/// it in slot order, so that no payload is lost. Unknown attributes go back on the element of their node, and extensions through the extension list handler of the reader
/// (<see cref="ThemePartReader.ExtensionList"/>) in the order that was read (<see cref="ThemePartReader.GetExtensionLayout"/>), with <c>thm15:themeFamily</c> written from
/// <see cref="Theme.Family"/>. The entries of the style lists and the object defaults are planned with the other payloads, so that the root declares what they need (for example
/// <c>r</c> for the <c>r:embed</c> of a picture fill).
/// </para>
/// <para>
/// <b>Relationships.</b> A style entry, an object default or any other payload may refer to a relationship of the part (<c>r:embed</c> of an <c>a:blip</c> in
/// <c>a:bgFillStyleLst</c>, say). When the save gives the relationships of the part new identifiers, it passes the map from the identifier as read to the identifier as
/// saved; every recorded reference of every payload that is written goes through it (<see cref="RelationshipReferenceRewriter"/>), and the model is not changed. Without a map
/// the identifiers are written as read, which is right when the save keeps the identifiers of the loaded relationships (FR-PPTX-064).
/// </para>
/// <para>The writer neither starts a process nor uses the network; the output depends only on the model and the map.</para>
/// </remarks>
internal static class ThemePartWriter
{
    private const string A = PptxNames.DrawingMl;
    private const string PrefixA = "a";
    private const string NameAttribute = "name";
    private const string TypefaceAttribute = "typeface";

    // The slot elements of a color scheme in schema order, which is the order of ThemeColorSlot.
    private static readonly string[] s_colorSlots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    private static readonly PptxAttributeOrder s_nameOrder = new(NameAttribute);
    private static readonly PptxAttributeOrder s_fontOrder = new(TypefaceAttribute, "panose", "pitchFamily", "charset");
    private static readonly PptxAttributeOrder s_scriptFontOrder = new("script", TypefaceAttribute);

    /// <summary>Writes a theme part (SR-THM-001 to SR-THM-009).</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="theme">The theme.</param>
    /// <param name="relationshipIds">
    /// Maps a relationship identifier that a payload holds as read to the identifier of the relationship in the saved part, or gives <see langword="null"/> to keep it;
    /// <see langword="null"/> keeps every identifier (see the remarks of the class).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="theme"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The map gave an empty identifier, or the text of a payload is not well-formed XML.</exception>
    /// <exception cref="InvalidOperationException">The root of the part was written already.</exception>
    public static void Write(PptxXmlWriter writer, PreservedXmlEmitter emitter, Theme theme, Func<string, string?>? relationshipIds = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(theme);
        new WriteState(writer, emitter, relationshipIds).WriteTheme(theme);
    }

    /// <summary>Writes a theme override part (SR-THM-020): the color, font and format schemes that the override has, in schema order.</summary>
    /// <param name="writer">The writer of the part, whose root has not been started. It is completed.</param>
    /// <param name="emitter">The emitter of the part, which writes the preserved payloads and starts the root.</param>
    /// <param name="themeOverride">The override.</param>
    /// <param name="relationshipIds">The map of relationship identifiers, as for <see cref="Write"/>, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/>, <paramref name="emitter"/> or <paramref name="themeOverride"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The map gave an empty identifier, or the text of a payload is not well-formed XML.</exception>
    /// <exception cref="InvalidOperationException">The root of the part was written already.</exception>
    public static void WriteOverride(PptxXmlWriter writer, PreservedXmlEmitter emitter, ThemeOverride themeOverride, Func<string, string?>? relationshipIds = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(themeOverride);
        new WriteState(writer, emitter, relationshipIds).WriteOverride(themeOverride);
    }

    // The state of one write of a theme or theme override part.
    private sealed class WriteState
    {
        private readonly PptxXmlWriter _writer;
        private readonly PreservedXmlEmitter _emitter;
        private readonly Func<string, string?>? _relationshipIds;

        // The payload to write for each payload of the model whose references the map changes.
        private readonly Dictionary<PreservedPayload, PreservedPayload> _remapped = new(ReferenceEqualityComparer.Instance);

        // What each node keeps for the elements inside it that have no node, by the path of the element; filled by Plan.
        private readonly Dictionary<ModelNode, Dictionary<string, List<PreservedPayload>>> _elements = new(ReferenceEqualityComparer.Instance);

        public WriteState(PptxXmlWriter writer, PreservedXmlEmitter emitter, Func<string, string?>? relationshipIds)
        {
            _writer = writer;
            _emitter = emitter;
            _relationshipIds = relationshipIds;
        }

        // ---- a:theme ---------------------------------------------------------------------------------------------------------------------------------

        public void WriteTheme(Theme theme)
        {
            PlanTheme(theme);
            _emitter.StartRoot(_writer, "theme", new NamespaceOrder(PrefixA, A), s_nameOrder);
            _writer.WriteAttribute(NameAttribute, theme.Name);
            WriteAttributes(theme);

            WriteGaps(theme, ThemePartReader.SlotThemeElements, ThemePartReader.SlotThemeElements + 1);
            _writer.StartElement(PrefixA, "themeElements");
            WriteElementContent(theme, "themeElements");
            WriteGaps(theme, ThemePartReader.SlotElementsColors, ThemePartReader.SlotElementsColors + 1);
            WriteColorScheme(theme.Colors);
            WriteGaps(theme, ThemePartReader.SlotElementsFonts, ThemePartReader.SlotElementsFonts + 1);
            WriteFontScheme(theme.Fonts);
            WriteGaps(theme, ThemePartReader.SlotElementsFormats, ThemePartReader.SlotElementsFormats + 1);
            WriteFormatScheme(theme.Formats);

            // The extension list of a:themeElements is kept whole at its own slot; what followed it in a:themeElements sits behind it.
            WriteGaps(theme, ThemePartReader.SlotElementsExtensions, ThemePartReader.SlotExtraColorSchemesBase);
            _writer.EndElement();

            WriteGaps(theme, ThemePartReader.SlotObjectDefaults, ThemePartReader.SlotObjectDefaults + 1);
            WriteObjectDefaults(theme.ObjectDefaults);

            WriteGaps(theme, ThemePartReader.SlotExtraColorSchemes, ThemePartReader.SlotExtraColorSchemes + 1);
            WriteExtraColorSchemes(theme);

            WriteGaps(theme, ThemePartReader.SlotCustomColors, ThemePartReader.SlotCustomColors + 1);
            WriteCustomColors(theme.CustomColors);

            WriteGaps(theme, ThemePartReader.SlotThemeExtensions, ThemePartReader.SlotThemeExtensions + 1);
            WriteExtensions(theme, "theme");
            WriteGaps(theme, ThemePartReader.SlotThemeExtensions + 1, ThemePartReader.SlotElementsColors);
            _writer.EndElement();
            _writer.Complete();
        }

        private void PlanTheme(Theme theme)
        {
            Plan(theme);
            Plan(theme.Colors);
            PlanFontScheme(theme.Fonts);
            PlanFormatScheme(theme.Formats);
            ObjectDefaults defaults = theme.ObjectDefaults;
            Plan(defaults);
            PlanEntry(defaults.Shape?.ToPayload("spDef"));
            PlanEntry(defaults.Line?.ToPayload("lnDef"));
            PlanEntry(defaults.Text?.ToPayload("txDef"));
            foreach (ExtraColorScheme variant in theme.ExtraColorSchemes)
            {
                Plan(variant);
                Plan(variant.Colors);
                if (variant.Map is { } map)
                {
                    Plan(map);
                }
            }

            Plan(theme.CustomColors);
        }

        // ---- a:themeOverride -------------------------------------------------------------------------------------------------------------------------

        public void WriteOverride(ThemeOverride themeOverride)
        {
            Plan(themeOverride);
            if (themeOverride.Colors is { } plannedColors)
            {
                Plan(plannedColors);
            }

            if (themeOverride.Fonts is { } plannedFonts)
            {
                PlanFontScheme(plannedFonts);
            }

            if (themeOverride.Formats is { } plannedFormats)
            {
                PlanFormatScheme(plannedFormats);
            }

            _emitter.StartRoot(_writer, "themeOverride", new NamespaceOrder(PrefixA, A));
            WriteAttributes(themeOverride);
            WriteGaps(themeOverride, ThemePartReader.SlotOverrideColors, ThemePartReader.SlotOverrideColors + 1);
            if (themeOverride.Colors is { } colors)
            {
                WriteColorScheme(colors);
            }

            WriteGaps(themeOverride, ThemePartReader.SlotOverrideFonts, ThemePartReader.SlotOverrideFonts + 1);
            if (themeOverride.Fonts is { } fonts)
            {
                WriteFontScheme(fonts);
            }

            WriteGaps(themeOverride, ThemePartReader.SlotOverrideFormats, ThemePartReader.SlotOverrideFormats + 1);
            if (themeOverride.Formats is { } formats)
            {
                WriteFormatScheme(formats);
            }

            WriteGaps(themeOverride, ThemePartReader.SlotOverrideFormats + 1, int.MaxValue);
            _writer.EndElement();
            _writer.Complete();
        }

        // ---- a:clrScheme -----------------------------------------------------------------------------------------------------------------------------


        private void WriteColorScheme(ColorScheme scheme)
        {
            _writer.StartElement(PrefixA, "clrScheme", s_nameOrder);
            _writer.WriteAttribute(NameAttribute, scheme.Name);
            WriteAttributes(scheme);
            for (int slot = 0; slot < s_colorSlots.Length; slot++)
            {
                WriteGaps(scheme, slot, slot + 1);
                _writer.StartElement(PrefixA, s_colorSlots[slot]);
                WriteElementContent(scheme, s_colorSlots[slot]);
                DrawingColorWriter.WriteChoice(_writer, scheme[(ThemeColorSlot)slot], PrefixA);

                // What the slot element held besides its color (further choices, PS0406) goes back inside it, after the color.
                int content = ThemePartReader.SlotColorContentBase + slot;
                WriteGaps(scheme, content, content + 1);
                _writer.EndElement();
            }

            WriteGaps(scheme, ThemePartReader.SlotColorSchemeExtensions, ThemePartReader.SlotColorSchemeExtensions + 1);
            WriteExtensions(scheme, "clrScheme");
            WriteGaps(scheme, ThemePartReader.SlotColorSchemeExtensions + 1, ThemePartReader.SlotColorContentBase);
            _writer.EndElement();
        }

        // ---- a:fontScheme ----------------------------------------------------------------------------------------------------------------------------

        private void PlanFontScheme(FontScheme scheme)
        {
            Plan(scheme);
            Plan(scheme.Major);
            Plan(scheme.Minor);
        }

        private void WriteFontScheme(FontScheme scheme)
        {
            _writer.StartElement(PrefixA, "fontScheme", s_nameOrder);
            _writer.WriteAttribute(NameAttribute, scheme.Name);
            WriteAttributes(scheme);
            WriteGaps(scheme, ThemePartReader.SlotFontSchemeMajor, ThemePartReader.SlotFontSchemeMajor + 1);
            WriteFontCollection(scheme.Major, "majorFont");
            WriteGaps(scheme, ThemePartReader.SlotFontSchemeMinor, ThemePartReader.SlotFontSchemeMinor + 1);
            WriteFontCollection(scheme.Minor, "minorFont");
            WriteGaps(scheme, ThemePartReader.SlotFontSchemeExtensions, ThemePartReader.SlotFontSchemeExtensions + 1);
            WriteExtensions(scheme, "fontScheme");
            WriteGaps(scheme, ThemePartReader.SlotFontSchemeExtensions + 1, int.MaxValue);
            _writer.EndElement();
        }

        private void WriteFontCollection(ThemeFontCollection collection, string localName)
        {
            _writer.StartElement(PrefixA, localName);
            WriteAttributes(collection);
            WriteGaps(collection, ThemePartReader.SlotLatin, ThemePartReader.SlotLatin + 1);
            WriteFont(collection, "latin", collection.Latin);
            WriteGaps(collection, ThemePartReader.SlotEastAsian, ThemePartReader.SlotEastAsian + 1);
            WriteFont(collection, "ea", collection.EastAsian);
            WriteGaps(collection, ThemePartReader.SlotComplexScript, ThemePartReader.SlotComplexScript + 1);
            WriteFont(collection, "cs", collection.ComplexScript);

            IReadOnlyList<ScriptFont> scripts = collection.Scripts;
            Dictionary<string, int>? seen = _elements.ContainsKey(collection) ? new Dictionary<string, int>(StringComparer.Ordinal) : null;
            for (int i = 0; i < scripts.Count; i++)
            {
                int slot = ThemePartReader.SlotScriptFontsBase + i;
                WriteGaps(collection, slot, slot + 1);
                _writer.StartElement(PrefixA, "font", s_scriptFontOrder);
                _writer.WriteAttribute("script", scripts[i].Script);
                _writer.WriteAttribute(TypefaceAttribute, scripts[i].Typeface);
                if (seen is not null)
                {
                    WriteElementContent(collection, ValueElementContent.Key("font", scripts[i].Script, seen));
                }

                _writer.EndElement();
            }

            // The gaps of the script fonts that the collection no longer has, then the extension list and what followed it.
            WriteGaps(collection, ThemePartReader.SlotScriptFontsBase + scripts.Count, ThemePartReader.SlotFontCollectionExtensions + 1);
            WriteExtensions(collection, localName);
            WriteGaps(collection, ThemePartReader.SlotFontCollectionExtensions + 1, int.MaxValue);
            _writer.EndElement();
        }

        // CT_TextFont: the typeface always (the schema requires it), the other attributes when the model has them; xsd:byte values signed.
        private void WriteFont(ThemeFontCollection collection, string localName, ThemeFont font)
        {
            _writer.StartElement(PrefixA, localName, s_fontOrder);
            _writer.WriteAttribute(TypefaceAttribute, font.Typeface);
            if (font.Panose is { } panose)
            {
                _writer.WriteAttribute("panose", panose);
            }

            if (font.PitchFamily is { } pitchFamily)
            {
                _writer.WriteInt32("pitchFamily", unchecked((sbyte)pitchFamily));
            }

            if (font.Charset is { } charset)
            {
                _writer.WriteInt32("charset", unchecked((sbyte)charset));
            }

            WriteElementContent(collection, localName);
            _writer.EndElement();
        }

        // ---- a:fmtScheme -----------------------------------------------------------------------------------------------------------------------------

        private void PlanFormatScheme(FormatScheme scheme)
        {
            Plan(scheme);
            PlanEntries(scheme.Entries(FormatStyleList.Fill));
            PlanEntries(scheme.Entries(FormatStyleList.Line));
            PlanEntries(scheme.Entries(FormatStyleList.Effect));
            PlanEntries(scheme.Entries(FormatStyleList.BackgroundFill));
        }

        private void WriteFormatScheme(FormatScheme scheme)
        {
            _writer.StartElement(PrefixA, "fmtScheme", s_nameOrder);
            _writer.WriteAttribute(NameAttribute, scheme.Name);
            WriteAttributes(scheme);
            WriteStyleList(scheme, FormatStyleList.Fill, "fillStyleLst", scheme.Entries(FormatStyleList.Fill));
            WriteStyleList(scheme, FormatStyleList.Line, "lnStyleLst", scheme.Entries(FormatStyleList.Line));
            WriteStyleList(scheme, FormatStyleList.Effect, "effectStyleLst", scheme.Entries(FormatStyleList.Effect));
            WriteStyleList(scheme, FormatStyleList.BackgroundFill, "bgFillStyleLst", scheme.Entries(FormatStyleList.BackgroundFill));
            WriteGaps(scheme, (int)FormatStyleList.BackgroundFill + 1, ThemePartReader.FormatListBase(FormatStyleList.Fill));
            _writer.EndElement();
        }

        // Writes one list with its entries, each in the gap of its slot; the list is written also when it is empty, as the schema requires it.
        private void WriteStyleList(FormatScheme scheme, FormatStyleList list, string localName, IReadOnlyList<PreservedPayload> entries)
        {
            WriteGaps(scheme, (int)list, (int)list + 1);
            _writer.StartElement(PrefixA, localName);
            WriteElementContent(scheme, localName);
            int listBase = ThemePartReader.FormatListBase(list);
            for (int i = 0; i < entries.Count; i++)
            {
                WriteGaps(scheme, listBase + i, listBase + i + 1);
                _ = _emitter.WritePayload(_writer.Writer, Resolve(entries[i]));
            }

            WriteGaps(scheme, listBase + entries.Count, ThemePartReader.FormatListBase(list + 1));
            _writer.EndElement();
        }

        // ---- a:objectDefaults ------------------------------------------------------------------------------------------------------------------------

        private void WriteObjectDefaults(ObjectDefaults defaults)
        {
            _writer.StartElement(PrefixA, "objectDefaults");
            WriteAttributes(defaults);
            WriteGaps(defaults, ThemePartReader.SlotShapeDefault, ThemePartReader.SlotShapeDefault + 1);
            WriteEntry(defaults.Shape?.ToPayload("spDef"));
            WriteGaps(defaults, ThemePartReader.SlotLineDefault, ThemePartReader.SlotLineDefault + 1);
            WriteEntry(defaults.Line?.ToPayload("lnDef"));
            WriteGaps(defaults, ThemePartReader.SlotTextDefault, ThemePartReader.SlotTextDefault + 1);
            WriteEntry(defaults.Text?.ToPayload("txDef"));
            WriteGaps(defaults, ThemePartReader.SlotObjectDefaultsExtensions, ThemePartReader.SlotObjectDefaultsExtensions + 1);
            WriteExtensions(defaults, "objectDefaults");
            WriteGaps(defaults, ThemePartReader.SlotObjectDefaultsExtensions + 1, int.MaxValue);
            _writer.EndElement();
        }

        // ---- a:extraClrSchemeLst ---------------------------------------------------------------------------------------------------------------------

        // The list has no node of its own: what it held besides the variants sits on the theme, from SlotExtraColorSchemesBase.
        private void WriteExtraColorSchemes(Theme theme)
        {
            _writer.StartElement(PrefixA, "extraClrSchemeLst");
            WriteElementContent(theme, "extraClrSchemeLst");
            int index = 0;
            foreach (ExtraColorScheme variant in theme.ExtraColorSchemes)
            {
                int slot = ThemePartReader.SlotExtraColorSchemesBase + index;
                WriteGaps(theme, slot, slot + 1);
                WriteExtraColorScheme(variant);
                index++;
            }

            WriteGaps(theme, ThemePartReader.SlotExtraColorSchemesBase + index, int.MaxValue);
            _writer.EndElement();
        }

        private void WriteExtraColorScheme(ExtraColorScheme variant)
        {
            _writer.StartElement(PrefixA, "extraClrScheme");
            WriteAttributes(variant);
            WriteGaps(variant, ThemePartReader.SlotVariantColors, ThemePartReader.SlotVariantColors + 1);
            WriteColorScheme(variant.Colors);

            if (variant.Map is { } map)
            {
                _writer.StartElement(PrefixA, "clrMap");
                WriteAttributes(map);
                ColorMapMapper.WriteAttributes(_writer, map);
                WriteGaps(map, 0, int.MaxValue);
                _writer.EndElement();
            }

            // What followed the color map sits behind it.
            WriteGaps(variant, ThemePartReader.SlotVariantColorMap, int.MaxValue);
            _writer.EndElement();
        }

        // ---- a:custClrLst ----------------------------------------------------------------------------------------------------------------------------

        private void WriteCustomColors(CustomColorCollection colors)
        {
            if (colors.Count == 0 && colors.PreservedOrNull is not { Count: > 0 })
            {
                return;
            }

            _writer.StartElement(PrefixA, "custClrLst");
            WriteAttributes(colors);
            for (int i = 0; i < colors.Count; i++)
            {
                WriteGaps(colors, i, i + 1);
                CustomColor color = colors[i];
                _writer.StartElement(PrefixA, "custClr", s_nameOrder);
                if (color.Name is { } name)
                {
                    _writer.WriteAttribute(NameAttribute, name);
                }

                if (_elements.ContainsKey(colors))
                {
                    WriteElementContent(colors, ThemePartReader.CustomColorPath(i));
                }

                DrawingColorWriter.WriteChoice(_writer, color.Color, PrefixA);
                int content = ThemePartReader.SlotCustomColorContentBase + i;
                WriteGaps(colors, content, content + 1);
                _writer.EndElement();
            }

            WriteGaps(colors, colors.Count, ThemePartReader.SlotCustomColorContentBase);
            _writer.EndElement();
        }

        // ---- preserved content -----------------------------------------------------------------------------------------------------------------------

        // Plans the payloads of a node that the writer writes: its attributes, the payloads of its gaps and its preserved extensions.
        private void Plan(ModelNode node)
        {
            if (node.PreservedOrNull is not { Count: > 0 } preserved)
            {
                return;
            }

            foreach (PreservedPayload payload in preserved)
            {
                if (payload.Element is { } element)
                {
                    if (!_elements.TryGetValue(node, out Dictionary<string, List<PreservedPayload>>? byPath))
                    {
                        _elements.Add(node, byPath = new Dictionary<string, List<PreservedPayload>>(StringComparer.Ordinal));
                    }

                    if (!byPath.TryGetValue(element.Path, out List<PreservedPayload>? payloads))
                    {
                        byPath.Add(element.Path, payloads = []);
                    }

                    payloads.Add(payload);
                }

                if (payload.Element is not null || payload.Anchor.Kind is PreservedAnchorKind.Attributes or PreservedAnchorKind.ExtensionList || payload.Anchor.IsChildRelative)
                {
                    _ = _emitter.Plan(Resolve(payload));
                }
            }
        }

        private void PlanEntries(IReadOnlyList<PreservedPayload> entries)
        {
            foreach (PreservedPayload entry in entries)
            {
                PlanEntry(entry);
            }
        }

        private void PlanEntry(PreservedPayload? entry)
        {
            if (entry is not null)
            {
                _ = _emitter.Plan(Resolve(entry));
            }
        }

        private void WriteEntry(PreservedPayload? entry)
        {
            if (entry is not null)
            {
                _ = _emitter.WritePayload(_writer.Writer, Resolve(entry));
            }
        }

        // The payload to write for a payload of the model: the same one, or a copy whose relationship identifiers the map changed.
        private PreservedPayload Resolve(PreservedPayload payload)
        {
            if (_relationshipIds is null || payload.RelationshipReferences.Count == 0)
            {
                return payload;
            }

            if (!_remapped.TryGetValue(payload, out PreservedPayload? remapped))
            {
                remapped = RelationshipReferenceRewriter.Remap(payload, _relationshipIds);
                _remapped.Add(payload, remapped);
            }

            return remapped;
        }

        // What the node keeps for an element without a node whose start tag is open: the attributes first, then the children of a font element.
        private void WriteElementContent(ModelNode node, string path)
        {
            if (!_elements.TryGetValue(node, out Dictionary<string, List<PreservedPayload>>? byPath) || !byPath.TryGetValue(path, out List<PreservedPayload>? payloads))
            {
                return;
            }

            foreach (PreservedPayload payload in payloads)
            {
                if (payload.Kind == PreservedKind.Attribute)
                {
                    _ = _emitter.WritePayload(_writer.Writer, Resolve(payload));
                }
            }

            foreach (PreservedPayload payload in payloads)
            {
                if (payload.Kind != PreservedKind.Attribute)
                {
                    _ = _emitter.WritePayload(_writer.Writer, Resolve(payload));
                }
            }
        }

        // The unknown attributes of the node on the element whose start tag is open.
        private void WriteAttributes(ModelNode node)
        {
            if (node.PreservedOrNull is not { Count: > 0 } preserved)
            {
                return;
            }

            IReadOnlyList<PreservedPayload> attributes = preserved.GetOfKind(PreservedAnchorKind.Attributes);
            bool changed = false;
            foreach (PreservedPayload attribute in attributes)
            {
                changed |= attribute.Element is null && !ReferenceEquals(Resolve(attribute), attribute);
            }

            if (!changed)
            {
                _ = _emitter.WriteAttributes(_writer.Writer, node, static payload => payload.Element is null);
                return;
            }

            foreach (PreservedPayload attribute in attributes)
            {
                if (attribute.Element is null)
                {
                    _ = _emitter.WritePayload(_writer.Writer, Resolve(attribute));
                }
            }
        }

        // Writes the gaps of the node from the slot `from` up to, not including, the slot `to`, in slot order: gap g holds the payloads at AfterChild(g - 1) and
        // BeforeChild(g). Only the gaps that hold a payload are visited, so a range may be wide.
        private void WriteGaps(ModelNode node, int from, int to)
        {
            if (node.PreservedOrNull is not { Count: > 0 } preserved)
            {
                return;
            }

            List<int>? gaps = null;
            foreach (PreservedPayload payload in preserved)
            {
                PreservedAnchor anchor = payload.Anchor;
                if (!anchor.IsChildRelative)
                {
                    continue;
                }

                long gap = anchor.Kind == PreservedAnchorKind.AfterChild ? (long)anchor.ChildIndex + 1 : anchor.ChildIndex;
                if (gap >= from && gap < to && !(gaps ??= []).Contains((int)gap))
                {
                    gaps.Add((int)gap);
                }
            }

            if (gaps is null)
            {
                return;
            }

            gaps.Sort();
            foreach (int gap in gaps)
            {
                foreach (PreservedPayload payload in preserved.GetInGap(gap))
                {
                    _ = _emitter.WritePayload(_writer.Writer, Resolve(payload));
                }
            }
        }

        // The extension list of the element of the node: the extensions of the extension table of the part and the preserved ones, in the order that was read.
        private void WriteExtensions(ModelNode node, string localName)
        {
            IEnumerable<PreservedPayload> preserved = node.PreservedOrNull is { } content ? content : [];
            _ = ThemePartReader.ExtensionList.Write(
                _writer,
                PrefixA,
                A,
                localName,
                node,
                preserved,
                ThemePartReader.GetExtensionLayout(node),
                (writer, payload) => _ = _emitter.WritePayload(writer.Writer, Resolve(payload)));
        }
    }
}
