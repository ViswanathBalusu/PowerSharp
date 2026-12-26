// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>A placeholder of a notes page as the writer needs it (FR-ODP-387): the slide image, the notes body, or a header, footer, date or slide-number frame.</summary>
/// <param name="Type">The type of the placeholder: <see cref="PlaceholderType.SlideImage"/> is the slide image (<c>draw:page-thumbnail</c>), <see cref="PlaceholderType.Body"/> the notes.</param>
/// <param name="Bounds">The bounds on the page after inheritance from the notes master: the model's effective frame. They are written whether the page declares them or not.</param>
/// <param name="HasDeclaredBounds">Whether the notes slide declares bounds of its own; only then <c>presentation:user-transformed</c> is written (FR-ODP-444).</param>
/// <param name="Text">The plain text of the placeholder (lines separated by <c>\n</c>) when no <paramref name="Content"/> is given; <see langword="null"/> or empty for a placeholder that holds no text.</param>
/// <param name="Content">Writes the child of the frame (the <c>draw:text-box</c> with its paragraphs) in place of <paramref name="Text"/>, or <see langword="null"/>; the text writer plugs in here.</param>
/// <param name="DirectProperties">What the placeholder formats beyond the notes style of its master page, as properties of an automatic presentation style, or <see langword="null"/> for none.</param>
internal sealed record NotesPlaceholder(
    PlaceholderType Type,
    Rect2D Bounds,
    bool HasDeclaredBounds = false,
    string? Text = null,
    PageShapeWriter? Content = null,
    IReadOnlyList<AutomaticStyleProperty>? DirectProperties = null) : PageElement;

/// <summary>A notes slide as <c>presentation:notes</c> is written from it (FR-ODP-320, FR-ODP-387).</summary>
/// <param name="Elements">The placeholders (<see cref="NotesPlaceholder"/>) and other shapes (<see cref="PageShapes"/>) of the notes page in z-order.</param>
/// <param name="ShowMasterShapes">Whether the page shows the shapes of the notes master (<c>showMasterSp</c>); <c>presentation:background-objects-visible</c> is false when it does not.</param>
/// <param name="Background">The solid background color of the notes page, or <see langword="null"/> when it declares none.</param>
/// <param name="BackgroundVisible">Whether the page shows a background; <see langword="false"/> without a <paramref name="Background"/> is a background with no fill.</param>
/// <param name="Theme">The resolver of the theme of the notes master for the background color, or <see langword="null"/> for the resolver of the writer.</param>
internal sealed record NotesSlideSource(
    IReadOnlyList<PageElement> Elements,
    bool ShowMasterShapes = true,
    ColorSpec? Background = null,
    bool BackgroundVisible = true,
    OdfThemeResolver? Theme = null);

/// <summary>The handout master as <c>style:handout-master</c> is written from it (FR-ODP-322, FR-ODP-387).</summary>
/// <param name="PageSize">The size of the handout page.</param>
/// <param name="Placeholders">
/// The placeholders of the handout master: every <see cref="PlaceholderType.SlideImage"/> is one slide image, so their number is the number of slides per
/// page; the header, footer, date and slide-number placeholders become frames with the field that stands for them. Other types are left out and recorded as omissions.
/// </param>
/// <param name="Background">The solid background color of the handout master, or <see langword="null"/> for none.</param>
/// <param name="Shapes">
/// Writes the other shapes of the handout master as the first children of the element, or <see langword="null"/> for none; it registers the automatic styles of
/// the shapes in the table it is given (that of <c>styles.xml</c>). The handout master has no presentation styles, so a shape on it refers to none.
/// </param>
internal sealed record HandoutMasterSource(
    Size2D PageSize,
    IReadOnlyList<MasterPagePlaceholder> Placeholders,
    ColorSpec? Background = null,
    Action<XmlWriter, AutomaticStyleTable>? Shapes = null);

