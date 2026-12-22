// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Web.Html;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;

namespace PowerSharp.Export.Web.Text;

// How an item of a list shows its bullet (FR-WEB-134): a counter of the list, a string of the style sheet, or a span of its own.
internal sealed record BulletMarkup
{
    // The scheme of an ordered list, or null for an unordered one.
    public AutoNumberScheme? Scheme { get; init; }

    public int Number { get; init; } = 1;

    // The list-style-type value of the item, or "none" when a span or a picture shows the bullet.
    public string? ListStyle { get; init; }

    // The text of the span.
    public string? Label { get; init; }

    public string SpanStyle { get; init; } = string.Empty;

    public Pictures.ImageReference? Picture { get; init; }
}

internal static class BulletMapper
{
    // The colour, size and font that the bullet declares; null or following the text when it has none of its own.
    public static BulletMarkup Map(EffectiveBullet bullet, BulletColor? color, BulletSize? size, BulletTypeface? font, IColorContext colors)
    {
        var style = new StringBuilder();
        if (color is BulletColor.Explicit own)
        {
            RunStyleMapper.Add(style, "color", RunStyleMapper.Css(own.Color, colors));
        }

        if (size is BulletSize.Points points)
        {
            RunStyleMapper.Add(style, "font-size", RunStyleMapper.Number(points.Value.ToPoints()) + "pt");
        }
        else if (size is BulletSize.Percent percent && percent.Value.ToFraction() != 1d)
        {
            RunStyleMapper.Add(style, "font-size", RunStyleMapper.Number(percent.Value.ToFraction() * 100d) + "%");
        }

        if (font is BulletTypeface.Explicit typeface && !typeface.Font.Typeface.StartsWith('+'))
        {
            RunStyleMapper.Add(style, "font-family", RunStyleMapper.FontList(typeface.Font.Typeface));
        }

        bool isStyled = style.Length != 0;
        var markup = new BulletMarkup { SpanStyle = style.ToString() };
        if (bullet.Kind == BulletKind.Picture)
        {
            return markup with { ListStyle = "none", Picture = bullet.Picture };
        }

        if (bullet.Kind == BulletKind.Character)
        {
            string text = bullet.Character ?? bullet.Label ?? "\u2022";
            return isStyled
                ? markup with { ListStyle = "none", Label = text }
                : markup with { ListStyle = HtmlEscaper.CssString(text + " ") };
        }

        AutoNumberScheme scheme = bullet.Scheme ?? AutoNumberScheme.ArabicPeriod;
        markup = markup with { Scheme = scheme, Number = bullet.Number ?? bullet.StartAt };

        // A list of HTML counts with a period after the number, in digits, letters or Roman numerals. Every other scheme is written out.
        bool isNative = scheme is AutoNumberScheme.ArabicPeriod or AutoNumberScheme.AlphaLcPeriod or AutoNumberScheme.AlphaUcPeriod
            or AutoNumberScheme.RomanLcPeriod or AutoNumberScheme.RomanUcPeriod;
        return isNative && !isStyled ? markup : markup with { ListStyle = "none", Label = bullet.Label ?? markup.Number.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." };
    }
}
