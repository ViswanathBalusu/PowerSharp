// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// The seam through which shapes reach a master page: writes the shapes of a master, of a layout or of a notes page as children of
/// <c>style:master-page</c> (or <c>presentation:notes</c>). The shape writers of chapter 09 and the text writers of T23.17 plug in here; the master page
/// writer itself writes only the frames of placeholders.
/// </summary>
/// <param name="writer">The writer of the part; the shapes are written as its next children.</param>
/// <param name="context">What a shape on a master page needs: the layer attributes, the automatic style table and the presentation style names.</param>
/// <remarks>
/// <para>
/// The callback must write every top-level shape element and, right after starting it, call <see cref="MasterPageShapeContext.WriteShapeAttributes"/>,
/// which writes <c>draw:layer</c> (FR-ODP-442) and the round-trip marker of a layout shape. It registers the automatic styles of the shapes in
/// <see cref="MasterPageShapeContext.AutomaticStyles"/>.
/// </para>
/// <para>
/// The callback is called once per master page that it belongs to, while the page is added (<see cref="MasterPageWriter.Add"/>), so that the automatic
/// styles of the shapes are known before <c>office:automatic-styles</c> is written, which comes first in <c>styles.xml</c>. A master that has three
/// used layouts has its shapes written three times, once into each master page.
/// </para>
/// </remarks>
internal delegate void MasterPageShapeWriter(XmlWriter writer, MasterPageShapeContext context);

/// <summary>What the shapes of one master page need to be written (FR-ODP-442, FR-ODP-374).</summary>
internal sealed class MasterPageShapeContext
{
    private readonly bool _markers;

    internal MasterPageShapeContext(string pageName, bool isLayoutShape, bool markers, AutomaticStyleTable automaticStyles, OutlineStyleSet textStyles)
    {
        PageName = pageName;
        IsLayoutShape = isLayoutShape;
        _markers = markers;
        AutomaticStyles = automaticStyles;
        TextStyles = textStyles;
    }

    /// <summary>Gets the <c>style:name</c> of the master page that the shapes are written into.</summary>
    public string PageName { get; }

    /// <summary>Gets a value indicating whether the shapes belong to the layout (and are marked as such when markers are written) and not to the master.</summary>
    public bool IsLayoutShape { get; }

    /// <summary>Gets the automatic style table of <c>styles.xml</c>, for the automatic styles of the shapes.</summary>
    public AutomaticStyleTable AutomaticStyles { get; }

    /// <summary>Gets the presentation styles of the master page, whose names placeholders and text refer to with <c>presentation:style-name</c>.</summary>
    public OutlineStyleSet TextStyles { get; }

    /// <summary>
    /// Writes the attributes that every top-level shape of a master page carries: <c>draw:layer</c> with <c>backgroundobjects</c> and, for a shape of the
    /// layout when round-trip markers are written, <c>ps:layout-shape</c> (FR-ODP-089). Call it right after starting the shape element.
    /// </summary>
    /// <param name="writer">The writer, positioned in the start tag of the shape.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteShapeAttributes(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteAttributeString(OdfNamespaces.PrefixOf(OdfNamespace.Draw)!, "layer", OdfNamespaces.DrawUri, MasterPageWriter.BackgroundObjectsLayer);
        if (IsLayoutShape && _markers)
        {
            writer.WriteAttributeString(OdfNamespaces.PrefixOf(OdfNamespace.PowerSharp)!, "layout-shape", OdfNamespaces.PowerSharpUri, "true");
        }
    }
}

/// <summary>A placeholder of a layout (or of a notes page) as the writer needs it: its type, its bounds on the page and its prompt text.</summary>
/// <param name="Type">The type of the placeholder.</param>
/// <param name="Bounds">
/// The bounds on the page after inheritance from the master: the model's effective frame. A layout placeholder without bounds of its own has those of its
/// master placeholder.
/// </param>
/// <param name="Orientation">The orientation; a vertical title or body selects the vertical layouts of the AutoLayout table.</param>
/// <param name="PromptText">The prompt text of the placeholder (paragraphs separated by <c>\n</c>), or <see langword="null"/> for none.</param>
internal sealed record MasterPagePlaceholder(
    PlaceholderType Type,
    Rect2D Bounds,
    PlaceholderOrientation Orientation = PlaceholderOrientation.Horizontal,
    string? PromptText = null);

/// <summary>The notes page that is written into a master page (<c>presentation:notes</c>, FR-ODP-387).</summary>
/// <param name="Placeholders">The placeholders of the notes page: the slide image, the notes body, header, footer, date and slide number.</param>
/// <param name="Shapes">Writes the other shapes of the notes master, or <see langword="null"/> for none.</param>
internal sealed record NotesPageSource(IReadOnlyList<MasterPagePlaceholder> Placeholders, MasterPageShapeWriter? Shapes = null);

