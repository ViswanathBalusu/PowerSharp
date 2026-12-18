// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf;

/// <summary>
/// Fills a buffer with random bytes: the source of the initialization vectors, file keys, salts, file identifier and generated owner
/// password of an encrypted export (spec 27 FR-PDF-379). Supplying a deterministic callback makes the encrypted output byte-identical
/// across runs; the library uses <see cref="System.Security.Cryptography.RandomNumberGenerator.Fill(Span{byte})"/> when there is none.
/// A deterministic callback is for tests and reproducible builds only: it defeats the purpose of the random values.
/// </summary>
/// <param name="destination">The buffer to fill completely.</param>
public delegate void PdfRandomFill(Span<byte> destination);
