// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

/// <summary>
/// The exception thrown when an image cannot be decoded at all: the format is unknown or has no decoder, the header is invalid, or no
/// row could be decoded (spec 14 FR-IMG-193, FR-IMG-210, IR-IMG-006). It carries the format, the byte offset where decoding stopped and
/// the reason.
/// </summary>
/// <remarks>
/// <para>
/// Data that is damaged after some rows were decoded is not an error: the decoder returns those rows and reports PS1402 (FR-IMG-193).
/// </para>
/// <para>
/// <see cref="PowerSharpException.Code"/> is the code of the diagnostic that the decoder reported before it threw (FR-DIA-112):
/// PS1402 for damaged data and PS1404 for a format or feature without a decoder. <see cref="PowerSharpException.Location"/> holds the
/// byte offset. A reason that quotes the file must be sanitized with <see cref="MessageText"/> by the code that builds it.
/// </para>
/// </remarks>
public sealed class ImageDecodeException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure, for example <c>PS1402</c>. It must not be <c>default</c>.</param>
    /// <param name="format">The format of the image as sniffed from its bytes; <see cref="ImageFormat.Unknown"/> when no signature matched.</param>
    /// <param name="reason">What is wrong, in one sentence.</param>
    /// <param name="offset">The zero-based byte offset in the image data where the problem was detected, or <see langword="null"/> when unknown.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="offset"/> is negative.</exception>
    public ImageDecodeException(DiagnosticCode code, ImageFormat format, string reason, long? offset = null, Exception? innerException = null)
        : base(code, BuildMessage(format, reason, offset), offset is { } at ? new DiagnosticLocation(ByteOffset: at) : null, innerException)
    {
        Format = format;
        Reason = reason;
        Offset = offset;
    }

    /// <summary>Gets the format of the image as sniffed from its bytes; <see cref="ImageFormat.Unknown"/> when no signature matched.</summary>
    public ImageFormat Format { get; }

    /// <summary>Gets what is wrong, in one sentence.</summary>
    public string Reason { get; }

    /// <summary>Gets the zero-based byte offset in the image data where the problem was detected, or <see langword="null"/> when unknown.</summary>
    public long? Offset { get; }

    private static string BuildMessage(ImageFormat format, string reason, long? offset)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (offset is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset), offset, "The offset must not be negative.");
        }

        string where = offset is { } at ? string.Create(CultureInfo.InvariantCulture, $" (offset {at})") : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"The {format} image cannot be decoded: {reason}{where}");
    }
}
