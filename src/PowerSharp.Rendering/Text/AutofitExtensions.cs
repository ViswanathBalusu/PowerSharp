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
        /// Computes the autofit of the body and writes it into the model (FR-LYT-266): the font scale and the line-spacing reduction for
        /// <see cref="Autofit.Normal"/>, the place and size of the shape for <see cref="Autofit.Shape"/>.
        /// </summary>
        /// <remarks>
        /// The call is one edit when it changes a value, and none otherwise. The body is no longer <see cref="TextBody.IsLayoutDirty"/> after it. A body without
        /// autofit, one in a table cell or in SmartArt, and one whose shape has no size stay as they are.
        /// </remarks>
        /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
        /// <param name="cancellationToken">Cancels the computation; the model is then unchanged.</param>
        /// <exception cref="ArgumentNullException">The body is <see langword="null"/>.</exception>
        /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
        public void RecomputeAutofit(MeasureOptions? options = null, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(body);
            cancellationToken.ThrowIfCancellationRequested();
            if (AutofitWriter.Compute(body, SharedFonts.For(body.Presentation, options?.Fonts), cancellationToken) is not { } change)
            {
                return;
            }

            if (change.IsNeeded)
            {
                using var batch = ChangeBatch.Begin(body);
                change.Write();
            }
            else
            {
                body.MarkLayoutClean();
            }
        }
    }
}
