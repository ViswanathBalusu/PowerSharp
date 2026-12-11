// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>
/// The base of the options of an encoder: one subtype per output format (spec 14 section 3.5, FR-IMG-196).
/// </summary>
/// <remarks>
/// The subtypes live in this assembly, and a caller cannot derive from the base type. Each subtype names the format it encodes, which
/// is how <see cref="RasterImage.Encode(System.IO.Stream, EncoderOptions, System.Threading.CancellationToken)"/> finds the encoder.
/// </remarks>
[ModelHierarchy]
public abstract record EncoderOptions
{
    internal EncoderOptions()
    {
    }

    /// <summary>Gets the format that the options encode.</summary>
    internal abstract ImageFormat Format { get; }
}
