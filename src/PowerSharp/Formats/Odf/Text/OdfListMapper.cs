// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>One <c>text:list</c> that encloses a paragraph: the attributes of the element that numbering and the choice of the list style depend on.</summary>
internal sealed class OdfListFrame
{
    /// <summary>Initializes a frame.</summary>
    /// <param name="depth">The nesting depth, 1 for a list that is not in another.</param>
    /// <param name="styleName"><c>text:style-name</c>, or <see langword="null"/>.</param>
    /// <param name="continueNumbering"><c>text:continue-numbering</c> as written, or <see langword="null"/>.</param>
    /// <param name="continueList"><c>text:continue-list</c>, or <see langword="null"/>.</param>
    /// <param name="id"><c>xml:id</c>, or <see langword="null"/>.</param>
    internal OdfListFrame(int depth, string? styleName, string? continueNumbering, string? continueList, string? id)
    {
        Depth = depth;
        StyleName = styleName;
        ContinueNumbering = continueNumbering;
        ContinueList = continueList;
        Id = id;
    }

    /// <summary>Gets the nesting depth, 1 for a list that is not in another.</summary>
    public int Depth { get; }

    /// <summary>Gets <c>text:style-name</c>, the list style of the list and of the lists inside it that name none, or <see langword="null"/>.</summary>
    public string? StyleName { get; }

    /// <summary>Gets <c>text:continue-numbering</c> as written, or <see langword="null"/>.</summary>
    public string? ContinueNumbering { get; }

    /// <summary>Gets <c>text:continue-list</c>, the <c>xml:id</c> of the list whose numbering this one continues, or <see langword="null"/>.</summary>
    public string? ContinueList { get; }

    /// <summary>Gets the <c>xml:id</c> of the list, or <see langword="null"/>.</summary>
    public string? Id { get; }

    /// <summary>Gets or sets what the mapper of lists remembers about the list; the reader does not look at it.</summary>
    internal object? State { get; set; }
}

/// <summary>Where a paragraph is in the lists of its text body (FR-ODP-192): the lists around it and the list item or list header that holds it.</summary>
internal sealed class OdfListPosition
{
    /// <summary>Initializes a position.</summary>
    /// <param name="frames">The lists around the paragraph, the outermost first; at least one.</param>
    /// <param name="isHeader">Whether the paragraph is in a <c>text:list-header</c>.</param>
    /// <param name="startValue"><c>text:start-value</c> of the list item as written, or <see langword="null"/>.</param>
    /// <param name="styleOverride"><c>text:style-override</c> of the list item, or <see langword="null"/>.</param>
    /// <param name="isFirstInItem">Whether the paragraph is the first one in its list item or list header (only that one has the label).</param>
    internal OdfListPosition(IReadOnlyList<OdfListFrame> frames, bool isHeader, string? startValue, string? styleOverride, bool isFirstInItem)
    {
        Frames = frames;
        IsHeader = isHeader;
        StartValue = startValue;
        StyleOverride = styleOverride;
        IsFirstInItem = isFirstInItem;
    }

    /// <summary>Gets the lists around the paragraph, the outermost first.</summary>
    public IReadOnlyList<OdfListFrame> Frames { get; }

    /// <summary>Gets the nesting depth of the paragraph's list.</summary>
    public int Depth => Frames[^1].Depth;

    /// <summary>Gets a value that tells whether the paragraph is in a <c>text:list-header</c>.</summary>
    public bool IsHeader { get; }

    /// <summary>Gets <c>text:start-value</c> of the list item as written, or <see langword="null"/>.</summary>
    public string? StartValue { get; }

    /// <summary>Gets <c>text:style-override</c> of the list item, or <see langword="null"/>.</summary>
    public string? StyleOverride { get; }

    /// <summary>Gets a value that tells whether the paragraph is the first one of its list item or list header.</summary>
    public bool IsFirstInItem { get; }
}

/// <summary>The kinds of list level of ODF (<c>text:list-level-style-none</c>, <c>-bullet</c>, <c>-number</c>, <c>-image</c>).</summary>
internal enum OdfListLevelKind
{
    /// <summary>No label.</summary>
    None = 0,

    /// <summary>A character bullet.</summary>
    Bullet,

    /// <summary>An automatic number.</summary>
    Number,

    /// <summary>A picture bullet.</summary>
    Image,
}