/// <summary>One (master, layout) pair that slides use, with everything a master page is written from (FR-ODP-374).</summary>
/// <param name="MasterName">The name of the master as the user sees it; it may be empty.</param>
/// <param name="LayoutName">The name of the layout; it may be empty.</param>
/// <param name="MasterId">The ID of the master (<c>p:sldMasterId@id</c>), written as <c>ps:master-id</c> with round-trip markers.</param>
/// <param name="LayoutId">The ID of the layout (<c>p:sldLayoutId@id</c>), written as <c>ps:layout-id</c> with round-trip markers.</param>
/// <param name="Styles">The text styles of the master (<c>p:txStyles</c>).</param>
/// <param name="Placeholders">The placeholders of the layout in z-order: the title first, as layouts have it.</param>
/// <param name="SubtitleStyle">The list style of the subtitle placeholder of the layout, or <see langword="null"/>; see <see cref="MasterTextStyleSource"/>.</param>
/// <param name="NotesStyle">The notes text style of the notes master, or <see langword="null"/>.</param>
/// <param name="Background">The solid background color of the master (or of the layout when it has its own), or <see langword="null"/> for none.</param>
/// <param name="ShowMasterShapes">Whether the layout shows the shapes of the master (<c>showMasterSp</c>); the master shapes are not written into the page when it does not.</param>
/// <param name="MasterShapes">Writes the shapes of the master, or <see langword="null"/> for none.</param>
/// <param name="LayoutShapes">Writes the non-placeholder shapes of the layout, or <see langword="null"/> for none.</param>
/// <param name="Notes">The notes page to write into the master page, or <see langword="null"/> for none.</param>
internal sealed record MasterPageSource(
    string MasterName,
    string LayoutName,
    uint MasterId,
    uint LayoutId,
    MasterTextStyles Styles,
    IReadOnlyList<MasterPagePlaceholder> Placeholders,
    ListStyle? SubtitleStyle = null,
    ListStyle? NotesStyle = null,
    ColorSpec? Background = null,
    bool ShowMasterShapes = true,
    MasterPageShapeWriter? MasterShapes = null,
    MasterPageShapeWriter? LayoutShapes = null,
    NotesPageSource? Notes = null)
{
    /// <summary>Gets a value indicating whether the frames of the placeholders are written; <see langword="false"/> when <see cref="LayoutShapes"/> writes them.</summary>
    public bool WritesPlaceholders { get; init; } = true;

    /// <summary>Gets the type of the layout, written as <c>ps:layout-type</c> with round-trip markers, or <see langword="null"/>.</summary>
    public string? LayoutTypeToken { get; init; }

    /// <summary>Gets what writes the placeholders of the master into <c>ps:master-shapes</c> with round-trip markers, or <see langword="null"/> when another page has them.</summary>
    public MasterPageShapeWriter? MasterPlaceholders { get; init; }

    /// <summary>Gets the background as properties of the drawing page, for one that is not a color, or <see langword="null"/> to take <see cref="Background"/>.</summary>
    public IReadOnlyList<AutomaticStyleProperty>? DrawingPageProperties { get; init; }
}

/// <summary>A master page that was added: the names that slides refer to (FR-ODP-376).</summary>
/// <param name="Name"><c>style:name</c> of the master page, which is also the base of the names of its presentation styles (FR-ODP-440); slides refer to it with <c>draw:master-page-name</c>.</param>
/// <param name="DisplayName"><c>style:display-name</c>, or <see langword="null"/> when it equals <paramref name="Name"/>.</param>
/// <param name="PageLayoutName">The <c>style:page-layout</c> of the slide size.</param>
/// <param name="NotesPageLayoutName">The <c>style:page-layout</c> of the notes page, or <see langword="null"/> when the master page has no notes page.</param>
/// <param name="PresentationLayoutName">The <c>style:presentation-page-layout</c> (<c>AL&lt;n&gt;T&lt;k&gt;</c>); slides refer to it with <c>presentation:presentation-page-layout-name</c>.</param>
/// <param name="TextStyles">The presentation styles of the page.</param>
/// <param name="MasterId">The ID of the master.</param>
/// <param name="LayoutId">The ID of the layout.</param>
internal sealed record MasterPageEntry(
    string Name,
    string? DisplayName,
    string PageLayoutName,
    string? NotesPageLayoutName,
    string PresentationLayoutName,
    OutlineStyleSet TextStyles,
    uint MasterId,
    uint LayoutId);

/// <summary>One row of the AutoLayout table: a number, the layout type of the specification it stands for, and what it holds.</summary>
/// <param name="Id">The number <c>k</c> of <c>AL&lt;n&gt;T&lt;k&gt;</c>.</param>
/// <param name="Token">The layout type token of spec 23 section 5.2 that the layout reads back as (<c>cust</c> when the table has none for it).</param>
/// <param name="Description">The placeholder kinds in the order they are given: T title, S subtitle, O outline, then the objects.</param>
internal sealed record AutoLayoutEntry(int Id, string Token, string Description);

/// <summary>A placeholder as the AutoLayout table sees it.</summary>
/// <param name="Class">The <c>presentation:class</c>.</param>
/// <param name="Bounds">The bounds on the page.</param>
/// <param name="Vertical">Whether the text of the placeholder runs vertically.</param>
internal sealed record AutoLayoutPlaceholder(string Class, Rect2D Bounds, bool Vertical = false);

/// <summary>
/// The AutoLayout table of the ODP writer (spec 23 FR-ODP-441, section 5.2, open question 7): the number <c>k</c> in the name <c>AL&lt;n&gt;T&lt;k&gt;</c>
/// of a presentation page layout, chosen from the placeholder kinds of the layout.
/// </summary>
/// <remarks>
/// <para>
/// <b>Authorship.</b> The specification leaves the table to the team and says no consumer is to be assumed to read the name, so the numbers are a
/// convention of this writer: they follow the order of the layouts that Impress offers (title slide, title and content, title and chart, ...), which is
/// the order of the rows below. They have not been checked against LibreOffice output (no fixture pair exists yet; TR-ODP-006), which is harmless
/// because the placeholder list of the layout decides what a consumer reads.
/// </para>
/// <para>
/// <b>Selection.</b> The classes that a presentation page layout lists are title, subtitle, outline and the object classes (<c>object</c>,
/// <c>graphic</c>, <c>chart</c>, <c>table</c>, <c>orgchart</c>); header, footer, date, slide number and the notes classes are not part of a layout. The
/// kinds are matched in the order the placeholders are given (spec 23 section 5.2 reads them the same way). Where two placeholders can stand next to or
/// above one another, the second is "over" the first when its top is at or below the middle of the first. A combination that the table has no row for
/// is <c>Custom</c>.
/// </para>
/// </remarks>
internal static class OdfAutoLayoutTable
{
    /// <summary>Title slide: title and subtitle (<c>title</c>).</summary>
    public const int Title = 0;

    /// <summary>Title and content (<c>obj</c>).</summary>
    public const int TitleContent = 1;

    /// <summary>Title and chart (<c>obj</c>).</summary>
    public const int TitleChart = 2;

    /// <summary>Title and two outlines (<c>twoObj</c>).</summary>
    public const int TwoText = 3;

    /// <summary>Title, outline and chart side by side (<c>txAndObj</c>).</summary>
    public const int TextAndChart = 4;

    /// <summary>Title and organization chart (<c>obj</c>).</summary>
    public const int TitleOrgChart = 5;

    /// <summary>Title, outline and picture side by side (<c>txAndObj</c>).</summary>
    public const int TextAndPicture = 6;

    /// <summary>Title, chart and outline side by side (<c>objAndTx</c>).</summary>
    public const int ChartAndText = 7;

