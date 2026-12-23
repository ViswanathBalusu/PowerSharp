// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Layout;

/// <summary>Lays out the text of a body (chapter 12 section 3.4): line breaks, positions and glyphs.</summary>
/// <remarks>
/// The same input, options and fonts give the same result to the last bit on every system (FR-LYT-214). The class holds no state and can be used
/// from several threads.
/// </remarks>
public static class TextLayoutEngine
{
    /// <summary>Lays out a body.</summary>
    /// <param name="input">The text, its formatting and the box.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults, which follow PowerPoint.</param>
    /// <param name="cancellationToken">Cancels the layout between paragraphs.</param>
    /// <returns>The positions of all lines, glyphs, bullets and inline objects.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="fonts"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static TextLayout Layout(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(fonts);
        return new BodyLayouter(input, fonts, options ?? TextLayoutOptions.Default).Layout(cancellationToken);
    }

    /// <summary>Lays out a body and explains the result (FR-LYT-314).</summary>
    /// <param name="input">The text, its formatting and the box.</param>
    /// <param name="fonts">The provider of the fonts.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults, which follow PowerPoint.</param>
    /// <param name="cancellationToken">Cancels the layout between paragraphs.</param>
    /// <returns>The explanation, with refs that are relative to the text: <c>para:0/run:1</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="input"/> or <paramref name="fonts"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static LayoutExplanation Explain(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        return LayoutExplanation.Create(input, Layout(input, fonts, options, cancellationToken));
    }
}
