// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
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
/// <b>Style.</b> The built-in style of an auto shape and of a line is a <see cref="ShapeStyleReference"/> of each new shape; that of a theme default is read from the default. A text box
/// without a default has none.
/// </para>
/// </remarks>
internal static class ShapeDefaults
{
    // Colors are immutable, so all shapes share those of the default style.
    private static readonly ColorSpec s_accent = ColorSpec.FromScheme(SchemeColor.Accent1);
    private static readonly ColorSpec s_shadedAccent = s_accent.AddTransform(ColorTransform.Shade(Ratio.FromPercent(15)));
    private static readonly ColorSpec s_light = ColorSpec.FromScheme(SchemeColor.Light1);

    /// <summary>Gives a detached auto shape that is not a text box its default formatting and an empty, centred text body.</summary>
    /// <param name="shape">The new shape.</param>
    /// <param name="theme">The theme of the page that the shape is made for, or <see langword="null"/>.</param>
    internal static void ApplyToAutoShape(AutoShape shape, Theme? theme)
    {
        TextBody? body = Apply(shape, shape.Format, theme?.ObjectDefaults.Shape?.ToPayload("spDef"), CreateAutoShapeStyle, null, CreateAutoShapeBody);
        ((ITextBodyOwner)shape).SetTextBody(body);
    }

    /// <summary>Gives a detached text box its default formatting and an empty text body that wraps at the width and fits the height to the text.</summary>
    /// <param name="shape">The new shape.</param>
    /// <param name="theme">The theme of the page that the shape is made for, or <see langword="null"/>.</param>
    internal static void ApplyToTextBox(AutoShape shape, Theme? theme)
    {
        TextBody? body = Apply(shape, shape.Format, theme?.ObjectDefaults.Text?.ToPayload("txDef"), static () => null, Fill.None, CreateTextBoxBody);
        ((ITextBodyOwner)shape).SetTextBody(body);
    }

    /// <summary>Gives a detached line its default formatting.</summary>
    /// <param name="line">The new line.</param>
    /// <param name="theme">The theme of the page that the line is made for, or <see langword="null"/>.</param>
    internal static void ApplyToLine(Connector line, Theme? theme)
    {
        _ = Apply(line, line.Format, theme?.ObjectDefaults.Line?.ToPayload("lnDef"), CreateLineStyle, null, static () => null);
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
            SlideMaster master => master.ThemeOrNull,
            SlideLayout layout => layout.Master?.ThemeOrNull,
            NotesMaster notes => notes.ThemeOrNull,
            HandoutMaster handout => handout.ThemeOrNull,
            NotesSlide notes => notes.HomePresentation.NotesMaster?.ThemeOrNull,
            Slide { Layout: { } layout } => layout.Master?.ThemeOrNull,
            Slide { HomePresentation.Masters: { Count: 1 } masters } => masters[0].ThemeOrNull,
            _ => null,
        };
    }

    private static TextBody? Apply(
        Shape shape,
        ShapeFormat format,
        PreservedPayload? themeDefault,
        Func<ShapeStyleReference?> createStyle,
        Fill? builtInFill,
        Func<TextBody?> createBody)
    {
        TextBody? body = createBody();
        if (themeDefault is null || !ObjectDefaultReader.TryRead(themeDefault, format, body, out ShapeStyleReference? style))
        {
            // A default that cannot be read is no default; the read may have changed the body before it failed.
            body = themeDefault is null ? body : createBody();
            style = createStyle();
            format.Fill = builtInFill;
        }

        if (style is not null)
        {
            switch (shape)
            {
                case AutoShape auto:
                    auto.Style = style;
                    break;
                case Connector line:
                    line.Style = style;
                    break;
                default:
                    break;
            }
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

    private static ShapeStyleReference CreateAutoShapeStyle()
    {
        return new ShapeStyleReference
        {
            Line = new StyleMatrixReference(2, s_shadedAccent),
            Fill = new StyleMatrixReference(1, s_accent),
            Effect = new StyleMatrixReference(0, s_accent),
            Font = new FontReference(ThemeFontCollectionIndex.Minor, s_light),
        };
    }

    private static ShapeStyleReference CreateLineStyle()
    {
        var accent = ColorSpec.FromScheme(SchemeColor.Accent1);
        return new ShapeStyleReference
        {
            Line = new StyleMatrixReference(1, accent),
            Fill = new StyleMatrixReference(0, accent),
            Effect = new StyleMatrixReference(0, accent),
            Font = new FontReference(ThemeFontCollectionIndex.Minor, ColorSpec.FromScheme(SchemeColor.Text1)),
        };
    }
}
