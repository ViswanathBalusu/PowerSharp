// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Pictures;

/// <summary>
/// The images of a presentation (<see cref="Presentation.Images"/>, spec 14 section 3.3, FR-IMG-040 to FR-IMG-052): every image that the model or preserved content uses, and
/// the images that were added and are not used yet. Images are addressed by the SHA-256 of their bytes, so byte-identical images are one
/// <see cref="PresentationImage"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> The images that are used come first, in the order of their first use in the document: the slides in show order, then the layouts, the masters, the
/// notes master and the handout master; on each page the background, then the shapes in drawing order, a group before its content. Preserved content that refers to an image
/// counts where the node that keeps it stands, after the model uses of that node. Then come the added images that nothing uses, in the order they were added. The order
/// depends only on the document, so it is the same for every order in which the document was built, and after a save and a load (FR-IMG-040).
/// </para>
/// <para>
/// <b>Usages and size.</b> Usages, the order and <see cref="PresentationImage.Ref"/> are always those of the current model, also inside a batch of agent operations, and after an
/// undo, a redo or a rollback. They come from one walk over the document that is kept for the version of the presentation, so reading the
/// usages of every image of an unchanged deck walks once, and the first read after a change walks again. An image whose bytes the presentation does not hold (a stale
/// <see cref="ImageReference"/>) is not listed (FR-IMG-003).
/// </para>
/// <para>
/// <b>Versioning.</b> Adding, removing and registering images does not change <see cref="Presentation.Version"/>: an image that nothing uses is not part of the document and is not
/// written. <see cref="ReplaceEverywhere"/> changes the model and is one change (FR-IMG-049).
/// </para>
/// <para>
/// <b>Loaded images.</b> Loading a file does not read its images (FR-IMG-051, spec 14 section 6.2.1): only images of the same size are read, because only they can be the same
/// image. Enumerating the collection, <see cref="Count"/> and the usages read none of the others; <see cref="Find(string)"/> and <see cref="PresentationImage.Ref"/> need the
/// identity of every image and read each one once, and <see cref="Find(BlobId)"/> does when it has to.
/// </para>
/// <para>
/// Reading the collection is safe from several threads; adding, removing and replacing images is a mutation of the presentation and follows the single-writer rule of spec 01
/// section 8.
/// </para>
/// </remarks>
public sealed partial class ImageCollection : IReadOnlyList<PresentationImage>
{
    private const int MinRefDigits = BlobId.ShortLength;
    private const string RefPrefix = "image:";

    // ImageSniffer.DetectFormat needs at most the first 64 KiB (SVG); binary signatures need 64 bytes.
    private const int FormatHeadBytes = 64 * 1024;

    private static readonly IReadOnlyList<ImageUsage> s_noUsages = [];

    private readonly Presentation _presentation;
    private readonly Lock _gate = new();

    // The image instances whose identity is known. Together with _pending these are all instances ever made, so that one BlobId always has one PresentationImage.
    private readonly Dictionary<BlobId, PresentationImage> _known = [];

    // The loaded images that nobody has read, by size. There is at most one of each size: a second one of the same size makes the identity of both (spec 14 section 6.2.1).
    private readonly Dictionary<long, PresentationImage> _pending = [];

    // The image of every loaded content, read or not; several contents with the same bytes lead to one image.
    private readonly Dictionary<DeferredImage, PresentationImage> _byDeferred = [];

    // The sizes of all instances: an image of another size cannot be one of them.
    private readonly HashSet<long> _lengths = [];

    // The images that were added or registered, in that order; the images that the model uses are members without being listed here.
    private readonly List<PresentationImage> _registered = [];
    private readonly HashSet<PresentationImage> _registeredSet = [];

    // The uses of images by the document, the walk over it that finds them, and the uses by preserved content that the readers recorded.
    private readonly ImageUsageTracker _usage;

    // The snapshot of the last read, and the state of the collection it was made for; see TakeSnapshot.
    private Snapshot? _snapshot;
    private long _stateStamp;

    // The temporary copies and open files that blobs of added images read from.
    private readonly List<PackageSource> _sources = [];

    /// <summary>Initializes the collection of a presentation; <see cref="Presentation.Images"/> creates it.</summary>
    /// <param name="presentation">The presentation.</param>
    internal ImageCollection(Presentation presentation)
    {
        _presentation = presentation;
        _usage = new ImageUsageTracker(presentation);
    }

    /// <summary>Gets the tracker of the uses, for tests that count its walks.</summary>
    internal ImageUsageTracker UsageTracker => _usage;

    /// <summary>Gets the number of images: those that the document uses and those that were added and not removed.</summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public int Count => TakeSnapshot().Members.Count;