/// <summary>
/// One level of an ODF list style as the model can have it (FR-ODP-198): the bullet groups and the margin and indent of the level (spec 23 section 6.7),
/// already in the ranges of <see cref="ParagraphProperties"/>.
/// </summary>
/// <param name="Level">The level, 1 to 10.</param>
/// <param name="Kind">The kind of level the style declares.</param>
/// <param name="Bullet">The bullet kind: for a number level the scheme with the start value of the level, for an image level the character that stands in for the picture.</param>
/// <param name="Scheme">The scheme of a number level; <see cref="AutoNumberScheme.ArabicPeriod"/> otherwise.</param>
/// <param name="StartValue">The first number of a number level, 1 to 32767.</param>
/// <param name="Color">The bullet color, or <see langword="null"/> when the label follows the text.</param>
/// <param name="Size">The bullet size, or <see langword="null"/> when the label has the size of the text.</param>
/// <param name="Font">The bullet typeface, or <see langword="null"/> when the label follows the text.</param>
/// <param name="MarginLeft">Where the text of the level starts.</param>
/// <param name="Indent">The first line relative to <paramref name="MarginLeft"/>: negative where the label hangs.</param>
/// <param name="ImageHref">The <c>xlink:href</c> of an image level, or <see langword="null"/>.</param>
/// <param name="ImageHasData">Whether an image level carries its picture as <c>office:binary-data</c>.</param>
/// <param name="ImageWidth">The width of the picture of an image level, or <see langword="null"/>.</param>
/// <param name="ImageHeight">The height of the picture of an image level, or <see langword="null"/>.</param>
internal sealed record OdfMappedListLevel(
    int Level,
    OdfListLevelKind Kind,
    Bullet Bullet,
    AutoNumberScheme Scheme,
    int StartValue,
    BulletColor? Color,
    BulletSize? Size,
    BulletTypeface? Font,
    Length MarginLeft,
    Length Indent,
    string? ImageHref = null,
    bool ImageHasData = false,
    Length? ImageWidth = null,
    Length? ImageHeight = null)
{
    /// <summary>Gets a value indicating whether the margin and the indent add to those of the paragraph: the mode <c>label-width-and-position</c>.</summary>
    public bool AddsToParagraph { get; init; }
}

