// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats;

/// <summary>Whether a font can be embedded.</summary>
internal enum FontSourceStatus
{
    Ready,
    NotFound,
    Unreadable,
    Forbidden,
}

/// <summary>A font that an operation wants to embed, checked before anything changes.</summary>
/// <param name="Status">Whether it can be embedded.</param>
/// <param name="Typeface">The family name, empty for data that cannot be read.</param>
/// <param name="Permission">The embedding permission that forbids it.</param>
/// <param name="Near">The families with a similar name, when no family has the one that was asked for.</param>
/// <param name="Styles">The styles, such as <c>regular</c> and <c>bold</c>.</param>
/// <param name="Handle">What the service needs to embed it.</param>
internal sealed record FontSource(FontSourceStatus Status, string Typeface, string? Permission, IReadOnlyList<string> Near, IReadOnlyList<string> Styles, object? Handle);

/// <summary>What the font operations need from a font embedding service; the one of the rendering package has it.</summary>
internal interface IFontEmbedder
{
    /// <summary>Looks for the styles of an installed typeface, or of one of the fonts that the presentation was loaded with.</summary>
    FontSource Find(Presentation presentation, string typeface);

    /// <summary>Reads a font file.</summary>
    FontSource Read(ReadOnlyMemory<byte> data);

    /// <summary>Embeds a font that is <see cref="FontSourceStatus.Ready"/>.</summary>
    EmbeddedFont Embed(Presentation presentation, FontSource source, FontEmbeddingScope scope);

    /// <summary>Leaves the used characters in the embedded fonts; returns the typefaces that got new data and those whose characters could not be reduced.</summary>
    (IReadOnlyList<string> Compressed, IReadOnlyList<string> Kept) Compress(Presentation presentation);

    /// <summary>
    /// Gives an embedded font as Embedded OpenType data in the order regular, bold, italic and bold italic, with <see langword="null"/> for a style that is not there or cannot be read.
    /// Gives <see langword="null"/> for a font whose permission forbids embedding, and for one without a style that can be read.
    /// </summary>
    byte[]?[]? EncodeAsEot(Presentation presentation, EmbeddedFont font);
}

/// <summary>How a text was fitted.</summary>
/// <param name="Size">The size of all text for a uniform size, the smallest one that was allowed when the text does not fit; otherwise <see cref="Length.Zero"/>.</param>
/// <param name="FontScale">The scale of the autofit.</param>
/// <param name="LineSpacingReduction">The reduction of the autofit.</param>
/// <param name="Overflow">By how much the text is still too high, <see cref="Length.Zero"/> when it fits.</param>
internal sealed record TextFitOutcome(Length Size, Ratio FontScale, Ratio LineSpacingReduction, Length Overflow);

/// <summary>What the operation <c>fitText</c> needs from a text layout service; the one of the rendering package has it.</summary>
internal interface ITextFitter
{
    /// <summary>Finds the scales with which normal autofit makes the text fit.</summary>
    TextFitOutcome FitByAutofit(TextBody body, CancellationToken cancellationToken);

    /// <summary>Finds the largest size of all text at which it fits.</summary>
    TextFitOutcome FitBySize(TextBody body, Length minimum, Length maximum, CancellationToken cancellationToken);

    /// <summary>Gets whether the text fits at the sizes that it declares, without autofit.</summary>
    bool FitsAsDeclared(TextBody body, CancellationToken cancellationToken);
}
