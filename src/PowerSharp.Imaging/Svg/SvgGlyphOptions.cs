// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Svg;

/// <summary>How a glyph of an <c>SVG</c> font table is interpreted (FR-LYT-336).</summary>
public sealed record SvgGlyphOptions
{
    private const int MaxReferences = 16;

    private readonly ImageLimits _limits = ImageLimits.Default;

    /// <summary>Gets the font units per em, which are the width and the height of the viewport of the document. The default is 1000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not greater than 0.</exception>
    public int UnitsPerEm
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = 1000;

    /// <summary>Gets the color of the text, which <c>currentColor</c> and <c>context-fill</c> stand for. The default is black.</summary>
    public ColorF TextColor { get; init; } = new(0f, 0f, 0f, 1f);

    /// <summary>Gets the colors that <c>var(--color0)</c>, <c>var(--color1)</c> and so on stand for. The default is none.</summary>
    public ReadOnlyMemory<ColorF> Palette { get; init; }

    /// <summary>Gets the limits. The default is <see cref="ImageLimits.Default"/>.</summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    public ImageLimits Limits
    {
        get => _limits;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _limits = value;
        }
    }

    /// <summary>Gets what receives the diagnostics, or <see langword="null"/>.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }

    // Replaces the values that only glyph documents have by colors of CSS. Text has no stroke, so context-stroke is none.
    internal string Substitute(string value)
    {
        if (value.StartsWith("context-fill", StringComparison.OrdinalIgnoreCase))
        {
            return ToCss(TextColor);
        }

        if (value.StartsWith("context-stroke", StringComparison.OrdinalIgnoreCase))
        {
            return "none";
        }

        int start;
        int references = 0;
        while ((start = value.LastIndexOf("var(", StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            // Each replacement copies the value, so a damaged document may not have many.
            if (++references > MaxReferences)
            {
                return string.Empty;
            }

            // The last one has no other inside.
            int depth = 0;
            int end = start + 3;
            for (; end < value.Length; end++)
            {
                depth += value[end] switch
                {
                    '(' => 1,
                    ')' => -1,
                    _ => 0,
                };
                if (depth == 0)
                {
                    break;
                }
            }

            if (end >= value.Length)
            {
                return string.Empty;
            }

            string arguments = value[(start + 4)..end];
            int comma = arguments.IndexOf(',', StringComparison.Ordinal);
            string name = (comma < 0 ? arguments : arguments[..comma]).Trim();
            string replacement = comma < 0 ? string.Empty : arguments[(comma + 1)..].Trim();
            if (name.StartsWith("--color", StringComparison.Ordinal)
                && int.TryParse(name.AsSpan(7), NumberStyles.None, CultureInfo.InvariantCulture, out int index) && index < Palette.Length)
            {
                replacement = ToCss(Palette.Span[index]);
            }

            value = string.Concat(value.AsSpan(0, start), replacement, value.AsSpan(end + 1));
        }

        return value;
    }

    internal static string ToCss(ColorF color)
    {
        return string.Create(CultureInfo.InvariantCulture, $"rgba({color.R * 100.0:0.#####}%, {color.G * 100.0:0.#####}%, {color.B * 100.0:0.#####}%, {(double)color.A:0.#####})");
    }
}
