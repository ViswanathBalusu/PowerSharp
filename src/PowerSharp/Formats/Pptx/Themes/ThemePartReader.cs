// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Drawing;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Pptx.Themes;

/// <summary>
/// Reads a theme part (<c>a:theme</c>, ECMA-376 Part 1 section 20.1.6.9) into a <see cref="Theme"/>, and a theme override part (<c>a:themeOverride</c>, section
/// 20.1.6.10) into a <see cref="ThemeOverride"/>, with the streaming reader of the load (spec 08 sections 5.1 and 5.2, SR-THM-001 to SR-THM-009, SR-THM-020).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>a:theme@name</c> is <see cref="Theme.Name"/>. <c>a:themeElements</c> holds <c>a:clrScheme</c> (<see cref="Theme.Colors"/>: the name and the twelve slots
/// <c>a:dk1</c> to <c>a:folHlink</c>, each read with the color choice reader of chapter 04, <see cref="DrawingColorReader"/>), <c>a:fontScheme</c> (<see cref="Theme.Fonts"/>: the name,
/// and <c>a:majorFont</c> and <c>a:minorFont</c> with <c>a:latin</c>, <c>a:ea</c>, <c>a:cs</c> and the <c>a:font</c> script fonts in file order) and <c>a:fmtScheme</c>
/// (<see cref="Theme.Formats"/>: the name and the four style lists, whose entries are kept as the XML of the entry element and read as records when asked for).
/// <c>a:objectDefaults</c> gives <see cref="Theme.ObjectDefaults"/> (<c>a:spDef</c>, <c>a:lnDef</c>, <c>a:txDef</c>, each kept as its XML), <c>a:extraClrSchemeLst</c> the
/// <see cref="Theme.ExtraColorSchemes"/> (each <c>a:clrScheme</c> read as above; the optional <c>a:clrMap</c> is preserved on the variant until the color map type exists),
/// <c>a:custClrLst</c> the <see cref="Theme.CustomColors"/>, and the <c>thm15:themeFamily</c> extension of <c>a:theme/a:extLst</c> (the row <see cref="ThemeFamilyUri"/> of the
/// extension table of chapter 21) <see cref="Theme.Family"/>, which is set last, after every other component, so that reading does not clear it (FR-THM-005).
/// </para>
/// <para>
/// <b>Values.</b> <c>pitchFamily</c> and <c>charset</c> are <c>xsd:byte</c>; a value is held as the unsigned byte with the same bits (<c>-122</c> is 134). The reader also takes the
/// unsigned spelling up to 255, which some producers write; a value outside -128..255 is clamped with PS0411. <c>panose</c> and the typefaces are kept exactly as written.
/// Names are <c>xsd:string</c> and are kept as written; a required name or typeface that is missing reads as empty with PS0410.
/// </para>
/// <para>
/// <b>Preserved content (SR-THM-009, FR-THM-004).</b> Unknown content is kept on the model node of the element that holds it, at an anchor that names a slot of the schema order
/// (<see cref="SettingsGapCursor"/>): a payload at <c>BeforeChild(s)</c> goes back in front of the known child with slot <c>s</c> and behind the one with slot <c>s - 1</c>. The slots
/// are the constants of this class, which the theme part writer uses too:
/// </para>
/// <list type="table">
/// <listheader><term>Node</term><description>Slots</description></listheader>
/// <item><term><see cref="Theme"/></term><description>The children of <c>a:theme</c> from <see cref="SlotThemeElements"/> (0) to <see cref="SlotThemeExtensions"/> (4); the children of
/// <c>a:themeElements</c> from <see cref="SlotElementsColors"/> (100) to <see cref="SlotElementsExtensions"/> (103), where the whole <c>a:themeElements/a:extLst</c> is kept as one element at
/// its own slot; and the children of <c>a:extraClrSchemeLst</c> from <see cref="SlotExtraColorSchemesBase"/> (1000), the variant at position <c>i</c> having slot 1000 + <c>i</c>. Unknown
/// attributes of <c>a:theme</c> sit at <c>Attributes</c>, the extensions of <c>a:theme/a:extLst</c> other than the theme family at <c>ExtensionList</c>.</description></item>
/// <item><term><see cref="ColorScheme"/></term><description>The twelve slot elements 0 to 11 in schema order and <see cref="SlotColorSchemeExtensions"/> (12); what a slot element holds
/// besides its first color choice (further choices, PS0406, and content that markup compatibility leaves out) at <see cref="SlotColorContentBase"/> (100) + slot, to be written inside that slot
/// element after its color. Extensions at <c>ExtensionList</c>.</description></item>
/// <item><term><see cref="FontScheme"/></term><description><c>a:majorFont</c> 0, <c>a:minorFont</c> 1, <c>a:extLst</c> 2; extensions at <c>ExtensionList</c>.</description></item>
/// <item><term><see cref="ThemeFontCollection"/></term><description><c>a:latin</c> 0, <c>a:ea</c> 1, <c>a:cs</c> 2, the script font at position <c>i</c> 3 + <c>i</c>, <c>a:extLst</c>
/// <see cref="SlotFontCollectionExtensions"/>; extensions at <c>ExtensionList</c>.</description></item>
/// <item><term><see cref="FormatScheme"/></term><description>The four lists 0 to 3; inside list <c>l</c> (<see cref="FormatStyleList"/> order), the entry at position <c>i</c> has slot
/// <see cref="FormatListBase"/>(<c>l</c>) + <c>i</c>. An element of a list that is not an entry of that list (a non-fill element in a fill list, say) is kept at its gap so that the style
/// indexes do not move.</description></item>
/// <item><term><see cref="ObjectDefaults"/></term><description><c>a:spDef</c> 0, <c>a:lnDef</c> 1, <c>a:txDef</c> 2, <c>a:extLst</c> 3; extensions at <c>ExtensionList</c>.</description></item>
/// <item><term><see cref="ExtraColorScheme"/></term><description><c>a:clrScheme</c> 0, <c>a:clrMap</c> 1.</description></item>
/// <item><term><see cref="CustomColorCollection"/></term><description>The custom color at position <c>i</c> has slot <c>i</c>; what an <c>a:custClr</c> holds besides its first color
/// choice at <see cref="SlotCustomColorContentBase"/> + <c>i</c>.</description></item>
/// <item><term><see cref="ThemeOverride"/></term><description><c>a:clrScheme</c> 0, <c>a:fontScheme</c> 1, <c>a:fmtScheme</c> 2.</description></item>
/// </list>
/// <para>
/// A second element where the schema allows one is kept like an unknown child. The unknown attributes of the elements that have a node are kept at its <c>Attributes</c> anchor; those of
/// elements without a node of their own (<c>a:themeElements</c>, the lists, the color slots, <c>a:latin</c>, <c>a:font</c>, <c>a:custClr</c>), and the children of the font elements, are kept on the node
/// around them with the path of the element (<see cref="ValueElementContent"/>). The extension
/// order of each list is kept for the writer (<see cref="GetExtensionLayout"/>).
/// </para>
/// <para>
/// <b>Repairs.</b> A color scheme that lacks slots, or whose slot holds no color or a scheme color (a slot cannot refer to a slot, FR-THM-021), takes those slots from the default
/// theme (<see cref="ThemeRepairs"/>) and is reported once with PS0802 (FR-THM-024). A font collection without <c>a:latin</c>, or whose <c>a:latin</c> has no typeface, and a font
/// scheme without <c>a:majorFont</c> or <c>a:minorFont</c>, take the Latin typeface of the default theme and are reported with PS0805 (FR-THM-044). A theme without
/// <c>a:clrScheme</c> or <c>a:fontScheme</c> reports PS0802 or PS0805 the same way. A style list with fewer than three entries is kept as read and reported with PS0807 (FR-THM-061). A script
/// code that is not four letters is kept with PS0808 (FR-THM-042). A custom color without a color is dropped with PS0410. The limits <c>MaxScriptFontsPerCollection</c>,
/// <c>MaxFormatStylesPerList</c>, <c>MaxExtraColorSchemes</c>, <c>MaxCustomColors</c> and <c>MaxPreservedBytesPerPart</c> of the load apply.
/// </para>
/// <para>
/// A root element that is not the expected one is reported with PS2108 and nothing is read; the caller keeps the part as it was. XML that is not well-formed raises
/// <see cref="XmlException"/> to the caller, which keeps the part as it was (and, for an override part, reports PS0806, SR-THM-021).
/// </para>
/// </remarks>
internal static class ThemePartReader
{
    /// <summary>The URI of the <c>thm15:themeFamily</c> extension of <c>a:theme</c>, as the extension table of chapter 21 records it (SR-THM-008).</summary>
    internal const string ThemeFamilyUri = "{05A4C25C-085E-4340-85A3-A5531E510DB2}";

