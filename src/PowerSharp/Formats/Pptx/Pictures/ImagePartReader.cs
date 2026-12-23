// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>
/// Gives the image handles of the image parts of a package (spec 14 sections 4.2 and 6.2.1, SR-IMG-010 to SR-IMG-013, SR-IMG-021, SR-IMG-022, FR-IMG-051, FR-IMG-070 to
/// FR-IMG-072). One reader serves one load; the part readers take their blip hosts from <see cref="CreateHost"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Nothing is read but candidates for duplicates.</b> An image part that a blip refers to becomes a <see cref="PresentationImage"/> that knows the size, the name and the
/// declared content type of the part and reads its bytes when somebody asks for them. Only when a second referenced part has the same uncompressed size are both read and hashed,
/// and equal ones are one image that remembers every part. A part whose size the package does not know is read too.
/// </para>
/// <para>
/// <b>The handle of a reference keeps its own part.</b> <see cref="ImageReference.PartName"/> is the part that the relationship led to, also when the image was read from several
/// parts, so that a save can write every reference to the part it came from (SR-IMG-023). An image that is used from a part of another family (the thumbnail of the package)
/// has no part name, because that part is not written with the images.
/// </para>
/// <para>
/// <b>Diagnostics.</b> A relationship that is missing, whose part is missing, or whose part is empty or holds no image gives no handle, and the blip reader reports PS1401 and keeps
/// the attribute (SR-IMG-011). PS1414 (SR-IMG-022) compares the declared content type with the first bytes, which the load does not read: it is reported during the
/// load for the parts that are read there, and for the others when the format of the image is first asked for, as the package layer does for PS0681. The bytes and the declared type are
/// kept in either case.
/// </para>
/// </remarks>
internal sealed class ImagePartReader
{
    private const string ImageTypePrefix = "image/";

    private readonly Presentation _presentation;
    private readonly BinaryPartRegistrar _registrar;
    private readonly DiagnosticsReporter _diagnostics;
    private readonly Dictionary<PartName, ImageReference?> _images = [];
    private readonly Dictionary<long, PresentationImage> _firstOfLength = [];
    private readonly List<RegisteredBinaryPart> _emptyParts = [];

