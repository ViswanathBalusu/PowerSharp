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
/// <para>
/// Loading a file does not read the images (FR-IMG-051), so the handle of a loaded image may not know its identity yet: the first read of <see cref="Id"/>, and of what is
/// derived from it (the hash code, the text form, the comparison with a handle to an image of the same size), reads the image once. <see cref="IsDefault"/>,
/// <see cref="Resolve"/> and <see cref="TryResolve"/> do not.
/// </para>
/// </remarks>
/// <param name="Id">The SHA-256 identity of the image bytes in the blob store.</param>
/// <param name="ContentType">The MIME type of the image, for example <c>image/png</c>, or <see langword="null"/> when not known.</param>
/// <param name="PartName">The OPC part name the image was read from, for example <c>/ppt/media/image1.png</c>, or <see langword="null"/> when it has none yet.</param>
public readonly record struct ImageReference(BlobId Id, string? ContentType = null, string? PartName = null)
{
    private readonly BlobId _id = Id;
    private readonly DeferredImage? _deferred;

    /// <summary>Initializes the handle of a loaded image whose identity is made when somebody asks for it (FR-IMG-051).</summary>
    /// <param name="deferred">The content of the image.</param>
    /// <param name="contentType">The content type, or <see langword="null"/>.</param>
    /// <param name="partName">The part name, or <see langword="null"/>.</param>
    internal ImageReference(DeferredImage deferred, string? contentType, string? partName)
        : this(default(BlobId), contentType, partName)
    {
        _deferred = deferred;
    }

    /// <summary>Gets the SHA-256 identity of the image bytes in the blob store. The first read for an image of a loaded file reads the image once.</summary>
    public BlobId Id
    {
        get => _deferred is null ? _id : _deferred.Id;
        init
        {
            _id = value;
            _deferred = null;
        }
    }

    /// <summary>Gets a value that tells whether this is <c>default(ImageReference)</c>, which refers to no image.</summary>
    public bool IsDefault => _deferred is null && _id.IsDefault;

    /// <summary>Gets the content of a loaded image whose identity was not known when the handle was made, or <see langword="null"/>.</summary>
    internal DeferredImage? Deferred => _deferred;

    /// <summary>Tells whether another handle refers to the same image bytes. The content type and part name are not compared.</summary>
    /// <param name="other">The handle to compare with.</param>
    /// <returns><see langword="true"/> when both handles have the same <see cref="Id"/>.</returns>
    public bool Equals(ImageReference other)
    {
        if (_deferred is not null && other._deferred is not null)
        {
            if (ReferenceEquals(_deferred, other._deferred))
            {
                return true;
            }

            if (_deferred.Length != other._deferred.Length)
            {
                return false;
            }
        }

        // A loaded image whose content is damaged has no identity and equals only itself.
        return IsDefault == other.IsDefault && TryGetId(out BlobId id) && other.TryGetId(out BlobId otherId) && id.Equals(otherId);
    }

    /// <summary>Gets a hash code over <see cref="Id"/>, the member that <see cref="Equals(ImageReference)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return TryGetId(out BlobId id) ? id.GetHashCode() : 0;
    }

    /// <summary>Returns the short reference form agents see: <c>image:</c> followed by the first eight hexadecimal digits of <see cref="Id"/>.</summary>
    /// <returns>For example <c>image:e3b0c442</c>.</returns>
    /// <remarks>The reference that <see cref="PresentationImage.Ref"/> gives can be longer when two images of a presentation share the first eight digits (FR-IMG-045).</remarks>
    public override string ToString()
    {
        return "image:" + (TryGetId(out BlobId id) ? id.ToShortString() : "unreadable");
    }

    /// <summary>Finds the image of a presentation that this handle denotes (spec 14 section 3.3).</summary>
    /// <param name="presentation">The presentation whose image collection holds the image.</param>
    /// <returns>The image, the one that <see cref="ImageCollection.Find(BlobId)"/> gives for <see cref="Id"/>.</returns>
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
        image = presentation.Images.Find(this);
        return image is not null;
    }

    private bool TryGetId(out BlobId id)
    {
        id = _id;
        return _deferred is null || _deferred.TryGetId(out id);
    }
}