    /// <summary>Gets the image at a position of the document order described in the remarks of the type.</summary>
    /// <param name="index">The position, from 0.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage this[int index]
    {
        get
        {
            IReadOnlyList<PresentationImage> members = TakeSnapshot().Members;
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, members.Count);
            return members[index];
        }
    }

    /// <summary>Returns the images in document order, as they are when the enumeration starts.</summary>
    /// <returns>An enumerator.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public IEnumerator<PresentationImage> GetEnumerator()
    {
        return TakeSnapshot().Members.GetEnumerator();
    }

    /// <inheritdoc/>
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

#pragma warning disable RS0026 // Both overloads are new and differ in the type of the first argument; the options are optional by spec 14 section 3.3.

    /// <summary>Adds an image from bytes in memory, or returns the image the presentation already has with the same bytes (FR-IMG-041).</summary>
    /// <param name="data">The encoded image; it is copied.</param>
    /// <param name="options">How to take the image, or <see langword="null"/> for the defaults. <see cref="AddImageOptions.Access"/> has no effect on bytes in memory.</param>
    /// <returns>The image. Nothing uses it until a model node refers to it through <see cref="PresentationImage.Reference"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="AddImageOptions.Access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// <see cref="AddImageOptions.ValidateHeader"/> is <see langword="true"/> and the bytes are not an image of a format the sniffer knows (PS1404). Nothing is added.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The bytes do not fit the blob store of the presentation.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage Add(ReadOnlyMemory<byte> data, AddImageOptions? options = null)
    {
        options = Validate(options);
        ImageFormat format = ImageSniffer.DetectFormat(data.Span);
        ThrowIfRejected(format, options);
        return Register(_presentation.Blobs.Add(data.Span), format);
    }

    /// <summary>Adds an image from a stream, read from its current position to its end, or returns the image the presentation already has with the same bytes (FR-IMG-041, FR-IMG-043).</summary>
    /// <param name="data">The encoded image. The stream is never disposed; see <see cref="AddImageOptions.Access"/> for how long it must stay open and unchanged.</param>
    /// <param name="options">How to take the image, or <see langword="null"/> for the defaults.</param>
    /// <returns>The image. Nothing uses it until a model node refers to it through <see cref="PresentationImage.Reference"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is not readable.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="AddImageOptions.Access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// <see cref="AddImageOptions.ValidateHeader"/> is <see langword="true"/> and the bytes are not an image of a format the sniffer knows (PS1404). No image is added.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The bytes do not fit the blob store of the presentation.</exception>
    /// <exception cref="PowerSharpException"><see cref="SourceAccess.CopyToTemp"/> was asked for and the blob store does not allow temporary files (PS0552).</exception>
    /// <exception cref="IOException">The stream failed.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage Add(Stream data, AddImageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        options = Validate(options);
        if (!data.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(data));
        }

        BlobStore store = _presentation.Blobs;
        if (options.Access == SourceAccess.LoadIntoMemory || (options.Access == SourceAccess.KeepOpen && data.CanSeek))
        {
            ImageFormat? format = null;
            if (data.CanSeek)
            {
                // Peeking before the bytes are stored keeps rejected data out of the blob store.
                format = PeekFormat(data);
                ThrowIfRejected(format.Value, options);
            }

            BlobId id = MediaIngestion.Ingest(store, data, options.Access == SourceAccess.KeepOpen ? StreamAccess.KeepOpen : StreamAccess.CopyAndRelease);
            if (format is null)
            {
                // Rejected bytes stay in the blob store, which has no removal, but no image refers to them, so they are never written.
                format = GetOrCreate(id).Format;
                ThrowIfRejected(format.Value, options);
            }

            return Register(id, format);
        }

        // A temporary copy; a stream that cannot seek cannot be read on demand, so KeepOpen spools it the same way.
        return AddSource(PackageSource.Open(data, options.Access, store), options, null);
    }

