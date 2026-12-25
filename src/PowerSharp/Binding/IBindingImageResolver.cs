// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Binding;

/// <summary>
/// Gives the image of a reference in the data (FR-ENH-044). Binding itself opens no file and no address: without a resolver only data URIs are images, and every other
/// reference is unresolved.
/// </summary>
/// <remarks>The reference comes from the data, which can be written by anyone. An implementation decides which references it accepts and must not open just any path or address.</remarks>
public interface IBindingImageResolver
{
    /// <summary>Gets the bytes of an image.</summary>
    /// <param name="reference">The text of the data, exactly as it is there.</param>
    /// <returns>A PNG, JPEG, GIF or SVG image, or <see langword="null"/> when the reference is not known.</returns>
    ReadOnlyMemory<byte>? Resolve(string reference);
}
