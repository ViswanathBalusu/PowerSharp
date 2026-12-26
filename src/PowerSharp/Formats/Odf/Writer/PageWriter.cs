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
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// The seam through which shapes reach a slide: writes shapes, the animations or the notes page of a slide as children of <c>draw:page</c>, or the child
/// of the frame of a placeholder. The shape writers of chapter 09 and the text writers of T23.17 plug in here; the page writer itself writes only the
/// page, its placeholder frames and the declarations.
/// </summary>
/// <param name="writer">The writer of the part; the callback writes the next children of the element it was called for.</param>
/// <param name="context">What the shapes of a slide need: the page name, the master page and the automatic style table of <c>content.xml</c>.</param>
/// <remarks>
/// The callback is called once per slide, while the page is added (<see cref="PageWriter.Add"/>), so that the automatic styles of the shapes are known
/// before <c>office:automatic-styles</c> is written, which comes first in <c>content.xml</c>.
/// </remarks>
internal delegate void PageShapeWriter(XmlWriter writer, PageShapeContext context);

/// <summary>What the shapes of one slide need to be written (FR-ODP-376).</summary>
internal sealed class PageShapeContext
{
    internal PageShapeContext(string pageName, int index, MasterPageEntry master, AutomaticStyleTable automaticStyles)
    {
        PageName = pageName;
        Index = index;
        Master = master;
        AutomaticStyles = automaticStyles;
    }

    /// <summary>Gets the <c>draw:name</c> of the page that the shapes are written into.</summary>
    public string PageName { get; }

    /// <summary>Gets the position of the slide in the deck, counted from 1.</summary>
    public int Index { get; }

    /// <summary>Gets the master page of the slide, whose presentation styles (<see cref="MasterPageEntry.TextStyles"/>) placeholders and text refer to.</summary>
    public MasterPageEntry Master { get; }

    /// <summary>Gets the automatic style table of <c>content.xml</c>, for the automatic styles of the shapes.</summary>
    public AutomaticStyleTable AutomaticStyles { get; }
}

/// <summary>One item of the shape tree of a slide, in z-order: a placeholder or a run of other shapes.</summary>
internal abstract record PageElement
{
    private protected PageElement()
    {
    }
}

/// <summary>Other shapes of a slide, written by a callback (the seam for the shape writers).</summary>
/// <param name="Write">Writes the top-level shape elements; it is called once, when the page is added.</param>
internal sealed record PageShapes(PageShapeWriter Write) : PageElement;

/// <summary>A placeholder of a slide as the writer needs it (FR-ODP-377, FR-ODP-444).</summary>
/// <param name="Type">The type of the placeholder. Date, slide number, footer and header placeholders are not frames of a slide: ODF has the declarations and visibility flags of <see cref="PageHeaderFooter"/> for them, so they are skipped.</param>
/// <param name="Bounds">The bounds on the page after inheritance: the model's effective frame. They are written whether the slide declares them or not.</param>
/// <param name="HasDeclaredBounds">Whether the slide declares bounds of its own (<c>a:xfrm</c> on the placeholder); only then <c>presentation:user-transformed</c> is written, so that a producer repositions an inheriting placeholder from the layout.</param>
/// <param name="IsEmpty">Whether the placeholder holds no content: it is written with <c>presentation:placeholder</c> true and an empty text box.</param>
/// <param name="Content">Writes the child of the frame of a placeholder that is not empty (the <c>draw:text-box</c> with its paragraphs, an image or an object), or <see langword="null"/>; a placeholder that is not empty and has no writer gets an empty text box.</param>
/// <param name="DirectProperties">What the placeholder formats beyond the presentation style of its master page, as properties of an automatic presentation style, or <see langword="null"/> for none.</param>
internal sealed record PagePlaceholder(
    PlaceholderType Type,
    Rect2D Bounds,
    bool HasDeclaredBounds,
    bool IsEmpty,
    PageShapeWriter? Content = null,
    IReadOnlyList<AutomaticStyleProperty>? DirectProperties = null) : PageElement;

/// <summary>The date and time of a slide's footer area (<c>presentation:date-time-decl</c>).</summary>
/// <param name="IsFixed">Whether the text is a fixed date (<c>fixed</c>) or the current date and time (<c>current-date</c>).</param>
/// <param name="Text">The fixed text; ignored for the current date.</param>
/// <param name="DataStyleName">The <c>style:data-style-name</c> of the date format of the current date, or <see langword="null"/>; it is the name of a data style that the caller writes.</param>
internal sealed record PageDateTime(bool IsFixed, string? Text = null, string? DataStyleName = null);

