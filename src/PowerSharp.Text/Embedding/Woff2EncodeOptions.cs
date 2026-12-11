// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Embedding;

/// <summary>The options of <see cref="Woff2Codec.Encode(ReadOnlySpan{byte}, Woff2EncodeOptions?)"/> (chapter 12 section 3.6, FR-LYT-353).</summary>
public sealed record Woff2EncodeOptions
{
    /// <summary>The Brotli quality that is used when none is given: 11, the highest.</summary>
    public const int DefaultQuality = 11;

    /// <summary>The lowest Brotli quality: 0.</summary>
    public const int MinQuality = 0;

    /// <summary>The highest Brotli quality: 11.</summary>
    public const int MaxQuality = 11;

    /// <summary>Gets the options with every default: Brotli quality 11, diagnostics discarded.</summary>
    public static Woff2EncodeOptions Default { get; } = new();

    /// <summary>
    /// Gets the Brotli quality of the table data, from <see cref="MinQuality"/> (fastest) to <see cref="MaxQuality"/> (smallest). The
    /// default is <see cref="DefaultQuality"/>. The same input and quality always give the same bytes.
    /// </summary>
    public int Quality { get; init; } = DefaultQuality;

    /// <summary>Gets the sink that receives the diagnostics of the encoding (PS1201, PS1202), or <see langword="null"/> (the default) to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
