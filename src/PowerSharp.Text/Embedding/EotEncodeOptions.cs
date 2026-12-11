// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Embedding;

/// <summary>The options of <see cref="EotCodec.Encode(ReadOnlySpan{byte}, EotEncodeOptions?)"/> (chapter 12 section 3.6, FR-LYT-356).</summary>
public sealed record EotEncodeOptions
{
    /// <summary>Gets the options with every default: not a subset, diagnostics discarded.</summary>
    public static EotEncodeOptions Default { get; } = new();

    /// <summary>Gets a value indicating whether the font is a subset: <c>TTEMBED_SUBSET</c> is set in the header (SR-LYT-008). The default is <see langword="false"/>.</summary>
    public bool IsSubset { get; init; }

    /// <summary>Gets the sink that receives the diagnostics of the encoding (PS1201, PS1202), or <see langword="null"/> (the default) to discard them.</summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