/// <summary>The headers and footers of a slide (FR-ODP-084, FR-ODP-376): which of the four areas show and their texts.</summary>
/// <param name="SlideNumberVisible">Whether the slide number shows.</param>
/// <param name="FooterVisible">Whether the footer shows.</param>
/// <param name="DateTimeVisible">Whether the date and time show.</param>
/// <param name="HeaderVisible">Whether the header shows.</param>
/// <param name="FooterText">The footer text, or <see langword="null"/> or empty for none.</param>
/// <param name="HeaderText">The header text, or <see langword="null"/> or empty for none.</param>
/// <param name="DateTime">The date and time, or <see langword="null"/> for none.</param>
internal sealed record PageHeaderFooter(
    bool SlideNumberVisible = false,
    bool FooterVisible = false,
    bool DateTimeVisible = false,
    bool HeaderVisible = false,
    string? FooterText = null,
    string? HeaderText = null,
    PageDateTime? DateTime = null);

/// <summary>One slide with everything a <c>draw:page</c> is written from (FR-ODP-376).</summary>
/// <param name="Name">The name of the slide, or <see langword="null"/> or white space for one that has none (the page is then named <c>page&lt;n&gt;</c>).</param>
/// <param name="Master">The master page of the slide's (master, layout) pair, as <see cref="MasterPageWriter.Add"/> returned it.</param>
/// <param name="Elements">The placeholders and other shapes of the slide in z-order.</param>
/// <param name="HeaderFooter">The headers and footers of the slide, or <see langword="null"/> when the slide shows none.</param>
/// <param name="Background">The solid background color of the slide's own background, or <see langword="null"/> when it declares none.</param>
/// <param name="BackgroundVisible">Whether the slide shows a background; <see langword="false"/> without a <paramref name="Background"/> is a background with no fill (FR-ODP-082).</param>
/// <param name="ShowMasterShapes">Whether the slide shows the shapes of its master (<c>showMasterSp</c>); <c>presentation:background-objects-visible</c> is false when it does not.</param>
/// <param name="Hidden">Whether the slide is hidden in the show.</param>
/// <param name="DrawingPageProperties">More properties of the drawing-page style (other fills, the transition), or <see langword="null"/>; they replace a property of the same name that the writer derives.</param>
/// <param name="Animations">Writes the animations of the slide after its shapes, or <see langword="null"/> for none.</param>
/// <param name="Notes">Writes <c>presentation:notes</c> after the animations, or <see langword="null"/> for none.</param>
/// <param name="Theme">The resolver of the theme of the slide's master for the background color, or <see langword="null"/> for the resolver of the writer.</param>
/// <param name="Id">The <c>xml:id</c> of the page when its timing refers to it (<see cref="SmilTimingWriter.FindId"/>), or <see langword="null"/>.</param>
internal sealed record PageSource(
    string? Name,
    MasterPageEntry Master,
    IReadOnlyList<PageElement> Elements,
    PageHeaderFooter? HeaderFooter = null,
    ColorSpec? Background = null,
    bool BackgroundVisible = true,
    bool ShowMasterShapes = true,
    bool Hidden = false,
    IReadOnlyList<AutomaticStyleProperty>? DrawingPageProperties = null,
    PageShapeWriter? Animations = null,
    PageShapeWriter? Notes = null,
    OdfThemeResolver? Theme = null,
    string? Id = null);

/// <summary>A page that was added: the names that other parts refer to.</summary>
/// <param name="Name">The <c>draw:name</c> of the page; slide jumps refer to it as <c>#&lt;name&gt;</c>.</param>
/// <param name="Index">The position of the slide, counted from 1.</param>
/// <param name="StyleName"><c>draw:style-name</c>, the automatic drawing-page style of the page.</param>
/// <param name="HeaderDeclarationName"><c>presentation:use-header-name</c>, or <see langword="null"/> when the slide has no header text.</param>
/// <param name="FooterDeclarationName"><c>presentation:use-footer-name</c>, or <see langword="null"/> when the slide has no footer text.</param>
/// <param name="DateTimeDeclarationName"><c>presentation:use-date-time-name</c>, or <see langword="null"/> when the slide has no date and time.</param>
internal sealed record PageEntry(
    string Name,
    int Index,
    string StyleName,
    string? HeaderDeclarationName,
    string? FooterDeclarationName,
    string? DateTimeDeclarationName);

