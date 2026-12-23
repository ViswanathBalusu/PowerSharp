// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>Moves the formatting that the binary format stores between the places where the model declares it.</summary>
internal static class TextPropertySets
{
    /// <summary>Declares the values of a property set on another one.</summary>
    /// <param name="source">The values; those that are not declared change nothing.</param>
    /// <param name="target">The property set that is changed.</param>
    internal static void Overlay(ParagraphProperties source, ParagraphProperties target)
    {
        target.MarginLeft = source.MarginLeft ?? target.MarginLeft;
        target.Indent = source.Indent ?? target.Indent;
        target.Alignment = source.Alignment ?? target.Alignment;
        target.DefaultTabSize = source.DefaultTabSize ?? target.DefaultTabSize;
        target.RightToLeft = source.RightToLeft ?? target.RightToLeft;
        target.EastAsianLineBreak = source.EastAsianLineBreak ?? target.EastAsianLineBreak;
        target.LatinLineBreak = source.LatinLineBreak ?? target.LatinLineBreak;
        target.HangingPunctuation = source.HangingPunctuation ?? target.HangingPunctuation;
        target.FontAlignment = source.FontAlignment ?? target.FontAlignment;
        target.LineSpacing = source.LineSpacing ?? target.LineSpacing;
        target.SpaceBefore = source.SpaceBefore ?? target.SpaceBefore;
        target.SpaceAfter = source.SpaceAfter ?? target.SpaceAfter;
        target.BulletColor = source.BulletColor ?? target.BulletColor;
        target.BulletSize = source.BulletSize ?? target.BulletSize;
        target.BulletFont = source.BulletFont ?? target.BulletFont;
        target.Bullet = source.Bullet ?? target.Bullet;
        if (source.TabStops is { } tabs)
        {
            target.SetTabStops(tabs);
        }
    }

    /// <summary>Declares the formatting of characters on another property set; the language and the links stay with the run.</summary>
    /// <param name="source">The values; those that are not declared change nothing.</param>
    /// <param name="target">The property set that is changed.</param>
    internal static void Overlay(RunProperties source, RunProperties target)
    {
        target.Size = source.Size ?? target.Size;
        target.Bold = source.Bold ?? target.Bold;
        target.Italic = source.Italic ?? target.Italic;
        target.Underline = source.Underline ?? target.Underline;
        target.Baseline = source.Baseline ?? target.Baseline;
        target.Kumimoji = source.Kumimoji ?? target.Kumimoji;
        target.Latin = source.Latin ?? target.Latin;
        target.EastAsian = source.EastAsian ?? target.EastAsian;
        target.ComplexScript = source.ComplexScript ?? target.ComplexScript;
        target.Symbol = source.Symbol ?? target.Symbol;
        target.Fill = source.Fill ?? target.Fill;
        target.Effects = source.Effects ?? target.Effects;
    }

    /// <summary>Removes the values that another property set declares in the same way.</summary>
    /// <param name="target">The property set that is changed.</param>
    /// <param name="other">The other one.</param>
    internal static void Subtract(ParagraphProperties target, ParagraphProperties other)
    {
        target.MarginLeft = Without(target.MarginLeft, other.MarginLeft);
        target.Indent = Without(target.Indent, other.Indent);
        target.Alignment = Without(target.Alignment, other.Alignment);
        target.DefaultTabSize = Without(target.DefaultTabSize, other.DefaultTabSize);
        target.RightToLeft = Without(target.RightToLeft, other.RightToLeft);
        target.EastAsianLineBreak = Without(target.EastAsianLineBreak, other.EastAsianLineBreak);
        target.LatinLineBreak = Without(target.LatinLineBreak, other.LatinLineBreak);
        target.HangingPunctuation = Without(target.HangingPunctuation, other.HangingPunctuation);
        target.FontAlignment = Without(target.FontAlignment, other.FontAlignment);
        target.LineSpacing = Without(target.LineSpacing, other.LineSpacing);
        target.SpaceBefore = Without(target.SpaceBefore, other.SpaceBefore);
        target.SpaceAfter = Without(target.SpaceAfter, other.SpaceAfter);
        target.BulletColor = Without(target.BulletColor, other.BulletColor);
        target.BulletSize = Without(target.BulletSize, other.BulletSize);
        target.BulletFont = Without(target.BulletFont, other.BulletFont);
        target.Bullet = Without(target.Bullet, other.Bullet);
        if (target.TabStops is { } tabs && other.TabStops is { } same && tabs.SequenceEqual(same))
        {
            target.SetTabStops(null);
        }
    }

    /// <summary>Removes the values that another property set declares in the same way; the language and the links are left.</summary>
    /// <param name="target">The property set that is changed.</param>
    /// <param name="other">The other one.</param>
    internal static void Subtract(RunProperties target, RunProperties other)
    {
        target.Size = Without(target.Size, other.Size);
        target.Bold = Without(target.Bold, other.Bold);
        target.Italic = Without(target.Italic, other.Italic);
        target.Underline = Without(target.Underline, other.Underline);
        target.Baseline = Without(target.Baseline, other.Baseline);
        target.Kumimoji = Without(target.Kumimoji, other.Kumimoji);
        target.Latin = Without(target.Latin, other.Latin);
        target.EastAsian = Without(target.EastAsian, other.EastAsian);
        target.ComplexScript = Without(target.ComplexScript, other.ComplexScript);
        target.Symbol = Without(target.Symbol, other.Symbol);
        target.Fill = Without(target.Fill, other.Fill);
        target.Effects = Without(target.Effects, other.Effects);
    }

