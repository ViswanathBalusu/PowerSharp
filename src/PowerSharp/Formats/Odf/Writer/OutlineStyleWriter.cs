// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>The presentation styles that a master is written as (spec 23 FR-ODP-372): each is named by the master name and a suffix.</summary>
internal enum OutlineStyleRole
{
    /// <summary><c>&lt;master&gt;-title</c>.</summary>
    Title = 0,

    /// <summary><c>&lt;master&gt;-subtitle</c>.</summary>
    Subtitle,

    /// <summary><c>&lt;master&gt;-outline1</c>, the body text of the first level.</summary>
    Outline1,

    /// <summary><c>&lt;master&gt;-outline2</c>, parented by <see cref="Outline1"/>.</summary>
    Outline2,

    /// <summary><c>&lt;master&gt;-outline3</c>, parented by <see cref="Outline2"/>.</summary>
    Outline3,

    /// <summary><c>&lt;master&gt;-outline4</c>, parented by <see cref="Outline3"/>.</summary>
    Outline4,

    /// <summary><c>&lt;master&gt;-outline5</c>, parented by <see cref="Outline4"/>.</summary>
    Outline5,

    /// <summary><c>&lt;master&gt;-outline6</c>, parented by <see cref="Outline5"/>.</summary>
    Outline6,

    /// <summary><c>&lt;master&gt;-outline7</c>, parented by <see cref="Outline6"/>.</summary>
    Outline7,

    /// <summary><c>&lt;master&gt;-outline8</c>, parented by <see cref="Outline7"/>.</summary>
    Outline8,

    /// <summary><c>&lt;master&gt;-outline9</c>, parented by <see cref="Outline8"/>.</summary>
    Outline9,

    /// <summary><c>&lt;master&gt;-notes</c>.</summary>
    Notes,

    /// <summary><c>&lt;master&gt;-background</c>.</summary>
    Background,

    /// <summary><c>&lt;master&gt;-backgroundobjects</c>.</summary>
    BackgroundObjects,
}

/// <summary>What one master gives the writer: its name, its text styles and what the writer cannot find in the text styles themselves.</summary>
/// <param name="MasterName">The name of the master as the user sees it; it may be empty (the writer then names it <c>Master</c>).</param>
/// <param name="Styles">The title, body and other list styles of the master (<c>p:txStyles</c>).</param>
/// <param name="SubtitleStyle">The list style of the subtitle placeholder of the master's title layout, or <see langword="null"/> when there is none (the subtitle then takes the first level of the body style, which is what a subtitle placeholder inherits).</param>
/// <param name="NotesStyle">The notes text style of the notes master (<c>p:notesStyle</c>), or <see langword="null"/> for none (the notes style then declares nothing).</param>
/// <param name="Background">The solid color of the master's background, or <see langword="null"/> for a background that declares no color.</param>
internal sealed record MasterTextStyleSource(
    string MasterName,
    MasterTextStyles Styles,
    ListStyle? SubtitleStyle = null,
    ListStyle? NotesStyle = null,
    ColorSpec? Background = null);

/// <summary>One property of an outline style: an attribute of one of its property elements, with the value as it is written.</summary>
/// <param name="Group">The property element that holds it: <see cref="OdfPropertyGroup.Graphic"/>, <see cref="OdfPropertyGroup.Paragraph"/> or <see cref="OdfPropertyGroup.Text"/>.</param>
/// <param name="Namespace">The namespace of the attribute.</param>
/// <param name="LocalName">The local name of the attribute.</param>
/// <param name="Value">The value as it is written.</param>
internal readonly record struct OutlineStyleProperty(OdfPropertyGroup Group, OdfNamespace Namespace, string LocalName, string Value);

/// <summary>The kind of a list level that an outline style holds.</summary>
internal enum OutlineListKind
{
    /// <summary>A paragraph without a bullet (<c>text:list-level-style-none</c>).</summary>
    None = 0,

    /// <summary>A character bullet (<c>text:list-level-style-bullet</c>).</summary>
    Bullet,

    /// <summary>An automatic number (<c>text:list-level-style-number</c>).</summary>
    Number,
}

/// <summary>The list level of one outline style: the bullet or number of the paragraphs at that level and where their text starts.</summary>
/// <param name="Level">The level, from 1 to 9.</param>
/// <param name="Kind">What the level has in front of its paragraphs.</param>
/// <param name="BulletChar">The bullet character, for <see cref="OutlineListKind.Bullet"/>.</param>
/// <param name="NumFormat"><c>style:num-format</c>, for <see cref="OutlineListKind.Number"/>.</param>
/// <param name="NumPrefix"><c>style:num-prefix</c>, or <see langword="null"/>.</param>
/// <param name="NumSuffix"><c>style:num-suffix</c>, or <see langword="null"/>.</param>
/// <param name="StartValue"><c>text:start-value</c>, 1 when the numbering starts at the default.</param>
/// <param name="RelativeSize"><c>text:bullet-relative-size</c>, or <see langword="null"/> when the bullet has the size of the text.</param>
/// <param name="MarginLeft"><c>fo:margin-left</c> of the level: where the text starts.</param>
/// <param name="TextIndent"><c>fo:text-indent</c> of the level: where the label starts relative to <paramref name="MarginLeft"/>.</param>
/// <param name="Color"><c>fo:color</c> of the label, or <see langword="null"/> when it follows the text.</param>
/// <param name="FontName"><c>style:font-name</c> of the label, or <see langword="null"/> when it follows the text.</param>
/// <param name="FontSize"><c>fo:font-size</c> of the label, or <see langword="null"/>.</param>
internal sealed record OutlineListLevel(
    int Level,
    OutlineListKind Kind,
    string? BulletChar,
    string? NumFormat,
    string? NumPrefix,
    string? NumSuffix,
    int StartValue,
    string? RelativeSize,
    string MarginLeft,
    string TextIndent,
    string? Color,
    string? FontName,
    string? FontSize)
{
    /// <summary>Gets <c>fo:font-size</c> of the label: LibreOffice reads the relative size from there, and not from <c>text:bullet-relative-size</c>.</summary>
    public string? LabelFontSize => FontSize ?? RelativeSize;

    /// <summary>
    /// Gets the place and the width of the label, or <see langword="null"/> when they cannot say where the text is: a first line that is indented to the right, or one
    /// that starts left of the text box. LibreOffice reads the margins of a list in a presentation in this form only, and adds the margin of the paragraph to them.
    /// </summary>
    public (string SpaceBefore, string LabelWidth)? LabelBox =>
        Kind != OutlineListKind.None && OdfLength.TryParse(MarginLeft, out Length margin) && OdfLength.TryParse(TextIndent, out Length indent)
            && indent <= Length.Zero && margin + indent >= Length.Zero
            ? (OdfLength.Format(margin + indent), OdfLength.Format(-indent))
            : null;
}

