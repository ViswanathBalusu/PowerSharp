// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Formats.Pptx.Pictures;

/// <summary>
/// Plans the image parts of a save (spec 14 sections 4.2 and 6.2.2, SR-IMG-013, SR-IMG-020 to SR-IMG-027, FR-IMG-076): which part every image handle of the presentation is written
/// to, its name and content type, and its bytes. One writer serves one save; the part writers take their blip hosts from <see cref="CreateHost"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Parts.</b> With <see cref="ImageDeduplication.PreserveParts"/> a handle that was read from a part is written to that part, with its name, declared content type and bytes,
/// also when another part holds the same bytes; a handle that was made in the session goes to one part for each image, a loaded one when the image has one. With
/// <see cref="ImageDeduplication.Full"/> every image has one part: the loaded part that is met first in document order, or a new one; every other loaded part that is
/// merged into it is reported with PS1419.
/// </para>
/// <para>
/// <b>Names.</b> A new part is <c>/ppt/media/image{N}.{ext}</c> with the number of the shared <see cref="PartNameAllocator"/>, which the charts use for their images too, and the
/// extension and content type of the sniffed format (<c>bin</c> and <c>application/octet-stream</c> when no format is recognized). <c>PartNaming.Normalize</c> renumbers
/// the parts of the whole package afterwards.
/// </para>
/// <para>
/// <b>Used images only.</b> The constructor plans the images that the document uses, in document order; <see cref="GetPart"/> adds an image that only an owner outside that walk
/// refers to (a chart, for example) when it is asked for. An image that nothing refers to has no part (SR-IMG-024). Planning a loaded part does not read it: its bytes are asked for only when
/// the part cannot be copied from the source package.
/// </para>
/// </remarks>
internal sealed class ImagePartWriter
{
    private static readonly IBlobSource s_empty = new EmptyBlob();

    private readonly Presentation _presentation;
    private readonly PartNameAllocator _names;
    private readonly ImageDeduplication _mode;
    private readonly DiagnosticsReporter _diagnostics;

    // The written parts in the order they were planned, and how to find one: by its name, by the loaded part it comes from, and the one of an image that session handles use.
    private readonly List<PartPlanEntry> _entries = [];
    private readonly Dictionary<PartName, IBlobSource> _content = [];
    private readonly Dictionary<PartName, PartName> _bySource = [];
    private readonly Dictionary<PresentationImage, PartName> _byImage = [];

    /// <summary>Initializes the writer and plans the images that the document uses.</summary>
    /// <param name="presentation">The presentation that is saved.</param>
    /// <param name="names">The part names of the save. The names of loaded parts that are kept are reserved here when the caller did not.</param>
    /// <param name="mode">How parts with the same bytes are shared (<see cref="PptxSaveOptions.ImageDeduplication"/>).</param>
    /// <param name="diagnostics">The reporter of the save.</param>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public ImagePartWriter(Presentation presentation, PartNameAllocator names, ImageDeduplication mode, DiagnosticsReporter diagnostics)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(diagnostics);
        _presentation = presentation;
        _names = names;
        _mode = mode;
        _diagnostics = diagnostics;

        IReadOnlyList<(ImageReference Reference, PresentationImage Image)> handles = presentation.Images.ListUsedHandles();
        foreach ((ImageReference reference, PresentationImage image) in handles)
        {
            // Every kept name is taken before the first new one is chosen.
            if (FindSource(image, reference.PartName) is { } source)
            {
                _ = _names.Reserve(PartName.Parse(source.Name));
            }
        }