/// <summary>
/// Writes slides as <c>draw:page</c> elements of <c>content.xml</c> (spec 23 FR-ODP-376, FR-ODP-377, FR-ODP-444, FR-ODP-084, FR-ODP-082, FR-ODP-083): a
/// unique name, an automatic drawing-page style, the master page and the presentation page layout of the slide's (master, layout) pair, the references to
/// the header, footer and date-time declarations, and the frames of the placeholders.
/// </summary>
/// <remarks>
/// <para>
/// <b>Names.</b> The page is named after the slide, or <c>page&lt;n&gt;</c> with n the position of the slide counted from 1 when the slide has no name.
/// Names are compared as given, case-sensitively (SR-ODP-008); a name that an earlier page has taken gets <c>(2)</c>, <c>(3)</c>, ... after it, which is
/// the first free name of that form. Slide jumps (<c>#&lt;name&gt;</c>, FR-ODP-381) may point at a slide that is added later, so <see cref="PlanNames"/>
/// gives the names of all slides before the first one is added; names that were planned come back unchanged from <see cref="Add"/>. Characters that XML
/// 1.0 forbids are dropped from names.
/// </para>
/// <para>
/// <b>Drawing-page style.</b> One automatic style of the <c>drawing-page</c> family per distinct content (deduplicated by the table, so slides that look
/// alike share <c>dp1</c>): the four <c>presentation:display-*</c> flags (always written, so that a consumer never falls back to its own default), a solid
/// <c>draw:fill</c> with the color of the slide's background resolved from the theme (PS2340, reported by the resolver), <c>presentation:background-visible</c>
/// false for a background without fill, <c>presentation:background-objects-visible</c> false when the master shapes do not show, and
/// <c>presentation:visibility</c> <c>hidden</c> for a hidden slide. Transition and other fill properties come from
/// <see cref="PageSource.DrawingPageProperties"/> and replace what the writer derived under the same name.
/// </para>
/// <para>
/// <b>Declarations.</b> A footer or header text becomes a <c>presentation:footer-decl</c> or <c>presentation:header-decl</c> and the date and time a
/// <c>presentation:date-time-decl</c> (<c>fixed</c> with its text, or <c>current-date</c> with the data style); equal declarations are shared by name
/// (<c>ftd1</c>, <c>hd1</c>, <c>dtd1</c>, ...), and the page refers to them with <c>presentation:use-*-name</c> whether the area shows or not, so the
/// text survives a slide that hides it. <see cref="WriteDeclarations"/> writes them as the first children of <c>office:presentation</c>.
/// </para>
/// <para>
/// <b>Placeholders.</b> A placeholder is a <c>draw:frame</c> with <c>presentation:class</c> (the reverse of table 5.2, as for the master pages),
/// <c>presentation:style-name</c> of the outline style of that class on the slide's master page (FR-ODP-377, FR-ODP-440), the bounds, <c>presentation:placeholder</c>
/// true when it is empty, and <c>presentation:user-transformed</c> true when and only when the slide declares bounds (FR-ODP-444); an inheriting placeholder
/// still carries its effective bounds, so a producer that ignores the layout still places it. Direct formatting becomes an automatic presentation style whose
/// parent is the outline style. A type without an ODF class of its own (<c>clipArt</c>, <c>media</c>, an unknown type, a slide image) is written as the nearest
/// class (<c>graphic</c> or <c>object</c>) and reported once as PS2360.
/// </para>
/// <para>
/// <b>Output.</b> Pages are rendered while they are added, because the automatic styles of their shapes have to be in the table before
/// <c>office:automatic-styles</c> is written. The caller writes <see cref="AutomaticStyleTable.Write"/> of the table that was given, then in
/// <c>office:presentation</c> <see cref="WriteDeclarations"/> and <see cref="WritePages"/>. The output depends on the order of <see cref="Add"/> and
/// nothing else. The writer is not thread-safe: it belongs to one save.
/// </para>
/// </remarks>
internal sealed class PageWriter
{
    private const string PartName = "content.xml";