/// <summary>One presentation style of a master, as it is written.</summary>
internal sealed class OutlineStyle
{
    internal OutlineStyle(
        OutlineStyleRole role,
        string name,
        string? displayName,
        string? parentName,
        IReadOnlyList<OutlineStyleProperty> properties,
        OutlineListLevel? listLevel)
    {
        Role = role;
        Name = name;
        DisplayName = displayName;
        ParentName = parentName;
        Properties = properties;
        ListLevel = listLevel;
    }

    /// <summary>Gets the role of the style.</summary>
    public OutlineStyleRole Role { get; }

    /// <summary>Gets <c>style:name</c>: an NCName, unique among the styles of the document.</summary>
    public string Name { get; }

    /// <summary>Gets <c>style:display-name</c>, or <see langword="null"/> when it would equal the name.</summary>
    public string? DisplayName { get; }

    /// <summary>Gets <c>style:parent-style-name</c>, or <see langword="null"/> for a style without a parent.</summary>
    public string? ParentName { get; }

    /// <summary>Gets the properties in the order they are written: graphic, paragraph, then text properties.</summary>
    public IReadOnlyList<OutlineStyleProperty> Properties { get; }

    /// <summary>Gets the list level of an outline style, or <see langword="null"/> when the level declares no bullet group.</summary>
    public OutlineListLevel? ListLevel { get; }
}

/// <summary>The styles that one master was written as.</summary>
internal sealed class OutlineStyleSet
{
    private readonly OutlineStyle[] _styles;

    internal OutlineStyleSet(string masterName, string baseName, OutlineStyle[] styles)
    {
        MasterName = masterName;
        BaseName = baseName;
        _styles = styles;
    }

    /// <summary>Gets the name of the master as the user sees it.</summary>
    public string MasterName { get; }

    /// <summary>Gets the NCName-safe, document-unique name that the names of the styles start with.</summary>
    public string BaseName { get; }

    /// <summary>Gets the styles in the order they are written: title, subtitle, outline 1 to 9, notes, background, background objects.</summary>
    public IReadOnlyList<OutlineStyle> Styles => _styles;

    /// <summary>Gets the style of a role.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The style.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a member of <see cref="OutlineStyleRole"/>.</exception>
    public OutlineStyle this[OutlineStyleRole role]
    {
        get
        {
            if ((uint)role >= (uint)_styles.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(role));
            }

            return _styles[(int)role];
        }
    }

    /// <summary>Gets the name of the style of a role, the name that placeholders refer to with <c>presentation:style-name</c> (FR-ODP-377).</summary>
    /// <param name="role">The role.</param>
    /// <returns>The name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a member of <see cref="OutlineStyleRole"/>.</exception>
    public string NameOf(OutlineStyleRole role)
    {
        return this[role].Name;
    }
}

/// <summary>
/// Writes the text styles of slide masters as the presentation styles that producers read as master text formatting (spec 23 FR-ODP-372, FR-ODP-373,
/// FR-ODP-440, section 6.8): <c>&lt;master&gt;-title</c>, <c>-subtitle</c>, <c>-outline1</c> to <c>-outline9</c>, <c>-notes</c>, <c>-background</c> and
/// <c>-backgroundobjects</c>, children of <c>office:styles</c> in <c>styles.xml</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Names.</b> The name of a master is turned into an NCName by <see cref="OdfName.Encode"/> (<c>Office Theme</c> is <c>Office_20_Theme</c>), and
/// the user-visible text goes in <c>style:display-name</c>. A master without a name is <c>Master</c>. When any of the fourteen names of a master is
/// taken (two masters with one name, or a name that happens to look like the style of another), the master takes the next free number: its
/// user-visible name gets the suffix <c> 2</c>, <c> 3</c> and so on, and the names follow from it. Names are compared as given (SR-ODP-008).
/// </para>
/// <para>
/// <b>Chain.</b> Outline level <c>n</c> has outline level <c>n - 1</c> as its parent, and writes only what differs from the values that the chain gives
/// it. The model's levels do not inherit from one another (a level of a list style inherits from the default level and then from the schema), so a
/// value that level <c>n</c> does not declare while the chain above it does is written as the schema default (<c>0cm</c> for a margin, <c>normal</c> for
/// a weight, <c>none</c> for an underline), which keeps the level what it was. The title, subtitle and notes styles and the first outline level have
/// no parent and write every value that their level declares. A value that no level declares is not written, so the producer's own default applies
/// there; the exceptions are the graphic properties of the title, subtitle, notes and first outline style, which write no stroke and no fill, because
/// the shape that a placeholder becomes would otherwise take the fill of the producer's default graphic style.
/// </para>
/// <para>
/// <b>Properties.</b> The paragraph properties are the margins, indent, alignment, line and paragraph spacing, tab distance, writing direction and
/// the line breaking flags; the text properties are the typefaces, size, weight, slant, underline, strike-through, capitals, spacing, baseline shift,
/// language, color, opacity and highlight color of the default run properties of the level (<c>a:defRPr</c>). The level's own values win over the default level
/// (<c>a:defPPr</c>) of the list style, property by property. Font sizes are written in points (exact in 0.01 pt), every other length in centimeters
/// (SR-ODP-001). The bullet group (<c>a:buChar</c>, <c>a:buAutoNum</c>, <c>a:buNone</c> with its color, size and font) of an outline level becomes a
/// <c>text:list-style</c> inside the style that holds that one level (FR-ODP-199 reads it back from there). Theme colors and fonts are resolved by
/// <see cref="OdfThemeResolver"/>, which reports <c>PS2340</c> once; the typefaces that were written are collected in <see cref="Typefaces"/> for the
/// font face declarations (FR-ODP-390).
/// </para>
/// <para>
/// The output depends on the order of <see cref="Add"/> and nothing else. The writer is not thread-safe: it belongs to one save.
/// </para>
/// </remarks>
internal sealed class OutlineStyleWriter
{
    private const int RoleCount = (int)OutlineStyleRole.BackgroundObjects + 1;
    private const int OutlineLevels = 9;
    private const int CentipointsPerPoint = 100;
    private const string BackgroundObjectsSuffix = "backgroundobjects";

    private static readonly string[] s_suffixes =
    [
        "title", "subtitle",
        "outline1", "outline2", "outline3", "outline4", "outline5", "outline6", "outline7", "outline8", "outline9",
        "notes", "background", BackgroundObjectsSuffix,
    ];

