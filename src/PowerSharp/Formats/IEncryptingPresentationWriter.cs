// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats;

/// <summary>
/// The declaration of a writer that writes a presentation with a password as an encrypted document. Every other writer is refused such a
/// presentation by <see cref="Presentation"/> before it is called, so that no document that asks for encryption is written in plain form (FR-SEC-058).
/// </summary>
internal interface IEncryptingPresentationWriter : IPresentationWriter;
