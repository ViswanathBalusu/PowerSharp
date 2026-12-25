// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formats;

/// <summary>
/// The declaration of a writer that computes queued signatures or refuses them itself. Every other writer is refused a presentation with a queued
/// signature by <see cref="Presentation"/> before it is called, so that no document that was to be signed is written unsigned (FR-SEC-140).
/// </summary>
internal interface ISigningPresentationWriter : IPresentationWriter;