    // The order is the order of writing: paragraph properties, then text properties. Reset is the value that the schema of the model gives a property
    // that nothing declares, so that a level can take it back from the chain above it; null for a property that has no such value.
    private static readonly SlotInfo[] s_slots = BuildSlots();

    private OdfThemeResolver _theme;
    private readonly OperationScope _scope;
    private readonly HashSet<string> _used = new(StringComparer.Ordinal);
    private readonly SortedSet<string> _typefaces = new(StringComparer.Ordinal);
    private readonly List<OutlineStyleSet> _sets = [];

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="theme">The resolver of theme colors and fonts of the save.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OutlineStyleWriter(OdfThemeResolver theme, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(scope);
        _theme = theme;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>The properties that a level of a text style declares, in the order they are written: the paragraph properties, then the text properties.</summary>
    internal enum Slot
    {
        MarginLeft,
        MarginRight,
        TextIndent,
        MarginTop,
        MarginBottom,
        LineHeight,
        TextAlign,
        TextAlignLast,
        TabStopDistance,
        WritingMode,
        PunctuationWrap,
        LineBreak,
        FontName,
        FontNameAsian,
        FontNameComplex,
        FontSize,
        FontWeight,
        FontStyle,
        UnderlineStyle,
        UnderlineType,
        UnderlineWidth,
        UnderlineMode,
        LineThroughStyle,
        LineThroughType,
        FontVariant,
        TextTransform,
        LetterSpacing,
        TextPosition,
        Language,
        Country,
        Script,
        Color,
        Opacity,
        BackgroundColor,
        Count,
    }

    /// <summary>Gets or sets the resolver of the theme colors and fonts of what is written next: the slides and masters of a presentation can have different themes.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    internal OdfThemeResolver Theme
    {
        get => _theme;
        set => _theme = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets the sets that were added, in the order they were added.</summary>
    public IReadOnlyList<OutlineStyleSet> Sets => _sets;

    /// <summary>Gets the typefaces that the written styles name with <c>style:font-name</c> and its variants, in ordinal order, without repeats.</summary>
    public IReadOnlyCollection<string> Typefaces => _typefaces;

    /// <summary>Gets what a slot is written as: its property element, namespace, local name, and the value that takes a value of the chain back.</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>The description.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slot"/> is not a property slot.</exception>
    internal static SlotInfo SlotOf(Slot slot)
    {
        if ((uint)slot >= (uint)Slot.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(slot));
        }

        return s_slots[(int)slot];
    }

    /// <summary>Gets the suffix that the name of a style of a role ends with, after the hyphen: <c>title</c>, <c>outline3</c>, <c>backgroundobjects</c>.</summary>
    /// <param name="role">The role.</param>
    /// <returns>The suffix.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="role"/> is not a member of <see cref="OutlineStyleRole"/>.</exception>
    public static string SuffixOf(OutlineStyleRole role)
    {
        if ((uint)role >= (uint)s_suffixes.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(role));
        }

        return s_suffixes[(int)role];
    }

    /// <summary>Adds a master: names its styles and derives their content.</summary>
    /// <param name="source">The master.</param>
    /// <returns>The styles of the master.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or one of its members that must be given is <see langword="null"/>.</exception>
    public OutlineStyleSet Add(MasterTextStyleSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.MasterName, nameof(source));
        ArgumentNullException.ThrowIfNull(source.Styles, nameof(source));
        _scope.Cancellation.ThrowIfCancellationRequested();

        (string baseName, string shown) = AllocateBase(source.MasterName);
        var styles = new OutlineStyle[RoleCount];
        string?[]? previousOutline = null;
        for (int i = 0; i < RoleCount; i++)
        {
            var role = (OutlineStyleRole)i;
            string name = baseName + "-" + s_suffixes[i];
            _ = _used.Add(name);
            string display = shown + "-" + s_suffixes[i];
            string? displayName = string.Equals(display, name, StringComparison.Ordinal) ? null : display;
            string? parentName = role is > OutlineStyleRole.Outline1 and <= OutlineStyleRole.Outline9 ? styles[i - 1].Name : null;
            styles[i] = BuildStyle(source, role, name, displayName, parentName, ref previousOutline);
        }

