// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp;

/// <summary>Derives a <see cref="BrandKit"/> from a template (spec 40 EN-06, FR-ENH-101).</summary>
public static class BrandKitDeriver
{
    private const int MinGridPoints = 4;

    private static readonly SchemeColor[] s_themeColors =
    [
        SchemeColor.Dark1, SchemeColor.Light1, SchemeColor.Dark2, SchemeColor.Light2,
        SchemeColor.Accent1, SchemeColor.Accent2, SchemeColor.Accent3, SchemeColor.Accent4, SchemeColor.Accent5, SchemeColor.Accent6,
        SchemeColor.Hyperlink, SchemeColor.FollowedHyperlink,
    ];

    /// <summary>Builds a brand kit from the themes, masters and layouts of a template. The template is not changed.</summary>
    /// <param name="template">The template.</param>
    /// <returns>
    /// <para>A kit with:</para>
    /// <list type="bullet">
    /// <item>as allowed fonts, the Latin and East Asian major and minor fonts of the themes of the masters;</item>
    /// <item>as palette, the twelve theme color slots;</item>
    /// <item>as smallest font size, the smallest default size of the first level of the body placeholders of the layouts, or zero without any;</item>
    /// <item>
    /// as grid spacing, the greatest common divisor of the edge positions of the layout placeholders in whole points, at least 4 points,
    /// or zero without placeholders;
    /// </item>
    /// <item>
    /// one logo rule per embedded picture on the masters and layouts that is not a placeholder, with the area and the sizes it has there; a
    /// master picture applies to every layout;
    /// </item>
    /// <item>one title rule per layout name, from the first title placeholder of that layout.</item>
    /// </list>
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="template"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation is disposed.</exception>
    public static BrandKit DeriveBrandKit(this Presentation template)
    {
        ArgumentNullException.ThrowIfNull(template);
        ObjectDisposedException.ThrowIf(template.IsDisposed, template);

        var fonts = new List<string>();
        var seenFonts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var logos = new Logos(template);
        var titles = new List<TitleRule>();
        var titleLayouts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long minSize = 0;
        long grid = 0;
        bool hasPlaceholders = false;

        foreach (SlideMaster master in template.Masters)
        {
            FontScheme scheme = master.Theme.Fonts;
            foreach (string typeface in new[] { scheme.Major.Latin.Typeface, scheme.Major.EastAsian.Typeface, scheme.Minor.Latin.Typeface, scheme.Minor.EastAsian.Typeface })
            {
                if (!string.IsNullOrWhiteSpace(typeface) && seenFonts.Add(typeface))
                {
                    fonts.Add(typeface);
                }
            }

            logos.Add(master.Shapes.Shapes, null);
            foreach (SlideLayout layout in master.Layouts)
            {
                string? name = string.IsNullOrWhiteSpace(layout.Name) ? null : layout.Name;
                if (name is not null)
                {
                    logos.Add(layout.Shapes.Shapes, name);
                }

                foreach (Shape shape in layout.Shapes.Shapes)
                {
                    if (shape.Placeholder is not { } placeholder)
                    {
                        continue;
                    }

                    Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
                    if (!frame.IsEmpty)
                    {
                        hasPlaceholders = true;
                        foreach (long edge in new[] { frame.X.Emu, frame.Y.Emu, frame.X.Emu + frame.Width.Emu, frame.Y.Emu + frame.Height.Emu })
                        {
                            grid = GreatestCommonDivisor(grid, ToPoints(edge));
                        }
                    }

                    TextStyleClass style = PlaceholderChain.GetTextStyleClass(placeholder.Type);
                    if (style == TextStyleClass.Title && name is not null && !frame.IsEmpty && titleLayouts.Add(name))
                    {
                        titles.Add(new TitleRule(name, frame));
                    }
                    else if (style == TextStyleClass.Body && shape is ITextBodyOwner { TextBody: { } body })
                    {
                        long size = body.ListStyle.Materialize(0, shape).DefaultRun.Size.Emu;
                        if (size > 0 && (minSize == 0 || size < minSize))
                        {
                            minSize = size;
                        }
                    }
                }
            }
        }

        var palette = new ColorSpec[s_themeColors.Length];
        for (int i = 0; i < palette.Length; i++)
        {
            palette[i] = ColorSpec.FromScheme(s_themeColors[i]);
        }

        Length spacing = hasPlaceholders && grid > 0 ? Length.FromPoints(Math.Max(grid, MinGridPoints)) : new Length(0);
        return new BrandKit(fonts, palette, new Length(minSize), spacing, logos.ToRules(), titles);
    }

