// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The PDF version that an encryption algorithm needs and what the writer has to do about it (spec 27 FR-PDF-361, FR-PDF-362).
/// <see cref="PdfSecurityHandler.ResolveVersion"/> computes it from the algorithm and the version that the options ask for.
/// </summary>
/// <param name="Major">The major version of the file after the adjustment: 1 or 2.</param>
/// <param name="Minor">The minor version of the file after the adjustment.</param>
/// <param name="Raised"><see langword="true"/> when the requested version was lower than the algorithm needs and was raised (<c>PS2702</c>).</param>
/// <param name="Conflict"><see langword="true"/> when the algorithm cannot be used with the version at all: RC4 and AES-128 with PDF 2.0 (<c>PS2701</c>, FR-PDF-362).</param>
/// <param name="AdobeExtensionLevel">The level of the <c>/Extensions /ADBE</c> entry of the catalog that the file needs, or 0 for none: 8 for AES-256 in a PDF 1.x file.</param>
internal readonly record struct PdfEncryptionVersion(int Major, int Minor, bool Raised, bool Conflict, int AdobeExtensionLevel);