    /// <summary>Initializes the reader of one load.</summary>
    /// <param name="presentation">The presentation that is loaded; its blob store is the one that <paramref name="registrar"/> fills.</param>
    /// <param name="registrar">The binary parts of the package, registered before the first image is asked for.</param>
    /// <param name="diagnostics">The reporter of the load.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public ImagePartReader(Presentation presentation, BinaryPartRegistrar registrar, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(registrar);
        ArgumentNullException.ThrowIfNull(diagnostics);
        _presentation = presentation;
        _registrar = registrar;
        _diagnostics = diagnostics;
    }

    /// <summary>
    /// Gets the image parts without content that a relationship led to, in the order they were met. They hold no image, but a save that writes back the attribute and the relationship
    /// needs the part: give them to <see cref="ImagePartWriter.KeepEmptyParts"/>.
    /// </summary>
    public ImmutableArray<RegisteredBinaryPart> EmptyParts => [.. _emptyParts];

    /// <summary>Creates the blip host of a part, for the readers of the pictures, fills, bullets and image layers in it.</summary>
    /// <param name="relationships">The relationships of the part that holds the blips (SR-IMG-013).</param>
    /// <returns>The host, which reports a missing image with PS1401.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>.</exception>
    public RelationshipBlipHost CreateHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipHost(relationships, GetImage, DiagnosticDescriptors.ImageMissing, _presentation.Images.AddPreservedUsage) { ReplaceTarget = _presentation.WithReplacedTarget };
    }

    /// <summary>Gets the handle of the image that a part holds; the first call for a part makes the image a member of <see cref="Presentation.Images"/>.</summary>
    /// <param name="part">The name of the part.</param>
    /// <returns>The handle, or <see langword="null"/> when the package has no such part or the part is empty or is not an image.</returns>
    /// <exception cref="ResourceLimitExceededException">The part had to be read and exceeds a limit of the load.</exception>
    /// <exception cref="OperationCanceledException">The load was cancelled.</exception>
    public ImageReference? GetImage(PartName part)
    {
        if (!_images.TryGetValue(part, out ImageReference? image))
        {
            image = _registrar.TryGet(part, out RegisteredBinaryPart? registered) && IsImage(registered!) ? Read(registered!) : null;
            _images.Add(part, image);
        }

        return image;
    }

    // An image relationship makes a part an image whatever its content type says (the dispatcher decided that); the thumbnail is an image of another family.
    private static bool IsImage(RegisteredBinaryPart part)
    {
        return part.Kind is PartKind.Image or PartKind.Thumbnail || part.ContentType.StartsWith(ImageTypePrefix, StringComparison.OrdinalIgnoreCase);
    }

    private ImageReference? Read(RegisteredBinaryPart part)
    {
        string? partName = part.Kind == PartKind.Image ? part.Name.Value : null;
        PresentationImage image;
        if (part.Length is { } length)
        {
            if (length == 0)
            {
                return ReadEmpty(part);
            }

            image = _presentation.Images.RegisterLoaded(new DeferredImage(length, part.Part.OpenRead, () => _registrar.GetBlobId(part)), part.ContentType, partName);
        }
        else
        {
            BlobId id;
            try
            {
                id = _registrar.GetBlobId(part);
            }
            catch (CorruptDocumentException)
            {
                // The package layer has reported the damage (PS0610).
                return null;
            }

            length = _presentation.Blobs.Get(id).Length;
            if (length == 0)
            {
                return ReadEmpty(part);
            }

            image = _presentation.Images.RegisterLoaded(id, part.ContentType, partName);
        }

        image.WhenFormatKnown(format => CheckContentType(part, format));
        if (!_firstOfLength.TryAdd(length, image))
        {
            // The second image of a size made the identity of both, so both are in the blob store and can be looked at.
            _ = _firstOfLength[length].Format;
        }

        if (part.IsResolved)
        {
            _ = image.Format;
        }

        return image.Reference with { ContentType = part.ContentType, PartName = partName };
    }

    private ImageReference? ReadEmpty(RegisteredBinaryPart part)
    {
        _emptyParts.Add(part);
        return null;
    }

    private void CheckContentType(RegisteredBinaryPart part, ImageFormat format)
    {
        if (format != ImageFormat.Unknown && !Matches(part.ContentType, format))
        {
            _diagnostics.Report(DiagnosticDescriptors.ImageContentTypeMismatch, new DiagnosticLocation(PartName: part.Name.Value));
        }
    }

    // Whether a declared media type names the sniffed format: the type that the save writes for it, or another name in use for the same type.
    private static bool Matches(string declared, ImageFormat format)
    {
        int parameters = declared.IndexOf(';', StringComparison.Ordinal);
        string type = (parameters < 0 ? declared : declared[..parameters]).Trim().ToLowerInvariant();
        string canonical = type switch
        {
            "image/jpg" or "image/pjpeg" or "image/jfif" => "image/jpeg",
            "image/x-png" => "image/png",
            "image/tif" or "image/x-tiff" => "image/tiff",
            "image/x-ms-bmp" or "image/x-bmp" => "image/bmp",
            "image/emf" => "image/x-emf",
            "image/wmf" => "image/x-wmf",
            "image/vnd.microsoft.icon" or "image/ico" => "image/x-icon",
            "image/x-pict" => "image/pict",
            "image/heif" => "image/heic",
            "image/jxr" => "image/vnd.ms-photo",
            _ => type,
        };
        return string.Equals(canonical, ImageSniffer.GetContentType(format), StringComparison.Ordinal);
    }
}