/// <summary>
/// Writes the notes of a presentation (spec 23 FR-ODP-387, the reverse of FR-ODP-320 to FR-ODP-322 and FR-ODP-127): the notes page of each slide
/// (<c>presentation:notes</c> in <c>draw:page</c>), the notes master that is copied into every master page, and the handout master.
/// </summary>
/// <remarks>
/// <para>
/// <b>Notes pages.</b> <see cref="ForSlide"/> makes the callback that goes into <see cref="PageSource.Notes"/>. It writes <c>presentation:notes</c> with
/// the notes page layout of the slide's master page (<see cref="MasterPageEntry.NotesPageLayoutName"/>; none when the master page has no notes page) and,
/// when the page does not show the master shapes or has its own background, an automatic drawing-page style. Its children are, in z-order, the slide
/// image as <c>draw:page-thumbnail</c> with <c>presentation:class</c> <c>page</c> and <c>draw:page-number</c> (the position of the slide), the notes
/// body as a frame of class <c>notes</c>, the header, footer, date and slide-number placeholders as frames of their classes, and the other shapes the
/// callbacks write. A frame carries <c>presentation:style-name</c> of the notes style of the master page (or an automatic presentation style whose parent
/// it is when the placeholder formats more), its bounds, <c>presentation:placeholder</c> when it holds no text, and <c>presentation:user-transformed</c> when
/// the page declares its bounds. Plain text is written as one <c>text:p</c> per line, spaces and tabs as <c>text:s</c> and <c>text:tab</c> (as for prompt
/// text).
/// </para>
/// <para>
/// <b>Notes master.</b> ODF has no notes master of its own: each master page holds a <c>presentation:notes</c> with the notes layout (FR-ODP-321). The
/// same <see cref="NotesPageSource"/> from <see cref="MasterNotes"/> goes into every <see cref="MasterPageSource"/> that is written, which is how the notes
/// master is copied into each master page; the master page writer writes it.
/// </para>
/// <para>
/// <b>Handout master.</b> <see cref="AddHandoutMaster"/> writes <c>style:handout-master</c> into memory, because its drawing-page style has to be in
/// the table of <c>styles.xml</c> before <c>office:automatic-styles</c> is written; the caller then writes <see cref="MasterPageWriter.WritePageLayouts"/> (which
/// now includes the handout page layout), and <see cref="WriteHandoutMaster"/> into <c>office:master-styles</c> after
/// <see cref="MasterPageWriter.WriteMasterPages"/>. The element has the page layout of the handout size, the drawing-page style of the background, one
/// <c>draw:page-thumbnail</c> of class <c>handout</c> per slide image, and the frames of the header, footer, date and slide number. At most one handout master is written.
/// </para>
/// <para>The writer is not thread-safe: it belongs to one save.</para>
/// </remarks>
internal sealed class OdfNotesWriter
{
    private const string StylesPart = "styles.xml";

    private readonly MasterPageWriter _masters;
    private readonly AutomaticStyleTable _styles;
    private readonly OdfThemeResolver _theme;
    private readonly OdfTargetProfile _profile;
    private readonly OperationScope _scope;
    private byte[]? _handout;

