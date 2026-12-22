// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.RichText;
using PowerSharp.Themes;

namespace PowerSharp.Shapes;

/// <summary>
/// The formatting of a new auto shape, text box or line (spec 09 section 6.16, FR-SHP-250 to FR-SHP-252, FR-THM-081): the object default of the theme of its page when the theme
/// declares one, else built-in defaults, which are those of PowerPoint 2019 (16.0 build 20625).
/// </summary>
/// <remarks>
/// <para>
/// <b>Theme defaults</b> (<c>a:spDef</c>, <c>a:lnDef</c>, <c>a:txDef</c>) are applied as PowerPoint applies them: the shape properties and the style come from the default alone, so a default
/// without a style gives a shape without one; the body properties and the paragraph properties lie on top of the built-in ones, so an empty <c>a:bodyPr</c> keeps the text in the centre.
/// The transform and the geometry of a default are ignored. <see cref="ObjectDefaultReader"/> reads them.
/// </para>
/// <para>
/// <b>Style.</b> A shape has no typed style reference yet (T08.03), so the style is the <c>p:style</c> element in <see cref="ModelNode.Preserved"/>, where the reader of a file keeps it too; the
/// shape-tree writer puts it behind <c>p:spPr</c>. <see cref="Apply"/> is the one place to change when the typed reference exists.
/// </para>
/// </remarks>
internal static class ShapeDefaults
{
    private const string PresentationMl = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // Payloads are immutable, so every new shape shares them.
    private static readonly PreservedPayload s_autoShapeStyle = CreateStyle(
        "<a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"><a:shade val=\"15000\"/></a:schemeClr></a:lnRef>"
        + "<a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef>"
        + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
        + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef>");

    private static readonly PreservedPayload s_lineStyle = CreateStyle(
        "<a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef>"
        + "<a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef>"
        + "<a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
        + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></a:fontRef>");

    /// <summary>Gives a detached auto shape that is not a text box its default formatting and an empty, centred text body.</summary>
    /// <param name="shape">The new shape.</param>
    /// <param name="theme">The theme of the page that the shape is made for, or <see langword="null"/>.</param>
    internal static void ApplyToAutoShape(AutoShape shape, Theme? theme)
    {
        TextBody? body = Apply(shape, shape.Format, theme?.ObjectDefaults.Shape, s_autoShapeStyle, null, CreateAutoShapeBody);
        ((ITextBodyOwner)shape).SetTextBody(body);
    }

    /// <summary>Gives a detached text box its default formatting and an empty text body that wraps at the width and fits the height to the text.</summary>
    /// <param name="shape">The new shape.</param>
    /// <param name="theme">The theme of the page that the shape is made for, or <see langword="null"/>.</param>
    internal static void ApplyToTextBox(AutoShape shape, Theme? theme)
    {
        TextBody? body = Apply(shape, shape.Format, theme?.ObjectDefaults.Text, null, Fill.None, CreateTextBoxBody);
        ((ITextBodyOwner)shape).SetTextBody(body);
    }

    /// <summary>Gives a detached line its default formatting.</summary>
    /// <param name="line">The new line.</param>
    /// <param name="theme">The theme of the page that the line is made for, or <see langword="null"/>.</param>
    internal static void ApplyToLine(Connector line, Theme? theme)
    {
        _ = Apply(line, line.Format, theme?.ObjectDefaults.Line, s_lineStyle, null, static () => null);
    }

    /// <summary>
    /// Finds the theme whose object defaults apply to new shapes of a page: the theme of its master (FR-THM-081), which is its own for a master, that of the notes master for a notes
    /// slide, and that of the master of its layout for a slide. A slide without a layout uses the only master of the presentation.
    /// </summary>
    /// <param name="page">The page, or <see langword="null"/>.</param>
    /// <returns>The theme, or <see langword="null"/> when the page has no master.</returns>
    internal static Theme? FindTheme(SlideBase? page)
    {
        return page switch
        {
            SlideMaster master => master.Theme,
            SlideLayout layout => layout.Master?.Theme,
            NotesMaster notes => notes.Theme,
            HandoutMaster handout => handout.Theme,
            NotesSlide notes => notes.HomePresentation.NotesMaster?.Theme,
            Slide { Layout: { } layout } => layout.Master?.Theme,
            Slide { HomePresentation.Masters: { Count: 1 } masters } => masters[0].Theme,
            _ => null,
        };
    }

    private static TextBody? Apply(
        Shape shape,
        ShapeFormat format,
        PreservedPayload? themeDefault,
        PreservedPayload? builtInStyle,
        Fill? builtInFill,
        Func<TextBody?> createBody)
    {
        TextBody? body = createBody();
        if (themeDefault is null || !ObjectDefaultReader.TryRead(themeDefault, format, body, out PreservedPayload? style))
        {
            // A default that cannot be read is no default; the read may have changed the body before it failed.
            body = themeDefault is null ? body : createBody();
            style = builtInStyle;
            format.Fill = builtInFill;
        }

        if (style is not null)
        {
            shape.Preserved.Add(style);
        }

        return body;
    }

    private static TextBody CreateAutoShapeBody()
    {
        var body = new TextBody();
        body.Properties.RightToLeftColumns = false;
        body.Properties.Anchor = TextAnchor.Center;
        body.Paragraphs[0].Properties.Alignment = TextAlignment.Center;
        return body;
    }

    private static TextBody CreateTextBoxBody()
    {
        var body = new TextBody();
        body.Properties.Wrap = TextWrapping.Square;
        body.Properties.RightToLeftColumns = false;
        body.Properties.Autofit = new Autofit.Shape();
        return body;
    }

    private static PreservedPayload CreateStyle(string content)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            PresentationMl,
            "style",
            "<p:style>" + content + "</p:style>",
            prefix: "p",
            namespaces: [new PreservedNamespace("p", PresentationMl), new PreservedNamespace("a", DrawingMl)]);
    }
}