    private readonly AutomaticStyleTable _automaticStyles;
    private readonly OdfThemeResolver _theme;
    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private readonly HashSet<string> _names = new(StringComparer.Ordinal);
    private readonly List<PageEntry> _entries = [];
    private readonly List<byte[]> _fragments = [];
    private readonly List<Declaration> _headers = [];
    private readonly List<Declaration> _footers = [];
    private readonly List<Declaration> _dateTimes = [];
    private readonly Dictionary<string, string> _headerNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _footerNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _dateTimeNames = new(StringComparer.Ordinal);
    private long _fragmentBytes;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="automaticStyles">The automatic style table of <c>content.xml</c>: the drawing-page styles of the pages and the styles of the shapes the callbacks write.</param>
    /// <param name="theme">The resolver of the theme colors of the backgrounds; a slide whose master has another theme brings its own (<see cref="PageSource.Theme"/>).</param>
    /// <param name="profile">The target profile; its version is the edition of the XML that is buffered.</param>
    /// <param name="scope">The operation scope that receives the diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PageWriter(AutomaticStyleTable automaticStyles, OdfThemeResolver theme, OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(automaticStyles);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _automaticStyles = automaticStyles;
        _theme = theme;
        _profile = profile;
        _scope = scope;
        Losses = new OdfSaveLosses(scope);
    }

    /// <summary>Gets what receives the losses of the save: the diagnostics, unless the save is planned.</summary>
    internal OdfSaveLosses Losses { get; init; }

    /// <summary>Gets the pages that were added, in the order they were added.</summary>
    public IReadOnlyList<PageEntry> Pages => _entries;

    /// <summary>Gives the names that the pages of a deck get, so that slide jumps can be written before the slide they point at is added.</summary>
    /// <param name="slideNames">The name of every slide in order; <see langword="null"/> or white space for a slide without a name.</param>
    /// <returns>The <c>draw:name</c> of every page, in order; pass them as <see cref="PageSource.Name"/> to get exactly these names back.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="slideNames"/> is <see langword="null"/>.</exception>
    public static IReadOnlyList<string> PlanNames(IReadOnlyList<string?> slideNames)
    {
        ArgumentNullException.ThrowIfNull(slideNames);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        string[] names = new string[slideNames.Count];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = Allocate(taken, slideNames[i], i + 1);
        }

        return names;
    }

    /// <summary>Adds a slide and writes its page into memory; see the remarks of the type for what is written and what is returned.</summary>
    /// <param name="source">The slide.</param>
    /// <returns>The names that other parts refer to.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or a member of it that must be given is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The pages exceed the size of a part (PS0511).</exception>
    public PageEntry Add(PageSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.Master, nameof(source));
        ArgumentNullException.ThrowIfNull(source.Elements, nameof(source));
        foreach (PageElement element in source.Elements)
        {
            ArgumentNullException.ThrowIfNull(element, nameof(source));
        }

        _scope.Cancellation.ThrowIfCancellationRequested();

        int index = _entries.Count + 1;
        string name = Allocate(_names, source.Name, index);
        PageHeaderFooter headerFooter = source.HeaderFooter ?? new PageHeaderFooter();
        string? header = Declare(_headers, _headerNames, "hd", headerFooter.HeaderText, null, null);
        string? footer = Declare(_footers, _footerNames, "ftd", headerFooter.FooterText, null, null);
        string? dateTime = DeclareDateTime(headerFooter.DateTime);
        string style = DrawingPageStyleName(source, headerFooter);
        var entry = new PageEntry(name, index, style, header, footer, dateTime);

        var context = new PageShapeContext(name, index, source.Master, _automaticStyles);
        using var buffer = new MemoryStream();
        OdfXmlPartWriter.Write(buffer, OdfRootKind.Content, _profile.Version, OdfProfileXmlWriter.DropForbiddenCharacters(xml => WritePage(xml, source, entry, context)), _scope);
        byte[] bytes = buffer.ToArray();
        _fragmentBytes += bytes.Length;
        long limit = _scope.Limits.MaxXmlPartBytes;
        if (_fragmentBytes > limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, limit, _fragmentBytes, new DiagnosticLocation(PartName: PartName));
        }

        _fragments.Add(bytes);
        _entries.Add(entry);
        return entry;
    }

    /// <summary>
    /// Writes the header, footer and date-time declarations as the first children of <c>office:presentation</c> of <c>content.xml</c>; nothing is
    /// written when no slide has one.
    /// </summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteDeclarations(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (Declaration declaration in _headers)
        {
            WriteDeclaration(writer, "header-decl", declaration);
        }

        foreach (Declaration declaration in _footers)
        {
            WriteDeclaration(writer, "footer-decl", declaration);
        }

        foreach (Declaration declaration in _dateTimes)
        {
            WriteDeclaration(writer, "date-time-decl", declaration);
        }
    }

    /// <summary>Writes the <c>draw:page</c> elements as children of <c>office:presentation</c> of <c>content.xml</c>, after the declarations.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WritePages(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (byte[] fragment in _fragments)
        {
            MasterPageWriter.ReplayChildren(fragment, writer, _scope, PartName);
        }
    }

    // The first free name: the requested one (or page<n>), then "<name> (2)", "<name> (3)", ...
    private static string Allocate(HashSet<string> taken, string? requested, int index)
    {
        string name = string.IsNullOrWhiteSpace(requested) ? string.Empty : XmlSafe(requested);
        if (name.Length == 0)
        {
            name = "page" + index.ToString(CultureInfo.InvariantCulture);
        }

        string candidate = name;
        for (int number = 2; !taken.Add(candidate); number++)
        {
            candidate = name + " (" + number.ToString(CultureInfo.InvariantCulture) + ")";
        }

        return candidate;
    }

    // Drops what XML 1.0 forbids: a lone surrogate or a control character would make the writer fail.
    private static string XmlSafe(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(c).Append(text[i + 1]);
                i++;
            }
            else if (XmlConvert.IsXmlChar(c))
            {
                _ = result.Append(c);
            }
        }

        return result.ToString();
    }

    private static string? Declare(List<Declaration> list, Dictionary<string, string> names, string prefix, string? text, string? source, string? dataStyle)
    {
        if (string.IsNullOrEmpty(text) && source is null)
        {
            return null;
        }

        string safe = XmlSafe(text ?? string.Empty);
        string key = (source ?? string.Empty) + "|" + (dataStyle ?? string.Empty) + "|" + safe;
        if (names.TryGetValue(key, out string? known))
        {
            return known;
        }

        string name = prefix + (list.Count + 1).ToString(CultureInfo.InvariantCulture);
        list.Add(new Declaration(name, safe, source, dataStyle));
        names.Add(key, name);
        return name;
    }

    private string? DeclareDateTime(PageDateTime? dateTime)
    {
        if (dateTime is null)
        {
            return null;
        }

        string? dataStyle = dateTime.DataStyleName is { Length: > 0 } given && OdfName.IsNCName(given) ? given : null;
        return dateTime.IsFixed
            ? Declare(_dateTimes, _dateTimeNames, "dtd", dateTime.Text, "fixed", null)
            : Declare(_dateTimes, _dateTimeNames, "dtd", null, "current-date", dataStyle);
    }

    private string DrawingPageStyleName(PageSource source, PageHeaderFooter headerFooter)
    {
        var properties = new Dictionary<(OdfNamespace, string), AutomaticStyleProperty>();
        Flag(properties, "display-header", headerFooter.HeaderVisible);
        Flag(properties, "display-footer", headerFooter.FooterVisible);
        Flag(properties, "display-page-number", headerFooter.SlideNumberVisible);
        Flag(properties, "display-date-time", headerFooter.DateTimeVisible);
        if (source.Background is { } background)
        {
            OdfThemeResolver theme = source.Theme ?? _theme;
            Put(properties, new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill", "solid"));
            Put(properties, new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill-color", OdfColor.Format(theme.ResolveColor(background)), OdfValueKind.Color));
        }
        else if (!source.BackgroundVisible)
        {
            Flag(properties, "background-visible", false);
        }

        if (!source.ShowMasterShapes)
        {
            Flag(properties, "background-objects-visible", false);
        }

        if (source.Hidden)
        {
            Put(properties, new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, "visibility", "hidden"));
        }

        if (source.DrawingPageProperties is { } extra)
        {
            foreach (AutomaticStyleProperty property in extra)
            {
                if (property.Group == OdfPropertyGroup.DrawingPage)
                {
                    Put(properties, property);
                }
            }
        }

        // Never empty: the four display flags are always there.
        return _automaticStyles.GetName(AutomaticStyleFamily.DrawingPage, new AutomaticStyleSpec(properties: properties.Values))!;
    }

    private static void Flag(Dictionary<(OdfNamespace, string), AutomaticStyleProperty> properties, string localName, bool value)
    {
        Put(properties, new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, localName, OdfBoolean.Format(value), OdfValueKind.Boolean));
    }

    private static void Put(Dictionary<(OdfNamespace, string), AutomaticStyleProperty> properties, AutomaticStyleProperty property)
    {
        properties[(property.Namespace, property.LocalName)] = property;
    }

    private static void WriteDeclaration(XmlWriter writer, string localName, Declaration declaration)
    {
        MasterPageWriter.Start(writer, OdfNamespace.Presentation, localName);
        MasterPageWriter.Attribute(writer, OdfNamespace.Presentation, "name", declaration.Name);
        if (declaration.Source is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Presentation, "source", declaration.Source);
        }

        if (declaration.DataStyleName is not null)
        {
            MasterPageWriter.Attribute(writer, OdfNamespace.Style, "data-style-name", declaration.DataStyleName);
        }

        if (declaration.Text.Length > 0)
        {
            writer.WriteString(declaration.Text);
        }

        writer.WriteEndElement();
    }

    private void WritePage(XmlWriter xml, PageSource source, PageEntry entry, PageShapeContext context)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Draw, "page");
        if (source.Id is not null)
        {
            xml.WriteAttributeString("xml", "id", null, source.Id);
        }

        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "name", entry.Name);
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "style-name", entry.StyleName);
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "master-page-name", source.Master.Name);
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "presentation-page-layout-name", source.Master.PresentationLayoutName);
        if (entry.HeaderDeclarationName is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "use-header-name", entry.HeaderDeclarationName);
        }

        if (entry.FooterDeclarationName is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "use-footer-name", entry.FooterDeclarationName);
        }

        if (entry.DateTimeDeclarationName is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "use-date-time-name", entry.DateTimeDeclarationName);
        }

        foreach (PageElement element in source.Elements)
        {
            switch (element)
            {
                case PagePlaceholder placeholder:
                    WritePlaceholder(xml, placeholder, context);
                    break;
                case PageShapes shapes:
                    shapes.Write(xml, context);
                    break;
                default:
                    break;
            }
        }

        source.Animations?.Invoke(xml, context);
        source.Notes?.Invoke(xml, context);
        xml.WriteEndElement();
    }

    private void WritePlaceholder(XmlWriter xml, PagePlaceholder placeholder, PageShapeContext context)
    {
        // The footer areas of a slide are the declarations and flags of its drawing-page style, not frames.
        if (placeholder.Type is PlaceholderType.DateTime or PlaceholderType.SlideNumber or PlaceholderType.Footer or PlaceholderType.Header)
        {
            return;
        }

        string presentationClass = ClassOf(placeholder.Type);
        string style = context.Master.TextStyles.NameOf(MasterPageWriter.StyleRoleOf(presentationClass));
        if (placeholder.DirectProperties is { Count: > 0 } direct)
        {
            style = _automaticStyles.GetName(AutomaticStyleFamily.Presentation, new AutomaticStyleSpec(style, direct))!;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Draw, "frame");
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "style-name", style);
        MasterPageWriter.WriteBounds(xml, placeholder.Bounds);
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "class", presentationClass);
        if (placeholder.IsEmpty)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "placeholder", OdfBoolean.Format(true));
        }

        if (placeholder.HasDeclaredBounds)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "user-transformed", OdfBoolean.Format(true));
        }

        if (placeholder.IsEmpty || placeholder.Content is null)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Draw, "text-box");
            xml.WriteEndElement();
        }
        else
        {
            placeholder.Content(xml, context);
        }

        xml.WriteEndElement();
    }

    // The class of a placeholder on a slide: the reverse of table 5.2; what it has no row for is written as the nearest class and reported (FR-ODP-415).
    private string ClassOf(PlaceholderType type)
    {
        if (type is PlaceholderType.Unknown or PlaceholderType.Media or PlaceholderType.SlideImage or PlaceholderType.ClipArt)
        {
            Losses.Report(DiagnosticDescriptors.PlaceholderTypeMappedToNearest2, "odf.page.placeholder." + type);
        }

        return type is PlaceholderType.SlideImage ? "object" : MasterPageWriter.ClassOf(type, onNotesPage: false);
    }

    private sealed record Declaration(string Name, string Text, string? Source, string? DataStyleName);
}
