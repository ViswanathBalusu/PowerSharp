// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>How much text fits a body (FR-LYT-267).</summary>
/// <param name="Characters">The number of characters (UTF-16 code units).</param>
/// <param name="Lines">The number of lines that they take.</param>
public readonly record struct TextCapacity(int Characters, int Lines);

public static partial class TextLayoutExtensions
{
    extension(TextBody body)
    {
        /// <summary>
        /// Finds the largest font size, in steps of half a point, at which the text of the body fits its area when all of it has that size (FR-LYT-267).
        /// </summary>
        /// <remarks>
        /// Bullets keep their proportion to the text unless their size is in points. Declared autofit values are left out, and the model does not change.
        /// </remarks>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="cancellationToken">Cancels the search.</param>
        /// <returns>The size, or <see cref="Length.Zero"/> when the text does not fit at the smallest size either.</returns>
        /// <exception cref="ArgumentNullException">The body is <see langword="null"/>.</exception>
        /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public Length FindMaxFontSize(FitOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            options ??= FitOptions.Default;
            TextLayoutInput input = FitHelpers.BuildInput(body, cancellationToken);
            input = input with { Box = input.Box with { Autofit = LayoutAutofit.None } };
            bool[] keepBullets = [.. body.Paragraphs.Select(static paragraph => paragraph.GetEffective().Bullet.Size is BulletSize.Points)];
            IFontProvider fonts = SharedFonts.For(body.Presentation, options.Fonts);

            // Sizes in half points; the last one that fits.
            int low = (int)Math.Ceiling(options.MinFontSize.ToPoints() * 2);
            int high = (int)Math.Floor(options.MaxFontSize.ToPoints() * 2);
            int found = FitHelpers.FindLast(low, high, size => TextLayoutEngine.Layout(FitHelpers.WithSize(input, size / 2f, keepBullets), fonts, cancellationToken: cancellationToken).Overflow.Fits);
            return found < low ? Length.Zero : Length.FromPoints(found / 2.0);
        }

        /// <summary>
        /// Estimates how much text like <paramref name="sampleText"/> fits the body (FR-LYT-267): the sample is repeated in the formatting of the first paragraph, at
        /// its effective size with the declared autofit values, until the area is full.
        /// </summary>
        /// <remarks>The text that the body has does not count. At most 65536 characters are tried. The model does not change.</remarks>
        /// <param name="sampleText">The sample, for example a sentence in the language of the text. Line breaks count as spaces.</param>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="cancellationToken">Cancels the estimate.</param>
        /// <returns>The characters and lines, both 0 when not even one character fits.</returns>
        /// <exception cref="ArgumentNullException">The body or <paramref name="sampleText"/> is <see langword="null"/>.</exception>
        /// <exception cref="ArgumentException"><paramref name="sampleText"/> is empty or white space.</exception>
        /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public TextCapacity EstimateCapacity(string sampleText, MeasureOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            ArgumentException.ThrowIfNullOrWhiteSpace(sampleText);
            TextLayoutInput input = FitHelpers.BuildInput(body, cancellationToken);
            if (input.Paragraphs.Count == 0)
            {
                return default;
            }

            LayoutAutofit autofit = input.Box.Autofit;
            input = input with { Box = input.Box with { Autofit = autofit.Kind == LayoutAutofitKind.Normal ? autofit with { IsStale = false } : LayoutAutofit.None } };
            return FitHelpers.Fill(input, sampleText, SharedFonts.For(body.Presentation, options?.Fonts), cancellationToken);
        }
    }
}

/// <summary>The searches behind the fit helpers of <see cref="TextLayoutExtensions"/>.</summary>
internal static class FitHelpers
{
    private const int FirstTry = 256;
    private const int MostCharacters = 65536;

    /// <summary>Builds the layout input of a body in its shape or cell.</summary>
    internal static TextLayoutInput BuildInput(TextBody body, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return TextFrame.Of(body, cancellationToken)?.BuildInput()
            ?? throw NoArea();
    }

    /// <summary>Creates the exception for a body that nothing shows.</summary>
    internal static InvalidOperationException NoArea()
    {
        return new InvalidOperationException("The text body is not shown by a shape with a size or by a table cell, so it has no area.");
    }

    /// <summary>Finds the last number for which a condition holds that is true up to some number.</summary>
    /// <returns>The number, or one less than <paramref name="low"/> when there is none.</returns>
    internal static int FindLast(int low, int high, Func<int, bool> holds)
    {
        int found = low - 1;
        while (low <= high)
        {
            int middle = low + ((high - low) / 2);
            if (holds(middle))
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    /// <summary>Gives all text one size.</summary>
    /// <param name="input">The input.</param>
    /// <param name="size">The size in points.</param>
    /// <param name="keepBullets">For each paragraph, whether its bullet has a size of its own in points.</param>
    internal static TextLayoutInput WithSize(TextLayoutInput input, float size, bool[] keepBullets)
    {
        return input with { Paragraphs = [.. input.Paragraphs.Select((paragraph, i) => WithSize(paragraph, size, keepBullets[i]))] };
    }

    /// <summary>Repeats a sample until the area of the first paragraph is full.</summary>
    internal static TextCapacity Fill(TextLayoutInput input, string sample, IFontProvider fonts, CancellationToken cancellationToken)
    {
        string unit = string.Join(' ', sample.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) + " ";
        LayoutParagraph paragraph = input.Paragraphs[0];
        LayoutRunStyle style = paragraph.Inlines.Count > 0 ? paragraph.Inlines[0].Style : paragraph.EndStyle;

        TextLayout LayOut(string text)
        {
            LayoutParagraph filled = paragraph with { Inlines = [new LayoutInline.Text(text, style, 0, text.Length)], EndStyle = style };
            return TextLayoutEngine.Layout(input with { Paragraphs = [filled] }, fonts, cancellationToken: cancellationToken);
        }

        int length = FirstTry;
        while (length < MostCharacters && LayOut(Repeat(unit, length)).Overflow.Fits)
        {
            length *= 2;
        }

        // A cut never splits a character that is made of several code points.
        string text = Repeat(unit, length);
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        int count = FindLast(1, starts.Length, i => LayOut(Cut(text, starts, i)).Overflow.Fits);
        if (count == 0)
        {
            return default;
        }

        string fitting = Cut(text, starts, count);
        return new TextCapacity(fitting.Length, LayOut(fitting).Lines.Count);
    }

    private static LayoutParagraph WithSize(LayoutParagraph paragraph, float size, bool keepBullet)
    {
        float before = (paragraph.Inlines.Count > 0 ? paragraph.Inlines[0].Style : paragraph.EndStyle).SizePt;
        LayoutBullet? bullet = paragraph.Bullet;
        if (bullet is not null && !keepBullet && before > 0)
        {
            bullet = bullet with { Style = bullet.Style with { SizePt = bullet.Style.SizePt * size / before } };
        }

        return paragraph with
        {
            Inlines = [.. paragraph.Inlines.Select(inline => inline with { Style = inline.Style with { SizePt = size } })],
            EndStyle = paragraph.EndStyle with { SizePt = size },
            Bullet = bullet,
        };
    }

    private static string Repeat(string unit, int length)
    {
        return string.Concat(Enumerable.Repeat(unit, (length / unit.Length) + 1))[..length];
    }

    private static string Cut(string text, int[] starts, int count)
    {
        return count < starts.Length ? text[..starts[count]] : text;
    }
}
