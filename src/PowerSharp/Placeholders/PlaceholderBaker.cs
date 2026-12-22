// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>Copies what a placeholder inherits into declared values, so that it looks the same without its counterparts (spec 07 section 6.3, FR-DOM-028).</summary>
internal static class PlaceholderBaker
{
    /// <summary>Declares the transform, geometry, style, fill, line, effects, 3-D settings, body properties and list styles that the shape takes from its placeholder chain.</summary>
    /// <param name="shape">A placeholder; other shapes inherit nothing and stay as they are.</param>
    /// <param name="includeMasterText">Whether the text style of the master is declared too, for a shape that goes to another master.</param>
    /// <remarks>
    /// Values are taken as they are declared on the layout and the master, not as they resolve, so that scheme colors and theme fonts go on following the theme. A value that
    /// nothing declares stays undeclared: it has the same default everywhere.
    /// </remarks>
    internal static void Bake(Shape shape, bool includeMasterText = false)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Placeholder is null)
        {
            return;
        }

        // Read before the first change: a change of the shape makes the scope of its text be computed again.
        IReadOnlyList<Shape> links = PlaceholderChain.GetLinks(shape).Links;
        TextBody? body = (shape as ITextBodyOwner)?.TextBody;
        TextScope? text = body is null ? null : TextScope.Of(body);
        ShapeFrame frame = EffectiveFrameResolver.Default.GetFrame(shape);
        bool inheritsFrame = links.Any(static link => link.DeclaredTransform is not null);

        using var batch = ChangeBatch.Begin(shape);
        if (inheritsFrame && shape is not GroupShape)
        {
            shape.DeclaredTransform = new DeclaredTransform(
                new Point2D(frame.X, frame.Y),
                new Size2D(frame.Width, frame.Height),
                frame.Rotation == Angle.Zero ? shape.DeclaredTransform?.Rotation : frame.Rotation,
                frame.FlipHorizontal ? true : shape.DeclaredTransform?.FlipHorizontal,
                frame.FlipVertical ? true : shape.DeclaredTransform?.FlipVertical);
        }

        if (shape is AutoShape or PictureFrame or Connector)
        {
            shape.DeclaredGeometry ??= links.Select(static link => link.DeclaredGeometry).FirstOrDefault(static geometry => geometry is not null);
            BakeStyle(shape, links);
            BakeFormat(shape, links);
        }

        if (body is not null && text is not null)
        {
            BakeBodyProperties(body.Properties, text.LayoutBody);
            BakeBodyProperties(body.Properties, text.MasterBody);
            BakeListStyle(body, text, includeMasterText);
        }
    }

    private static void BakeStyle(Shape shape, IReadOnlyList<Shape> links)
    {
        if (ShapeStyleReference.Of(shape) is not null || links.Select(ShapeStyleReference.Of).FirstOrDefault(static style => style is not null) is not { } inherited)
        {
            return;
        }

        switch (shape)
        {
            case AutoShape auto:
                auto.Style = inherited.Copy();
                break;
            case PictureFrame picture:
                picture.Style = inherited.Copy();
                break;
            case Connector connector:
                connector.Style = inherited.Copy();
                break;
            default:
                break;
        }
    }

    private static void BakeFormat(Shape shape, IReadOnlyList<Shape> links)
    {
        foreach (Shape link in links)
        {
            if (FormatQuery.FormatOf(link) is not ShapeFormat { IsEmpty: false } inherited || FormatOf(shape) is not { } own)
            {
                continue;
            }

            bool empty = own.IsEmpty;
            own.Fill ??= inherited.Fill;
            own.Line = Over(own.Line, inherited.Line);
            own.Effects ??= inherited.Effects;
            own.Scene3D ??= inherited.Scene3D;
            own.Shape3D ??= inherited.Shape3D;
            if (empty)
            {
                // The details belong to the values, which all come from here.
                own.SetReadDetails(inherited.ReadDetails);
            }
        }
    }

    private static ShapeFormat? FormatOf(Shape shape)
    {
        return shape switch
        {
            AutoShape auto => auto.Format,
            PictureFrame picture => picture.Format,
            Connector connector => connector.Format,
            _ => null,
        };
    }

    private static LineProperties? Over(LineProperties? own, LineProperties? inherited)
    {
        return own is null || inherited is null
            ? own ?? inherited
            : own with
            {
                Width = own.Width ?? inherited.Width,
                Cap = own.Cap ?? inherited.Cap,
                Compound = own.Compound ?? inherited.Compound,
                Alignment = own.Alignment ?? inherited.Alignment,
                Fill = own.Fill ?? inherited.Fill,
                Dash = own.Dash ?? inherited.Dash,
                Join = own.Join ?? inherited.Join,
                Head = own.Head ?? inherited.Head,
                Tail = own.Tail ?? inherited.Tail,
                Sketch = own.Sketch ?? inherited.Sketch,
            };
    }

    private static void BakeBodyProperties(TextBodyProperties own, TextBodyProperties? inherited)
    {
        if (inherited is null)
        {
            return;
        }

        own.Rotation ??= inherited.Rotation;
        own.SpaceFirstLastParagraph ??= inherited.SpaceFirstLastParagraph;
        if (own.VerticalOverflow is null && inherited.VerticalOverflow is { } verticalOverflow)
        {
            SetToken(verticalOverflow == TextVerticalOverflow.Unknown, inherited.VerticalOverflowRawToken, own.SetVerticalOverflowToken, () => own.VerticalOverflow = verticalOverflow);
        }

        if (own.HorizontalOverflow is null && inherited.HorizontalOverflow is { } horizontalOverflow)
        {
            SetToken(horizontalOverflow == TextHorizontalOverflow.Unknown, inherited.HorizontalOverflowRawToken, own.SetHorizontalOverflowToken, () => own.HorizontalOverflow = horizontalOverflow);
        }

        if (own.VerticalType is null && inherited.VerticalType is { } vertical)
        {
            SetToken(vertical == VerticalTextKind.Unknown, inherited.VerticalTypeRawToken, own.SetVerticalTypeToken, () => own.VerticalType = vertical);
        }

        if (own.Wrap is null && inherited.Wrap is { } wrap)
        {
            SetToken(wrap == TextWrapping.Unknown, inherited.WrapRawToken, own.SetWrapToken, () => own.Wrap = wrap);
        }

        if (own.Anchor is null && inherited.Anchor is { } anchor)
        {
            SetToken(anchor == TextAnchor.Unknown, inherited.AnchorRawToken, own.SetAnchorToken, () => own.Anchor = anchor);
        }

        // Through the path of the reader: a file may hold a negative inset.
        own.LoadInsets(own.InsetLeft ?? inherited.InsetLeft, own.InsetTop ?? inherited.InsetTop, own.InsetRight ?? inherited.InsetRight, own.InsetBottom ?? inherited.InsetBottom);
        own.ColumnCount ??= inherited.ColumnCount;
        own.ColumnSpacing ??= inherited.ColumnSpacing;
        own.RightToLeftColumns ??= inherited.RightToLeftColumns;
        own.FromWordArt ??= inherited.FromWordArt;
        own.AnchorCenter ??= inherited.AnchorCenter;
        own.ForceAntialias ??= inherited.ForceAntialias;
        own.Upright ??= inherited.Upright;
        own.CompatibleLineSpacing ??= inherited.CompatibleLineSpacing;
        own.Warp ??= inherited.Warp;
        own.Autofit ??= inherited.Autofit;
    }

    private static void SetToken(bool unknown, string? token, Action<string> setToken, Action setValue)
    {
        if (unknown && token is not null)
        {
            setToken(token);
        }
        else if (!unknown)
        {
            setValue();
        }
    }

    // The levels in the order of the text chain (spec 11 section 6.1): layout, master, style of the shape, text style of the master.
    private static void BakeListStyle(TextBody body, TextScope text, bool includeMasterText)
    {
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            ParagraphProperties? master = includeMasterText ? text.MasterTextStyle?.GetLevel(level) : null;
            BakeLevel(body, level, text.LayoutStyle?.GetLevel(level));
            BakeLevel(body, level, text.MasterStyle?.GetLevel(level));
            if (master is null)
            {
                continue;
            }

            if (text.ShapeStyle is { } style)
            {
                RunProperties run = body.ListStyle.GetOrCreateLevel(level).DefaultRunProperties;
                run.Latin ??= style.Latin;
                run.EastAsian ??= style.EastAsian;
                run.ComplexScript ??= style.ComplexScript;
                run.Fill ??= style.Fill;
            }

            BakeLevel(body, level, master);
        }
    }

    private static void BakeLevel(TextBody body, int level, ParagraphProperties? inherited)
    {
        if (inherited is null)
        {
            return;
        }

        ParagraphProperties own = body.ListStyle.GetOrCreateLevel(level);
        own.MarginLeft ??= inherited.MarginLeft;
        own.MarginRight ??= inherited.MarginRight;
        own.Indent ??= inherited.Indent;
        if (own.Alignment is null && inherited.Alignment is { } alignment)
        {
            SetToken(alignment == TextAlignment.Unknown, inherited.AlignmentRawToken, own.SetAlignmentToken, () => own.Alignment = alignment);
        }

        own.LoadDefaultTabSize(own.DefaultTabSize ?? inherited.DefaultTabSize);
        own.RightToLeft ??= inherited.RightToLeft;
        own.EastAsianLineBreak ??= inherited.EastAsianLineBreak;
        own.LatinLineBreak ??= inherited.LatinLineBreak;
        own.HangingPunctuation ??= inherited.HangingPunctuation;
        if (own.FontAlignment is null && inherited.FontAlignment is { } fontAlignment)
        {
            SetToken(fontAlignment == FontAlignment.Unknown, inherited.FontAlignmentRawToken, own.SetFontAlignmentToken, () => own.FontAlignment = fontAlignment);
        }

        own.LineSpacing ??= inherited.LineSpacing;
        own.SpaceBefore ??= inherited.SpaceBefore;
        own.SpaceAfter ??= inherited.SpaceAfter;
        own.BulletColor ??= inherited.BulletColor;
        own.BulletSize ??= inherited.BulletSize;
        own.BulletFont ??= inherited.BulletFont;
        own.Bullet ??= inherited.Bullet;
        if (own.TabStops is null && inherited.TabStops is { } tabStops)
        {
            own.LoadTabStops(tabStops);
        }

        if (inherited.DefaultRunPropertiesOrNull is { } run)
        {
            BakeRun(own.DefaultRunProperties, run);
        }
    }

    private static void BakeRun(RunProperties own, RunProperties inherited)
    {
        own.Size ??= inherited.Size;
        own.Bold ??= inherited.Bold;
        own.Italic ??= inherited.Italic;
        if (own.Underline is null && inherited.Underline is { } underline)
        {
            SetToken(underline == TextUnderline.Unknown, inherited.UnderlineRawToken, own.SetUnknownUnderline, () => own.Underline = underline);
        }

        if (own.Strike is null && inherited.Strike is { } strike)
        {
            SetToken(strike == TextStrike.Unknown, inherited.StrikeRawToken, own.SetUnknownStrike, () => own.Strike = strike);
        }

        if (own.Caps is null && inherited.Caps is { } caps)
        {
            SetToken(caps == TextCaps.Unknown, inherited.CapsRawToken, own.SetUnknownCaps, () => own.Caps = caps);
        }

        own.Spacing ??= inherited.Spacing;
        own.KerningMinSize ??= inherited.KerningMinSize;
        own.SetBaselineFromFile(own.Baseline ?? inherited.Baseline);
        own.SetLanguageFromFile(own.Language ?? inherited.Language);
        own.SetAlternateLanguageFromFile(own.AlternateLanguage ?? inherited.AlternateLanguage);
        own.Kumimoji ??= inherited.Kumimoji;
        own.NormalizeHeight ??= inherited.NormalizeHeight;
        own.NoProof ??= inherited.NoProof;
        own.Latin ??= inherited.Latin;
        own.EastAsian ??= inherited.EastAsian;
        own.ComplexScript ??= inherited.ComplexScript;
        own.Symbol ??= inherited.Symbol;
        own.Highlight ??= inherited.Highlight;
        own.RightToLeft ??= inherited.RightToLeft;
        own.Fill ??= inherited.Fill;
        own.Outline ??= inherited.Outline;
        own.Effects ??= inherited.Effects;
        own.UnderlineLine ??= inherited.UnderlineLine;
        own.UnderlineFill ??= inherited.UnderlineFill;
    }
}