    /// <summary>Title and table (<c>obj</c>).</summary>
    public const int TitleTable = 8;

    /// <summary>Title, picture and outline side by side (<c>objAndTx</c>).</summary>
    public const int PictureAndText = 9;

    /// <summary>Title, outline and object side by side (<c>txAndObj</c>).</summary>
    public const int TextAndObject = 10;

    /// <summary>Title and object (<c>obj</c>).</summary>
    public const int TitleObject = 11;

    /// <summary>Title, outline and two objects (<c>cust</c>).</summary>
    public const int TextAndTwoObjects = 12;

    /// <summary>Title, object and outline side by side (<c>objAndTx</c>).</summary>
    public const int ObjectAndText = 13;

    /// <summary>Title, object above outline (<c>objOverTx</c>).</summary>
    public const int ObjectOverText = 14;

    /// <summary>Title, two objects and outline side by side (<c>cust</c>).</summary>
    public const int TwoObjectsAndText = 15;

    /// <summary>Title, two objects above outline (<c>cust</c>).</summary>
    public const int TwoObjectsOverText = 16;

    /// <summary>Title, outline above object (<c>txOverObj</c>).</summary>
    public const int TextOverObject = 17;

    /// <summary>Title and four objects (<c>fourObj</c>).</summary>
    public const int FourObjects = 18;

    /// <summary>Title only (<c>titleOnly</c>).</summary>
    public const int TitleOnly = 19;

    /// <summary>Blank, no placeholder (<c>blank</c>).</summary>
    public const int Blank = 20;

    /// <summary>Outline only (<c>cust</c>).</summary>
    public const int TextOnly = 21;

    /// <summary>Title and two objects (<c>twoObj</c>).</summary>
    public const int TwoObjects = 22;

    /// <summary>Vertical title and vertical outline (<c>vertTitleAndTx</c>).</summary>
    public const int VerticalTitleAndText = 23;

    /// <summary>Title and vertical outline (<c>vertTx</c>).</summary>
    public const int VerticalText = 24;

    /// <summary>Any other combination (<c>cust</c>).</summary>
    public const int Custom = 25;

    private static readonly AutoLayoutEntry[] s_entries =
    [
        new(Title, "title", "T S"),
        new(TitleContent, "obj", "T O"),
        new(TitleChart, "obj", "T chart"),
        new(TwoText, "twoObj", "T O O"),
        new(TextAndChart, "txAndObj", "T O chart"),
        new(TitleOrgChart, "obj", "T orgchart"),
        new(TextAndPicture, "txAndObj", "T O graphic"),
        new(ChartAndText, "objAndTx", "T chart O"),
        new(TitleTable, "obj", "T table"),
        new(PictureAndText, "objAndTx", "T graphic O"),
        new(TextAndObject, "txAndObj", "T O object"),
        new(TitleObject, "obj", "T object"),
        new(TextAndTwoObjects, "cust", "T O X X"),
        new(ObjectAndText, "objAndTx", "T X O"),
        new(ObjectOverText, "objOverTx", "T X over O"),
        new(TwoObjectsAndText, "cust", "T X X O"),
        new(TwoObjectsOverText, "cust", "T X X over O"),
        new(TextOverObject, "txOverObj", "T O over X"),
        new(FourObjects, "fourObj", "T X X X X"),
        new(TitleOnly, "titleOnly", "T"),
        new(Blank, "blank", string.Empty),
        new(TextOnly, "cust", "O"),
        new(TwoObjects, "twoObj", "T X X"),
        new(VerticalTitleAndText, "vertTitleAndTx", "vertical T, vertical O"),
        new(VerticalText, "vertTx", "T, vertical O"),
        new(Custom, "cust", "anything else"),
    ];

    /// <summary>Gets the rows of the table, in the order of their numbers.</summary>
    public static IReadOnlyList<AutoLayoutEntry> Entries => s_entries;

    /// <summary>Tells whether a <c>presentation:class</c> is one that a presentation page layout lists.</summary>
    /// <param name="presentationClass">The class.</param>
    /// <returns><see langword="true"/> for title, subtitle, outline and the object classes.</returns>
    public static bool IsLayoutClass(string presentationClass)
    {
        return presentationClass is "title" or "subtitle" or "outline" || IsObjectClass(presentationClass);
    }

    /// <summary>Tells whether a <c>presentation:class</c> is one of the object classes: <c>object</c>, <c>graphic</c>, <c>chart</c>, <c>table</c> and <c>orgchart</c>.</summary>
    /// <param name="presentationClass">The class.</param>
    /// <returns><see langword="true"/> for an object class.</returns>
    public static bool IsObjectClass(string presentationClass)
    {
        return presentationClass is "object" or "graphic" or "chart" or "table" or "orgchart";
    }

    /// <summary>Gets the row of a number.</summary>
    /// <param name="id">The number.</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is not the number of a row.</exception>
    public static AutoLayoutEntry Get(int id)
    {
        if ((uint)id >= (uint)s_entries.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(id));
        }