    private static long ToPoints(long emu)
    {
        return (long)Math.Round(emu / (double)Length.FromPoints(1).Emu, MidpointRounding.AwayFromZero);
    }

    private static long GreatestCommonDivisor(long a, long b)
    {
        b = Math.Abs(b);
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return a;
    }

    // The pictures of masters and layouts by image hash, and for each the areas and sizes by layout name, in order of appearance.
    private sealed class Logos(Presentation template)
    {
        private readonly List<string> _hashes = [];
        private readonly Dictionary<string, List<LogoPlacement>> _placements = new(StringComparer.Ordinal);

        internal void Add(IEnumerable<Shape> shapes, string? layoutName)
        {
            foreach (Shape shape in shapes)
            {
                if (shape is GroupShape group)
                {
                    Add(group.Shapes, layoutName);
                }
                else if (shape is PictureFrame { Placeholder: null, Image: { IsDefault: false } reference } picture
                    && picture.Kind == ShapeKind.Picture
                    && reference.TryResolve(template, out PresentationImage? image))
                {
                    Note(
                        Convert.ToHexStringLower(SHA256.HashData(image.ReadAllBytes().Span)),
                        layoutName,
                        picture.GetSlideBounds(),
                        picture.GetSlideBounds(BoundsKind.Frame));
                }
            }
        }

        internal LogoRule[] ToRules()
        {
            var rules = new LogoRule[_hashes.Count];
            for (int i = 0; i < rules.Length; i++)
            {
                rules[i] = new LogoRule(_hashes[i], _placements[_hashes[i]]);
            }

            return rules;
        }

        // A picture that is on a layout (or on the masters) more than once widens the one placement.
        private void Note(string hash, string? layoutName, Rect2D area, Rect2D frame)
        {
            if (!_placements.TryGetValue(hash, out List<LogoPlacement>? places))
            {
                _hashes.Add(hash);
                places = [];
                _placements.Add(hash, places);
            }

            var min = new Size2D(frame.Width, frame.Height);
            Size2D max = min;
            int index = places.FindIndex(place => string.Equals(place.LayoutName, layoutName, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                LogoPlacement old = places[index];
                long x = Math.Min(old.Area.X.Emu, area.X.Emu);
                long y = Math.Min(old.Area.Y.Emu, area.Y.Emu);
                long right = Math.Max(old.Area.X.Emu + old.Area.Width.Emu, area.X.Emu + area.Width.Emu);
                long bottom = Math.Max(old.Area.Y.Emu + old.Area.Height.Emu, area.Y.Emu + area.Height.Emu);
                area = new Rect2D(new Length(x), new Length(y), new Length(right - x), new Length(bottom - y));
                min = new Size2D(
                    new Length(Math.Min(old.MinSize.Width.Emu, min.Width.Emu)),
                    new Length(Math.Min(old.MinSize.Height.Emu, min.Height.Emu)));
                max = new Size2D(
                    new Length(Math.Max(old.MaxSize.Width.Emu, max.Width.Emu)),
                    new Length(Math.Max(old.MaxSize.Height.Emu, max.Height.Emu)));
                places[index] = new LogoPlacement(old.LayoutName, area, min, max);
                return;
            }

            places.Add(new LogoPlacement(layoutName, area, min, max));
        }
    }
}