        var set = new OutlineStyleSet(source.MasterName, baseName, styles);
        _sets.Add(set);
        return set;
    }

    /// <summary>Writes the styles of every added master as children of <c>office:styles</c>; the element itself is the caller's.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void Write(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (OutlineStyleSet set in _sets)
        {
            foreach (OutlineStyle style in set.Styles)
            {
                WriteStyle(writer, style);
            }
        }
    }

    private static SlotInfo[] BuildSlots()
    {
        const OdfPropertyGroup P = OdfPropertyGroup.Paragraph;
        const OdfPropertyGroup T = OdfPropertyGroup.Text;
        var slots = new SlotInfo[(int)Slot.Count];
        slots[(int)Slot.MarginLeft] = new(P, OdfNamespace.Fo, "margin-left", "0cm");
        slots[(int)Slot.MarginRight] = new(P, OdfNamespace.Fo, "margin-right", "0cm");
        slots[(int)Slot.TextIndent] = new(P, OdfNamespace.Fo, "text-indent", "0cm");
        slots[(int)Slot.MarginTop] = new(P, OdfNamespace.Fo, "margin-top", "0cm");
        slots[(int)Slot.MarginBottom] = new(P, OdfNamespace.Fo, "margin-bottom", "0cm");
        slots[(int)Slot.LineHeight] = new(P, OdfNamespace.Fo, "line-height", "100%");
        slots[(int)Slot.TextAlign] = new(P, OdfNamespace.Fo, "text-align", "left");
        slots[(int)Slot.TextAlignLast] = new(P, OdfNamespace.Fo, "text-align-last", "start");
        slots[(int)Slot.TabStopDistance] = new(P, OdfNamespace.Style, "tab-stop-distance", "2.54cm");
        slots[(int)Slot.WritingMode] = new(P, OdfNamespace.Style, "writing-mode", "lr-tb");
        slots[(int)Slot.PunctuationWrap] = new(P, OdfNamespace.Style, "punctuation-wrap", "simple");
        slots[(int)Slot.LineBreak] = new(P, OdfNamespace.Style, "line-break", "strict");
        slots[(int)Slot.FontName] = new(T, OdfNamespace.Style, "font-name", null);
        slots[(int)Slot.FontNameAsian] = new(T, OdfNamespace.Style, "font-name-asian", null);
        slots[(int)Slot.FontNameComplex] = new(T, OdfNamespace.Style, "font-name-complex", null);
        slots[(int)Slot.FontSize] = new(T, OdfNamespace.Fo, "font-size", null);
        slots[(int)Slot.FontWeight] = new(T, OdfNamespace.Fo, "font-weight", "normal");
        slots[(int)Slot.FontStyle] = new(T, OdfNamespace.Fo, "font-style", "normal");
        slots[(int)Slot.UnderlineStyle] = new(T, OdfNamespace.Style, "text-underline-style", "none");
        slots[(int)Slot.UnderlineType] = new(T, OdfNamespace.Style, "text-underline-type", null);
        slots[(int)Slot.UnderlineWidth] = new(T, OdfNamespace.Style, "text-underline-width", null);
        slots[(int)Slot.UnderlineMode] = new(T, OdfNamespace.Style, "text-underline-mode", "continuous");
        slots[(int)Slot.LineThroughStyle] = new(T, OdfNamespace.Style, "text-line-through-style", "none");
        slots[(int)Slot.LineThroughType] = new(T, OdfNamespace.Style, "text-line-through-type", null);
        slots[(int)Slot.FontVariant] = new(T, OdfNamespace.Fo, "font-variant", "normal");
        slots[(int)Slot.TextTransform] = new(T, OdfNamespace.Fo, "text-transform", "none");
        slots[(int)Slot.LetterSpacing] = new(T, OdfNamespace.Fo, "letter-spacing", "0cm");
        slots[(int)Slot.TextPosition] = new(T, OdfNamespace.Style, "text-position", "0% 100%");
        slots[(int)Slot.Language] = new(T, OdfNamespace.Fo, "language", null);
        slots[(int)Slot.Country] = new(T, OdfNamespace.Fo, "country", null);
        slots[(int)Slot.Script] = new(T, OdfNamespace.Fo, "script", null);
        slots[(int)Slot.Color] = new(T, OdfNamespace.Fo, "color", "#000000");
        slots[(int)Slot.Opacity] = new(T, OdfNamespace.Loext, "opacity", "100%");
        slots[(int)Slot.BackgroundColor] = new(T, OdfNamespace.Fo, "background-color", "transparent");
        return slots;
    }

    private (string BaseName, string Shown) AllocateBase(string masterName)
    {
        string visible = masterName.Length == 0 ? "Master" : masterName;
        for (int number = 1; ; number++)
        {
            string shown = number == 1 ? visible : visible + " " + number.ToString(CultureInfo.InvariantCulture);
            string encoded = OdfName.Encode(shown, out _);
            bool free = true;
            foreach (string suffix in s_suffixes)
            {
                if (_used.Contains(encoded + "-" + suffix))
                {
                    free = false;
                    break;
                }
            }

            if (free)
            {
                return (encoded, shown);
            }
        }
    }

    private OutlineStyle BuildStyle(
        MasterTextStyleSource source,
        OutlineStyleRole role,
        string name,
        string? displayName,
        string? parentName,
        ref string?[]? previousOutline)
    {
        var properties = new List<OutlineStyleProperty>();
        switch (role)
        {
            case OutlineStyleRole.Background:
                AddBackgroundGraphic(properties, source.Background);
                return new OutlineStyle(role, name, displayName, parentName, properties, null);
            case OutlineStyleRole.BackgroundObjects:
                AddGraphicNone(properties);
                return new OutlineStyle(role, name, displayName, parentName, properties, null);
            default:
                break;
        }

        ListStyle? list = role switch
        {
            OutlineStyleRole.Title => source.Styles.Title,
            OutlineStyleRole.Subtitle => source.SubtitleStyle ?? source.Styles.Body,
            OutlineStyleRole.Notes => source.NotesStyle,
            _ => source.Styles.Body,
        };
        int level = role is >= OutlineStyleRole.Outline1 and <= OutlineStyleRole.Outline9 ? role - OutlineStyleRole.Outline1 : 0;
        bool isOutline = role is >= OutlineStyleRole.Outline1 and <= OutlineStyleRole.Outline9;
        if (!isOutline || role == OutlineStyleRole.Outline1)
        {
            AddGraphicNone(properties);
        }

        ParagraphProperties? own = list?.GetLevel(level);
        ParagraphProperties? fallback = list?.DefaultLevel;
        string?[] declared = Declare(own, fallback);
        OutlineListLevel? listLevel = isOutline ? BuildListLevel(level + 1, own, fallback) : null;
        if (listLevel?.LabelBox is not null)
        {
            // The list has the margin and the indent; those of the paragraph would come on top.
            declared[(int)Slot.MarginLeft] = "0cm";
            declared[(int)Slot.TextIndent] = "0cm";
        }

        string?[] effective = new string?[(int)Slot.Count];
        string?[]? parent = role > OutlineStyleRole.Outline1 && isOutline ? previousOutline : null;
        for (int i = 0; i < effective.Length; i++)
        {
            string? desired = declared[i];
            string? inherited = parent?[i];
            if (desired is null && inherited is not null)
            {
                desired = s_slots[i].Reset;
            }

            if (desired is not null && !string.Equals(desired, inherited, StringComparison.Ordinal))
            {
                properties.Add(new OutlineStyleProperty(s_slots[i].Group, s_slots[i].Namespace, s_slots[i].LocalName, desired));
            }

            effective[i] = desired ?? inherited;
        }

        if (isOutline)
        {
            previousOutline = effective;
        }

        return new OutlineStyle(role, name, displayName, parentName, properties, listLevel);
    }

    private static void AddGraphicNone(List<OutlineStyleProperty> properties)
    {
        properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", "none"));
        properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "none"));
    }

    private void AddBackgroundGraphic(List<OutlineStyleProperty> properties, ColorSpec? background)
    {
        properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "stroke", "none"));
        if (background is null)
        {
            properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "none"));
            return;
        }

        properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill", "solid"));
        properties.Add(new OutlineStyleProperty(OdfPropertyGroup.Graphic, OdfNamespace.Draw, "fill-color", OdfColor.Format(_theme.ResolveColor(background))));
    }

    // The values that a level declares, as ODF text, by slot. The level's own value wins over the default level of the list style, property by property.
    private string?[] Declare(ParagraphProperties? own, ParagraphProperties? fallback)
    {
        string?[] values = new string?[(int)Slot.Count];
        // Writing must not create the default run properties of a level that has none.
        RunProperties? ownRun = own?.DefaultRunPropertiesOrNull;
        RunProperties? fallbackRun = fallback?.DefaultRunPropertiesOrNull;
        DeclareParagraph(values, own, fallback, PickValue(ownRun, fallbackRun, r => r.Size));
        DeclareText(values, ownRun, fallbackRun);
        CollectTypefaces(values);
        return values;
    }

    /// <summary>Declares the paragraph properties of a level, by slot: the value of <paramref name="own"/> wins over that of <paramref name="fallback"/>, property by property.</summary>
    /// <param name="values">The values by <see cref="Slot"/>; the slots that a level declares are set, the others are left as they are.</param>
    /// <param name="own">The level, or <see langword="null"/>.</param>
    /// <param name="fallback">The level that it falls back to, or <see langword="null"/>.</param>
    /// <param name="fontSize">The size of the text that a percentage of the text size is taken of, or <see langword="null"/> when the size is not known (PS2325 when a percentage needs it).</param>
    internal void DeclareParagraph(string?[] values, ParagraphProperties? own, ParagraphProperties? fallback, Length? fontSize)
    {
        if (PickValue(own, fallback, p => p.MarginLeft) is { } marginLeft)
        {
            values[(int)Slot.MarginLeft] = OdfLength.Format(marginLeft);
        }

        if (PickValue(own, fallback, p => p.MarginRight) is { } marginRight)
        {
            values[(int)Slot.MarginRight] = OdfLength.Format(marginRight);
        }

        if (PickValue(own, fallback, p => p.Indent) is { } indent)
        {
            values[(int)Slot.TextIndent] = OdfLength.Format(indent);
        }

        values[(int)Slot.MarginTop] = FormatParagraphSpacing(PickValue(own, fallback, p => p.SpaceBefore), fontSize);
        values[(int)Slot.MarginBottom] = FormatParagraphSpacing(PickValue(own, fallback, p => p.SpaceAfter), fontSize);
        if (PickValue(own, fallback, p => p.LineSpacing) is { } lineSpacing)
        {
            values[(int)Slot.LineHeight] = lineSpacing.Unit == TextSpacingUnit.Percent ? OdfPercent.Format(lineSpacing.Percent) : OdfLength.Format(lineSpacing.Points);
        }

        if (PickValue(own, fallback, p => p.Alignment) is { } alignment)
        {
            DeclareAlignment(values, alignment);
        }

        if (PickValue(own, fallback, p => p.DefaultTabSize) is { } tabSize)
        {
            values[(int)Slot.TabStopDistance] = OdfLength.Format(tabSize);
        }

        if (PickValue(own, fallback, p => p.RightToLeft) is { } rightToLeft)
        {
            values[(int)Slot.WritingMode] = rightToLeft ? "rl-tb" : "lr-tb";
        }

        if (PickValue(own, fallback, p => p.HangingPunctuation) is { } hanging)
        {
            values[(int)Slot.PunctuationWrap] = hanging ? "hanging" : "simple";
        }

        if (PickValue(own, fallback, p => p.EastAsianLineBreak) is { } eastAsian)
        {
            values[(int)Slot.LineBreak] = eastAsian ? "strict" : "normal";
        }
    }

    // A percentage of the text size becomes a length by the size of the text at the level; without a declared size there is nothing to take it of.
    private string? FormatParagraphSpacing(TextSpacing? spacing, Length? fontSize)
    {
        if (spacing is not { } value)
        {
            return null;
        }

        if (value.Unit == TextSpacingUnit.Points)
        {
            return OdfLength.Format(value.Points);
        }

        if (fontSize is { } size && OdfPercent.TryResolve(value.Percent, size, out Length length))
        {
            return OdfLength.Format(length);
        }

        Losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "outline.spacing.percent");
        return null;
    }

    private void DeclareAlignment(string?[] values, TextAlignment alignment)
    {
        switch (alignment)
        {
            case TextAlignment.Left:
                values[(int)Slot.TextAlign] = "left";
                break;
            case TextAlignment.Center:
                values[(int)Slot.TextAlign] = "center";
                break;
            case TextAlignment.Right:
                values[(int)Slot.TextAlign] = "right";
                break;
            case TextAlignment.Justify:
                values[(int)Slot.TextAlign] = "justify";
                break;
            case TextAlignment.Distributed:
                // Distributed text spreads the last line too: justified with a justified last line (the reverse of FR-ODP-195).
                values[(int)Slot.TextAlign] = "justify";
                values[(int)Slot.TextAlignLast] = "justify";
                break;
            case TextAlignment.JustifyLow:
            case TextAlignment.ThaiDistributed:
                values[(int)Slot.TextAlign] = "justify";
                Losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "outline.alignment");
                break;
            default:
                break;
        }
    }

    /// <summary>
    /// Declares the text properties of run properties, by slot: the value of <paramref name="own"/> wins over that of <paramref name="fallback"/>,
    /// property by property. The typefaces are not collected: <see cref="CollectTypefaces"/> collects those that are used.
    /// </summary>
    /// <param name="values">The values by <see cref="Slot"/>; the slots that the run properties declare are set, the others are left as they are.</param>
    /// <param name="own">The run properties, or <see langword="null"/>.</param>
    /// <param name="fallback">The run properties that it falls back to, or <see langword="null"/>.</param>
    /// <param name="nearer">
    /// What nearer layers declare already, or <see langword="null"/>: a typeface or a color that is not used then is not taken from the theme either, so that <c>PS2340</c> is only
    /// reported for a value that is written.
    /// </param>
    internal void DeclareText(string?[] values, RunProperties? own, RunProperties? fallback, string?[]? nearer = null)
    {
        DeclareTypeface(values, Slot.FontName, PickReference(own, fallback, r => r.Latin), nearer);
        DeclareTypeface(values, Slot.FontNameAsian, PickReference(own, fallback, r => r.EastAsian), nearer);
        DeclareTypeface(values, Slot.FontNameComplex, PickReference(own, fallback, r => r.ComplexScript), nearer);
        if (PickValue(own, fallback, r => r.Size) is { } size)
        {
            values[(int)Slot.FontSize] = FormatPoints(size);
        }

        if (PickValue(own, fallback, r => r.Bold) is { } bold)
        {
            values[(int)Slot.FontWeight] = bold ? "bold" : "normal";
        }

        if (PickValue(own, fallback, r => r.Italic) is { } italic)
        {
            values[(int)Slot.FontStyle] = italic ? "italic" : "normal";
        }

        if (PickValue(own, fallback, r => r.Underline) is { } underline)
        {
            DeclareUnderline(values, underline);
        }

        if (PickValue(own, fallback, r => r.Strike) is { } strike)
        {
            DeclareStrike(values, strike);
        }

        if (PickValue(own, fallback, r => r.Caps) is { } caps)
        {
            DeclareCaps(values, caps);
        }

        if (PickValue(own, fallback, r => r.Spacing) is { } spacing)
        {
            values[(int)Slot.LetterSpacing] = OdfLength.Format(spacing);
        }

        if (PickValue(own, fallback, r => r.Baseline) is { } baseline)
        {
            // A shifted line is set smaller, as producers set superscript and subscript; the baseline of the model has no size of its own.
            values[(int)Slot.TextPosition] = baseline.Units == 0 ? "0% 100%" : OdfPercent.Format(baseline) + " 58%";
        }

        if (PickReference(own, fallback, r => r.Language) is { } language)
        {
            DeclareLanguage(values, language);
        }

        if (nearer?[(int)Slot.Color] is null && nearer?[(int)Slot.Opacity] is null && PickReference(own, fallback, r => r.Fill) is { } fill)
        {
            DeclareFill(values, fill);
        }

        if (nearer?[(int)Slot.BackgroundColor] is null && PickReference(own, fallback, r => r.Highlight) is { } highlight)
        {
            values[(int)Slot.BackgroundColor] = OdfColor.Format(_theme.ResolveColor(highlight));
        }
    }

    private void DeclareTypeface(string?[] values, Slot slot, TextFont? font, string?[]? nearer)
    {
        if (nearer?[(int)slot] is null)
        {
            values[(int)slot] = _theme.ResolveTypeface(font);
        }
    }

    // Text has one color in ODF: a gradient, a pattern or a picture becomes its first color. Text without a fill is drawn, but cannot be seen.
    private void DeclareFill(string?[] values, Fill fill)
    {
        if (fill is not SolidFill)
        {
            Losses.Report(DiagnosticDescriptors.TextFeatureApproximated, "text.fill");
        }

        if (OdfGraphicStyleWriter.ColorOf(fill) is not { } color)
        {
            values[(int)Slot.Opacity] = "0%";
            return;
        }

        values[(int)Slot.Color] = OdfColor.Format(_theme.ResolveColor(color));
        Ratio opacity = _theme.ResolveOpacity(color);
        values[(int)Slot.Opacity] = opacity == Ratio.One ? null : OdfPercent.Format(opacity);
    }

    // The reverse of spec 23 section 5.7: style, type and width of the underline, and the mode for the underline of words only.
    private static void DeclareUnderline(string?[] values, TextUnderline underline)
    {
        string style;
        string type = "single";
        string width = "auto";
        switch (underline)
        {
            case TextUnderline.None:
                values[(int)Slot.UnderlineStyle] = "none";
                return;
            case TextUnderline.Words:
                values[(int)Slot.UnderlineMode] = "skip-white-space";
                style = "solid";
                break;
            case TextUnderline.Single:
                style = "solid";
                break;
            case TextUnderline.Double:
                style = "solid";
                type = "double";
                break;
            case TextUnderline.Heavy:
                style = "solid";
                width = "bold";
                break;
            case TextUnderline.Dotted:
                style = "dotted";
                break;
            case TextUnderline.DottedHeavy:
                style = "dotted";
                width = "bold";
                break;
            case TextUnderline.Dash:
                style = "dash";
                break;
            case TextUnderline.DashHeavy:
                style = "dash";
                width = "bold";
                break;
            case TextUnderline.DashLong:
                style = "long-dash";
                break;
            case TextUnderline.DashLongHeavy:
                style = "long-dash";
                width = "bold";
                break;
            case TextUnderline.DotDash:
                style = "dot-dash";
                break;
            case TextUnderline.DotDashHeavy:
                style = "dot-dash";
                width = "bold";
                break;
            case TextUnderline.DotDotDash:
                style = "dot-dot-dash";
                break;
            case TextUnderline.DotDotDashHeavy:
                style = "dot-dot-dash";
                width = "bold";
                break;
            case TextUnderline.Wavy:
                style = "wave";
                break;
            case TextUnderline.WavyHeavy:
                style = "wave";
                width = "bold";
                break;
            case TextUnderline.WavyDouble:
                style = "wave";
                type = "double";
                break;
            default:
                return;
        }

        values[(int)Slot.UnderlineStyle] = style;
        values[(int)Slot.UnderlineType] = type;
        values[(int)Slot.UnderlineWidth] = width;
    }

    private static void DeclareStrike(string?[] values, TextStrike strike)
    {
        switch (strike)
        {
            case TextStrike.None:
                values[(int)Slot.LineThroughStyle] = "none";
                break;
            case TextStrike.Single:
                values[(int)Slot.LineThroughStyle] = "solid";
                values[(int)Slot.LineThroughType] = "single";
                break;
            case TextStrike.Double:
                values[(int)Slot.LineThroughStyle] = "solid";
                values[(int)Slot.LineThroughType] = "double";
                break;
            default:
                break;
        }
    }

    private static void DeclareCaps(string?[] values, TextCaps caps)
    {
        switch (caps)
        {
            case TextCaps.None:
                values[(int)Slot.FontVariant] = "normal";
                values[(int)Slot.TextTransform] = "none";
                break;
            case TextCaps.Small:
                values[(int)Slot.FontVariant] = "small-caps";
                values[(int)Slot.TextTransform] = "none";
                break;
            case TextCaps.All:
                values[(int)Slot.FontVariant] = "normal";
                values[(int)Slot.TextTransform] = "uppercase";
                break;
            default:
                break;
        }
    }

    // A BCP 47 tag becomes language, script (four letters) and country (two letters or three digits); a tag that is not of that shape writes nothing.
    private static void DeclareLanguage(string?[] values, string tag)
    {
        string[] parts = tag.Split('-');
        if (parts.Length == 0 || parts[0].Length is < 2 or > 3 || !IsLetters(parts[0]))
        {
            return;
        }

        values[(int)Slot.Language] = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string part = parts[i];
            if (part.Length == 4 && IsLetters(part) && values[(int)Slot.Script] is null)
            {
                values[(int)Slot.Script] = string.Concat(char.ToUpperInvariant(part[0]).ToString(CultureInfo.InvariantCulture), part[1..].ToLowerInvariant());
            }
            else if (((part.Length == 2 && IsLetters(part)) || (part.Length == 3 && IsDigits(part))) && values[(int)Slot.Country] is null)
            {
                values[(int)Slot.Country] = part.ToUpperInvariant();
            }
        }
    }

    private static bool IsLetters(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiLetter(c))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsDigits(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private string? ResolveTypeface(TextFont? font)
    {
        string? name = _theme.ResolveTypeface(font);
        if (name is not null)
        {
            _ = _typefaces.Add(name);
        }

        return name;
    }

    /// <summary>Collects the typefaces that were declared in the font slots of a set of values, so that they get a font face declaration (FR-ODP-390).</summary>
    /// <param name="values">The values by <see cref="Slot"/>.</param>
    internal void CollectTypefaces(string?[] values)
    {
        foreach (Slot slot in new[] { Slot.FontName, Slot.FontNameAsian, Slot.FontNameComplex })
        {
            if (values[(int)slot] is { } name)
            {
                _ = _typefaces.Add(name);
            }
        }
    }

    // The bullet group of a level. The groups of the model inherit independently, so each is picked on its own.
    private OutlineListLevel? BuildListLevel(int level, ParagraphProperties? own, ParagraphProperties? fallback)
    {
        var layers = new List<ParagraphProperties>(2);
        if (own is not null)
        {
            layers.Add(own);
        }

        if (fallback is not null)
        {
            layers.Add(fallback);
        }

        return DescribeListLevel(level, layers);
    }

    /// <summary>
    /// Describes the list level of a paragraph: the bullet group that the first of the layers declares for each of the independent groups (kind,
    /// color, size, typeface), and the margin and the indent that the layers give the level.
    /// </summary>
    /// <param name="level">The level, from 1 to 9.</param>
    /// <param name="layers">The paragraph properties that the level is taken from, strongest first.</param>
    /// <returns>The level, or <see langword="null"/> when no layer declares the kind of bullet.</returns>
    internal OutlineListLevel? DescribeListLevel(int level, IReadOnlyList<ParagraphProperties> layers)
    {
        Bullet? bullet = PickFirst(layers, p => p.Bullet);
        if (bullet is null)
        {
            return null;
        }

        string marginLeft = OdfLength.Format(PickFirstValue(layers, p => p.MarginLeft) ?? Length.Zero);
        string indent = OdfLength.Format(PickFirstValue(layers, p => p.Indent) ?? Length.Zero);
        if (bullet is Bullet.None)
        {
            return new OutlineListLevel(level, OutlineListKind.None, null, null, null, null, 1, null, marginLeft, indent, null, null, null);
        }

        string? color = null;
        if (PickFirst(layers, p => p.BulletColor) is BulletColor.Explicit explicitColor)
        {
            color = OdfColor.Format(_theme.ResolveColor(explicitColor.Color));
        }

        string? font = PickFirst(layers, p => p.BulletFont) is BulletTypeface.Explicit explicitFont ? ResolveTypeface(explicitFont.Font) : null;
        string? relativeSize = null;
        string? fontSize = null;
        switch (PickFirst(layers, p => p.BulletSize))
        {
            case BulletSize.Percent percent:
                relativeSize = OdfPercent.Format(percent.Value);
                break;
            case BulletSize.Points points:
                fontSize = FormatPoints(points.Value);
                break;
            default:
                // The size of the text. Without a size, LibreOffice draws a bullet at 45% of it.
                relativeSize = "100%";
                break;
        }

        if (bullet is Bullet.Character character)
        {
            string mark = FirstCharacter(character.Char, out bool shortened);
            if (shortened)
            {
                Losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, "outline.bullet.char");
            }

            return new OutlineListLevel(level, OutlineListKind.Bullet, mark, null, null, null, 1, relativeSize, marginLeft, indent, color, font, fontSize);
        }

        if (bullet is Bullet.AutoNumber number)
        {
            if (!NumberFormats.TryMap(number.Scheme, out string format, out string? prefix, out string? suffix))
            {
                Losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, "outline.number.scheme");
            }

            return new OutlineListLevel(level, OutlineListKind.Number, null, format, prefix, suffix, number.StartAt, relativeSize, marginLeft, indent, color, font, fontSize);
        }

        return null;
    }

    // text:bullet-char is one character: the first code point of the model's bullet text.
    private static string FirstCharacter(string text, out bool shortened)
    {
        _ = Rune.DecodeFromUtf16(text, out Rune first, out int used);
        shortened = used < text.Length;
        return first.ToString();
    }

    private static string FormatPoints(Length size)
    {
        long centipoints = size.ToCentipoints();
        long whole = centipoints / CentipointsPerPoint;
        long fraction = centipoints % CentipointsPerPoint;
        string text = whole.ToString(CultureInfo.InvariantCulture);
        if (fraction != 0)
        {
            text += "." + (fraction < 10 ? "0" : string.Empty) + fraction.ToString(CultureInfo.InvariantCulture);
            if (text.EndsWith('0'))
            {
                text = text[..^1];
            }
        }

        return text + "pt";
    }

    private static T? PickFirst<TSource, T>(IReadOnlyList<TSource> layers, Func<TSource, T?> get)
        where TSource : class
        where T : class
    {
        foreach (TSource layer in layers)
        {
            if (get(layer) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    private static T? PickFirstValue<TSource, T>(IReadOnlyList<TSource> layers, Func<TSource, T?> get)
        where TSource : class
        where T : struct
    {
        foreach (TSource layer in layers)
        {
            if (get(layer) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    private static T? PickValue<TSource, T>(TSource? own, TSource? fallback, Func<TSource, T?> get)
        where TSource : class
        where T : struct
    {
        T? value = own is null ? null : get(own);
        return value ?? (fallback is null ? null : get(fallback));
    }

    private static T? PickReference<TSource, T>(TSource? own, TSource? fallback, Func<TSource, T?> get)
        where TSource : class
        where T : class
    {
        T? value = own is null ? null : get(own);
        return value ?? (fallback is null ? null : get(fallback));
    }

    private static void WriteStyle(XmlWriter writer, OutlineStyle style)
    {
        Start(writer, OdfNamespace.Style, "style");
        Attribute(writer, OdfNamespace.Style, "name", style.Name);
        if (style.DisplayName is not null)
        {
            Attribute(writer, OdfNamespace.Style, "display-name", style.DisplayName);
        }

        Attribute(writer, OdfNamespace.Style, "family", "presentation");
        if (style.ParentName is not null)
        {
            Attribute(writer, OdfNamespace.Style, "parent-style-name", style.ParentName);
        }

        // The schema has the list style of a presentation style in its graphic properties.
        WriteProperties(writer, style.Properties, OdfPropertyGroup.Graphic, style.ListLevel is { } level ? () => WriteListStyle(writer, style.Name, level) : null);
        WriteProperties(writer, style.Properties, OdfPropertyGroup.Paragraph);
        WriteProperties(writer, style.Properties, OdfPropertyGroup.Text);
        writer.WriteEndElement();
    }

    private static void WriteProperties(XmlWriter writer, IReadOnlyList<OutlineStyleProperty> properties, OdfPropertyGroup group, Action? writeChild = null)
    {
        bool open = false;
        foreach (OutlineStyleProperty property in properties)
        {
            if (property.Group != group)
            {
                continue;
            }

            if (!open)
            {
                Start(writer, OdfNamespace.Style, OdfPropertyGroups.NameOf(group)!);
                open = true;
            }

            Attribute(writer, property.Namespace, property.LocalName, property.Value);
        }

        if (writeChild is not null)
        {
            if (!open)
            {
                Start(writer, OdfNamespace.Style, OdfPropertyGroups.NameOf(group)!);
                open = true;
            }

            writeChild();
        }

        if (open)
        {
            writer.WriteEndElement();
        }
    }

    private static void WriteListStyle(XmlWriter writer, string name, OutlineListLevel level)
    {
        Start(writer, OdfNamespace.Text, "list-style");
        Attribute(writer, OdfNamespace.Style, "name", name);
        string levelText = level.Level.ToString(CultureInfo.InvariantCulture);
        switch (level.Kind)
        {
            case OutlineListKind.None:
                // ODF has no element for a level without a label: it is a number without a format.
                Start(writer, OdfNamespace.Text, "list-level-style-number");
                Attribute(writer, OdfNamespace.Text, "level", levelText);
                Attribute(writer, OdfNamespace.Style, "num-format", string.Empty);
                writer.WriteEndElement();
                break;
            case OutlineListKind.Bullet:
                Start(writer, OdfNamespace.Text, "list-level-style-bullet");
                Attribute(writer, OdfNamespace.Text, "level", levelText);
                Attribute(writer, OdfNamespace.Text, "bullet-char", level.BulletChar!);
                if (level.RelativeSize is not null)
                {
                    Attribute(writer, OdfNamespace.Text, "bullet-relative-size", level.RelativeSize);
                }

                WriteLevelContent(writer, level);
                writer.WriteEndElement();
                break;
            default:
                Start(writer, OdfNamespace.Text, "list-level-style-number");
                Attribute(writer, OdfNamespace.Text, "level", levelText);
                if (level.NumPrefix is not null)
                {
                    Attribute(writer, OdfNamespace.Style, "num-prefix", level.NumPrefix);
                }

                if (level.NumSuffix is not null)
                {
                    Attribute(writer, OdfNamespace.Style, "num-suffix", level.NumSuffix);
                }

                Attribute(writer, OdfNamespace.Style, "num-format", level.NumFormat!);
                if (level.StartValue != 1)
                {
                    Attribute(writer, OdfNamespace.Text, "start-value", level.StartValue.ToString(CultureInfo.InvariantCulture));
                }

                // The size of a number is the font size of its label: text:bullet-relative-size is for bullets only.
                WriteLevelContent(writer, level);
                writer.WriteEndElement();
                break;
        }

        writer.WriteEndElement();
    }

    private static void WriteLevelContent(XmlWriter writer, OutlineListLevel level)
    {
        Start(writer, OdfNamespace.Style, "list-level-properties");
        if (level.LabelBox is { } box)
        {
            Attribute(writer, OdfNamespace.Text, "space-before", box.SpaceBefore);
            Attribute(writer, OdfNamespace.Text, "min-label-width", box.LabelWidth);
        }
        else
        {
            Attribute(writer, OdfNamespace.Text, "list-level-position-and-space-mode", "label-alignment");
            Start(writer, OdfNamespace.Style, "list-level-label-alignment");
            Attribute(writer, OdfNamespace.Text, "label-followed-by", "listtab");
            Attribute(writer, OdfNamespace.Text, "list-tab-stop-position", level.MarginLeft);
            Attribute(writer, OdfNamespace.Fo, "text-indent", level.TextIndent);
            Attribute(writer, OdfNamespace.Fo, "margin-left", level.MarginLeft);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        if (level.Color is null && level.FontName is null && level.LabelFontSize is null)
        {
            return;
        }

        Start(writer, OdfNamespace.Style, "text-properties");
        if (level.FontName is not null)
        {
            Attribute(writer, OdfNamespace.Style, "font-name", level.FontName);
        }

        if (level.LabelFontSize is { } size)
        {
            Attribute(writer, OdfNamespace.Fo, "font-size", size);
        }

        if (level.Color is not null)
        {
            Attribute(writer, OdfNamespace.Fo, "color", level.Color);
        }

        writer.WriteEndElement();
    }

    private static void Start(XmlWriter writer, OdfNamespace ns, string localName)
    {
        writer.WriteStartElement(OdfNamespaces.PrefixOf(ns)!, localName, OdfNamespaces.UriOf(ns)!);
    }

    private static void Attribute(XmlWriter writer, OdfNamespace ns, string localName, string value)
    {
        writer.WriteAttributeString(OdfNamespaces.PrefixOf(ns)!, localName, OdfNamespaces.UriOf(ns)!, value);
    }

    /// <summary>How a slot is written.</summary>
    /// <param name="Group">The property element that holds it.</param>
    /// <param name="Namespace">The namespace of the attribute.</param>
    /// <param name="LocalName">The local name of the attribute.</param>
    /// <param name="Reset">The value that the schema of the model gives a property nothing declares, or <see langword="null"/> when there is none.</param>
    internal readonly record struct SlotInfo(OdfPropertyGroup Group, OdfNamespace Namespace, string LocalName, string? Reset);

    // The automatic numbering schemes that have a form in ODF number styles (spec 23 section 5.8, reversed): the Latin digits, letters and Roman numerals
    // with their three punctuation forms. Every other scheme is approximated by arabic numerals with a period.
    private static class NumberFormats
    {
        public static bool TryMap(AutoNumberScheme scheme, out string format, out string? prefix, out string? suffix)
        {
            (string Format, string? Prefix, string? Suffix)? mapped = scheme switch
            {
                AutoNumberScheme.ArabicPeriod => ("1", null, "."),
                AutoNumberScheme.ArabicParenR => ("1", null, ")"),
                AutoNumberScheme.ArabicParenBoth => ("1", "(", ")"),
                AutoNumberScheme.ArabicPlain => ("1", null, null),
                AutoNumberScheme.AlphaLcPeriod => ("a", null, "."),
                AutoNumberScheme.AlphaLcParenR => ("a", null, ")"),
                AutoNumberScheme.AlphaLcParenBoth => ("a", "(", ")"),
                AutoNumberScheme.AlphaUcPeriod => ("A", null, "."),
                AutoNumberScheme.AlphaUcParenR => ("A", null, ")"),
                AutoNumberScheme.AlphaUcParenBoth => ("A", "(", ")"),
                AutoNumberScheme.RomanLcPeriod => ("i", null, "."),
                AutoNumberScheme.RomanLcParenR => ("i", null, ")"),
                AutoNumberScheme.RomanLcParenBoth => ("i", "(", ")"),
                AutoNumberScheme.RomanUcPeriod => ("I", null, "."),
                AutoNumberScheme.RomanUcParenR => ("I", null, ")"),
                AutoNumberScheme.RomanUcParenBoth => ("I", "(", ")"),
                _ => null,
            };

            if (mapped is { } found)
            {
                (format, prefix, suffix) = found;
                return true;
            }

            format = "1";
            prefix = null;
            suffix = ".";
            return false;
        }
    }
}
