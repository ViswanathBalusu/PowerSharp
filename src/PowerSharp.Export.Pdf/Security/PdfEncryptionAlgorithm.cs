// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Export.Pdf;

/// <summary>The algorithm of the standard security handler that protects a PDF (spec 27 section 3.4, FR-PDF-360).</summary>
public enum PdfEncryptionAlgorithm
{
    /// <summary>RC4 with a 40-bit key: <c>/V 1 /R 2</c>. Weak; the writer reports <c>PS2736</c>.</summary>
    Rc4With40BitKey,

    /// <summary>RC4 with a 128-bit key: <c>/V 2 /R 3</c>. Weak; the writer reports <c>PS2736</c>.</summary>
    Rc4With128BitKey,

    /// <summary>AES with a 128-bit key through the <c>AESV2</c> crypt filter: <c>/V 4 /R 4</c>.</summary>
    Aes128,

    /// <summary>AES with a 256-bit key through the <c>AESV3</c> crypt filter: <c>/V 5 /R 6</c>. The default.</summary>
    Aes256,
}