    /// <summary>The namespace of <c>thm15:themeFamily</c> ([MS-ODRAWXML]).</summary>
    internal const string Thm15 = "http://schemas.microsoft.com/office/thememl/2012/main";

    /// <summary>The slot of <c>a:themeElements</c> among the children of <c>a:theme</c>.</summary>
    internal const int SlotThemeElements = 0;

    /// <summary>The slot of <c>a:objectDefaults</c> among the children of <c>a:theme</c>.</summary>
    internal const int SlotObjectDefaults = 1;

    /// <summary>The slot of <c>a:extraClrSchemeLst</c> among the children of <c>a:theme</c>.</summary>
    internal const int SlotExtraColorSchemes = 2;

    /// <summary>The slot of <c>a:custClrLst</c> among the children of <c>a:theme</c>.</summary>
    internal const int SlotCustomColors = 3;

    /// <summary>The slot of <c>a:extLst</c> among the children of <c>a:theme</c>.</summary>
    internal const int SlotThemeExtensions = 4;

    /// <summary>The slot of <c>a:clrScheme</c> among the children of <c>a:themeElements</c>, on the theme.</summary>
    internal const int SlotElementsColors = 100;

    /// <summary>The slot of <c>a:fontScheme</c> among the children of <c>a:themeElements</c>, on the theme.</summary>
    internal const int SlotElementsFonts = 101;

    /// <summary>The slot of <c>a:fmtScheme</c> among the children of <c>a:themeElements</c>, on the theme.</summary>
    internal const int SlotElementsFormats = 102;

    /// <summary>The slot of <c>a:themeElements/a:extLst</c>, kept whole as an element at this slot of the theme.</summary>
    internal const int SlotElementsExtensions = 103;

    /// <summary>The slot of the first <c>a:extraClrScheme</c> among the children of <c>a:extraClrSchemeLst</c>, on the theme.</summary>
    internal const int SlotExtraColorSchemesBase = 1000;

    /// <summary>The slot of <c>a:extLst</c> among the children of <c>a:clrScheme</c> (after the twelve color slots 0 to 11).</summary>
    internal const int SlotColorSchemeExtensions = 12;

    /// <summary>The base of the slots for what a color slot element holds besides its color: slot element <c>s</c> uses this plus <c>s</c>.</summary>
    internal const int SlotColorContentBase = 100;

    /// <summary>The slot of <c>a:majorFont</c> among the children of <c>a:fontScheme</c>.</summary>
    internal const int SlotFontSchemeMajor = 0;

    /// <summary>The slot of <c>a:minorFont</c> among the children of <c>a:fontScheme</c>.</summary>
    internal const int SlotFontSchemeMinor = 1;

    /// <summary>The slot of <c>a:extLst</c> among the children of <c>a:fontScheme</c>.</summary>
    internal const int SlotFontSchemeExtensions = 2;

    /// <summary>The slot of <c>a:latin</c> among the children of a font collection.</summary>
    internal const int SlotLatin = 0;

    /// <summary>The slot of <c>a:ea</c> among the children of a font collection.</summary>
    internal const int SlotEastAsian = 1;

