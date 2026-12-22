// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>Resolves the bullet of a paragraph (spec 11 section 6.1.3, FR-TXT-060, FR-TXT-065, FR-TXT-066).</summary>
internal static class BulletResolver
{
    /// <summary>Resolves the bullet of a paragraph.</summary>
    internal static EffectiveBullet Resolve(Paragraph paragraph, TextQuery query)
    {
        RunProperties? first = null;
        bool hasText = false;
        foreach (InlineItem item in paragraph.Items)
        {
            if (item.AgentLength == 0)
            {
                continue;
            }

            hasText = true;
            first = item switch
            {
                Run run => run.Properties,
                TextField field => field.Properties,
                _ => null,
            };
            if (first is not null)
            {
                break;
            }
        }

        return Resolve(query, RunChains.Resolve(query.WithRun(first ?? paragraph.EndProperties)), hasText);
    }

    /// <summary>Resolves a bullet for text with the given formatting.</summary>
    internal static EffectiveBullet Resolve(TextQuery query, EffectiveRunProperties text, bool hasText)
    {
        Bullet bullet = ParagraphChains.Bullet.Resolve(query).Value;
        BulletKind kind = bullet switch
        {
            Bullet.Character => BulletKind.Character,
            Bullet.AutoNumber => BulletKind.AutoNumber,
            Bullet.Picture => BulletKind.Picture,
            _ => BulletKind.None,
        };
        var color = ParagraphChains.BulletColor.Resolve(query).Value as BulletColor.Explicit;
        EffectiveValue<BulletTypeface> typeface = ParagraphChains.BulletFont.Resolve(query);
        var font = typeface.Value as BulletTypeface.Explicit;
        var number = bullet as Bullet.AutoNumber;
        return new EffectiveBullet
        {
            Kind = kind,
            IsVisible = OfficeDeviations.IsBulletVisible(kind, hasText),
            Character = (bullet as Bullet.Character)?.Char,
            Scheme = number?.Scheme,
            StartAt = number?.StartAt ?? TextValueChecks.MinStartAt,
            Picture = (bullet as Bullet.Picture)?.Image,
            Color = color is null ? ColorOf(text.Fill) : color.Color,
            ColorFollowsText = color is null,
            Size = ParagraphChains.BulletSize.Resolve(query).Value is { } size and not BulletSize.FollowText ? size : SizeOf(text.Size),
            Font = font is null ? text.Latin : TextFontResolver.Resolve(font.Font, typeface.Source, query.Scope.Theme),
            FontFollowsText = font is null,
        };
    }

    private static ColorSpec? ColorOf(Fill fill)
    {
        return fill switch
        {
            SolidFill solid => solid.Color,
            GradientFill { Stops: { Count: > 0 } stops } => stops[0].Color,
            PatternFill pattern => pattern.Foreground,
            _ => null,
        };
    }

    // A text size of a damaged file can be outside the range of a bullet size.
    private static BulletSize.Points SizeOf(Length textSize)
    {
        return new BulletSize.Points(Length.FromCentipoints(Math.Clamp(textSize.ToCentipoints(), TextValueChecks.MinBulletSizeCentipoints, TextValueChecks.MaxBulletSizeCentipoints)));
    }
}