    /// <summary>
    /// Moves the formatting of the first paragraph to the list style of the shape, as PowerPoint does for the date, footer, slide number and header
    /// placeholders of a master: only the list style is inherited by the layouts and slides, while in the binary format the text itself is.
    /// </summary>
    /// <param name="body">The text of the placeholder.</param>
    internal static void PromoteFirstParagraph(TextBody body)
    {
        if (body.Paragraphs.Count == 0)
        {
            return;
        }

        Paragraph paragraph = body.Paragraphs[0];
        RunProperties run = paragraph.Items.Count > 0 && PropertiesOf(paragraph.Items[0]) is { } first ? first : paragraph.EndProperties;
        ParagraphProperties level = body.ListStyle.GetOrCreateLevel(paragraph.Level);
        Overlay(paragraph.Properties, level);
        Overlay(run, level.DefaultRunProperties);
        Subtract(paragraph.Properties, level);
        foreach (InlineItem item in paragraph.Items)
        {
            if (PropertiesOf(item) is { } properties)
            {
                Subtract(properties, level.DefaultRunProperties);
            }
        }

        Subtract(paragraph.EndProperties, level.DefaultRunProperties);
    }

    private static RunProperties? PropertiesOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.Properties,
            TextField field => field.Properties,
            LineBreak lineBreak => lineBreak.Properties,
            _ => null,
        };
    }

    private static T? Without<T>(T? value, T? other)
        where T : struct
    {
        return EqualityComparer<T?>.Default.Equals(value, other) ? null : value;
    }

    private static T? Without<T>(T? value, T? other)
        where T : class
    {
        return Equals(value, other) ? null : value;
    }
}

/// <summary>
/// What a shape outside the title and content placeholders must declare to look as in the binary format. There its text follows the style that the master has
/// for the type of the text; in the model it follows the default text style of the presentation only (spec 11 section 6.1.6), so the difference between the
/// two styles is declared on the shape. PowerPoint 16.0 build 20625 does the same when it converts a file (measured).
/// </summary>
internal sealed class FreeTextStyles
{
    private readonly Dictionary<ListStyle, ListStyle?> _differences = new(ReferenceEqualityComparer.Instance);
    private readonly ListStyle _defaults;

    /// <summary>Initializes the styles.</summary>
    /// <param name="defaults">The default text style of the presentation, complete.</param>
    internal FreeTextStyles(ListStyle defaults)
    {
        _defaults = defaults;
    }

    /// <summary>Declares the difference on a list style that is still empty.</summary>
    /// <param name="style">The style of the master for the text.</param>
    /// <param name="target">The list style of the shape.</param>
    internal void Apply(ListStyle style, ListStyle target)
    {
        if (!_differences.TryGetValue(style, out ListStyle? difference))
        {
            difference = Subtract(style);
            _differences.Add(style, difference);
        }

        if (difference is not null)
        {
            target.CopyFrom(difference, null);
        }
    }

    private ListStyle? Subtract(ListStyle style)
    {
        var difference = new ListStyle();
        bool any = false;
        for (int i = 0; i < StyleTextPropReader.LevelCount; i++)
        {
            if (style.GetLevel(i) is not { } level)
            {
                continue;
            }

            var own = new ParagraphProperties();
            TextPropertySets.Overlay(level, own);
            TextPropertySets.Overlay(level.DefaultRunProperties, own.DefaultRunProperties);
            if (_defaults.GetLevel(i) is { } known)
            {
                TextPropertySets.Subtract(own, known);
                TextPropertySets.Subtract(own.DefaultRunProperties, known.DefaultRunProperties);
            }

            if (!IsEmpty(own))
            {
                ParagraphProperties target = difference.GetOrCreateLevel(i);
                TextPropertySets.Overlay(own, target);
                TextPropertySets.Overlay(own.DefaultRunProperties, target.DefaultRunProperties);
                any = true;
            }
        }

        return any ? difference : null;
    }

    private static bool IsEmpty(ParagraphProperties value)
    {
        return value is
        {
            MarginLeft: null,
            Indent: null,
            Alignment: null,
            DefaultTabSize: null,
            RightToLeft: null,
            EastAsianLineBreak: null,
            LatinLineBreak: null,
            HangingPunctuation: null,
            FontAlignment: null,
            LineSpacing: null,
            SpaceBefore: null,
            SpaceAfter: null,
            BulletColor: null,
            BulletSize: null,
            BulletFont: null,
            Bullet: null,
            TabStops: null,
        }
        && value.DefaultRunProperties is
        {
            Size: null,
            Bold: null,
            Italic: null,
            Underline: null,
            Baseline: null,
            Kumimoji: null,
            Latin: null,
            EastAsian: null,
            ComplexScript: null,
            Symbol: null,
            Fill: null,
            Effects: null,
        };
    }
}
