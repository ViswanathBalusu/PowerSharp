// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO;

namespace PowerSharp.Packaging.Detection;

/// <summary>
/// What <see cref="FormatDetector"/> found out about an input (FR-PKG-400): the format, its container, whether it is encrypted, how sure
/// the detector is, the content type of the main part for OPC packages, the media type for media files and the evidence that led to the
/// result.
/// </summary>
/// <param name="Format">The recognized format; <see cref="DetectedFormat.Unknown"/> when nothing matched.</param>
/// <param name="Container">The container of the content.</param>
/// <param name="IsEncrypted">Whether the content is encrypted (password-protected), so that it cannot be read without a password.</param>
/// <param name="Confidence">How sure the detector is.</param>
/// <param name="MainPartContentType">For an OPC package, the content type of the main part that decided the format; otherwise <see langword="null"/>.</param>
/// <param name="MediaType">For <see cref="DetectedFormat.Image"/>, the media type; otherwise <see langword="null"/>.</param>
/// <param name="Evidence">The facts that were looked at, in the order they were found. The wording is for people and is not a contract.</param>
public sealed record DetectionResult(
    DetectedFormat Format,
    ContainerKind Container,
    bool IsEncrypted,
    DetectionConfidence Confidence,
    string? MainPartContentType,
    string? MediaType,
    IReadOnlyList<string> Evidence)
{
    /// <summary>
    /// Gets the stream to read the input from after detection when the input could not seek, or <see langword="null"/> when it could.
    /// </summary>
    /// <remarks>
    /// Detection consumes the prefix of a stream that cannot seek (FR-PKG-402). This forward-only, read-only stream returns that prefix
    /// again and then continues with the input, so no byte is lost. Closing it leaves the input open: the caller still owns the input and
    /// closes it. A seekable input is left at the position it had, and this property is <see langword="null"/>; read the input itself.
    /// </remarks>
    public Stream? Replay { get; init; }
}