        return s_entries[id];
    }

    /// <summary>Chooses the row for the placeholders of a layout.</summary>
    /// <param name="placeholders">The placeholders that the layout lists, in the order they are given; classes that a layout does not list are ignored.</param>
    /// <returns>The row; <see cref="Custom"/> when no row fits.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="placeholders"/> is <see langword="null"/>.</exception>
    public static AutoLayoutEntry Select(IReadOnlyList<AutoLayoutPlaceholder> placeholders)
    {
        ArgumentNullException.ThrowIfNull(placeholders);
        var listed = new List<AutoLayoutPlaceholder>(placeholders.Count);
        var signature = new StringBuilder(placeholders.Count);
        foreach (AutoLayoutPlaceholder placeholder in placeholders)
        {
            if (IsLayoutClass(placeholder.Class))
            {
                listed.Add(placeholder);
                signature.Append(Letter(placeholder.Class));
            }
        }

        return s_entries[Choose(signature.ToString(), listed)];
    }

    // T title, S subtitle, O outline, X object, G graphic, C chart, B table, D organization chart.
    private static char Letter(string presentationClass)
    {
        return presentationClass switch
        {
            "title" => 'T',
            "subtitle" => 'S',
            "outline" => 'O',
            "graphic" => 'G',
            "chart" => 'C',
            "table" => 'B',
            "orgchart" => 'D',
            _ => 'X',
        };
    }

    private static bool IsObjectLetter(char letter)
    {
        return letter is 'X' or 'G' or 'C' or 'B' or 'D';
    }

    private static int Choose(string signature, List<AutoLayoutPlaceholder> listed)
    {
        switch (signature)
        {
            case "":
                return Blank;
            case "T":
                return TitleOnly;
            case "TS":
                return Title;
            case "TOO":
                return TwoText;
            case "O":
                return TextOnly;
            case "TO":
                return listed[1].Vertical ? (listed[0].Vertical ? VerticalTitleAndText : VerticalText) : TitleContent;
            case "TC":
                return TitleChart;
            case "TD":
                return TitleOrgChart;
            case "TB":
                return TitleTable;
            case "TX":
            case "TG":
                return TitleObject;
            default:
                break;
        }

        if (signature.Length == 3 && signature[0] == 'T')
        {
            return ChooseThree(signature, listed);
        }

        if (signature[0] != 'T')
        {
            return Custom;
        }

        // Four and five placeholders: the objects are all of the object classes.
        bool onlyObjects = true;
        for (int i = 1; i < signature.Length; i++)
        {
            onlyObjects &= IsObjectLetter(signature[i]);
        }

        if (onlyObjects && signature.Length == 5)
        {
            return FourObjects;
        }

        if (signature.Length == 4 && signature[1] == 'O' && IsObjectLetter(signature[2]) && IsObjectLetter(signature[3]))
        {
            return TextAndTwoObjects;
        }

        if (signature.Length == 4 && IsObjectLetter(signature[1]) && IsObjectLetter(signature[2]) && signature[3] == 'O')
        {
            return IsOver(listed[1].Bounds, listed[3].Bounds) ? TwoObjectsOverText : TwoObjectsAndText;
        }

        return Custom;
    }

    private static int ChooseThree(string signature, List<AutoLayoutPlaceholder> listed)
    {
        char second = signature[1];
        char third = signature[2];
        if (IsObjectLetter(second) && IsObjectLetter(third))
        {
            return TwoObjects;
        }

        if (second == 'O' && IsObjectLetter(third))
        {
            if (IsOver(listed[1].Bounds, listed[2].Bounds))
            {
                return TextOverObject;
            }

            return third switch
            {
                'C' => TextAndChart,
                'G' => TextAndPicture,
                _ => TextAndObject,
            };
        }

        if (IsObjectLetter(second) && third == 'O')
        {
            if (IsOver(listed[1].Bounds, listed[2].Bounds))
            {
                return ObjectOverText;
            }

            return second switch
            {
                'C' => ChartAndText,
                'G' => PictureAndText,
                _ => ObjectAndText,
            };
        }

        return Custom;
    }

    // The second is over the first when its top is at or below the middle of the first: twice the top against twice the top plus the height, exactly.
    private static bool IsOver(Rect2D first, Rect2D second)
    {
        return ((Int128)second.Y.Emu * 2) >= ((Int128)first.Y.Emu * 2) + first.Height.Emu;
    }
}

/// <summary>
/// Writes the (master, layout) pairs that slides use as master pages (spec 23 FR-ODP-374, FR-ODP-375, FR-ODP-441, FR-ODP-442, FR-ODP-440): a
/// <c>style:master-page</c> with the master shapes, the layout's shapes and the frames of the layout's placeholders on the <c>backgroundobjects</c>
/// layer, a <c>style:presentation-page-layout</c> named by the AutoLayout table, and the <c>style:page-layout</c> of the slide and notes sizes.
/// </summary>
/// <remarks>
/// <para>
/// <b>One master page per pair.</b> ODF has master pages and no layouts, so each (master, layout) pair becomes one master page, named from both names
/// (<c>&lt;master&gt; - &lt;layout&gt;</c>; the name of one when the other is empty; see <see cref="OutlineStyleWriter"/> for the encoding and the
/// numbering of repeated names). The master page gets its own set of fourteen presentation styles, because LibreOffice finds the text formatting of a
/// master page by its name (FR-ODP-440): the <c>style:name</c> of the page is the base of the style names (<see cref="OutlineStyleSet.BaseName"/>),
/// and the subtitle style comes from the layout. <see cref="Add"/> returns the names that slides refer to.
/// </para>
/// <para>
/// <b>Content.</b> In document order: the shapes of the master (not when the layout hides them), the non-placeholder shapes of the layout, and the
/// frames of the layout's placeholders; then <c>presentation:notes</c> when a notes page was given. The shapes come from the callbacks of the source
/// (<see cref="MasterPageShapeWriter"/>, the seam for the shape writers). Placeholder frames carry <c>presentation:class</c> from the reverse of table
/// 5.2, <c>presentation:style-name</c> from the master page's styles (title, subtitle, outline 1, notes, or the background objects style for the object
/// classes and for header, footer, date and slide number), their bounds, and <c>presentation:user-transformed</c>. Title, subtitle, header and the like
/// are text boxes holding the prompt text; the date, footer, header and slide number frames hold the field that stands for them; the slide image is a
/// <c>draw:page-thumbnail</c>. The placeholders of the master itself are not written: a layout placeholder has the bounds of its master placeholder
/// unless it declares its own, and the source carries the resulting bounds.
/// </para>
/// <para>
/// <b>Layouts.</b> The presentation page layout of a master page lists the placeholders of title, subtitle, outline and object classes with their
/// boxes (FR-ODP-374). Its name is <c>AL&lt;n&gt;T&lt;k&gt;</c>: <c>k</c> comes from <see cref="OdfAutoLayoutTable"/> and <c>n</c> counts the distinct
/// layouts in order of first use from 1, so equal layouts share one element and layouts of the same kind with other boxes get another number
/// (FR-ODP-441). The page layouts (<c>PM1</c>, <c>PM2</c>) hold the slide size and the notes size with zero margins and the print orientation
/// (FR-ODP-375); equal sizes share one.
/// </para>
/// <para>
/// <b>Markers.</b> With round-trip markers (<see cref="OdfTargetProfile.WritesRoundTripMarkers"/>) each master page carries <c>ps:master-id</c> and
/// <c>ps:layout-id</c> (FR-ODP-089), plus <c>ps:master-name</c> and <c>ps:layout-name</c> (spec gap: the names cannot be recovered from the page name),
/// and the layout's non-placeholder shapes carry <c>ps:layout-shape</c> through <see cref="MasterPageShapeContext.WriteShapeAttributes"/>. The type of the
/// layout is <c>ps:layout-type</c>, a placeholder has <c>ps:placeholder</c> (<see cref="PlaceholderMarker"/>), every shape has its place in <c>ps:order</c>, and the
/// first page of a master holds the placeholders of the master in <c>ps:master-shapes</c>.
/// </para>
/// <para>
/// <b>Output.</b> The master pages are rendered while they are added, because the automatic styles of their shapes have to be in the table before
/// <c>office:automatic-styles</c> is written. The caller then writes, as children of the elements it owns: <see cref="WritePageLayouts"/> into
/// <c>office:automatic-styles</c> of <c>styles.xml</c> (next to <see cref="AutomaticStyleTable.Write"/> of the table that was given),
/// <see cref="WritePresentationLayouts"/> and <see cref="OutlineStyleWriter.Write"/> into <c>office:styles</c>, and <see cref="WriteMasterPages"/> into
/// <c>office:master-styles</c>. PS2341 is reported once, when the first page is added. The output depends on the order of <see cref="Add"/> and nothing
/// else. The writer is not thread-safe: it belongs to one save.
/// </para>
/// </remarks>
internal sealed class MasterPageWriter
{
    /// <summary>The layer of every shape on a master page (FR-ODP-442).</summary>
    internal const string BackgroundObjectsLayer = "backgroundobjects";

