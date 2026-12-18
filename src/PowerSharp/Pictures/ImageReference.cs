// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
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
/// package reader and writer and are <see langword="null"/> when unknown; the image collection (<see cref="Presentation.Images"/>) is the authority,
/// and <see cref="Resolve"/> and <see cref="TryResolve"/> find the <see cref="PresentationImage"/> a handle denotes. <c>default(ImageReference)</c> has the
/// all-zero <see cref="BlobId"/> and refers to no image.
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
    /// <remarks>The reference that <see cref="PresentationImage.Ref"/> gives can be longer when two images of a presentation share the first eight digits (FR-IMG-045).</remarks>
    public override string ToString()
    {
        return "image:" + Id.ToShortString();
    }

    /// <summary>Finds the image of a presentation that this handle denotes (spec 14 section 3.3).</summary>
    /// <param name="presentation">The presentation whose image collection holds the image.</param>
    /// <returns>The image: <see cref="ImageCollection.Find(BlobId)"/> of <see cref="Id"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">
    /// The handle is stale: it is <c>default(ImageReference)</c>, or the collection does not hold the image (the bytes are not in the presentation, or the image was removed).
    /// </exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage Resolve(Presentation presentation)
    {
        if (!TryResolve(presentation, out PresentationImage? image))
        {
            throw new KeyNotFoundException("The presentation has no image " + ToString() + "; the handle is stale.");
        }

        return image;
    }

    /// <summary>Tries to find the image of a presentation that this handle denotes (spec 14 section 3.3, FR-IMG-003).</summary>
    /// <param name="presentation">The presentation whose image collection holds the image.</param>
    /// <param name="image">The image, or <see langword="null"/> when the handle is stale.</param>
    /// <returns><see langword="true"/> when the collection holds the image; <see langword="false"/> for a stale handle and for <c>default(ImageReference)</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public bool TryResolve(Presentation presentation, [NotNullWhen(true)] out PresentationImage? image)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        image = Id.IsDefault ? null : presentation.Images.Find(Id);
        return image is not null;
    }
}
