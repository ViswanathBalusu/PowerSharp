// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.RichText;

/// <summary>The values at the end of every text chain (spec 11 section 6.1.7, FR-TXT-140).</summary>
internal static class TextDefaults
{
    internal const string Language = "en-US";
    internal static readonly Length Size = Length.FromPoints(18);
    internal static readonly Length TabSize = new(914_400);
    internal static readonly Length HorizontalInset = new(91_440);
    internal static readonly Length VerticalInset = new(45_720);
    internal static readonly TextSpacing LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(100));
    internal static readonly TextSpacing ParagraphSpacing = TextSpacing.FromPoints(Length.Zero);
    internal static readonly TextFont Latin = TextFont.FromTheme(ThemeFontRef.MinorLatin);
    internal static readonly TextFont EastAsian = TextFont.FromTheme(ThemeFontRef.MinorEastAsian);
    internal static readonly TextFont ComplexScript = TextFont.FromTheme(ThemeFontRef.MinorComplexScript);
    internal static readonly Fill Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1));
    internal static readonly UnderlineLine UnderlineLine = new UnderlineLine.FollowText();
    internal static readonly UnderlineFill UnderlineFill = new UnderlineFill.FollowText();
    internal static readonly Bullet Bullet = new Bullet.None();
    internal static readonly BulletColor BulletColor = new BulletColor.FollowText();
    internal static readonly BulletSize BulletSize = new BulletSize.FollowText();
    internal static readonly BulletTypeface BulletFont = new BulletTypeface.FollowText();
    internal static readonly Autofit Autofit = new Autofit.None();
    internal static readonly IReadOnlyList<TabStop> TabStops = new ReadOnlyCollection<TabStop>([]);
}