    /// <summary>The layer of hidden shapes: ODF hides layers, not shapes.</summary>
    internal const string HiddenLayer = "hidden";

    private const string TitleSuffix = "-title";
    private const string PartName = "styles.xml";

    private static readonly string[] s_layers = ["layout", "background", BackgroundObjectsLayer, "controls", "measurelines"];

    private readonly OutlineStyleWriter _outline;
    private readonly AutomaticStyleTable _automaticStyles;
    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private readonly Length _slideWidth;
    private readonly Length _slideHeight;
    private readonly Length _notesWidth;
    private readonly Length _notesHeight;
    private readonly List<PageLayout> _pageLayouts = [];
    private readonly List<PresentationLayout> _presentationLayouts = [];
    private readonly List<MasterPageEntry> _entries = [];
    private readonly List<byte[]> _fragments = [];
    private long _fragmentBytes;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="outline">The writer of the presentation styles; each master page adds one set of styles to it.</param>
    /// <param name="automaticStyles">The automatic style table of <c>styles.xml</c>: the drawing-page styles of the master pages and the styles of the shapes the callbacks write.</param>
    /// <param name="profile">The target profile, which decides whether round-trip markers are written.</param>
    /// <param name="slideSize">The size of the slides.</param>
    /// <param name="notesSize">The size of the notes pages.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public MasterPageWriter(
        OutlineStyleWriter outline,
        AutomaticStyleTable automaticStyles,
        OdfTargetProfile profile,
        SlideSize slideSize,
        Size2D notesSize,
        OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(outline);
        ArgumentNullException.ThrowIfNull(automaticStyles);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _outline = outline;
        _automaticStyles = automaticStyles;
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
        _slideWidth = slideSize.Width;
        _slideHeight = slideSize.Height;
        _notesWidth = notesSize.Width;
        _notesHeight = notesSize.Height;
    }

    /// <summary>Gets or sets a value indicating whether a shape is on <see cref="HiddenLayer"/>, so that the layer must be declared.</summary>
    internal bool HasHiddenShapes { get; set; }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Gets the master pages that were added, in the order they were added.</summary>
    public IReadOnlyList<MasterPageEntry> Pages => _entries;

    /// <summary>Gets the names of the presentation page layouts that were written, in the order of their numbers.</summary>
    public IReadOnlyList<string> PresentationLayoutNames
    {
        get
        {
            var names = new List<string>(_presentationLayouts.Count);
            foreach (PresentationLayout layout in _presentationLayouts)
            {
                names.Add(layout.Name);
            }

            return names;
        }
    }

    /// <summary>Gets the names of the page layouts that were written, in the order of their numbers.</summary>
    public IReadOnlyList<string> PageLayoutNames
    {
        get
        {
            var names = new List<string>(_pageLayouts.Count);
            foreach (PageLayout layout in _pageLayouts)
            {
                names.Add(layout.Name);
            }

            return names;
        }
    }

    /// <summary>Gets the <c>presentation:class</c> that a placeholder type is written as (the reverse of spec 23 table 5.2).</summary>
    /// <param name="type">The type of the placeholder.</param>
    /// <param name="onNotesPage">Whether the placeholder is on a notes page, where the body is the notes.</param>
    /// <returns>The class.</returns>
    public static string ClassOf(PlaceholderType type, bool onNotesPage)
    {
        return type switch
        {
            PlaceholderType.Title or PlaceholderType.CenteredTitle => "title",
            PlaceholderType.Subtitle => "subtitle",
            PlaceholderType.Body => onNotesPage ? "notes" : "outline",
            PlaceholderType.Chart => "chart",
            PlaceholderType.Table => "table",
            PlaceholderType.Diagram => "orgchart",
            PlaceholderType.Picture or PlaceholderType.ClipArt => "graphic",
            PlaceholderType.SlideImage => "page",
            PlaceholderType.DateTime => "date-time",
            PlaceholderType.SlideNumber => "page-number",
            PlaceholderType.Footer => "footer",
            PlaceholderType.Header => "header",
            _ => "object",
        };
    }

    /// <summary>Adds a master page and writes it into memory; see the remarks of the type for what is written and what is returned.</summary>
    /// <param name="source">The (master, layout) pair.</param>
    /// <returns>The names that slides refer to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or a member of it that must be given is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The master pages exceed the size of a part (PS0511).</exception>
    public MasterPageEntry Add(MasterPageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.MasterName, nameof(source));
        ArgumentNullException.ThrowIfNull(source.LayoutName, nameof(source));
        ArgumentNullException.ThrowIfNull(source.Styles, nameof(source));
        ArgumentNullException.ThrowIfNull(source.Placeholders, nameof(source));
        _scope.Cancellation.ThrowIfCancellationRequested();

        OutlineStyleSet set = _outline.Add(new MasterTextStyleSource(
            Compose(source.MasterName, source.LayoutName),
            source.Styles,
            source.SubtitleStyle,
            source.NotesStyle,
            source.Background));
        string? displayName = set[OutlineStyleRole.Title].DisplayName is { } shown ? shown[..^TitleSuffix.Length] : null;

        PlaceholderFrame[] frames = Frames(source.Placeholders, onNotesPage: false);
        string presentationLayout = PresentationLayoutFor(frames);
        string pageLayout = PageLayoutFor(_slideWidth, _slideHeight);
        string? notesLayout = source.Notes is null ? null : PageLayoutFor(_notesWidth, _notesHeight);
        PlaceholderFrame[] noteFrames = source.Notes is null ? [] : Frames(source.Notes.Placeholders, onNotesPage: true);
        string? drawingPage = source.DrawingPageProperties is { } background
            ? _automaticStyles.GetName(AutomaticStyleFamily.DrawingPage, new AutomaticStyleSpec(properties: background))
            : DrawingPageStyleName(set);

        bool markers = _profile.WritesRoundTripMarkers;
        var entry = new MasterPageEntry(set.BaseName, displayName, pageLayout, notesLayout, presentationLayout, set, source.MasterId, source.LayoutId);
        using var buffer = new MemoryStream();
        OdfXmlPartWriter.Write(
            buffer,
            OdfRootKind.Styles,
            _profile.Version,
            OdfProfileXmlWriter.DropForbiddenCharacters(xml => WritePage(xml, source, entry, drawingPage, frames, noteFrames, markers)),
            _scope);
        byte[] bytes = buffer.ToArray();
        _fragmentBytes += bytes.Length;
        long limit = _scope.Limits.MaxXmlPartBytes;
        if (_fragmentBytes > limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, limit, _fragmentBytes, new DiagnosticLocation(PartName: PartName));
        }

        _fragments.Add(bytes);
        _entries.Add(entry);
        Losses.Report(DiagnosticDescriptors.LayoutsWrittenAsMasterPages, "odf.masterpages");
        return entry;
    }

    /// <summary>Writes the <c>style:page-layout</c> elements of the slide and notes sizes as children of <c>office:automatic-styles</c> of <c>styles.xml</c>.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WritePageLayouts(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (PageLayout layout in _pageLayouts)
        {
            Start(writer, OdfNamespace.Style, "page-layout");
            Attribute(writer, OdfNamespace.Style, "name", layout.Name);
            Start(writer, OdfNamespace.Style, "page-layout-properties");
            Attribute(writer, OdfNamespace.Fo, "margin-top", "0cm");
            Attribute(writer, OdfNamespace.Fo, "margin-bottom", "0cm");
            Attribute(writer, OdfNamespace.Fo, "margin-left", "0cm");
            Attribute(writer, OdfNamespace.Fo, "margin-right", "0cm");
            Attribute(writer, OdfNamespace.Fo, "page-width", OdfLength.Format(layout.Width));
            Attribute(writer, OdfNamespace.Fo, "page-height", OdfLength.Format(layout.Height));
            Attribute(writer, OdfNamespace.Style, "print-orientation", layout.Height > layout.Width ? "portrait" : "landscape");
            writer.WriteEndElement();
            writer.WriteEndElement();
        }
    }

    /// <summary>Writes the <c>style:presentation-page-layout</c> elements as children of <c>office:styles</c> of <c>styles.xml</c>.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WritePresentationLayouts(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (PresentationLayout layout in _presentationLayouts)
        {
            Start(writer, OdfNamespace.Style, "presentation-page-layout");
            Attribute(writer, OdfNamespace.Style, "name", layout.Name);
            foreach (PlaceholderFrame box in layout.Boxes)
            {
                Start(writer, OdfNamespace.Presentation, "placeholder");
                Attribute(writer, OdfNamespace.Presentation, "object", box.Class);
                WriteBounds(writer, box.Bounds);
                writer.WriteEndElement();
            }

            writer.WriteEndElement();
        }
    }

    /// <summary>
    /// Writes the layer declarations and the master pages as children of <c>office:master-styles</c> of <c>styles.xml</c>; nothing is written when no
    /// page was added.
    /// </summary>
    /// <param name="writer">The writer of the part.</param>
    /// <param name="afterLayers">Writes what comes between the layers and the master pages, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteMasterPages(XmlWriter writer, Action<XmlWriter>? afterLayers = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_fragments.Count == 0)
        {
            return;
        }

        Start(writer, OdfNamespace.Draw, "layer-set");
        foreach (string layer in s_layers)
        {
            Start(writer, OdfNamespace.Draw, "layer");
            Attribute(writer, OdfNamespace.Draw, "name", layer);
            writer.WriteEndElement();
        }

        if (HasHiddenShapes)
        {
            Start(writer, OdfNamespace.Draw, "layer");
            Attribute(writer, OdfNamespace.Draw, "name", HiddenLayer);
            Attribute(writer, OdfNamespace.Draw, "display", "none");
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
        afterLayers?.Invoke(writer);
        foreach (byte[] fragment in _fragments)
        {
            Replay(fragment, writer);
        }
    }

    private static string Compose(string masterName, string layoutName)
    {
        if (masterName.Length == 0)
        {
            return layoutName;
        }

        return layoutName.Length == 0 ? masterName : masterName + " - " + layoutName;
    }

    private void Replay(byte[] fragment, XmlWriter target)
    {
        ReplayChildren(fragment, target, _scope, PartName);
    }

    // The fragment is a complete part with its children; its root and declarations are dropped, the namespaces come from the part that it is copied into.
    internal static void ReplayChildren(byte[] fragment, XmlWriter target, OperationScope scope, string partName)
    {
        using var stream = new MemoryStream(fragment, writable: false);
        using XmlReader reader = OdfXmlReaderFactory.Create(stream, scope, partName);
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return;
        }

        int depth = reader.Depth;
        _ = reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            target.WriteNode(reader, defattr: true);
        }
    }

    private PlaceholderFrame[] Frames(IReadOnlyList<MasterPagePlaceholder> placeholders, bool onNotesPage)
    {
        var frames = new PlaceholderFrame[placeholders.Count];
        for (int i = 0; i < frames.Length; i++)
        {
            MasterPagePlaceholder placeholder = placeholders[i];
            ArgumentNullException.ThrowIfNull(placeholder, nameof(placeholders));
            if (placeholder.Type is PlaceholderType.Unknown or PlaceholderType.Media)
            {
                // Neither has a presentation class of its own: the placeholder is written as an object placeholder.
                Losses.Report(DiagnosticDescriptors.ForeignOrUnmappedContentPreserved, "odf.masterpage.placeholder." + placeholder.Type);
            }

            frames[i] = new PlaceholderFrame(
                ClassOf(placeholder.Type, onNotesPage),
                placeholder.Bounds,
                placeholder.Orientation == PlaceholderOrientation.Vertical,
                placeholder.PromptText);
        }

        return frames;
    }

    private string PresentationLayoutFor(PlaceholderFrame[] frames)
    {
        var listed = new List<PlaceholderFrame>(frames.Length);
        var table = new List<AutoLayoutPlaceholder>(frames.Length);
        foreach (PlaceholderFrame frame in frames)
        {
            if (OdfAutoLayoutTable.IsLayoutClass(frame.Class))
            {
                listed.Add(frame);
                table.Add(new AutoLayoutPlaceholder(frame.Class, frame.Bounds, frame.Vertical));
            }
        }

        AutoLayoutEntry row = OdfAutoLayoutTable.Select(table);
        foreach (PresentationLayout known in _presentationLayouts)
        {
            if (known.Matches(row.Id, listed))
            {
                return known.Name;
            }
        }

        string name = "AL" + (_presentationLayouts.Count + 1).ToString(CultureInfo.InvariantCulture) + "T" + row.Id.ToString(CultureInfo.InvariantCulture);
        _presentationLayouts.Add(new PresentationLayout(name, row.Id, listed));
        return name;
    }

    internal string PageLayoutFor(Length width, Length height)
    {
        foreach (PageLayout known in _pageLayouts)
        {
            if (known.Width == width && known.Height == height)
            {
                return known.Name;
            }
        }

        string name = "PM" + (_pageLayouts.Count + 1).ToString(CultureInfo.InvariantCulture);
        _pageLayouts.Add(new PageLayout(name, width, height));
        return name;
    }

    // The background of the master is the drawing-page style of the master page: the solid fill of its background style, when it has one.
    private string? DrawingPageStyleName(OutlineStyleSet set)
    {
        string? fill = null;
        string? color = null;
        foreach (OutlineStyleProperty property in set[OutlineStyleRole.Background].Properties)
        {
            if (property.Namespace != OdfNamespace.Draw)
            {
                continue;
            }

            if (property.LocalName == "fill")
            {
                fill = property.Value;
            }
            else if (property.LocalName == "fill-color")
            {
                color = property.Value;
            }
        }

        if (fill != "solid" || color is null)
        {
            return null;
        }

        var spec = new AutomaticStyleSpec(
            properties:
            [
                new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill", "solid"),
                new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill-color", color, OdfValueKind.Color),
            ]);
        return _automaticStyles.GetName(AutomaticStyleFamily.DrawingPage, spec);
    }

    private void WritePage(
        XmlWriter xml,
        MasterPageSource source,
        MasterPageEntry entry,
        string? drawingPage,
        PlaceholderFrame[] frames,
        PlaceholderFrame[] noteFrames,
        bool markers)
    {
        Start(xml, OdfNamespace.Style, "master-page");
        Attribute(xml, OdfNamespace.Style, "name", entry.Name);
        if (entry.DisplayName is not null)
        {
            Attribute(xml, OdfNamespace.Style, "display-name", entry.DisplayName);
        }

        Attribute(xml, OdfNamespace.Style, "page-layout-name", entry.PageLayoutName);
        if (drawingPage is not null)
        {
            Attribute(xml, OdfNamespace.Draw, "style-name", drawingPage);
        }

        if (markers)
        {
            Attribute(xml, OdfNamespace.PowerSharp, "master-id", entry.MasterId.ToString(CultureInfo.InvariantCulture));
            Attribute(xml, OdfNamespace.PowerSharp, "layout-id", entry.LayoutId.ToString(CultureInfo.InvariantCulture));
            Attribute(xml, OdfNamespace.PowerSharp, "master-name", source.MasterName);
            Attribute(xml, OdfNamespace.PowerSharp, "layout-name", source.LayoutName);
            if (source.LayoutTypeToken is { Length: > 0 } type)
            {
                Attribute(xml, OdfNamespace.PowerSharp, "layout-type", OdfMetaWriter.XmlSafe(type));
            }
        }

        if (source.ShowMasterShapes)
        {
            source.MasterShapes?.Invoke(xml, new MasterPageShapeContext(entry.Name, isLayoutShape: false, markers, _automaticStyles, entry.TextStyles));
        }

        source.LayoutShapes?.Invoke(xml, new MasterPageShapeContext(entry.Name, isLayoutShape: true, markers, _automaticStyles, entry.TextStyles));
        foreach (PlaceholderFrame frame in source.WritesPlaceholders ? frames : [])
        {
            WriteFrame(xml, frame, entry.TextStyles);
        }

        if (markers && source.MasterPlaceholders is { } kept)
        {
            Start(xml, OdfNamespace.PowerSharp, "master-shapes");
            kept(xml, new MasterPageShapeContext(entry.Name, isLayoutShape: false, markers, _automaticStyles, entry.TextStyles));
            xml.WriteEndElement();
        }

        if (source.Notes is { } notes)
        {
            Start(xml, OdfNamespace.Presentation, "notes");
            Attribute(xml, OdfNamespace.Style, "page-layout-name", entry.NotesPageLayoutName!);
            notes.Shapes?.Invoke(xml, new MasterPageShapeContext(entry.Name, isLayoutShape: false, markers, _automaticStyles, entry.TextStyles));
            foreach (PlaceholderFrame frame in noteFrames)
            {
                WriteFrame(xml, frame, entry.TextStyles);
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    internal static OutlineStyleRole StyleRoleOf(string presentationClass)
    {
        return presentationClass switch
        {
            "title" or "page" => OutlineStyleRole.Title,
            "subtitle" => OutlineStyleRole.Subtitle,
            "outline" => OutlineStyleRole.Outline1,
            "notes" => OutlineStyleRole.Notes,
            _ => OutlineStyleRole.BackgroundObjects,
        };
    }

    private static void WriteFrame(XmlWriter xml, PlaceholderFrame frame, OutlineStyleSet styles)
    {
        bool thumbnail = frame.Class == "page";
        Start(xml, OdfNamespace.Draw, thumbnail ? "page-thumbnail" : "frame");
        Attribute(xml, OdfNamespace.Presentation, "style-name", styles.NameOf(StyleRoleOf(frame.Class)));
        Attribute(xml, OdfNamespace.Draw, "layer", BackgroundObjectsLayer);
        WriteBounds(xml, frame.Bounds);
        Attribute(xml, OdfNamespace.Presentation, "class", frame.Class);
        if (thumbnail)
        {
            xml.WriteEndElement();
            return;
        }

        Attribute(xml, OdfNamespace.Presentation, "user-transformed", "true");
        Start(xml, OdfNamespace.Draw, "text-box");
        switch (frame.Class)
        {
            case "date-time":
                WriteFieldParagraph(xml, OdfNamespace.Presentation, "date-time", null);
                break;
            case "footer":
                WriteFieldParagraph(xml, OdfNamespace.Presentation, "footer", null);
                break;
            case "header":
                WriteFieldParagraph(xml, OdfNamespace.Presentation, "header", null);
                break;
            case "page-number":
                WriteFieldParagraph(xml, OdfNamespace.Text, "page-number", "<number>");
                break;
            case "outline":
                WritePrompt(xml, frame.PromptText, inList: true);
                break;
            case "title" or "subtitle" or "notes":
                WritePrompt(xml, frame.PromptText, inList: false);
                break;
            default:
                break;
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    internal static void WriteBounds(XmlWriter xml, Rect2D bounds)
    {
        Attribute(xml, OdfNamespace.Svg, "width", OdfLength.Format(bounds.Width));
        Attribute(xml, OdfNamespace.Svg, "height", OdfLength.Format(bounds.Height));
        Attribute(xml, OdfNamespace.Svg, "x", OdfLength.Format(bounds.X));
        Attribute(xml, OdfNamespace.Svg, "y", OdfLength.Format(bounds.Y));
    }

    internal static void WriteFieldParagraph(XmlWriter xml, OdfNamespace ns, string field, string? content)
    {
        Start(xml, OdfNamespace.Text, "p");
        Start(xml, ns, field);
        if (content is not null)
        {
            xml.WriteString(content);
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    internal static void WritePrompt(XmlWriter xml, string? prompt, bool inList)
    {
        if (inList)
        {
            Start(xml, OdfNamespace.Text, "list");
        }

        string[] lines = string.IsNullOrEmpty(prompt) ? [string.Empty] : prompt.Split('\n');
        foreach (string line in lines)
        {
            if (inList)
            {
                Start(xml, OdfNamespace.Text, "list-item");
            }

            Start(xml, OdfNamespace.Text, "p");
            WriteLine(xml, line);
            xml.WriteEndElement();
            if (inList)
            {
                xml.WriteEndElement();
            }
        }

        if (inList)
        {
            xml.WriteEndElement();
        }
    }

    // Prompt text is plain text: a space that XML would collapse becomes text:s, a tab becomes text:tab, and a character that XML 1.0 forbids is dropped.
    internal static void WriteLine(XmlWriter xml, string line)
    {
        var run = new StringBuilder();
        int i = 0;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == ' ')
            {
                int end = i;
                while (end < line.Length && line[end] == ' ')
                {
                    end++;
                }

                int count = end - i;
                if (count == 1 && i > 0 && end < line.Length)
                {
                    _ = run.Append(' ');
                }
                else
                {
                    Flush(xml, run);
                    Start(xml, OdfNamespace.Text, "s");
                    if (count > 1)
                    {
                        Attribute(xml, OdfNamespace.Text, "c", count.ToString(CultureInfo.InvariantCulture));
                    }

                    xml.WriteEndElement();
                }

                i = end;
            }
            else if (c == '\t')
            {
                Flush(xml, run);
                Start(xml, OdfNamespace.Text, "tab");
                xml.WriteEndElement();
                i++;
            }
            else if (char.IsHighSurrogate(c) && i + 1 < line.Length && char.IsLowSurrogate(line[i + 1]))
            {
                _ = run.Append(c).Append(line[i + 1]);
                i += 2;
            }
            else
            {
                if (XmlConvert.IsXmlChar(c))
                {
                    _ = run.Append(c);
                }

                i++;
            }
        }

        Flush(xml, run);
    }

    private static void Flush(XmlWriter xml, StringBuilder run)
    {
        if (run.Length > 0)
        {
            xml.WriteString(run.ToString());
            _ = run.Clear();
        }
    }

    internal static void Start(XmlWriter writer, OdfNamespace ns, string localName)
    {
        writer.WriteStartElement(OdfNamespaces.PrefixOf(ns)!, localName, OdfNamespaces.UriOf(ns)!);
    }

    internal static void Attribute(XmlWriter writer, OdfNamespace ns, string localName, string value)
    {
        writer.WriteAttributeString(OdfNamespaces.PrefixOf(ns)!, localName, OdfNamespaces.UriOf(ns)!, value);
    }

    private sealed record PlaceholderFrame(string Class, Rect2D Bounds, bool Vertical, string? PromptText);

    private sealed record PageLayout(string Name, Length Width, Length Height);

    private sealed class PresentationLayout
    {
        public PresentationLayout(string name, int kind, List<PlaceholderFrame> boxes)
        {
            Name = name;
            Kind = kind;
            Boxes = boxes;
        }

        public string Name { get; }

        public int Kind { get; }

        public List<PlaceholderFrame> Boxes { get; }

        public bool Matches(int kind, List<PlaceholderFrame> boxes)
        {
            if (kind != Kind || boxes.Count != Boxes.Count)
            {
                return false;
            }

            for (int i = 0; i < boxes.Count; i++)
            {
                if (boxes[i].Class != Boxes[i].Class || boxes[i].Bounds != Boxes[i].Bounds)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