        foreach ((ImageReference reference, PresentationImage image) in handles)
        {
            _ = Plan(image, reference.PartName);
        }
    }

    /// <summary>Gets the image parts of the save so far, in the order they were planned. A part that no written relationship leads to is dropped by <see cref="PartPlan"/>.</summary>
    public ImmutableArray<PartPlanEntry> Entries => [.. _entries];

    /// <summary>Creates the blip host of a part that is written; it makes or reuses the image relationships of that part (SR-IMG-013, SR-IMG-025 to SR-IMG-027).</summary>
    /// <param name="relationships">The relationships of the part that is written.</param>
    /// <returns>The host.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>.</exception>
    public RelationshipBlipWriteHost CreateHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipWriteHost(relationships, GetPart);
    }

    /// <summary>Gets the part that an image handle is written to, and plans it when no handle asked for it before.</summary>
    /// <param name="reference">The handle.</param>
    /// <returns>The name of the part in the saved package, or <see langword="null"/> for a stale handle, whose image is not written (FR-IMG-003).</returns>
    public PartName? GetPart(ImageReference reference)
    {
        return _presentation.Images.FindForUse(reference) is { } image ? Plan(image, reference.PartName) : null;
    }

    /// <summary>
    /// Gets the part that holds the image of a loaded part in this save, for the relationships of preserved content, which name the loaded part.
    /// </summary>
    /// <param name="loaded">The name of the loaded part.</param>
    /// <returns>The name of the part in the saved package, or <see langword="null"/> when no image of the presentation was read from the part.</returns>
    public PartName? GetWrittenPart(PartName loaded)
    {
        if (_bySource.TryGetValue(loaded, out PartName written))
        {
            return written;
        }

        foreach (PresentationImage image in _presentation.Images)
        {
            if (FindExact(image, loaded.Value) is not null)
            {
                return Plan(image, loaded.Value);
            }
        }

        return null;
    }

    /// <summary>
    /// Adds the image parts without content of the load (<see cref="ImagePartReader.EmptyParts"/>), so that a relationship to one that a part writer keeps
    /// (<see cref="IBlipWriteHost.KeepUnresolvedRelationship"/>) still has its target (SR-IMG-011).
    /// </summary>
    /// <param name="parts">The parts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="parts"/> is <see langword="null"/>.</exception>
    public void KeepEmptyParts(IEnumerable<RegisteredBinaryPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        foreach (RegisteredBinaryPart part in parts)
        {
            if (part.Kind == PartKind.Image && !_bySource.ContainsKey(part.Name) && !_content.ContainsKey(part.Name))
            {
                _ = _names.Reserve(part.Name);
                Add(part.Name, part.ContentType, part.Name, s_empty);
            }
        }
    }

    /// <summary>Gets the bytes of a planned image part, exactly as they were loaded or added (SR-IMG-022, FR-IMG-050).</summary>
    /// <param name="part">The name of the part in the saved package.</param>
    /// <param name="content">The bytes. Opening them reads a loaded image that nobody has read yet.</param>
    /// <returns><see langword="true"/> when the part is one of <see cref="Entries"/>.</returns>
    public bool TryGetContent(PartName part, [NotNullWhen(true)] out IBlobSource? content)
    {
        return _content.TryGetValue(part, out content);
    }

    // The loaded part that a handle is written back to, when its image has one: the part the handle was read from, or else the first one.
    private static ImageSourcePart? FindSource(PresentationImage image, string? partName)
    {
        if (partName is not null && FindExact(image, partName) is { } own)
        {
            return own;
        }

        IReadOnlyList<ImageSourcePart> sources = image.SourceParts;
        return sources.Count > 0 ? sources[0] : null;
    }

    private static ImageSourcePart? FindExact(PresentationImage image, string partName)
    {
        foreach (ImageSourcePart source in image.SourceParts)
        {
            if (string.Equals(source.Name, partName, StringComparison.OrdinalIgnoreCase))
            {
                return source;
            }
        }

        return null;
    }

    private PartName Plan(PresentationImage image, string? partName)
    {
        bool planned = _byImage.TryGetValue(image, out PartName part);
        bool isOwnPart = partName is not null && FindExact(image, partName) is not null;
        if (planned && !isOwnPart)
        {
            return part;
        }

        if (FindSource(image, partName) is not { } source)
        {
            PartName added = PlanNew(image);
            _byImage.Add(image, added);
            return added;
        }

        var loaded = PartName.Parse(source.Name);
        if (_bySource.TryGetValue(loaded, out PartName existing))
        {
            return existing;
        }

        if (planned && _mode == ImageDeduplication.Full)
        {
            _bySource.Add(loaded, part);
            _diagnostics.Report(DiagnosticDescriptors.DuplicateImagePartsMerged, new DiagnosticLocation(PartName: source.Name));
            return part;
        }

        PartName name = loaded;
        if (_content.ContainsKey(loaded))
        {
            // A new part took the name before anybody asked for this one.
            name = _names.Allocate(PartKind.Image, GetExtension(loaded));
        }
        else
        {
            _ = _names.Reserve(loaded);
        }

        // The declaration of the file is kept, also when it does not name the format of the bytes (SR-IMG-022).
        Add(name, string.IsNullOrEmpty(source.ContentType) ? image.ContentType : source.ContentType, loaded, new ImageBlob(image));
        _bySource.Add(loaded, name);
        _byImage.TryAdd(image, name);
        return name;
    }

    private PartName PlanNew(PresentationImage image)
    {
        ImageFormat format = image.Format;
        PartName name = _names.Allocate(PartKind.Image, ImageSniffer.GetFileExtension(format));
        string contentType = format == ImageFormat.Unknown ? image.ContentType : ImageSniffer.GetContentType(format);
        Add(name, contentType, null, new ImageBlob(image));
        return name;
    }

    private void Add(PartName name, string contentType, PartName? source, IBlobSource content)
    {
        _entries.Add(new PartPlanEntry(new PlannedPart(name, contentType, []) { Source = source }, PartKind.Image));
        _content.Add(name, content);
    }

    private static string GetExtension(PartName name)
    {
        return Path.GetExtension(name.Value).TrimStart('.');
    }

    // The bytes of an image, asked for only when the part is written and not copied from the source package.
    private sealed class ImageBlob(PresentationImage image) : IBlobSource
    {
        public long Length => image.ByteLength;

        public Stream OpenRead()
        {
            return image.OpenRead();
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            return image.Owner.GetSource(image.Id).TryGetMemory(out memory);
        }
    }

    private sealed class EmptyBlob : IBlobSource
    {
        public long Length => 0;

        public Stream OpenRead()
        {
            return Stream.Null;
        }

        public bool TryGetMemory(out ReadOnlyMemory<byte> memory)
        {
            memory = default;
            return true;
        }
    }
}
