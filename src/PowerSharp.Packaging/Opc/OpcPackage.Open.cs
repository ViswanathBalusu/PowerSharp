// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Detection;
using PowerSharp.Packaging.FlatOpc;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <content>
/// The dispatch of <c>Open</c> to the container of the input (T06.05.03; FR-PKG-381, FR-PKG-407): an input that the format detector recognizes as
/// a flat OPC document is read by <see cref="FlatOpcReader"/>, and everything else is read as a ZIP archive.
/// </content>
public sealed partial class OpcPackage
{
    // The length of the ZIP signatures that start an archive without a prefix: "PK" and either 03 04 (local header) or 05 06 (empty archive).
    private const int ZipSignatureLength = 4;

    /// <summary>
    /// Reads the input as a flat OPC document when the detector says it is one. The check is cheap for an archive: an input that starts with a ZIP
    /// signature is never given to the detector, so opening a PPTX costs four bytes more than before.
    /// </summary>
    /// <param name="input">A readable stream; one that cannot seek is never read as flat OPC (the caller of <c>Open</c> has to hand over a seekable one).</param>
    /// <param name="options">The options of the read.</param>
    /// <param name="scope">The operation of the read.</param>
    /// <returns>The package of the flat document, or <see langword="null"/> when the input is not one; the stream is then at the position it had.</returns>
    private static OpcPackage? TryReadFlat(Stream input, PackageReadOptions options, OperationScope scope)
    {
        if (!input.CanSeek || !IsFlatOpc(input, scope))
        {
            return null;
        }

        return FlatOpcReader.Read(input, options, scope);
    }

    // Whether the content from the current position on is a flat OPC document: the XML container of the detector with a flat OPC root or
    // the mso-application instruction (FR-PKG-407). The detector reports a Word or Excel flat document as such, which is an OPC package as well.
    // The position is the one it was at when the method returns.
    private static bool IsFlatOpc(Stream input, OperationScope scope)
    {
        long origin = input.Position;
        Span<byte> signature = stackalloc byte[ZipSignatureLength];
        int length = 0;
        while (length < signature.Length)
        {
            int read = input.Read(signature[length..]);
            if (read <= 0)
            {
                break;
            }

            length += read;
        }

        input.Position = origin;
        if (length >= 2 && signature[0] == (byte)'P' && signature[1] == (byte)'K')
        {
            return false;
        }

        DetectionResult detection = FormatDetector.Detect(input, fileName: null, scope);
        return detection.Container == ContainerKind.Xml
            && detection.Format is DetectedFormat.FlatOpcPresentation or DetectedFormat.Docx or DetectedFormat.Xlsx or DetectedFormat.OtherOoxml;
    }
}
