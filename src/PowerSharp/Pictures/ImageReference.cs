// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Pictures;

/// <summary>
/// The handle of one image of the presentation image collection (spec 14 section 3.3, FR-IMG-070): the content identity of its bytes
/// (<see cref="Id"/>, a SHA-256 <see cref="BlobId"/>) with the content type and part name the image was read with or will be written as.
/// Chapter 10 <c>Blip</c> records (<c>r:embed</c>, <c>asvg:svgBlip</c>, <c>a14:imgLayer</c>) and bullet pictures hold images only through this
/// handle, so no pixel data is loaded by the formatting model.
/// </summary>
/// <remarks>
/// <para>
/// A handle is a small immutable value. Equality and hashing use <see cref="Id"/> only: two handles to the same bytes denote the
/// same image, whatever part name or content type they carry. <see cref="ContentType"/> and <see cref="PartName"/> are hints for the
/// package reader and writer and are <see langword="null"/> when unknown; the image collection of chapter 14 (T14.01.02) is the authority and
/// adds <c>Resolve</c> and <c>TryResolve</c>. <c>default(ImageReference)</c> has the all-zero <see cref="BlobId"/> and refers to no image.
/// </para>
/// </remarks>
/// <param name="Id">The SHA-256 identity of the image bytes in the blob store.</param>
/// <param name="ContentType">The MIME type of the image, for example <c>image/png</c>, or <see langword="null"/> when not known.</param>
/// <param name="PartName">The OPC part name the image was read from, for example <c>/ppt/media/image1.png</c>, or <see langword="null"/> when it has none yet.</param>
public readonly record struct ImageReference(BlobId Id, string? ContentType = null, string? PartName = null)
{
    /// <summary>Gets a value that tells whether this is <c>default(ImageReference)</c>, which refers to no image.</summary>
    public bool IsDefault => Id.IsDefault;

    /// <summary>Tells whether another handle refers to the same image bytes. The content type and part name are not compared.</summary>
    /// <param name="other">The handle to compare with.</param>
    /// <returns><see langword="true"/> when both handles have the same <see cref="Id"/>.</returns>
    public bool Equals(ImageReference other)
    {
        return Id.Equals(other.Id);
    }

    /// <summary>Gets a hash code over <see cref="Id"/>, the member that <see cref="Equals(ImageReference)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }

    /// <summary>Returns the short reference form agents see: <c>image:</c> followed by the first eight hexadecimal digits of <see cref="Id"/>.</summary>
    /// <returns>For example <c>image:e3b0c442</c>.</returns>
    public override string ToString()
    {
        return "image:" + Id.ToShortString();
    }
}