#pragma warning restore RS0026

    /// <summary>Adds an image from a file of the local file system (FR-IMG-044), or returns the image the presentation already has with the same bytes.</summary>
    /// <param name="path">The path of the file; a relative path is resolved against the current directory now.</param>
    /// <param name="options">
    /// How to take the image, or <see langword="null"/> for the defaults. With <see cref="SourceAccess.KeepOpen"/> the file stays open and must stay where it is,
    /// unchanged, until the presentation is disposed; a read that finds it changed fails with <see cref="CorruptDocumentException"/> (PS0553).
    /// </param>
    /// <returns>The image. Nothing uses it until a model node refers to it through <see cref="PresentationImage.Reference"/>.</returns>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty or malformed.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="AddImageOptions.Access"/> is not a member of <see cref="SourceAccess"/>.</exception>
    /// <exception cref="FileNotFoundException">The file does not exist.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be read, or <paramref name="path"/> is a directory.</exception>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnsupportedFormatException">
    /// <see cref="AddImageOptions.ValidateHeader"/> is <see langword="true"/> and the file is not an image of a format the sniffer knows (PS1404). No image is added.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">The bytes do not fit the blob store of the presentation.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage AddFile(string path, AddImageOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        options = Validate(options);
        string fullPath = Path.GetFullPath(path);
        BlobStore store = _presentation.Blobs;
        if (options.Access == SourceAccess.LoadIntoMemory)
        {
            using var file = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            return Add(file, options);
        }

        return AddSource(PackageSource.Open(fullPath, options.Access, store), options, options.Access == SourceAccess.KeepOpen ? fullPath : null);
    }

    /// <summary>Finds an image by the identity of its bytes (FR-IMG-046).</summary>
    /// <param name="id">The SHA-256 identity.</param>
    /// <returns>The image, or <see langword="null"/> when the collection has no image with the identity.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage? Find(BlobId id)
    {
        if (id.IsDefault)
        {
            return null;
        }

        BlobStore store = _presentation.Blobs;
        PresentationImage? image;
        lock (_gate)
        {
            if (!_known.TryGetValue(id, out image) && !store.Contains(id))
            {
                // The identity can be that of a loaded image that nobody has read; nothing but the bytes of all of them tells.
                foreach (long length in _pending.Keys.ToArray())
                {
                    ResolvePendingLocked(length);
                }

                if (!_known.TryGetValue(id, out image))
                {
                    return null;
                }
            }

            image ??= GetOrCreateLocked(id);
        }

        return IsMember(image) ? image : null;
    }

    /// <summary>
    /// Finds an image by its text reference (FR-IMG-046): the 64 hexadecimal digits of its identity, or <c>image:</c> followed by at least eight hexadecimal digits that
    /// start the identity of exactly one image, such as <see cref="PresentationImage.Ref"/>.
    /// </summary>
    /// <param name="imageRef">The reference; hexadecimal digits are accepted in either case.</param>
    /// <returns>The image, or <see langword="null"/> when the text is not such a reference, matches no image, or its prefix matches several images.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="imageRef"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public PresentationImage? Find(string imageRef)
    {
        ArgumentNullException.ThrowIfNull(imageRef);
        ReadOnlySpan<char> text = imageRef;
        bool isRef = text.StartsWith(RefPrefix, StringComparison.Ordinal);
        ReadOnlySpan<char> digits = isRef ? text[RefPrefix.Length..] : text;
        if (BlobId.TryParse(digits, out BlobId id))
        {
            return Find(id);
        }

        if (!isRef || digits.Length is < MinRefDigits or >= BlobId.HexLength || !IsHex(digits))
        {
            return null;
        }

        PresentationImage? match = null;
        foreach (PresentationImage image in TakeSnapshot().Members)
        {
            if (TryGetId(image, out BlobId imageId) && imageId.HasHexPrefix(digits))
            {
                if (match is not null)
                {
                    return null;
                }

                match = image;
            }
        }

        return match;
    }

    /// <summary>
    /// Makes everything that uses <paramref name="oldImage"/> use <paramref name="newImage"/> instead, as one change of the presentation (FR-IMG-049, spec 14 section 6.2.3): the
    /// picture frames, the shape and background picture fills and the relationships of preserved content. Crops, fill modes, image effects and every other property are kept.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Presentation.Version"/> increases by one, or not at all when nothing uses <paramref name="oldImage"/>. Afterwards <paramref name="oldImage"/> has no usages;
    /// it stays in the collection until it is removed, and an unused image is not written. The change can be undone as one step of an agent transaction, except the
    /// relationships of preserved content.
    /// </para>
    /// </remarks>
    /// <param name="oldImage">An image of this collection.</param>
    /// <param name="newImage">The image to use instead, an image of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="oldImage"/> or <paramref name="newImage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">One of the images is not in this collection. Nothing changes.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public void ReplaceEverywhere(PresentationImage oldImage, PresentationImage newImage)
    {
        ArgumentNullException.ThrowIfNull(oldImage);
        ArgumentNullException.ThrowIfNull(newImage);
        ThrowIfForeign(oldImage, nameof(oldImage));
        ThrowIfForeign(newImage, nameof(newImage));
        if (!IsMember(newImage))
        {
            throw new ArgumentException("The image " + newImage.ShortRef() + " is not in the image collection of the presentation (it was removed).", nameof(newImage));
        }

        if (ReferenceEquals(oldImage, newImage))
        {
            return;
        }

        IReadOnlyList<ImageUsage> usages = TakeSnapshot().UsagesOf(oldImage);
        if (usages.Count == 0)
        {
            return;
        }

        ImageReference old = oldImage.Reference;
        ImageReference replacement = newImage.Reference;
        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            var visited = new HashSet<(ModelNode Node, ImageUsageKind Kind)>();
            foreach (ImageUsage usage in usages)
            {
                if (!visited.Add((usage.Node, usage.Kind)))
                {
                    // Another handle of the same blip; the first visit replaced all of them.
                    continue;
                }

                switch (usage.Kind)
                {
                    case ImageUsageKind.Picture:
                        var frame = (PictureFrame)usage.Node;
                        frame.Fill = ImageHandles.Replace(frame.Fill, old, replacement);
                        break;
                    case ImageUsageKind.ShapeFill when usage.Node is TableCell cell:
                        cell.Format.Fill = cell.Format.Fill is { } cellFill ? ImageHandles.Replace(cellFill, old, replacement) : null;
                        break;
                    case ImageUsageKind.ShapeFill when usage.Node is Table table:
                        table.Background = table.Background is { } fill ? ImageHandles.Replace(fill, old, replacement) : null;
                        table.Effects = ImageHandles.Replace(table.Effects, old, replacement);
                        break;
                    case ImageUsageKind.ShapeFill:
                        var shape = (Shape)usage.Node;
                        if (ImageUsageTracker.GetFormatFill(shape) is { } formatFill)
                        {
                            SetFormatFill(shape, ImageHandles.Replace(formatFill, old, replacement));
                        }

                        if (ImageUsageTracker.GetFormatEffects(shape) is { } formatEffects)
                        {
                            SetFormatEffects(shape, ImageHandles.Replace(formatEffects, old, replacement));
                        }

                        break;
                    case ImageUsageKind.Background:
                        SlideBackground background = ((SlideBase)usage.Node).Background;
                        background.Properties = ImageHandles.Replace(background.Properties!, old, replacement);
                        break;
                    case ImageUsageKind.Preserved:
                        RetargetPreserved(usage.Node, old, replacement);

                        // The list of preserved uses is not a field of a node, so an open transaction learns that it cannot undo this part.
                        stamp.Record(ChangeKind.Property, _presentation, null);
                        break;
                    default:
                        throw new InvalidOperationException("The image usage kind " + usage.Kind + " has no replacement rule.");
                }
            }
        }
        finally
        {
            stamp.EndBatch(_presentation, changed: false);
        }
    }

    /// <summary>Removes an image that nothing uses (FR-IMG-048).</summary>
    /// <param name="image">The image.</param>
    /// <returns><see langword="true"/> when the image was removed; <see langword="false"/> and nothing changes when it is used or is not in this collection.</returns>
    /// <remarks>Handles to the image become stale: <see cref="ImageReference.TryResolve"/> then returns <see langword="false"/>. The bytes stay in the blob store until the presentation is disposed, but a save does not write them.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public bool Remove(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!ReferenceEquals(image.Owner, this) || GetUsages(image).Count > 0)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_registeredSet.Remove(image))
            {
                return false;
            }

            _registered.Remove(image);
            _stateStamp++;
            return true;
        }
    }

    /// <summary>Removes every image that nothing uses (FR-IMG-048); a save leaves unused images out anyway.</summary>
    /// <returns>The number of images removed.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public int RemoveUnused()
    {
        Snapshot snapshot = TakeSnapshot();
        lock (_gate)
        {
            int removed = _registered.RemoveAll(image => !snapshot.IsUsed(image));
            if (removed > 0)
            {
                _registeredSet.Clear();
                _registeredSet.UnionWith(_registered);
                _stateStamp++;
            }

            return removed;
        }
    }

    // ---- The seams of the readers, of import and of the model ----

    /// <summary>
    /// Registers an image of a loaded file whose bytes the blob store holds already ( spec 14 section 6.2.1), without reading them: the image becomes a member of the
    /// collection, with or without usages, and remembers the part and the content type. Registering the same bytes again adds the part name to the same image.
    /// </summary>
    /// <param name="id">The identity of the bytes.</param>
    /// <param name="contentType">The content type the package declares for the part, or <see langword="null"/>; the first one is kept.</param>
    /// <param name="partName">The name of the part, or <see langword="null"/>.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ArgumentException"><paramref name="id"/> is default, or the blob store does not hold the bytes.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal PresentationImage RegisterLoaded(BlobId id, string? contentType = null, string? partName = null)
    {
        if (id.IsDefault || !_presentation.Blobs.Contains(id))
        {
            throw new ArgumentException("The blob store of the presentation does not hold the image.", nameof(id));
        }

        PresentationImage image = Register(id);
        image.AddSource(partName, contentType);
        return image;
    }

    /// <summary>
    /// Registers an image of a loaded file that nobody has read (FR-IMG-051, spec 14 section 6.2.1). Its identity stays unmade unless an image of the same size is registered,
    /// before or after it: then the identities of both are made, and equal ones give one image that remembers every part. Damaged content is an image of its own.
    /// </summary>
    /// <param name="content">The content of the image; registering the same object again gives the same image.</param>
    /// <param name="contentType">The content type the package declares for the part, or <see langword="null"/>; the first one is kept for the image.</param>
    /// <param name="partName">The name of the part, or <see langword="null"/>.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal PresentationImage RegisterLoaded(DeferredImage content, string? contentType = null, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        ThrowIfDisposed();
        PresentationImage? image;
        lock (_gate)
        {
            if (!_byDeferred.TryGetValue(content, out image))
            {
                if (_lengths.Contains(content.Length))
                {
                    // Only the digest tells whether images of one size are the same image.
                    ResolvePendingLocked(content.Length);
                    bool readable = content.TryGetId(out BlobId id);
                    if (!readable || !_known.TryGetValue(id, out image))
                    {
                        image = new PresentationImage(this, content);
                        if (readable)
                        {
                            _known.Add(id, image);
                        }
                    }
                }
                else
                {
                    image = new PresentationImage(this, content);
                    _pending.Add(content.Length, image);
                    _lengths.Add(content.Length);
                }

                _byDeferred.Add(content, image);
                _stateStamp++;
            }

            RegisterLocked(image);
        }

        image.AddSource(partName, contentType);
        return image;
    }

    /// <summary>
    /// Records that preserved content of a node refers to an image through a relationship (FR-IMG-047, SR-IMG-043), for example the <c>v:imagedata</c> of a kept VML drawing.
    /// The use counts while the node belongs to the presentation. The readers of the preserved content call it.
    /// </summary>
    /// <param name="id">The identity of the image.</param>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is default, or <paramref name="relationshipId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="relationshipId"/> is <see langword="null"/>.</exception>
    internal void AddPreservedUsage(BlobId id, ModelNode owner, string relationshipId)
    {
        AddPreservedUsage(new ImageReference(id), owner, relationshipId);
    }

    /// <summary>Records that preserved content of a node refers to an image through a relationship, as <see cref="AddPreservedUsage(BlobId, ModelNode, string)"/> does, without making the identity of the image.</summary>
    /// <param name="image">The handle of the image.</param>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    /// <exception cref="ArgumentException"><paramref name="image"/> is default, or <paramref name="relationshipId"/> is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="owner"/> or <paramref name="relationshipId"/> is <see langword="null"/>.</exception>
    internal void AddPreservedUsage(ImageReference image, ModelNode owner, string relationshipId)
    {
        ArgumentNullException.ThrowIfNull(owner);
        ArgumentException.ThrowIfNullOrEmpty(relationshipId);
        if (image.IsDefault)
        {
            throw new ArgumentException("The image reference must not be the default value, which refers to no image.", nameof(image));
        }

        _usage.AddPreserved(image, owner, relationshipId);
    }

    /// <summary>
    /// Records the preserved uses of a node for a clone of it (FR-IMG-047, SR-IMG-043): the clone refers to the same images through the same relationships, so the images stay
    /// in use when the original is deleted. Cloning a slide, a shape, a table or a group calls it once for every pair of a node and its clone that keeps preserved content;
    /// the model uses need no call, because a clone that is inserted is found by the walk like every other node.
    /// </summary>
    /// <param name="source">A node of this presentation.</param>
    /// <param name="clone">The node that was cloned from it.</param>
    /// <returns>The number of uses that the clone has now and had not before; 0 when <paramref name="source"/> keeps no preserved content that refers to an image.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="clone"/> is <see langword="null"/>.</exception>
    internal int CopyPreservedUsages(ModelNode source, ModelNode clone)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(clone);
        return _usage.CopyPreserved(source, clone);
    }

    /// <summary>Gets the image that preserved content of a node refers to now: the one that was recorded for the relationship, which <see cref="ReplaceEverywhere"/> may have replaced.</summary>
    /// <param name="owner">The node that keeps the preserved content.</param>
    /// <param name="relationshipId">The relationship identifier in the preserved content.</param>
    /// <param name="read">The image that the relationship led to when the content was read.</param>
    /// <returns>The image; <paramref name="read"/> when no use is recorded.</returns>
    internal ImageReference GetPreservedImage(ModelNode owner, string relationshipId, ImageReference read)
    {
        return _usage.GetPreserved(owner, relationshipId, read);
    }

    /// <summary>
    /// Takes an image of another presentation into this collection by its identity (FR-IMG-052): the image this collection has with the same bytes, or a copy of the bytes.
    /// The importer of nodes calls it for every image that an imported node refers to; the identity does not change, so the handles of the node stay valid.
    /// </summary>
    /// <param name="image">An image of another presentation, or of this one.</param>
    /// <returns>The image of this collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The bytes do not fit the blob store of the presentation.</exception>
    /// <exception cref="ObjectDisposedException">One of the presentations has been disposed.</exception>
    internal PresentationImage Import(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (ReferenceEquals(image.Owner, this))
        {
            lock (_gate)
            {
                RegisterLocked(image);
            }

            return image;
        }

        BlobStore store = _presentation.Blobs;
        if (!store.Contains(image.Id))
        {
            using Stream content = image.OpenRead();
            store.Add(content);
        }

        PresentationImage own = Register(image.Id, image.Format);
        own.AddSource(null, image.DeclaredContentType);
        return own;
    }

    /// <summary>
    /// Finds the image of a handle that a model node of this presentation holds: the node uses the image, so it is a member of the collection exactly when the blob store
    /// holds its bytes or the load registered it. Unlike <see cref="Find(ImageReference)"/> it never walks the model, and it makes no identity of an image of this presentation.
    /// </summary>
    /// <param name="reference">The handle.</param>
    /// <returns>The image, or <see langword="null"/> for a stale handle (FR-IMG-003).</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal PresentationImage? FindForUse(ImageReference reference)
    {
        BlobStore store = _presentation.Blobs;
        if (reference.IsDefault)
        {
            return null;
        }

        if (reference.Deferred is { } deferred)
        {
            lock (_gate)
            {
                if (_byDeferred.TryGetValue(deferred, out PresentationImage? image))
                {
                    return image;
                }
            }
        }

        BlobId id = reference.Id;
        return store.Contains(id) ? GetOrCreate(id) : null;
    }

    /// <summary>Finds the image that a handle denotes when it is a member of the collection, without making the identity of an image of this presentation.</summary>
    /// <param name="reference">The handle.</param>
    /// <returns>The image, or <see langword="null"/> for a stale handle (FR-IMG-003).</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal PresentationImage? Find(ImageReference reference)
    {
        return FindForUse(reference) is { } image && IsMember(image) ? image : null;
    }

    /// <summary>Lists every handle that the document holds, with its image, in the document order of the collection; a handle is listed once for each use, and stale handles are left out.</summary>
    /// <param name="includeLayers">Whether the original images of image layers are listed; a save that discards editing data does not write them (SR-IMG-016).</param>
    /// <returns>The handles. A handle carries the part name that its own reference was read from, also when images of several parts became one.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal IReadOnlyList<(ImageReference Reference, PresentationImage Image)> ListUsedHandles(bool includeLayers = true)
    {
        var handles = new List<(ImageReference Reference, PresentationImage Image)>();
        foreach ((ImageReference reference, ImageUsage usage) in EnumerateUses())
        {
            if ((includeLayers || usage.Role != ImageUsageRole.LayerOriginal) && FindForUse(reference) is { } image)
            {
                handles.Add((reference, image));
            }
        }

        return handles;
    }

    /// <summary>Lists every use of an image by the document with the image, in the document order of the collection; stale handles are left out.</summary>
    /// <returns>The uses.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal IReadOnlyList<(PresentationImage Image, ImageUsage Usage)> ListUses()
    {
        var uses = new List<(PresentationImage Image, ImageUsage Usage)>();
        foreach ((ImageReference reference, ImageUsage usage) in EnumerateUses())
        {
            if (FindForUse(reference) is { } image)
            {
                uses.Add((image, usage));
            }
        }

        return uses;
    }

    /// <summary>Gets the uses of an image in document order.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The uses; empty when nothing uses the image.</returns>
    internal IReadOnlyList<ImageUsage> GetUsages(PresentationImage image)
    {
        return TakeSnapshot().UsagesOf(image);
    }

    /// <summary>Fails when the presentation has been disposed.</summary>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    internal void ThrowIfDisposed()
    {
        _ = _presentation.Blobs;
    }

    /// <summary>Gets the reference of an image of this collection (FR-IMG-045): the shortest unique prefix of at least eight digits.</summary>
    /// <param name="image">The image.</param>
    /// <returns>The reference; the eight-digit one for an image that is not a member.</returns>
    internal string GetRef(PresentationImage image)
    {
        Snapshot snapshot = TakeSnapshot();
        int digits = snapshot.IsMember(image) ? snapshot.GetRefDigits(image) : MinRefDigits;
        return RefPrefix + image.Id.ToHexPrefix(digits);
    }

    /// <summary>Closes the files and deletes the temporary copies that added images read from; the presentation calls it when it is disposed, before it disposes the blob store.</summary>
    internal void ReleaseSources()
    {
        PackageSource[] sources;
        lock (_gate)
        {
            sources = [.. _sources];
            _sources.Clear();
        }

        foreach (PackageSource source in sources)
        {
            source.Dispose();
        }
    }

    /// <summary>Gets the blob source of an image of this collection.</summary>
    /// <param name="id">The identity of the image.</param>
    /// <returns>The source.</returns>
    internal IBlobSource GetSource(BlobId id)
    {
        return _presentation.Blobs.Get(id);
    }

    // ---- Implementation ----

    private static AddImageOptions Validate(AddImageOptions? options)
    {
        options ??= AddImageOptions.Default;
        if (!Enum.IsDefined(options.Access))
        {
            throw new ArgumentOutOfRangeException(nameof(options), options.Access, "AddImageOptions.Access is not a source access mode.");
        }

        return options;
    }

    private static void ThrowIfRejected(ImageFormat format, AddImageOptions options)
    {
        if (format == ImageFormat.Unknown && options.ValidateHeader)
        {
            ThrowUnknownFormat();
        }
    }

    // Reads the bytes that decide the format and puts a seekable stream back where it was.
    private static ImageFormat PeekFormat(Stream stream)
    {
        long origin = stream.Position;
        byte[] buffer = ArrayPool<byte>.Shared.Rent(FormatHeadBytes);
        try
        {
            int read = stream.ReadAtLeast(buffer.AsSpan(0, FormatHeadBytes), FormatHeadBytes, throwOnEndOfStream: false);
            return ImageSniffer.DetectFormat(buffer.AsSpan(0, read));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
            stream.Position = origin;
        }
    }

    private static bool IsHex(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    [DoesNotReturn]
    private static void ThrowUnknownFormat()
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        DiagnosticsOptions.Default.CreateReporter().ReportAndThrow(
            descriptor,
            new UnsupportedFormatException(descriptor.Code, "The data is not an image of a format that PowerSharp recognizes; set AddImageOptions.ValidateHeader to false to add it anyway."));
    }

    // Registers the content of an open source (a temporary copy or an open file) as a blob that reads from it. The collection owns the source from then on.
    private PresentationImage AddSource(PackageSource source, AddImageOptions options, string? path)
    {
        bool kept = false;
        try
        {
            ImageFormat format;
            BlobId id;
            using (Stream content = source.OpenRead())
            {
                format = PeekFormat(content);
                ThrowIfRejected(format, options);
                id = BlobId.Compute(content);
            }

            BlobStore store = _presentation.Blobs;
            if (!store.Contains(id))
            {
                Func<Stream> open = path is null ? source.OpenRead : SourceGuard.ForFile(path, source.Length).Guard(source.OpenRead);
                store.AddRange(id, open, 0, source.Length);
                lock (_gate)
                {
                    _sources.Add(source);
                }

                kept = true;
            }

            return Register(id, format);
        }
        finally
        {
            if (!kept)
            {
                source.Dispose();
            }
        }
    }

    private void ThrowIfForeign(PresentationImage image, string parameterName)
    {
        if (!ReferenceEquals(image.Owner, this))
        {
            throw new ArgumentException("The image " + image.ShortRef() + " belongs to another presentation; add its bytes to this one first.", parameterName);
        }
    }

    // The identity of an image, or false for a loaded image whose content is damaged: it equals no other image.
    private static bool TryGetId(PresentationImage image, out BlobId id)
    {
        if (image.Deferred is { } deferred)
        {
            return deferred.TryGetId(out id);
        }

        id = image.Id;
        return true;
    }

    private bool IsMember(PresentationImage image)
    {
        lock (_gate)
        {
            if (_registeredSet.Contains(image))
            {
                return true;
            }
        }

        return TakeSnapshot().IsMember(image);
    }

    private PresentationImage GetOrCreate(BlobId id)
    {
        lock (_gate)
        {
            return GetOrCreateLocked(id);
        }
    }

    // The image of bytes that the blob store holds.
    private PresentationImage GetOrCreateLocked(BlobId id)
    {
        if (_known.TryGetValue(id, out PresentationImage? image))
        {
            return image;
        }

        // A loaded image of the same size that nobody has read can be the same image.
        long length = GetSource(id).Length;
        ResolvePendingLocked(length);
        if (!_known.TryGetValue(id, out image))
        {
            image = new PresentationImage(this, id, null);
            _known.Add(id, image);
            _lengths.Add(length);
        }

        return image;
    }

    // Makes the identity of the loaded image of a size, if one has none, so that it is found by it. The content is read under the lock, which happens once for an image.
    private void ResolvePendingLocked(long length)
    {
        if (_pending.TryGetValue(length, out PresentationImage? image))
        {
            if (TryGetId(image, out BlobId id))
            {
                _known.TryAdd(id, image);
            }

            _pending.Remove(length);
        }
    }

    private PresentationImage Register(BlobId id, ImageFormat? format = null)
    {
        PresentationImage image;
        lock (_gate)
        {
            image = GetOrCreateLocked(id);
            RegisterLocked(image);
        }

        if (format is { } known)
        {
            image.SetFormatIfUnknown(known);
        }

        return image;
    }

    private void RegisterLocked(PresentationImage image)
    {
        if (_registeredSet.Add(image))
        {
            _registered.Add(image);
            _stateStamp++;
        }
    }

    private void RetargetPreserved(ModelNode owner, ImageReference old, ImageReference replacement)
    {
        _usage.RetargetPreserved(owner, old, replacement);
    }

    // The members and usages of the collection. They come from the walk over the document that the tracker keeps for the version of the presentation, so the snapshot is kept
    // as long as the walk is the same instance and the collection itself has not changed: an image that was added or removed, a content that was registered, a blob that
    // was stored (which can make a handle of the model that was stale a handle of a member). While a change batch is open the tracker walks every time, so nothing is kept.
    private Snapshot TakeSnapshot()
    {
        ThrowIfDisposed();
        ImageUses walk = _usage.GetUses();
        int blobs = _presentation.Blobs.Count;
        long stamp;
        lock (_gate)
        {
            stamp = _stateStamp;
        }

        Snapshot? kept = Volatile.Read(ref _snapshot);
        if (kept is not null && ReferenceEquals(kept.Walk, walk) && kept.StateStamp == stamp && kept.BlobCount == blobs)
        {
            return kept;
        }

        var usages = new Dictionary<PresentationImage, List<ImageUsage>>();
        var members = new List<PresentationImage>();
        foreach ((ImageReference reference, ImageUsage usage) in walk.Items)
        {
            if (FindForUse(reference) is not { } image)
            {
                // A stale handle: the presentation does not hold the image (FR-IMG-003).
                continue;
            }

            if (!usages.TryGetValue(image, out List<ImageUsage>? list))
            {
                list = [];
                usages.Add(image, list);
                members.Add(image);
            }

            list.Add(usage);
        }

        lock (_gate)
        {
            // The registered images were read for the stamp above; a later change makes the next read build again.
            foreach (PresentationImage image in _registered)
            {
                if (!usages.ContainsKey(image))
                {
                    members.Add(image);
                }
            }
        }

        var made = new Snapshot(walk, stamp, blobs, members, usages);
        if (!_presentation.VersionStamp.InBatch)
        {
            Volatile.Write(ref _snapshot, made);
        }

        return made;
    }

    // Every use of an image by the document in document order, with the handle it holds.
    private (ImageReference Reference, ImageUsage Usage)[] EnumerateUses()
    {
        return _usage.GetUses().Items;
    }

    private static void SetFormatEffects(Shape shape, EffectProperties? effects)
    {
        switch (shape)
        {
            case PictureFrame picture:
                picture.Format.Effects = effects;
                break;
            case AutoShape autoShape:
                autoShape.Format.Effects = effects;
                break;
            case Connector connector:
                connector.Format.Effects = effects;
                break;
            case GroupShape group:
                group.Format.Effects = effects;
                break;
        }
    }

    private static void SetFormatFill(Shape shape, Fill fill)
    {
        switch (shape)
        {
            case PictureFrame picture:
                picture.Format.Fill = fill;
                break;
            case AutoShape autoShape:
                autoShape.Format.Fill = fill;
                break;
            case Connector connector:
                connector.Format.Fill = fill;
                break;
            case GroupShape group:
                group.Format.Fill = fill;
                break;
        }
    }

    private sealed class Snapshot(
        ImageUses walk,
        long stateStamp,
        int blobCount,
        List<PresentationImage> members,
        Dictionary<PresentationImage, List<ImageUsage>> usages)
    {
        private readonly HashSet<PresentationImage> _memberSet = [.. members];
        private Dictionary<PresentationImage, int>? _refDigits;
        private readonly Dictionary<PresentationImage, IReadOnlyList<ImageUsage>> _lists = usages.ToDictionary(static pair => pair.Key, static pair => (IReadOnlyList<ImageUsage>)pair.Value.AsReadOnly());

        public ImageUses Walk => walk;

        public long StateStamp => stateStamp;

        public int BlobCount => blobCount;

        public IReadOnlyList<PresentationImage> Members => members;

        public bool IsMember(PresentationImage image)
        {
            return _memberSet.Contains(image);
        }

        public bool IsUsed(PresentationImage image)
        {
            return _lists.ContainsKey(image);
        }

        public IReadOnlyList<ImageUsage> UsagesOf(PresentationImage image)
        {
            return _lists.TryGetValue(image, out IReadOnlyList<ImageUsage>? list) ? list : s_noUsages;
        }

        // The number of hexadecimal digits of the reference of a member (FR-IMG-045): eight, or one more than the longest prefix that the member shares with another one. The
        // members are sorted once, so a neighbour in the order shares the longest prefix, and every reference after the first costs a lookup. A member whose content is damaged
        // has no identity and shares none.
        public int GetRefDigits(PresentationImage image)
        {
            Dictionary<PresentationImage, int> digits = Volatile.Read(ref _refDigits) ?? BuildRefDigits();
            return digits.TryGetValue(image, out int count) ? count : MinRefDigits;
        }

        private Dictionary<PresentationImage, int> BuildRefDigits()
        {
            var identified = new List<(string Hex, PresentationImage Image)>(members.Count);
            foreach (PresentationImage member in members)
            {
                if (TryGetId(member, out BlobId id))
                {
                    identified.Add((id.ToHexPrefix(BlobId.HexLength), member));
                }
            }

            identified.Sort(static (left, right) => string.CompareOrdinal(left.Hex, right.Hex));
            var result = new Dictionary<PresentationImage, int>(identified.Count);
            for (int i = 0; i < identified.Count; i++)
            {
                int shared = 0;
                if (i > 0)
                {
                    shared = identified[i].Hex.AsSpan().CommonPrefixLength(identified[i - 1].Hex);
                }

                if (i + 1 < identified.Count)
                {
                    shared = Math.Max(shared, identified[i].Hex.AsSpan().CommonPrefixLength(identified[i + 1].Hex));
                }

                result.Add(identified[i].Image, Math.Max(MinRefDigits, shared + 1));
            }

            return Interlocked.CompareExchange(ref _refDigits, result, null) ?? result;
        }
    }
}