    /// <summary>Initializes a writer for one save.</summary>
    /// <param name="masters">The master page writer, which owns the page layouts (the handout page layout is added to it).</param>
    /// <param name="stylesTable">The automatic style table of <c>styles.xml</c>, for the drawing-page style of the handout master.</param>
    /// <param name="theme">The resolver of theme colors for backgrounds; a source whose master has another theme brings its own.</param>
    /// <param name="profile">The target profile, which receives what is left out.</param>
    /// <param name="scope">The operation scope: limits and diagnostics.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public OdfNotesWriter(MasterPageWriter masters, AutomaticStyleTable stylesTable, OdfThemeResolver theme, OdfTargetProfile profile, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(masters);
        ArgumentNullException.ThrowIfNull(stylesTable);
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(scope);
        _masters = masters;
        _styles = stylesTable;
        _theme = theme;
        _profile = profile;
        _scope = scope;
    }

    /// <summary>Gets a value indicating whether a handout master was added.</summary>
    public bool HasHandoutMaster => _handout is not null;

    /// <summary>Makes the notes page of a master page from the notes master; give the same instance to every master page that is written (FR-ODP-387).</summary>
    /// <param name="placeholders">The placeholders of the notes master: the slide image, the notes body, header, footer, date and slide number.</param>
    /// <param name="shapes">Writes the other shapes of the notes master, or <see langword="null"/> for none.</param>
    /// <returns>The notes page for <see cref="MasterPageSource.Notes"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="placeholders"/> or a placeholder in it is <see langword="null"/>.</exception>
    public static NotesPageSource MasterNotes(IReadOnlyList<MasterPagePlaceholder> placeholders, MasterPageShapeWriter? shapes = null)
    {
        ArgumentNullException.ThrowIfNull(placeholders);
        foreach (MasterPagePlaceholder placeholder in placeholders)
        {
            ArgumentNullException.ThrowIfNull(placeholder, nameof(placeholders));
        }

        return new NotesPageSource(placeholders, shapes);
    }

    /// <summary>Makes the callback that writes the notes page of a slide, for <see cref="PageSource.Notes"/>.</summary>
    /// <param name="source">The notes slide.</param>
    /// <returns>The callback; the page writer calls it once, while the slide is added.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or a member of it is <see langword="null"/>.</exception>
    public PageShapeWriter ForSlide(NotesSlideSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.Elements, nameof(source));
        foreach (PageElement element in source.Elements)
        {
            ArgumentNullException.ThrowIfNull(element, nameof(source));
            if (element is not (NotesPlaceholder or PageShapes))
            {
                throw new ArgumentException("A notes page has notes placeholders and other shapes only.", nameof(source));
            }
        }

        return (xml, context) => WriteNotesPage(xml, context, source);
    }

    /// <summary>Adds the handout master and writes it into memory; see the remarks of the type.</summary>
    /// <param name="source">The handout master.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or a member of it is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A handout master was added already.</exception>
    /// <exception cref="ResourceLimitExceededException">The handout master exceeds the size of a part (PS0511).</exception>
    public void AddHandoutMaster(HandoutMasterSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(source.Placeholders, nameof(source));
        foreach (MasterPagePlaceholder placeholder in source.Placeholders)
        {
            ArgumentNullException.ThrowIfNull(placeholder, nameof(source));
        }

        if (_handout is not null)
        {
            throw new InvalidOperationException("A presentation has at most one handout master.");
        }

        _scope.Cancellation.ThrowIfCancellationRequested();
        string pageLayout = _masters.PageLayoutFor(source.PageSize.Width, source.PageSize.Height);
        string? drawingPage = DrawingPageStyleName(source.Background, backgroundVisible: true, showMasterShapes: true, _theme);
        using var buffer = new MemoryStream();
        OdfXmlPartWriter.Write(buffer, OdfRootKind.Styles, _profile.Version, OdfProfileXmlWriter.DropForbiddenCharacters(xml => WriteHandout(xml, source, pageLayout, drawingPage)), _scope);
        byte[] bytes = buffer.ToArray();
        long limit = _scope.Limits.MaxXmlPartBytes;
        if (bytes.Length > limit)
        {
            _scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxXmlPartBytes, limit, bytes.Length, new DiagnosticLocation(PartName: StylesPart));
        }

        _handout = bytes;
    }

    /// <summary>Writes <c>style:handout-master</c> as a child of <c>office:master-styles</c> of <c>styles.xml</c>, after the master pages; nothing is written when none was added.</summary>
    /// <param name="writer">The writer of the part.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteHandoutMaster(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (_handout is { } fragment)
        {
            MasterPageWriter.ReplayChildren(fragment, writer, _scope, StylesPart);
        }
    }

    private void WriteNotesPage(XmlWriter xml, PageShapeContext context, NotesSlideSource source)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Presentation, "notes");
        if (context.Master.NotesPageLayoutName is { } layout)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Style, "page-layout-name", layout);
        }

        string? style = DrawingPageStyleName(source.Background, source.BackgroundVisible, source.ShowMasterShapes, source.Theme ?? _theme, context.AutomaticStyles);
        if (style is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "style-name", style);
        }

        foreach (PageElement element in source.Elements)
        {
            switch (element)
            {
                case NotesPlaceholder placeholder:
                    WritePlaceholder(xml, placeholder, context);
                    break;
                case PageShapes shapes:
                    shapes.Write(xml, context);
                    break;
                default:
                    break;
            }
        }

        xml.WriteEndElement();
    }

    private static void WritePlaceholder(XmlWriter xml, NotesPlaceholder placeholder, PageShapeContext context)
    {
        string presentationClass = MasterPageWriter.ClassOf(placeholder.Type, onNotesPage: true);
        string style = context.Master.TextStyles.NameOf(MasterPageWriter.StyleRoleOf(presentationClass));
        if (presentationClass == "page")
        {
            MasterPageWriter.Start(xml, OdfNamespace.Draw, "page-thumbnail");
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "style-name", style);
            MasterPageWriter.WriteBounds(xml, placeholder.Bounds);
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "class", presentationClass);
            MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "page-number", context.Index.ToString(CultureInfo.InvariantCulture));
            xml.WriteEndElement();
            return;
        }

        if (placeholder.DirectProperties is { Count: > 0 } direct)
        {
            style = context.AutomaticStyles.GetName(AutomaticStyleFamily.Presentation, new AutomaticStyleSpec(style, direct))!;
        }

        bool empty = placeholder.Content is null && string.IsNullOrEmpty(placeholder.Text);
        MasterPageWriter.Start(xml, OdfNamespace.Draw, "frame");
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "style-name", style);
        MasterPageWriter.WriteBounds(xml, placeholder.Bounds);
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "class", presentationClass);
        if (empty)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "placeholder", OdfBoolean.Format(true));
        }

        if (placeholder.HasDeclaredBounds)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "user-transformed", OdfBoolean.Format(true));
        }

        if (placeholder.Content is { } content)
        {
            content(xml, context);
        }
        else
        {
            MasterPageWriter.Start(xml, OdfNamespace.Draw, "text-box");
            if (!empty)
            {
                MasterPageWriter.WritePrompt(xml, Lines(placeholder.Text!), inList: false);
            }

            xml.WriteEndElement();
        }

        xml.WriteEndElement();
    }

    private void WriteHandout(XmlWriter xml, HandoutMasterSource source, string pageLayout, string? drawingPage)
    {
        MasterPageWriter.Start(xml, OdfNamespace.Style, "handout-master");
        MasterPageWriter.Attribute(xml, OdfNamespace.Style, "page-layout-name", pageLayout);
        if (drawingPage is not null)
        {
            MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "style-name", drawingPage);
        }

        source.Shapes?.Invoke(xml, _styles);
        foreach (MasterPagePlaceholder placeholder in source.Placeholders)
        {
            WriteHandoutFrame(xml, placeholder);
        }

        xml.WriteEndElement();
    }

    private void WriteHandoutFrame(XmlWriter xml, MasterPagePlaceholder placeholder)
    {
        string? field = placeholder.Type switch
        {
            PlaceholderType.DateTime => "date-time",
            PlaceholderType.SlideNumber => "page-number",
            PlaceholderType.Footer => "footer",
            PlaceholderType.Header => "header",
            _ => null,
        };
        if (placeholder.Type == PlaceholderType.SlideImage)
        {
            MasterPageWriter.Start(xml, OdfNamespace.Draw, "page-thumbnail");
            MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "layer", MasterPageWriter.BackgroundObjectsLayer);
            MasterPageWriter.WriteBounds(xml, placeholder.Bounds);
            MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "class", "handout");
            xml.WriteEndElement();
            return;
        }

        if (field is null)
        {
            _profile.Omit(OdfTargetProfile.OmissionCode, "handout.placeholder." + placeholder.Type);
            return;
        }

        MasterPageWriter.Start(xml, OdfNamespace.Draw, "frame");
        MasterPageWriter.Attribute(xml, OdfNamespace.Draw, "layer", MasterPageWriter.BackgroundObjectsLayer);
        MasterPageWriter.WriteBounds(xml, placeholder.Bounds);
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "class", field);
        MasterPageWriter.Attribute(xml, OdfNamespace.Presentation, "user-transformed", OdfBoolean.Format(true));
        MasterPageWriter.Start(xml, OdfNamespace.Draw, "text-box");
        MasterPageWriter.WriteFieldParagraph(xml, field == "page-number" ? OdfNamespace.Text : OdfNamespace.Presentation, field, field == "page-number" ? "<number>" : null);
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    // The solid background of a page as a drawing-page style, plus the flags that differ from the defaults; null when the page declares none of them.
    private string? DrawingPageStyleName(ColorSpec? background, bool backgroundVisible, bool showMasterShapes, OdfThemeResolver theme, AutomaticStyleTable? table = null)
    {
        var properties = new List<AutomaticStyleProperty>();
        if (background is { } color)
        {
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill", "solid"));
            properties.Add(new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Draw, "fill-color", OdfColor.Format(theme.ResolveColor(color)), OdfValueKind.Color));
        }
        else if (!backgroundVisible)
        {
            properties.Add(Flag("background-visible", false));
        }

        if (!showMasterShapes)
        {
            properties.Add(Flag("background-objects-visible", false));
        }

        return properties.Count == 0 ? null : (table ?? _styles).GetName(AutomaticStyleFamily.DrawingPage, new AutomaticStyleSpec(properties: properties));
    }

    private static AutomaticStyleProperty Flag(string localName, bool value)
    {
        return new AutomaticStyleProperty(OdfPropertyGroup.DrawingPage, OdfNamespace.Presentation, localName, OdfBoolean.Format(value), OdfValueKind.Boolean);
    }

    private static string Lines(string text)
    {
        return text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}