/// <summary>
/// Maps ODF lists and list styles onto paragraph levels, bullets and numbering of the model (spec 23 FR-ODP-192, FR-ODP-198, FR-ODP-199, section 6.7,
/// table 5.8).
/// </summary>
/// <remarks>
/// <para>
/// <b>Use.</b> The mapper is an <see cref="IOdfTextExtension"/> of <see cref="OdfTextReader"/>: the reader tells it where every paragraph is in the lists
/// of its body (<see cref="IOdfTextExtension.FormatParagraphList"/>), and the mapper declares the bullet groups, the margin and the indent on the
/// paragraph. A reader has one extension, so a caller that also uses the mappers of paragraph and text properties combines them. Master text styles
/// are mapped by <see cref="ApplyOutlineStyle"/> and <see cref="ApplyOutlineStyles"/>. One mapper serves one part: the numbering of lists that continue
/// one another (<c>text:continue-numbering</c>, <c>text:continue-list</c>) is remembered across the text bodies of the part.
/// </para>
/// <para>
/// <b>Levels.</b> The paragraph's level is the nesting of the lists (FR-ODP-192, set by the reader, the tenth level written as the ninth with PS2326);
/// the list style level that applies is the nesting depth itself, up to 10. The list style is found in this order: <c>text:style-override</c> of the
/// list item, the <c>text:style-name</c> of the innermost list that has one, then of the lists around it, then the <c>style:list-style-name</c> of the
/// paragraph style. A style that has no definition for the level hands the paragraph to the next one in that order (ODF 1.4 part 3 section 5.3.5).
/// </para>
/// <para>
/// <b>Labels.</b> Only the first paragraph of a list item has the label of the level; a header (<c>text:list-header</c>) and the other paragraphs of an
/// item get no bullet and are aligned with the text of the level (margin of the level, no hanging indent). A list item that holds no paragraph of its own
/// has no label and does not count. A character level becomes <see cref="Bullet.Character"/> with the relative size, color and typeface of the level;
/// a number level becomes <see cref="Bullet.AutoNumber"/> by <see cref="NumberFormatMap"/> (spec 23 table 5.8; a format with no scheme is
/// <see cref="AutoNumberScheme.ArabicPeriod"/> with PS2326); an empty <c>style:num-format</c> has no label. <c>text:display-levels</c> above 1 cannot be
/// shown (the label of the model has one level) and is reported with PS2326. An image level has no model counterpart yet (<c>Bullet.Picture</c> comes with
/// spec 14), so the paragraph gets the character U+2022 and PS2326 is reported; the picture is in <see cref="OdfMappedListLevel.ImageHref"/> for a caller
/// that can keep it.
/// </para>
/// <para>
/// <b>Numbering.</b> The numbers of ODF follow the lists: the first item of a level is <c>text:start-value</c> of the level, an item with
/// <c>text:start-value</c> has that number, every other item follows its predecessor, an item restarts the levels below it, <c>text:continue-numbering</c>
/// continues the preceding list with the same style, <c>text:continue-list</c> the list with that <c>xml:id</c>. The model numbers differently
/// (spec 11 section 6.2): a sequence per level continues while scheme and start value stay the same, a paragraph that has a label that is not a number
/// ends it, and an empty paragraph shows no number. The mapper follows both and declares the start value only where the model's continuation would give another
/// number: <c>Bullet.AutoNumber(scheme, startAt)</c> with the number that the item must show for the first one of a sequence, and with the start of the
/// running sequence for the ones that continue it. When two sequences of one scheme and one start follow each other directly (a list that restarts at 1
/// right behind another), the model cannot restart and PS2326 is reported.
/// </para>
/// <para>
/// <b>Indents.</b> Spec 23 section 6.7: in <c>label-width-and-position</c> mode (the default) the text starts at <c>text:space-before</c> plus
/// <c>text:min-label-width</c> and the label at <c>text:space-before</c>, so the model margin is the text start and the indent is the label position minus
/// it; in <c>label-alignment</c> mode the margin is <c>fo:margin-left</c> and the indent <c>fo:text-indent</c> of <c>style:list-level-label-alignment</c>.
/// A margin or indent that the paragraph's own style chain sets (not the shape's formatting, not the default style) overrides the list level's; values
/// outside the model's ranges are clamped with PS2326. Values the model would inherit anyway (<see cref="InheritedLevel"/>) are not declared.
/// </para>
/// <para>The mapper belongs to one operation and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfListMapper : IOdfTextExtension
{
    internal const int MaxOdfLevel = 10;
    internal const string FallbackBulletCharacter = "\u2022";

    private const long MaxMarginEmu = 51_206_400;
    private const int ModelLevels = 9;
    private const int MaxStartAt = 32767;
    private const string ListStyleName = "list-style";

    private static readonly Ratio s_minBulletSize = new(25_000);
    private static readonly Ratio s_maxBulletSize = new(400_000);
    private static readonly Bullet s_noBullet = new Bullet.None();

    private readonly OdfStyleResolver _resolver;
    private readonly OdfStyleIndex _index;
    private readonly OperationScope _scope;
    private readonly OdfLoadReportBuilder _losses;
    private readonly Dictionary<string, ListInstance> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ListInstance> _lastByStyle = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Style, int Depth), int> _history = [];
    private readonly Dictionary<(OdfStyleResource Style, int Level), OdfMappedListLevel?> _levels = [];
    private readonly int[] _counter = new int[ModelLevels];
    private readonly AutoNumberScheme[] _scheme = new AutoNumberScheme[ModelLevels];
    private readonly int[] _start = new int[ModelLevels];

    /// <summary>Initializes a mapper.</summary>
    /// <param name="resolver">The resolver of the document's styles.</param>
    /// <param name="index">The index the resolver reads: the list styles, the paragraph styles and the font faces.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <param name="losses">Where approximations are reported, or <see langword="null"/> for the diagnostics of the scope alone.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfListMapper(OdfStyleResolver resolver, OdfStyleIndex index, OperationScope scope, OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(scope);
        _resolver = resolver;
        _index = index;
        _scope = scope;
        _losses = losses ?? new OdfLoadReportBuilder(scope, enabled: false);
    }

    /// <summary>
    /// Gets or sets what the model inherits for a paragraph at a level (0 to 8): the effective properties of the placeholder's layout or master, or
    /// <see langword="null"/> for the function or its result when nothing is known, in which case every value is declared.
    /// </summary>
    public Func<int, ParagraphProperties?>? InheritedLevel { get; set; }

    /// <summary>
    /// Gets or sets the mapper of paragraph properties that runs on the same paragraphs, or <see langword="null"/>: when the margin of a list paragraph
    /// differs from the one the tab stops were converted with, the mapper moves them by the difference.
    /// </summary>
    public OdfParagraphPropertiesMapper? ParagraphMapper { get; set; }

    /// <summary>Starts the numbering of the model for a new text body: the numbering sequences of the model are per text body (spec 11 section 6.2).</summary>
    public void BeginTextBody()
    {
        Array.Clear(_counter);
        Array.Clear(_scheme);
        Array.Clear(_start);
    }

    /// <summary>Maps the list level and the numbering of a paragraph (FR-ODP-192, FR-ODP-198).</summary>
    /// <param name="paragraph">The paragraph, with its items and its level.</param>
    /// <param name="refs">The style names of the paragraph.</param>
    /// <param name="list">Where the paragraph is in the lists of its body, or <see langword="null"/> when it is in none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="paragraph"/> is <see langword="null"/>.</exception>
    public void FormatParagraphList(Paragraph paragraph, in OdfParagraphStyleRefs refs, OdfListPosition? list)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        int level = Math.Min(paragraph.Level, ModelLevels - 1);
        bool visible = AgentText.GetLength(paragraph) > 0;
        if (list is null)
        {
            // A paragraph that is no list item ends the numbering sequences at its level and below (spec 11 section 6.2 step 3).
            if (visible)
            {
                ClearFrom(level);
            }

            return;
        }

        int depth = list.Depth;
        OdfMappedListLevel? mapped = FindLevel(list, in refs, Math.Min(depth, MaxOdfLevel), out string styleKey);
        bool counted = !list.IsHeader && list.IsFirstInItem;
        int number = counted ? CountItem(list, in refs, mapped, styleKey) : 0;
        if (mapped is null)
        {
            if (visible)
            {
                ClearFrom(level);
            }

            return;
        }

        ParagraphProperties properties = paragraph.Properties;
        ParagraphProperties? baseline = InheritedLevel?.Invoke(level);
        Bullet bullet;
        if (!counted)
        {
            bullet = s_noBullet;
        }
        else if (mapped.Kind == OdfListLevelKind.Number && mapped.Bullet is Bullet.AutoNumber)
        {
            bullet = ChooseNumber(level, mapped, number, visible, refs.Location);
        }
        else
        {
            bullet = mapped.Bullet;
        }

        if (bullet is not Bullet.AutoNumber && visible)
        {
            ClearFrom(level);
        }

        bool labelled = counted && mapped.Kind != OdfListLevelKind.None;
        Length indent = counted || mapped.Kind == OdfListLevelKind.None ? mapped.Indent : Length.Zero;
        DeclareLevel(properties, baseline, mapped, bullet, labelled, indent, in refs);
    }

    /// <summary>Maps a level of a list style (<c>text:list-level-style-bullet</c>, <c>-number</c>, <c>-image</c> or <c>-none</c>), reporting what the model cannot hold.</summary>
    /// <param name="element">The level element.</param>
    /// <param name="source">The file that has the list style: the scope of font names.</param>
    /// <param name="location">Where the list style is, or <see langword="null"/>.</param>
    /// <returns>The level, or <see langword="null"/> when the element is not a level of a list style or has no valid <c>text:level</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="element"/> is <see langword="null"/>.</exception>
    public OdfMappedListLevel? MapLevel(OdfStyleElement element, OdfStyleSource source, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(element);
        OdfListLevelKind kind;
        if (element.Is(OdfNamespace.Text, "list-level-style-bullet"))
        {
            kind = OdfListLevelKind.Bullet;
        }
        else if (element.Is(OdfNamespace.Text, "list-level-style-number"))
        {
            kind = OdfListLevelKind.Number;
        }
        else if (element.Is(OdfNamespace.Text, "list-level-style-image"))
        {
            kind = OdfListLevelKind.Image;
        }
        else if (element.Is(OdfNamespace.Text, "list-level-style-none"))
        {
            kind = OdfListLevelKind.None;
        }
        else
        {
            return null;
        }

        if (!OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Text, "level"), _scope, "text:level", location, out int level) || level < 1)
        {
            return null;
        }

        level = Math.Min(level, MaxOdfLevel);
        (Length margin, Length indent) = ReadIndents(element, location);
        (BulletColor? color, BulletSize? size, BulletTypeface? font) = ReadLabelFormatting(element, source, location);
        Bullet bullet = s_noBullet;
        AutoNumberScheme scheme = AutoNumberScheme.ArabicPeriod;
        int start = 1;
        string? href = null;
        bool hasData = false;
        Length? width = null;
        Length? height = null;
        switch (kind)
        {
            case OdfListLevelKind.Bullet:
                bullet = MapBullet(element.GetAttribute(OdfNamespace.Text, "bullet-char"), location);
                break;
            case OdfListLevelKind.Number:
                (bullet, scheme, start) = MapNumber(element, location);
                if (bullet is Bullet.None)
                {
                    color = null;
                    size = null;
                    font = null;
                }

                break;
            case OdfListLevelKind.Image:
                bullet = new Bullet.Character(FallbackBulletCharacter);
                href = element.GetAttribute(OdfNamespace.Xlink, "href");
                hasData = element.FindChild(OdfNamespace.Office, "binary-data") is not null;
                (width, height) = ReadImageSize(element, location);
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.image");
                break;
            default:
                color = null;
                size = null;
                font = null;
                break;
        }

        return new OdfMappedListLevel(
            level,
            kind,
            bullet,
            scheme,
            start,
            color,
            size,
            font,
            ClampMargin(margin, location),
            ClampIndent(indent, location),
            href,
            hasData,
            width,
            height)
        {
            AddsToParagraph = !IsLabelAlignment(element.FindChild(OdfNamespace.Style, "list-level-properties")),
        };
    }

    /// <summary>
    /// Maps the list style of a master presentation style (<c>text:list-style</c> inside the <c>style:style</c> of an outline level, FR-ODP-199) onto
    /// the properties of the master's body level: the bullet groups, the margin and the indent of the level. The paragraph properties of the style
    /// come after, from <see cref="OdfParagraphPropertiesMapper"/>, and override the margin and indent as spec 23 section 6.7 says.
    /// </summary>
    /// <param name="outlineStyle">The presentation style of the outline level.</param>
    /// <param name="level">The level of the master's body, 0 to 8.</param>
    /// <param name="target">The properties of that level.</param>
    /// <returns><see langword="true"/> when the style has a list style with a definition for the level and it was applied.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outlineStyle"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is outside 0 to 8.</exception>
    public bool ApplyOutlineStyle(OdfStyle outlineStyle, int level, ParagraphProperties target)
    {
        ArgumentNullException.ThrowIfNull(outlineStyle);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, ModelLevels - 1);
        OdfStyleElement? listStyle = null;
        foreach (OdfStyleElement child in outlineStyle.OtherChildren)
        {
            if (child.Is(OdfNamespace.Text, ListStyleName))
            {
                listStyle = child;
                break;
            }
        }

        // LibreOffice writes the list style inside the graphic properties of the outline style.
        listStyle ??= outlineStyle.FindPropertyChild(OdfPropertyGroup.Graphic, OdfNamespace.Text, ListStyleName);
        if (listStyle is null)
        {
            return false;
        }

        OdfMappedListLevel? mapped = null;
        foreach (OdfStyleElement child in listStyle.Children)
        {
            if (MapLevel(child, outlineStyle.Source, outlineStyle.Location) is { } candidate && candidate.Level == level + 1)
            {
                mapped = candidate;
                break;
            }
        }

        if (mapped is null)
        {
            return false;
        }

        Declare(target, null, mapped.Bullet, mapped, mapped.Kind != OdfListLevelKind.None);
        target.MarginLeft = mapped.MarginLeft;
        target.Indent = mapped.Indent;
        return true;
    }

    /// <summary>Maps the list styles of the nine outline styles of a master onto the levels of its body style (FR-ODP-199).</summary>
    /// <param name="outlineStyles">The presentation styles of the outline levels 1 to 9, in that order; <see langword="null"/> for a level that has none.</param>
    /// <param name="target">The body list style of the master.</param>
    /// <returns>The number of levels that were mapped.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public int ApplyOutlineStyles(IReadOnlyList<OdfStyle?> outlineStyles, ListStyle target)
    {
        ArgumentNullException.ThrowIfNull(outlineStyles);
        ArgumentNullException.ThrowIfNull(target);
        int count = 0;
        for (int level = 0; level < outlineStyles.Count && level < ModelLevels; level++)
        {
            if (outlineStyles[level] is { } style)
            {
                ParagraphProperties properties = target.GetOrCreateLevel(level);
                if (ApplyOutlineStyle(style, level, properties))
                {
                    count++;
                }
            }
        }

        return count;
    }

    private void DeclareLevel(ParagraphProperties properties, ParagraphProperties? baseline, OdfMappedListLevel mapped, Bullet bullet, bool labelled, Length indent, in OdfParagraphStyleRefs refs)
    {
        Declare(properties, baseline, bullet, mapped, labelled);
        bool ownMargin = OwnStyleDefines(in refs, "margin-left");
        bool ownIndent = OwnStyleDefines(in refs, "text-indent");
        if (mapped.AddsToParagraph)
        {
            // In this mode the list adds to the margin of the paragraph, so a zero, which LibreOffice writes for every paragraph, leaves the text where the list puts it.
            if (ownMargin && (properties.MarginLeft ?? baseline?.MarginLeft ?? Length.Zero) == Length.Zero)
            {
                properties.MarginLeft = null;
                ownMargin = false;
            }

            if (ownIndent && (properties.Indent ?? baseline?.Indent ?? Length.Zero) == Length.Zero)
            {
                properties.Indent = null;
                ownIndent = false;
            }
        }

        if (!ownMargin)
        {
            ShiftTabStops(properties, mapped.MarginLeft);
            if (baseline is null || (baseline.MarginLeft ?? Length.Zero) != mapped.MarginLeft)
            {
                properties.MarginLeft = mapped.MarginLeft;
            }
        }

        if (!ownIndent && (baseline is null || (baseline.Indent ?? Length.Zero) != indent))
        {
            properties.Indent = indent;
        }
    }

    private static void Declare(ParagraphProperties properties, ParagraphProperties? baseline, Bullet bullet, OdfMappedListLevel mapped, bool labelled)
    {
        if (baseline?.Bullet is null || !baseline.Bullet.Equals(bullet))
        {
            properties.Bullet = bullet;
        }

        if (!labelled)
        {
            return;
        }

        if (mapped.Color is not null && (baseline?.BulletColor is null || !baseline.BulletColor.Equals(mapped.Color)))
        {
            properties.BulletColor = mapped.Color;
        }

        // 100% is the size of a bullet that says nothing.
        if (mapped.Size is not null && !(baseline?.BulletSize is null ? mapped.Size is BulletSize.Percent { Value: var size } && size == Ratio.One : baseline.BulletSize.Equals(mapped.Size)))
        {
            properties.BulletSize = mapped.Size;
        }

        if (mapped.Font is not null && (baseline?.BulletFont is null || !baseline.BulletFont.Equals(mapped.Font)))
        {
            properties.BulletFont = mapped.Font;
        }
    }

    // The tab stops were converted with the margin of the paragraph's own formatting; the margin of the list level moves them.
    private void ShiftTabStops(ParagraphProperties properties, Length margin)
    {
        if (ParagraphMapper is not { } mapper || properties.TabStops is not { Count: > 0 } stops)
        {
            return;
        }

        long delta = margin.Emu - mapper.LastMarginLeft.Emu;
        if (delta == 0)
        {
            return;
        }

        var moved = new List<TabStop>(stops.Count);
        foreach (TabStop stop in stops)
        {
            long position = Math.Clamp(stop.Position.Emu + delta, int.MinValue, int.MaxValue);
            moved.Add(new TabStop(new Length(position), stop.Alignment, stop.RawToken));
        }

        properties.LoadTabStops(moved);
    }

    // Whether the chain of the paragraph's own styles (not the shape's, not the default style) sets the property: it overrides the list level (section 6.7).
    private bool OwnStyleDefines(in OdfParagraphStyleRefs refs, string localName)
    {
        string? applied = string.IsNullOrEmpty(refs.StyleName) ? refs.CondStyleName : refs.StyleName;
        if (OwnChainDefines(applied, refs.Source, localName))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(refs.ClassNames))
        {
            foreach (string name in refs.ClassNames.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (OwnChainDefines(name, refs.Source, localName))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private bool OwnChainDefines(string? name, OdfStyleSource source, string localName)
    {
        return _index.TryFind(OdfStyleFamily.Paragraph, name, source, out OdfStyle style)
            && _resolver.TryResolveInChain(style, OdfPropertyGroup.Paragraph, OdfNamespace.Fo, localName, out _);
    }

    // ---- Finding the level ----

    private OdfMappedListLevel? FindLevel(OdfListPosition list, in OdfParagraphStyleRefs refs, int styleLevel, out string styleKey)
    {
        styleKey = string.Empty;
        if (TryFindNamed(list.StyleOverride, in refs, styleLevel, report: true, out OdfMappedListLevel? found, out styleKey))
        {
            return found;
        }

        for (int i = list.Frames.Count - 1; i >= 0; i--)
        {
            if (TryFindNamed(list.Frames[i].StyleName, in refs, styleLevel, report: true, out found, out styleKey))
            {
                return found;
            }
        }

        if (TryFindNamed(ParagraphStyleListName(in refs), in refs, styleLevel, report: false, out found, out styleKey))
        {
            return found;
        }

        styleKey = string.Empty;
        return null;
    }

    private bool TryFindNamed(string? name, in OdfParagraphStyleRefs refs, int styleLevel, bool report, out OdfMappedListLevel? mapped, out string styleKey)
    {
        mapped = null;
        styleKey = string.Empty;
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        if (!_index.TryFindResource(OdfNamespace.Text, ListStyleName, name, refs.Source, out OdfStyleResource? resource))
        {
            if (report)
            {
                _scope.Diagnostics.Report(
                    DiagnosticDescriptors.UnresolvedOrDuplicateReference,
                    refs.Location,
                    deduplicationKey: "missing-list-style:" + refs.Source.ToString() + ":" + name);
            }

            return false;
        }

        mapped = LevelOf(resource, styleLevel);
        if (mapped is null)
        {
            return false;
        }

        styleKey = name;
        return true;
    }

    private string? ParagraphStyleListName(in OdfParagraphStyleRefs refs)
    {
        string? applied = string.IsNullOrEmpty(refs.StyleName) ? refs.CondStyleName : refs.StyleName;
        if (!_index.TryFind(OdfStyleFamily.Paragraph, applied, refs.Source, out OdfStyle style))
        {
            return null;
        }

        foreach (OdfStyle member in _resolver.GetChain(style).Styles)
        {
            if (member.ListStyleName is { } name)
            {
                return name;
            }
        }

        return null;
    }

    private OdfMappedListLevel? LevelOf(OdfStyleResource resource, int styleLevel)
    {
        if (_levels.TryGetValue((resource, styleLevel), out OdfMappedListLevel? cached))
        {
            return cached;
        }

        OdfMappedListLevel? found = null;
        foreach (OdfStyleElement child in resource.Element.Children)
        {
            if (child.Namespace == OdfNamespace.Text
                && child.LocalName.StartsWith("list-level-style-", StringComparison.Ordinal)
                && OdfNumber.TryParseInt32(child.GetAttribute(OdfNamespace.Text, "level") ?? string.Empty, out int level)
                && Math.Min(level, MaxOdfLevel) == styleLevel)
            {
                found = MapLevel(child, resource.Source, resource.Location);
                break;
            }
        }

        _levels[(resource, styleLevel)] = found;
        return found;
    }

    // ---- ODF numbering ----

    private int CountItem(OdfListPosition list, in OdfParagraphStyleRefs refs, OdfMappedListLevel? mapped, string styleKey)
    {
        ListInstance instance = GetInstance(list.Frames, list.Frames.Count - 1, styleKey, in refs);
        int depth = list.Depth;
        int number;
        if (list.StartValue is not null
            && OdfNumber.TryReadInt32(list.StartValue, _scope, "text:start-value", refs.Location, out int explicitStart)
            && explicitStart >= 0)
        {
            number = explicitStart;
        }
        else if (instance.Get(depth) is { } previous)
        {
            number = previous == int.MaxValue ? int.MaxValue : previous + 1;
        }
        else
        {
            number = mapped is { Kind: OdfListLevelKind.Number } ? mapped.StartValue : 1;
        }

        instance.Set(depth, number);
        instance.ClearBelow(depth);
        _history[(styleKey, depth)] = number;
        return number;
    }

    private ListInstance GetInstance(IReadOnlyList<OdfListFrame> frames, int index, string styleKey, in OdfParagraphStyleRefs refs)
    {
        OdfListFrame frame = frames[index];
        if (frame.State is ListInstance existing)
        {
            return existing;
        }

        ListInstance instance;
        bool continues = !string.IsNullOrEmpty(frame.ContinueList) || ReadContinue(frame, in refs);
        if (index == 0)
        {
            if (frame.ContinueList is { Length: > 0 } id && _byId.TryGetValue(id, out ListInstance? referenced))
            {
                instance = referenced;
            }
            else if (ReadContinue(frame, in refs) && _lastByStyle.TryGetValue(styleKey, out ListInstance? preceding))
            {
                instance = preceding;
            }
            else
            {
                instance = new ListInstance();
            }

            if (frame.Id is { Length: > 0 } ownId)
            {
                _byId[ownId] = instance;
            }

            _lastByStyle[styleKey] = instance;
        }
        else
        {
            // A list inside a list item shares the numbering of the list around it; one that continues numbering takes up where the last list of its style left off.
            instance = GetInstance(frames, index - 1, styleKey, in refs);
            if (continues && _history.TryGetValue((styleKey, frame.Depth), out int last))
            {
                instance.Set(frame.Depth, last);
            }

            if (frame.Id is { Length: > 0 } nestedId)
            {
                _byId[nestedId] = instance;
            }
        }

        frame.State = instance;
        return instance;
    }

    private bool ReadContinue(OdfListFrame frame, in OdfParagraphStyleRefs refs)
    {
        return frame.ContinueNumbering is not null
            && OdfBoolean.TryRead(frame.ContinueNumbering, _scope, "text:continue-numbering", refs.Location, out bool value)
            && value;
    }

    // ---- The numbering of the model ----

    private Bullet.AutoNumber ChooseNumber(int level, OdfMappedListLevel mapped, int number, bool visible, DiagnosticLocation? location)
    {
        AutoNumberScheme scheme = mapped.Scheme;
        if (!visible)
        {
            // An empty paragraph shows no number and leaves the sequence as it is (spec 11 section 6.2 step 2).
            return new Bullet.AutoNumber(scheme, mapped.StartValue);
        }

        int wanted = number;
        if (wanted > MaxStartAt)
        {
            wanted = MaxStartAt;
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.number.range");
        }
        else if (wanted < 1)
        {
            wanted = 1;
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.number.range");
        }

        int startAt;
        bool continuing;
        if (_counter[level] > 0 && _scheme[level] == scheme)
        {
            if (_counter[level] + 1 == wanted)
            {
                startAt = _start[level];
                continuing = true;
            }
            else if (_start[level] != wanted)
            {
                startAt = wanted;
                continuing = false;
            }
            else
            {
                // Same scheme and start as the running sequence: the model continues it and cannot start another here.
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.number.restart");
                startAt = _start[level];
                continuing = true;
            }
        }
        else
        {
            startAt = wanted;
            continuing = false;
        }

        if (continuing)
        {
            _counter[level]++;
        }
        else
        {
            _counter[level] = startAt;
            _scheme[level] = scheme;
            _start[level] = startAt;
        }

        ClearFrom(level + 1);
        return new Bullet.AutoNumber(scheme, startAt);
    }

    private void ClearFrom(int level)
    {
        for (int i = Math.Max(level, 0); i < ModelLevels; i++)
        {
            _counter[i] = 0;
        }
    }

    // ---- Reading a level ----

    private static bool IsLabelAlignment(OdfStyleElement? properties)
    {
        return string.Equals(properties?.GetAttribute(OdfNamespace.Text, "list-level-position-and-space-mode"), "label-alignment", StringComparison.Ordinal);
    }

    private (Length Margin, Length Indent) ReadIndents(OdfStyleElement element, DiagnosticLocation? location)
    {
        OdfStyleElement? properties = element.FindChild(OdfNamespace.Style, "list-level-properties");
        if (properties is null)
        {
            return (Length.Zero, Length.Zero);
        }

        if (IsLabelAlignment(properties))
        {
            OdfStyleElement? alignment = properties.FindChild(OdfNamespace.Style, "list-level-label-alignment");
            if (alignment is null)
            {
                return (Length.Zero, Length.Zero);
            }

            return (
                ReadLength(alignment, OdfNamespace.Fo, "margin-left", location),
                ReadLength(alignment, OdfNamespace.Fo, "text-indent", location));
        }

        // The default mode: the label is at text:space-before and the text after text:min-label-width.
        Length spaceBefore = ReadLength(properties, OdfNamespace.Text, "space-before", location);
        Length labelWidth = ReadLength(properties, OdfNamespace.Text, "min-label-width", location);
        return (spaceBefore + labelWidth, -labelWidth);
    }

    private (Length? Width, Length? Height) ReadImageSize(OdfStyleElement element, DiagnosticLocation? location)
    {
        OdfStyleElement? properties = element.FindChild(OdfNamespace.Style, "list-level-properties");
        if (properties is null)
        {
            return (null, null);
        }

        Length? width = OdfLength.TryRead(properties.GetAttribute(OdfNamespace.Fo, "width"), _scope, "fo:width", location, out Length w) ? Sane(w) : null;
        Length? height = OdfLength.TryRead(properties.GetAttribute(OdfNamespace.Fo, "height"), _scope, "fo:height", location, out Length h) ? Sane(h) : null;
        return (width, height);
    }

    private Length ReadLength(OdfStyleElement element, OdfNamespace ns, string localName, DiagnosticLocation? location)
    {
        string? text = element.GetAttribute(ns, localName);
        string name = (OdfNamespaces.PrefixOf(ns) ?? "?") + ":" + localName;
        return OdfLength.TryRead(text, _scope, name, location, out Length value) ? Sane(value) : Length.Zero;
    }

    // Lengths that no sum of two can overflow.
    private static Length Sane(Length value)
    {
        return value.Clamp(Length.MinCoordinate, Length.MaxCoordinate);
    }

    private (BulletColor? Color, BulletSize? Size, BulletTypeface? Font) ReadLabelFormatting(OdfStyleElement element, OdfStyleSource source, DiagnosticLocation? location)
    {
        OdfStyleElement? text = element.FindChild(OdfNamespace.Style, "text-properties");
        BulletColor? color = null;
        BulletSize? size = null;
        BulletTypeface? font = null;
        Ratio? relative = null;
        if (OdfPercent.TryRead(element.GetAttribute(OdfNamespace.Text, "bullet-relative-size"), _scope, "text:bullet-relative-size", location, out Ratio ratio))
        {
            relative = ratio;
        }

        if (text is not null)
        {
            bool windowColor = OdfBoolean.TryRead(text.GetAttribute(OdfNamespace.Style, "use-window-font-color"), _scope, "style:use-window-font-color", location, out bool follow) && follow;
            if (!windowColor && OdfColor.TryRead(text.GetAttribute(OdfNamespace.Fo, "color"), _scope, "fo:color", location, out Rgb24 rgb))
            {
                color = new BulletColor.Explicit(ColorSpec.FromSrgb(rgb));
            }

            font = ReadBulletFont(text, source);
            if (relative is null)
            {
                relative = ReadFontSizePercent(text, location, out size);
            }
        }

        if (relative is { } percent)
        {
            Ratio clamped = percent.Clamp(s_minBulletSize, s_maxBulletSize);
            if (clamped != percent)
            {
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.bulletSize");
            }

            size = new BulletSize.Percent(clamped);
        }

        return (color, size, font);
    }

    // fo:font-size of the label: a length is a size in points, a percentage the relative size (which text:bullet-relative-size takes over).
    private Ratio? ReadFontSizePercent(OdfStyleElement text, DiagnosticLocation? location, out BulletSize? points)
    {
        points = null;
        string? value = text.GetAttribute(OdfNamespace.Fo, "font-size");
        if (value is null)
        {
            return null;
        }

        if (OdfPercent.TryParse(value, out Ratio ratio))
        {
            return ratio;
        }

        if (OdfLength.TryRead(value, _scope, "fo:font-size", location, out Length size))
        {
            long centipoints = size.ToCentipoints();
            if (centipoints is < 100 or > 400_000)
            {
                centipoints = Math.Clamp(centipoints, 100, 400_000);
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.bulletSize");
            }

            points = new BulletSize.Points(Length.FromCentipoints(centipoints));
        }

        return null;
    }

    private BulletTypeface.Explicit? ReadBulletFont(OdfStyleElement text, OdfStyleSource source)
    {
        if (_index.FontFaces.Resolve(text.GetAttribute(OdfNamespace.Style, "font-name"), source) is { } typeface)
        {
            return new BulletTypeface.Explicit(typeface.ToTextFont());
        }

        IReadOnlyList<string> families = OdfFontFace.ParseFamilyList(text.GetAttribute(OdfNamespace.Fo, "font-family"));
        return families.Count > 0 ? new BulletTypeface.Explicit(new TextFont(families[0])) : null;
    }

    private Bullet MapBullet(string? character, DiagnosticLocation? location)
    {
        if (string.IsNullOrEmpty(character))
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.bulletChar");
            return s_noBullet;
        }

        // text:bullet-char is one character: the first code point.
        int length = char.IsHighSurrogate(character[0]) && character.Length > 1 && char.IsLowSurrogate(character[1]) ? 2 : 1;
        if (length == 1 && char.IsSurrogate(character[0]))
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.bulletChar");
            return s_noBullet;
        }

        if (TextValueChecks.FindInvalidXmlCharacter(character[..length]) >= 0)
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.bulletChar");
            return s_noBullet;
        }

        return new Bullet.Character(character[..length]);
    }

    private (Bullet Bullet, AutoNumberScheme Scheme, int Start) MapNumber(OdfStyleElement element, DiagnosticLocation? location)
    {
        string? format = element.GetAttribute(OdfNamespace.Style, "num-format");
        string? prefix = element.GetAttribute(OdfNamespace.Style, "num-prefix");
        string? suffix = element.GetAttribute(OdfNamespace.Style, "num-suffix");
        if (OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Text, "display-levels"), _scope, "text:display-levels", location, out int displayLevels) && displayLevels > 1)
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.displayLevels");
        }

        if (NumberFormatMap.IsEmpty(format))
        {
            // An empty format shows no number, only the prefix and suffix, which the label of the model cannot be.
            if (!string.IsNullOrEmpty(prefix) || !string.IsNullOrEmpty(suffix))
            {
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.numberFormat");
            }

            return (s_noBullet, AutoNumberScheme.ArabicPeriod, 1);
        }

        NumberFormatMapping mapping = NumberFormatMap.FromOdf(format, prefix, suffix);
        if (mapping.Approximated)
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.numberFormat");
        }

        int start = 1;
        if (OdfNumber.TryReadInt32(element.GetAttribute(OdfNamespace.Text, "start-value"), _scope, "text:start-value", location, out int declared))
        {
            start = Math.Clamp(declared, 1, MaxStartAt);
            if (start != declared)
            {
                _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.number.range");
            }
        }

        return (new Bullet.AutoNumber(mapping.Scheme, start), mapping.Scheme, start);
    }

    private Length ClampMargin(Length value, DiagnosticLocation? location)
    {
        Length clamped = value.Clamp(Length.Zero, new Length(MaxMarginEmu));
        if (clamped != value)
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.margin");
        }

        return clamped;
    }

    private Length ClampIndent(Length value, DiagnosticLocation? location)
    {
        Length clamped = value.Clamp(new Length(-MaxMarginEmu), new Length(MaxMarginEmu));
        if (clamped != value)
        {
            _losses.Report(DiagnosticDescriptors.ListLevelOrNumberingApproximated, location, deduplicationKey: "odf.list.margin");
        }

        return clamped;
    }

    /// <summary>The numbering of one list as ODF counts it: the number of the last counted item at each depth.</summary>
    private sealed class ListInstance
    {
        private readonly List<int?> _counters = [];

        public int? Get(int depth)
        {
            return depth < _counters.Count ? _counters[depth] : null;
        }

        public void Set(int depth, int? value)
        {
            while (_counters.Count <= depth)
            {
                _counters.Add(null);
            }

            _counters[depth] = value;
        }

        public void ClearBelow(int depth)
        {
            for (int i = depth + 1; i < _counters.Count; i++)
            {
                _counters[i] = null;
            }
        }
    }
}
