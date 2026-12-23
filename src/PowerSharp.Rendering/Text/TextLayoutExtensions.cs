// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Text;

/// <summary>Measuring, fitting and laying out the text of a body (chapter 12 section 3.5).</summary>
public static partial class TextLayoutExtensions
{
    extension(TextBody body)
    {
        /// <summary>
        /// Measures the text of the body as it is rendered (FR-LYT-310): the lines and the box of each paragraph, the place of each run and its baseline, and whether
        /// the text fits, in the text rectangle and on the slide.
        /// </summary>
        /// <remarks>The model does not change. Each call lays the text out; a cell of a table lays its table out too.</remarks>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="cancellationToken">Cancels the layout.</param>
        /// <returns>The measurements.</returns>
        /// <exception cref="ArgumentNullException">The body is <see langword="null"/>.</exception>
        /// <exception cref="InvalidOperationException">No shape with a size and no table cell shows the body.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public TextMeasurement MeasureText(MeasureOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            return PlacedText.Create(body, options, cancellationToken).Measure();
        }
    }
}