    /// <summary>The slot of <c>a:cs</c> among the children of a font collection.</summary>
    internal const int SlotComplexScript = 2;

    /// <summary>The slot of the first <c>a:font</c> among the children of a font collection; the script font at position <c>i</c> has this plus <c>i</c>.</summary>
    internal const int SlotScriptFontsBase = 3;

    /// <summary>The slot of <c>a:extLst</c> among the children of a font collection, above any script font.</summary>
    internal const int SlotFontCollectionExtensions = 1 << 30;

    /// <summary>The slot of <c>a:spDef</c> among the children of <c>a:objectDefaults</c>.</summary>
    internal const int SlotShapeDefault = 0;

    /// <summary>The slot of <c>a:lnDef</c> among the children of <c>a:objectDefaults</c>.</summary>
    internal const int SlotLineDefault = 1;

    /// <summary>The slot of <c>a:txDef</c> among the children of <c>a:objectDefaults</c>.</summary>
    internal const int SlotTextDefault = 2;

    /// <summary>The slot of <c>a:extLst</c> among the children of <c>a:objectDefaults</c>.</summary>
    internal const int SlotObjectDefaultsExtensions = 3;

    /// <summary>The slot of <c>a:clrScheme</c> among the children of <c>a:extraClrScheme</c>.</summary>
    internal const int SlotVariantColors = 0;

    /// <summary>The slot of <c>a:clrMap</c> among the children of <c>a:extraClrScheme</c>; what follows it is kept behind this slot of the variant.</summary>
    internal const int SlotVariantColorMap = 1;

    /// <summary>The base of the slots for what an <c>a:custClr</c> holds besides its color: the custom color at position <c>i</c> uses this plus <c>i</c>.</summary>
    internal const int SlotCustomColorContentBase = 1 << 30;

    /// <summary>The slot of <c>a:clrScheme</c> among the children of <c>a:themeOverride</c>.</summary>
    internal const int SlotOverrideColors = 0;

    /// <summary>The slot of <c>a:fontScheme</c> among the children of <c>a:themeOverride</c>.</summary>
    internal const int SlotOverrideFonts = 1;

    /// <summary>The slot of <c>a:fmtScheme</c> among the children of <c>a:themeOverride</c>.</summary>
    internal const int SlotOverrideFormats = 2;

    private const string A = PptxNames.DrawingMl;
    private const string NameAttribute = "name";
    private const string TypefaceAttribute = "typeface";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares its PS04xx codes the same way.
    private static readonly DiagnosticDescriptor s_missingColor = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");
    // The twelve color slot elements in schema order, which is the order of ThemeColorSlot.
    private static readonly string[] s_colorSlots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];

    // The extension table of the theme part: the one row that this reader owns, with its delegates. The shipped table of PptxExtensions lists the row as a placeholder; the
    // other parents of the part (a:clrScheme, a:fontScheme, a:majorFont, a:minorFont, a:objectDefaults) have no rows, so their extensions are preserved.
    private static readonly PptxExtensionTable s_extensions = new(
    [
        new PptxExtensionRow(
            [new PptxExtensionParent(A, "theme")],
            ThemeFamilyUri,
            "thm15:themeFamily",
            Thm15,
            PptxExtensionStatus.Observed,
            "namespace " + Thm15,
            [8],
            ReadThemeFamily,
            WriteThemeFamily,
            HasThemeFamily),
    ]);

    private static readonly ExtensionListHandler s_extensionList = new(s_extensions);

    // The element hand-off table without rows: the children are dispatched by the callbacks of the read state.
    private static readonly string[] s_fontAttributes = [TypefaceAttribute, "panose", "pitchFamily", "charset"];
    private static readonly string[] s_scriptFontAttributes = ["script", TypefaceAttribute];

    private static readonly PptxElementHandlerTable s_noRows = new([]);

    // The order of the extensions of each node as read, for the write (FR-PPTX-104): by the node that holds the preserved extensions.
    private static readonly ConditionalWeakTable<ModelNode, ExtensionListLayout> s_layouts = new();

    // The theme family that the extension delegate read, until the read of the theme sets it last.
    private static readonly ConditionalWeakTable<Theme, ThemeFamily> s_pendingFamilies = new();

    /// <summary>Gets the extension table of the theme part: the <c>thm15:themeFamily</c> row of <c>a:theme</c> with its delegates.</summary>
    internal static PptxExtensionTable Extensions => s_extensions;

    /// <summary>Gets the extension list handler over <see cref="Extensions"/>, which the writer of the part uses too.</summary>
    internal static ExtensionListHandler ExtensionList => s_extensionList;

    /// <summary>Gives the base of the slots of the entries of a style list of a format scheme (see the remarks of the class).</summary>
    /// <param name="list">The list.</param>
    /// <returns>The slot of the first entry of the list.</returns>
    internal static int FormatListBase(FormatStyleList list)
    {
        return ((int)list + 1) * 100_000_000;
    }

    /// <summary>Gets the order of the extensions of a node of a theme as they were read, for the writer (FR-PPTX-104).</summary>
    /// <param name="node">The theme, a color scheme, a font scheme, a font collection or the object defaults.</param>
    /// <returns>The layout, or <see langword="null"/> when the node was not read with an extension list.</returns>
    internal static ExtensionListLayout? GetExtensionLayout(ModelNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return s_layouts.TryGetValue(node, out ExtensionListLayout? layout) ? layout : null;
    }

    /// <summary>
    /// Gives the nodes of a copy of a theme the order of extensions that the nodes of the theme it was copied from were read with, so that a theme that a master stored as a copy
    /// (<c>SlideMaster.Theme</c> stores a clone, FR-THM-100) is written with its extensions in the order of the file (FR-PPTX-104). The two themes must have the same structure,
    /// as a theme and its <see cref="Theme.Clone"/> have.
    /// </summary>
    /// <param name="source">The theme that was read.</param>
    /// <param name="copy">A copy of <paramref name="source"/>.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static void CopyExtensionLayouts(Theme source, Theme copy)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(copy);
        CopyLayout(source, copy);
        CopyLayout(source.Colors, copy.Colors);
        CopyLayout(source.Fonts, copy.Fonts);
        CopyLayout(source.Fonts.Major, copy.Fonts.Major);
        CopyLayout(source.Fonts.Minor, copy.Fonts.Minor);
        CopyLayout(source.ObjectDefaults, copy.ObjectDefaults);
        int count = Math.Min(source.ExtraColorSchemes.Count, copy.ExtraColorSchemes.Count);
        for (int i = 0; i < count; i++)
        {
            CopyLayout(source.ExtraColorSchemes[i].Colors, copy.ExtraColorSchemes[i].Colors);
        }
    }

    private static void CopyLayout(ModelNode source, ModelNode copy)
    {
        if (s_layouts.TryGetValue(source, out ExtensionListLayout? layout))
        {
            s_layouts.AddOrUpdate(copy, layout);
        }
    }

    /// <summary>Reads a theme part (SR-THM-001 to SR-THM-009).</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="report">The report of the load, which counts what is preserved and takes the repairs of the recorder, or <see langword="null"/>.</param>
    /// <returns>The theme, which has no owner; <see langword="null"/> when the part has no root element or its root is not <c>a:theme</c> (PS2108).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the load was exceeded.</exception>
    public static Theme? Read(PptxReadContext context, PptxPartReader reader, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);

        // The recorder exists before the reader moves to the root, so it also receives the attributes of the root in ignored namespaces, which markup
        // compatibility hands out while it moves there.
        var theme = new Theme();
        var recorder = new PreservedXmlRecorder(reader, theme, context.Scope, report);
        try
        {
            if (!MoveToRoot(reader, "theme"))
            {
                return null;
            }

            new ReadState(context, reader, recorder, PartKind.Theme).ReadTheme(theme);
        }
        finally
        {
            recorder.Complete();
        }

        return theme;
    }

    /// <summary>Reads a theme override part (SR-THM-020): the color, font and format schemes that it holds, each present or not.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader of the part, before its first node or on its root element. On return it is on the end tag of the root, or on the root when it is empty.</param>
    /// <param name="report">The report of the load, or <see langword="null"/>.</param>
    /// <returns>The override, which has no owner; <see langword="null"/> when the part has no root element or its root is not <c>a:themeOverride</c> (PS2108).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="reader"/> is <see langword="null"/>.</exception>
    /// <exception cref="XmlException">The part is not well-formed; the caller preserves it and reports PS0806 (SR-THM-021).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of the load was exceeded.</exception>
    public static ThemeOverride? ReadOverride(PptxReadContext context, PptxPartReader reader, LoadReportBuilder? report = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(reader);

        var themeOverride = new ThemeOverride();
        var recorder = new PreservedXmlRecorder(reader, themeOverride, context.Scope, report);
        try
        {
            if (!MoveToRoot(reader, "themeOverride"))
            {
                return null;
            }

            new ReadState(context, reader, recorder, PartKind.ThemeOverride).ReadOverride(themeOverride);
        }
        finally
        {
            recorder.Complete();
        }

        return themeOverride;
    }

    // Moves the reader to the root element and tells whether it is the expected DrawingML element; another root is reported with PS2108.
    private static bool MoveToRoot(PptxPartReader reader, string localName)
    {
        while (reader.NodeType != XmlNodeType.Element)
        {
            if (!reader.Read())
            {
                return false;
            }
        }

        if (!string.Equals(reader.NamespaceURI, A, StringComparison.Ordinal) || !string.Equals(reader.LocalName, localName, StringComparison.Ordinal))
        {
            reader.Report(DiagnosticDescriptors.UnexpectedRootElement);
            return false;
        }

        return true;
    }

    private static bool IsNameAttribute(string namespaceUri, string localName)
    {
        return namespaceUri.Length == 0 && string.Equals(localName, NameAttribute, StringComparison.Ordinal);
    }


    private static int ColorSlotOf(string localName)
    {
        return Array.IndexOf(s_colorSlots, localName);
    }

    private static bool IsFill(string localName)
    {
        return localName is "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill";
    }

    // ---- the theme family extension ------------------------------------------------------------------------------------------------------------------

    // The reader is on the start tag of the a:ext. Its first thm15:themeFamily gives the family; anything else in the extension is not schema content and is dropped. The
    // family is held until the theme has been read, then set last (FR-THM-005).
    private static void ReadThemeFamily(PptxReadContext context, PptxPartReader reader, object owner)
    {
        var theme = (Theme)owner;
        if (reader.IsEmptyElement)
        {
            return;
        }

        int depth = reader.Depth;
        var values = new PptxValueReader(context, reader);
        bool taken = false;
        bool onNextNode = false;
        while (onNextNode || reader.Read())
        {
            onNextNode = false;
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth)
            {
                return;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            if (!taken
                && string.Equals(reader.NamespaceURI, Thm15, StringComparison.Ordinal)
                && string.Equals(reader.LocalName, "themeFamily", StringComparison.Ordinal))
            {
                taken = true;
                string name = values.TryReadString(NameAttribute, out _, required: true) ? reader.GetAttribute(NameAttribute) ?? string.Empty : string.Empty;
                _ = values.TryReadGuid("id", out Guid id, required: true);
                _ = values.TryReadGuid("vid", out Guid variantId, required: true);
                s_pendingFamilies.AddOrUpdate(theme, new ThemeFamily(name, id, variantId));
            }

            // The element is consumed with its content; the reader is then on the node after it, which the walk handles next.
            reader.Skip();
            onNextNode = true;
        }
    }

    // Writes thm15:themeFamily with its namespace declared on the element, as PowerPoint does; the GUIDs in upper case with braces.
    private static void WriteThemeFamily(PptxXmlWriter writer, object owner)
    {
        if (((Theme)owner).Family is not { } family)
        {
            return;
        }

        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("thm15", "themeFamily", Thm15);
        xml.WriteAttributeString(NameAttribute, family.Name);
        xml.WriteAttributeString("id", family.Id.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant());
        xml.WriteAttributeString("vid", family.VariantId.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant());
        xml.WriteEndElement();
    }

    private static bool HasThemeFamily(object owner)
    {
        return owner is Theme { Family: not null };
    }

    // The state of one read of a theme or theme override part.
    private sealed class ReadState
    {
        private readonly PptxReadContext _context;
        private readonly PptxPartReader _reader;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxValueReader _values;
        private readonly PartKind _kind;
        private readonly SettingsGapCursor _cursor = new();
        private readonly DiagnosticsReporter _diagnostics;
        private readonly ResourceLimits _limits;

        public ReadState(PptxReadContext context, PptxPartReader reader, PreservedXmlRecorder recorder, PartKind kind)
        {
            _context = context;
            _reader = reader;
            _recorder = recorder;
            _kind = kind;
            _values = new PptxValueReader(context, reader);
            _diagnostics = context.Scope.Diagnostics;
            _limits = context.Scope.Limits;
        }

        // ---- a:theme ---------------------------------------------------------------------------------------------------------------------------------

        public void ReadTheme(Theme theme)
        {
            theme.Name = _reader.GetAttribute(NameAttribute) ?? string.Empty;
            theme.ExtraColorSchemes.MaxCount = _limits.MaxExtraColorSchemes;
            theme.CustomColors.MaxCount = _limits.MaxCustomColors;
            ApplyLimits(theme.Fonts);
            theme.Formats.MaxStylesPerList = _limits.MaxFormatStylesPerList;
            _ = s_pendingFamilies.Remove(theme);

            bool elementsSeen = false;
            bool defaultsSeen = false;
            bool variantsSeen = false;
            bool customSeen = false;
            bool extensionsSeen = false;
            var found = new SchemesFound();
            using (_recorder.Enter(theme, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(IsNameAttribute);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    theme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "themeElements" when !elementsSeen:
                                    elementsSeen = true;
                                    ReadThemeElements(theme, found);
                                    _cursor.Known(SlotThemeElements);
                                    return;
                                case "objectDefaults" when !defaultsSeen:
                                    defaultsSeen = true;
                                    ReadObjectDefaults(theme.ObjectDefaults);
                                    _cursor.Known(SlotObjectDefaults);
                                    return;
                                case "extraClrSchemeLst" when !variantsSeen:
                                    variantsSeen = true;
                                    ReadExtraColorSchemes(theme);
                                    _cursor.Known(SlotExtraColorSchemes);
                                    return;
                                case "custClrLst" when !customSeen:
                                    customSeen = true;
                                    ReadCustomColors(theme.CustomColors);
                                    _cursor.Known(SlotCustomColors);
                                    return;
                                case PptxNames.ExtLst when !extensionsSeen:
                                    extensionsSeen = true;
                                    s_layouts.AddOrUpdate(theme, s_extensionList.Read(_context, reader, _recorder, A, "theme", theme));
                                    _cursor.Known(SlotThemeExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            // A theme without a color or font scheme takes them from the default theme, as a scheme without slots does (FR-THM-024, FR-THM-044).
            if (!found.Colors)
            {
                _reader.Report(DiagnosticDescriptors.ColorSchemeIncomplete);
                ThemeRepairs.FillMissingColors(theme.Colors, []);
            }

            if (!found.Fonts)
            {
                _reader.Report(DiagnosticDescriptors.FontSchemeIncomplete);
                theme.Fonts.Major.Latin = ThemeRepairs.GetLatinFont(major: true);
                theme.Fonts.Minor.Latin = ThemeRepairs.GetLatinFont(major: false);
            }

            // Last, so that no edit made while reading clears it (FR-THM-005).
            if (s_pendingFamilies.TryGetValue(theme, out ThemeFamily? family))
            {
                _ = s_pendingFamilies.Remove(theme);
                theme.SetFamilyForRead(family);
            }
        }

        // a:themeElements has no node of its own: its children are anchored on the theme, from SlotElementsColors.
        private void ReadThemeElements(Theme theme, SchemesFound found)
        {
            ReadOwnAttributes("themeElements");
            using (_cursor.Enter(SlotElementsColors))
            {
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    theme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "clrScheme" when !found.Colors:
                                    found.Colors = true;
                                    ReadColorScheme(theme.Colors);
                                    _cursor.Known(SlotElementsColors);
                                    return;
                                case "fontScheme" when !found.Fonts:
                                    found.Fonts = true;
                                    ReadFontScheme(theme.Fonts);
                                    _cursor.Known(SlotElementsFonts);
                                    return;
                                case "fmtScheme" when !found.Formats:
                                    found.Formats = true;
                                    ReadFormatScheme(theme.Formats);
                                    _cursor.Known(SlotElementsFormats);
                                    return;
                                case PptxNames.ExtLst when !found.Extensions:
                                    // The extension list of a:themeElements has no node to hold its extensions apart from those of a:theme: it is kept whole at its slot.
                                    found.Extensions = true;
                                    _cursor.Preserve(_recorder, in child, reader, SlotElementsExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // ---- a:themeOverride -------------------------------------------------------------------------------------------------------------------------

        public void ReadOverride(ThemeOverride themeOverride)
        {
            using (_recorder.Enter(themeOverride, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    themeOverride,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "clrScheme" when themeOverride.Colors is null:
                                    var colors = new ColorScheme();
                                    themeOverride.Colors = colors;
                                    ReadColorScheme(colors);
                                    _cursor.Known(SlotOverrideColors);
                                    return;
                                case "fontScheme" when themeOverride.Fonts is null:
                                    var fonts = new FontScheme();
                                    ApplyLimits(fonts);
                                    themeOverride.Fonts = fonts;
                                    ReadFontScheme(fonts);
                                    _cursor.Known(SlotOverrideFonts);
                                    return;
                                case "fmtScheme" when themeOverride.Formats is null:
                                    var formats = new FormatScheme { MaxStylesPerList = _limits.MaxFormatStylesPerList };
                                    themeOverride.Formats = formats;
                                    ReadFormatScheme(formats);
                                    _cursor.Known(SlotOverrideFormats);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // ---- a:clrScheme -----------------------------------------------------------------------------------------------------------------------------

        // Reads a:clrScheme into the scheme; the slots that the element does not give a usable color come from the default theme and are reported once (PS0802).
        private void ReadColorScheme(ColorScheme scheme)
        {
            scheme.Name = RequiredString(NameAttribute);
            bool[] seen = new bool[s_colorSlots.Length];
            bool[] read = new bool[s_colorSlots.Length];
            bool extensionsSeen = false;
            using (_recorder.Enter(scheme, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(IsNameAttribute);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    scheme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            int slot = ColorSlotOf(child.LocalName);
                            if (slot >= 0 && !seen[slot])
                            {
                                seen[slot] = true;
                                read[slot] = ReadColorSlot(scheme, slot);
                                _cursor.Known(slot);
                                return;
                            }

                            if (string.Equals(child.LocalName, PptxNames.ExtLst, StringComparison.Ordinal) && !extensionsSeen)
                            {
                                extensionsSeen = true;
                                s_layouts.AddOrUpdate(scheme, s_extensionList.Read(_context, reader, _recorder, A, "clrScheme", scheme));
                                _cursor.Known(SlotColorSchemeExtensions);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            if (Array.IndexOf(read, false) >= 0)
            {
                _reader.Report(DiagnosticDescriptors.ColorSchemeIncomplete);
                ThemeRepairs.FillMissingColors(scheme, read);
            }
        }

        // The reader is on the start tag of a slot element: its first color choice is the slot color; what else it holds is kept at the content slot of the slot.
        private bool ReadColorSlot(ColorScheme scheme, int slot)
        {
            ReadOwnAttributes(_reader.LocalName);
            using (_cursor.Enter(SlotColorContentBase + slot))
            {
                ColorSpec? color = DrawingColorReader.ReadChoice(_reader, _values, _recorder);
                if (color is null || color.Kind == ColorKind.Scheme)
                {
                    return false;
                }

                scheme[(ThemeColorSlot)slot] = color;
                return true;
            }
        }

        // ---- a:fontScheme ----------------------------------------------------------------------------------------------------------------------------

        private void ReadFontScheme(FontScheme scheme)
        {
            scheme.Name = RequiredString(NameAttribute);
            bool majorSeen = false;
            bool minorSeen = false;
            bool extensionsSeen = false;
            using (_recorder.Enter(scheme, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(IsNameAttribute);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    scheme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "majorFont" when !majorSeen:
                                    majorSeen = true;
                                    ReadFontCollection(scheme.Major);
                                    _cursor.Known(SlotFontSchemeMajor);
                                    return;
                                case "minorFont" when !minorSeen:
                                    minorSeen = true;
                                    ReadFontCollection(scheme.Minor);
                                    _cursor.Known(SlotFontSchemeMinor);
                                    return;
                                case PptxNames.ExtLst when !extensionsSeen:
                                    extensionsSeen = true;
                                    s_layouts.AddOrUpdate(scheme, s_extensionList.Read(_context, reader, _recorder, A, "fontScheme", scheme));
                                    _cursor.Known(SlotFontSchemeExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            if (!majorSeen || !minorSeen)
            {
                _reader.Report(DiagnosticDescriptors.FontSchemeIncomplete);
                if (!majorSeen)
                {
                    scheme.Major.Latin = ThemeRepairs.GetLatinFont(major: true);
                }

                if (!minorSeen)
                {
                    scheme.Minor.Latin = ThemeRepairs.GetLatinFont(major: false);
                }
            }
        }

        // Reads a:majorFont or a:minorFont into the collection, whose script fonts are replaced by those of the file.
        private void ReadFontCollection(ThemeFontCollection collection)
        {
            string localName = _reader.LocalName;
            collection.ClearLoadedScriptFonts();
            bool latinSeen = false;
            bool latinRead = false;
            bool eastAsianSeen = false;
            bool complexSeen = false;
            bool extensionsSeen = false;
            var scripts = new Dictionary<string, int>(StringComparer.Ordinal);
            using (_recorder.Enter(collection, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    collection,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "latin" when !latinSeen:
                                    latinSeen = true;
                                    if (ReadFont(isLatin: true) is { } latin)
                                    {
                                        collection.Latin = latin;
                                        latinRead = true;
                                    }

                                    ReadFontContent("latin", s_fontAttributes);
                                    _cursor.Known(SlotLatin);
                                    return;
                                case "ea" when !eastAsianSeen:
                                    eastAsianSeen = true;
                                    collection.EastAsian = ReadFont(isLatin: false) ?? ThemeFont.Empty;
                                    ReadFontContent("ea", s_fontAttributes);
                                    _cursor.Known(SlotEastAsian);
                                    return;
                                case "cs" when !complexSeen:
                                    complexSeen = true;
                                    collection.ComplexScript = ReadFont(isLatin: false) ?? ThemeFont.Empty;
                                    ReadFontContent("cs", s_fontAttributes);
                                    _cursor.Known(SlotComplexScript);
                                    return;
                                case "font" when !extensionsSeen:
                                    string script = RequiredString("script");
                                    string typeface = RequiredString(TypefaceAttribute);
                                    collection.AddLoadedScriptFont(script, typeface, _diagnostics);
                                    ReadFontContent(ValueElementContent.Key("font", script, scripts), s_scriptFontAttributes);
                                    _cursor.Known(SlotScriptFontsBase + collection.Scripts.Count - 1);
                                    return;
                                case PptxNames.ExtLst when !extensionsSeen:
                                    extensionsSeen = true;
                                    s_layouts.AddOrUpdate(collection, s_extensionList.Read(_context, reader, _recorder, A, localName, collection));
                                    _cursor.Known(SlotFontCollectionExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            if (!latinRead)
            {
                _reader.Report(DiagnosticDescriptors.FontSchemeIncomplete);
                collection.Latin = ThemeRepairs.GetLatinFont(major: string.Equals(localName, "majorFont", StringComparison.Ordinal));
            }
        }

        // Reads a:latin, a:ea or a:cs (CT_TextFont). A Latin font without a typeface gives null, so that the collection takes that of the default theme (FR-THM-044); another
        // font without one reads as empty with PS0410.
        private ThemeFont? ReadFont(bool isLatin)
        {
            string? typeface = _reader.GetAttribute(TypefaceAttribute);
            if (typeface is null)
            {
                if (isLatin)
                {
                    return null;
                }

                typeface = RequiredString(TypefaceAttribute);
            }

            string? panose = _reader.GetAttribute("panose");
            byte? pitchFamily = ReadSignedByte("pitchFamily");
            byte? charset = ReadSignedByte("charset");
            return new ThemeFont(typeface, panose, pitchFamily, charset);
        }

        // An xsd:byte held as the unsigned byte with the same bits; the unsigned spelling up to 255 is taken too.
        private byte? ReadSignedByte(string attribute)
        {
            if (!_values.TryReadInteger(attribute, sbyte.MinValue, byte.MaxValue, out long value))
            {
                return null;
            }

            return value < 0 ? unchecked((byte)(sbyte)value) : (byte)value;
        }

        // ---- a:fmtScheme -----------------------------------------------------------------------------------------------------------------------------

        private void ReadFormatScheme(FormatScheme scheme)
        {
            scheme.Name = _reader.GetAttribute(NameAttribute) ?? string.Empty;
            scheme.ClearStylesForRead();
            bool[] seen = new bool[4];
            using (_recorder.Enter(scheme, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(IsNameAttribute);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    scheme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            FormatStyleList? list = child.LocalName switch
                            {
                                "fillStyleLst" => FormatStyleList.Fill,
                                "lnStyleLst" => FormatStyleList.Line,
                                "effectStyleLst" => FormatStyleList.Effect,
                                "bgFillStyleLst" => FormatStyleList.BackgroundFill,
                                _ => null,
                            };
                            if (list is { } known && !seen[(int)known])
                            {
                                seen[(int)known] = true;
                                ReadStyleList(scheme, known);
                                _cursor.Known((int)known);
                                return;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            // A list with fewer than three entries, a missing one included, is kept as read (FR-THM-061).
            ReportShortList(scheme.FillStyles.Count, "fillStyleLst");
            ReportShortList(scheme.LineStyles.Count, "lnStyleLst");
            ReportShortList(scheme.EffectStyles.Count, "effectStyleLst");
            ReportShortList(scheme.BackgroundFillStyles.Count, "bgFillStyleLst");
        }

        // Reads the entries of one style list, each kept as the XML of its element (FR-THM-064); the frame of the format scheme is current.
        private void ReadStyleList(FormatScheme scheme, FormatStyleList list)
        {
            ReadOwnAttributes(_reader.LocalName);
            int listBase = FormatListBase(list);
            int count = 0;
            using (_cursor.Enter(listBase))
            {
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    scheme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal) && IsEntry(list, child.LocalName))
                        {
                            // The recorder builds the payload with the declarations, markup-compatibility context and relationship references it needs; it becomes the entry.
                            PreservedPayload entry = _recorder.RecordElement(PreservedAnchor.PartLevel);
                            _ = scheme.Preserved.Remove(entry);
                            scheme.AddLoadedStyle(list, entry, _diagnostics);
                            _cursor.Known(listBase + count);
                            count++;
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private static bool IsEntry(FormatStyleList list, string localName)
        {
            return list switch
            {
                FormatStyleList.Line => string.Equals(localName, "ln", StringComparison.Ordinal),
                FormatStyleList.Effect => string.Equals(localName, "effectStyle", StringComparison.Ordinal),
                _ => IsFill(localName),
            };
        }

        // The message names no list, so the list's element name keeps the reports of two short lists of one scheme apart (FR-DIA-042 would merge them).
        private void ReportShortList(int count, string listName)
        {
            if (count < 3)
            {
                _reader.Report(DiagnosticDescriptors.FormatSchemeShortList, deduplicationKey: "PS0807 " + listName);
            }
        }

        // ---- a:objectDefaults ------------------------------------------------------------------------------------------------------------------------

        private void ReadObjectDefaults(ObjectDefaults defaults)
        {
            bool extensionsSeen = false;
            using (_recorder.Enter(defaults, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    defaults,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "spDef" when defaults.Shape is null:
                                    defaults.Shape = ShapeDefaults.FromPayload(TakeElement(defaults));
                                    _cursor.Known(SlotShapeDefault);
                                    return;
                                case "lnDef" when defaults.Line is null:
                                    defaults.Line = ShapeDefaults.FromPayload(TakeElement(defaults));
                                    _cursor.Known(SlotLineDefault);
                                    return;
                                case "txDef" when defaults.Text is null:
                                    defaults.Text = ShapeDefaults.FromPayload(TakeElement(defaults));
                                    _cursor.Known(SlotTextDefault);
                                    return;
                                case PptxNames.ExtLst when !extensionsSeen:
                                    extensionsSeen = true;
                                    s_layouts.AddOrUpdate(defaults, s_extensionList.Read(_context, reader, _recorder, A, "objectDefaults", defaults));
                                    _cursor.Known(SlotObjectDefaultsExtensions);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // The element the reader is on as a payload of its own: recorded on the node of the current frame, then taken from it.
        private PreservedPayload TakeElement(ModelNode node)
        {
            PreservedPayload payload = _recorder.RecordElement(PreservedAnchor.PartLevel);
            _ = node.Preserved.Remove(payload);
            return payload;
        }

        // ---- a:extraClrSchemeLst ---------------------------------------------------------------------------------------------------------------------

        // a:extraClrSchemeLst has no node of its own: its children are anchored on the theme, from SlotExtraColorSchemesBase.
        private void ReadExtraColorSchemes(Theme theme)
        {
            ReadOwnAttributes("extraClrSchemeLst");
            using (_cursor.Enter(SlotExtraColorSchemesBase))
            {
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    theme,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal) && string.Equals(child.LocalName, "extraClrScheme", StringComparison.Ordinal))
                        {
                            ReadExtraColorScheme(theme.ExtraColorSchemes.AddLoaded(new ColorScheme(), _diagnostics));
                            _cursor.Known(SlotExtraColorSchemesBase + theme.ExtraColorSchemes.Count - 1);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        private void ReadExtraColorScheme(ExtraColorScheme variant)
        {
            bool colorsSeen = false;
            bool mapSeen = false;
            using (_recorder.Enter(variant, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    variant,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal))
                        {
                            switch (child.LocalName)
                            {
                                case "clrScheme" when !colorsSeen:
                                    colorsSeen = true;
                                    ReadColorScheme(variant.Colors);
                                    _cursor.Known(SlotVariantColors);
                                    return;
                                case "clrMap" when !mapSeen:
                                    mapSeen = true;
                                    ReadVariantColorMap(variant);
                                    _cursor.Known(SlotVariantColorMap);
                                    return;
                                default:
                                    break;
                            }
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }

            if (!colorsSeen)
            {
                _reader.Report(DiagnosticDescriptors.ColorSchemeIncomplete);
                ThemeRepairs.FillMissingColors(variant.Colors, []);
            }
        }

        // ---- a:custClrLst ----------------------------------------------------------------------------------------------------------------------------

        private static readonly Func<int, string> s_customColorPath = CustomColorPath;

        private void ReadCustomColors(CustomColorCollection colors)
        {
            using (_recorder.Enter(colors, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, _) => false);
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    colors,
                    (in PptxUnhandledChild child, PptxPartReader reader) =>
                    {
                        if (string.Equals(child.Namespace, A, StringComparison.Ordinal) && string.Equals(child.LocalName, "custClr", StringComparison.Ordinal))
                        {
                            ReadCustomColor(colors);
                            return;
                        }

                        _cursor.Preserve(_recorder, in child, reader, -1);
                    });
            }
        }

        // a:clrMap of an extra color scheme (SR-THM-033); unknown attributes and children stay with the map.
        private void ReadVariantColorMap(ExtraColorScheme variant)
        {
            var map = new ColorMap();
            ColorMapMapper.ReadAttributes(_reader, map, _diagnostics);
            variant.SetMap(map);
            using (_recorder.Enter(map, _cursor.Map))
            using (_cursor.Enter(0))
            {
                _ = _recorder.RecordUnknownAttributes(static (_, name) => ColorMapMapper.IsAttribute(name));
                _ = s_noRows.ReadChildren(
                    _context,
                    _reader,
                    _kind,
                    map,
                    (in PptxUnhandledChild child, PptxPartReader reader) => _cursor.Preserve(_recorder, in child, reader, -1));
            }
        }

        // Reads one a:custClr; one without a color is dropped with PS0410.
        private void ReadCustomColor(CustomColorCollection colors)
        {
            ThemeEdits.EnsureRoom(colors, LimitIds.MaxCustomColors, colors.MaxCount, colors.Count, _diagnostics);
            int index = colors.Count;
            string? name = _reader.GetAttribute(NameAttribute);
            int before = colors.PreservedOrNull?.Count ?? 0;
            ValueElementContent.ReadAttributes(_recorder, s_customColorPath, index, static (ns, local) => ns.Length == 0 && local == NameAttribute);
            _ = _reader.MoveToElement();
            ColorSpec? color;
            using (_cursor.Enter(SlotCustomColorContentBase + index))
            {
                color = DrawingColorReader.ReadChoice(_reader, _values, _recorder);
            }

            if (color is null)
            {
                _diagnostics.Report(s_missingColor, _reader.CurrentLocation());

                // The next color takes the path of this one.
                for (int i = (colors.PreservedOrNull?.Count ?? 0) - 1; i >= before; i--)
                {
                    if (colors.Preserved[i].Element is not null)
                    {
                        colors.Preserved.RemoveAt(i);
                    }
                }

                return;
            }

            colors.AddLoaded(name, color);
            _cursor.Known(index);
        }

        // ---- helpers ---------------------------------------------------------------------------------------------------------------------------------

        // Keeps the unknown attributes of an element without a node on the current node; the reader stays on the start tag.
        private void ReadOwnAttributes(string path, params string[] known)
        {
            ValueElementContent.ReadAttributes(_recorder, path, known);
            _ = _reader.MoveToElement();
        }

        // Keeps what a font element has beside its values; the reader ends on the end of the element.
        private void ReadFontContent(string path, string[] known)
        {
            ValueElementContent.ReadLeaf(_recorder, _reader, path, known);
        }

        private void ApplyLimits(FontScheme fonts)
        {
            fonts.Major.MaxScriptFonts = _limits.MaxScriptFontsPerCollection;
            fonts.Minor.MaxScriptFonts = _limits.MaxScriptFontsPerCollection;
        }

        // A required xsd:string attribute as written; a missing one is reported with PS0410 and reads as empty.
        private string RequiredString(string attribute)
        {
            return _values.TryReadString(attribute, out _, required: true) ? _reader.GetAttribute(attribute) ?? string.Empty : string.Empty;
        }
    }


    /// <summary>Makes the path of an <c>a:custClr</c> (<see cref="ValueElementContent"/>).</summary>
    /// <param name="index">The index of the color.</param>
    /// <returns>The path.</returns>
    internal static string CustomColorPath(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"custClr[{index}]");
    }

    // Which schemes a:themeElements held.
    private sealed class SchemesFound
    {
        public bool Colors { get; set; }

        public bool Fonts { get; set; }

        public bool Formats { get; set; }

        public bool Extensions { get; set; }
    }
}
