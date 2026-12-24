

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;

namespace PowerSharp
{
    /// <content>The embedded media (spec 15 section 4.2).</content>
    public sealed partial class Presentation
    {
        private MediaAssetCollection? _media;

        // For lint rules: the bytes of the embedded media. It neither keeps nor updates a collection, because reading must not change the presentation.
        internal long SumMediaBytes()
        {
            return (Volatile.Read(ref _media) ?? new MediaAssetCollection(this)).SumBytes();
        }

        /// <summary>Gets the media if the collection was created, without creating it.</summary>
        internal MediaAssetCollection? MediaOrNull => Volatile.Read(ref _media);

        /// <summary>
        /// Gets the embedded audio and video of the presentation, each content once (FR-MED-001): the media parts of the loaded file, the sounds of
        /// hyperlinks and what <see cref="MediaAssetCollection.Add(ReadOnlyMemory{byte}, string?, string?)"/> added.
        /// </summary>
        public MediaAssetCollection Media
        {
            get
            {
                MediaAssetCollection? existing = Volatile.Read(ref _media);
                if (existing is not null)
                {
                    return existing;
                }

                var created = new MediaAssetCollection(this);
                return Interlocked.CompareExchange(ref _media, created, null) ?? created;
            }
        }
    }
}

namespace PowerSharp.Media
{
    /// <summary>A shape or other node that refers to media assets; <see cref="MediaAssetCollection.RemoveUnused"/> keeps what it names.</summary>
    internal interface IMediaUser
    {
        IEnumerable<BlobId> UsedMedia { get; }
    }

    /// <summary>
    /// The embedded media of a presentation (<see cref="PowerSharp.Presentation.Media"/>). Assets are deduplicated by content hash. Adding and removing
    /// assets does not change <see cref="PowerSharp.Presentation.Version"/>: media that nothing uses is not part of the document.
    /// </summary>
    public sealed class MediaAssetCollection : IReadOnlyList<MediaAsset>
    {
        private readonly Presentation _presentation;
        private readonly Lock _gate = new();
        private readonly List<MediaAsset> _assets = [];
        private readonly Dictionary<PartName, MediaAsset> _byPart = [];
        private bool _packageRead;
        private long _soundVersion = -1;

        internal MediaAssetCollection(Presentation presentation)
        {
            _presentation = presentation;
        }

        /// <summary>Gets the number of assets.</summary>
        public int Count => Snapshot().Length;

        /// <summary>Gets an asset: those of the loaded file come first, in part name order, then the others in the order they were found.</summary>
        /// <param name="index">The position, from 0.</param>
        /// <returns>The asset.</returns>
        public MediaAsset this[int index] => Snapshot()[index];

        /// <summary>Returns the assets as they are now.</summary>
        /// <returns>An enumerator.</returns>
        public IEnumerator<MediaAsset> GetEnumerator()
        {
            return ((IEnumerable<MediaAsset>)Snapshot()).GetEnumerator();
        }

        /// <inheritdoc/>
        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

#pragma warning disable RS0026 // The overloads of spec 15 section 3.2 differ in the type of the first argument.

        /// <summary>Adds media read from a stream (from its position to its end), or returns the asset that has the same bytes.</summary>
        /// <param name="data">The media; the stream is not disposed.</param>
        /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data. It is used for data that is not recognized, or when it names the container of the data.</param>
        /// <param name="fileExtension">The extension, with or without the dot, or <see langword="null"/> to take it from the data.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">No content type is given and the data is not a recognized audio or video container (FR-MED-004), or the stream is not readable.</exception>
        public MediaAsset Add(Stream data, string? contentType = null, string? fileExtension = null)
        {
            ArgumentNullException.ThrowIfNull(data);
            (BlobId id, string type, string? extension) = Ingest(data, contentType, fileExtension);
            return Register(id, type, extension);
        }

        private (BlobId Id, string ContentType, string? Extension) Ingest(Stream data, string? contentType, string? fileExtension)
        {
            BlobStore store = _presentation.Blobs;
            BlobId id = MediaIngestion.Ingest(store, data, StreamAccess.CopyAndRelease);
            byte[] prefix = new byte[Math.Min(MediaSniffer.PrefixLength, store.Get(id).Length)];
            using (Stream content = store.Get(id).OpenRead())
            {
                content.ReadExactly(prefix);
            }

            (string type, string? extension) = Describe(prefix, contentType, fileExtension);
            return (id, type, extension);
        }

        /// <summary>Adds media from memory, or returns the asset that has the same bytes.</summary>
        /// <param name="data">The media; it is copied.</param>
        /// <param name="contentType">The content type, or <see langword="null"/> to take it from the data. It is used for data that is not recognized, or when it names the container of the data.</param>
        /// <param name="fileExtension">The extension, with or without the dot, or <see langword="null"/> to take it from the data.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">No content type is given and the data is not a recognized audio or video container (FR-MED-004).</exception>
        public MediaAsset Add(ReadOnlyMemory<byte> data, string? contentType = null, string? fileExtension = null)
        {
            (string type, string? extension) = Describe(data.Span[..Math.Min(MediaSniffer.PrefixLength, data.Length)], contentType, fileExtension);
            return Register(_presentation.Blobs.Add(data.Span), type, extension);
        }

#pragma warning restore RS0026

        /// <summary>Gets the asset that holds the bytes of a hyperlink sound (FR-MED-008).</summary>
        /// <param name="sound">The sound.</param>
        /// <returns>The asset, or <see langword="null"/> when no asset has these bytes.</returns>
        public MediaAsset? Find(HyperlinkSound sound)
        {
            ArgumentNullException.ThrowIfNull(sound);
            MediaAsset[] assets = Snapshot();
            BlobId id = _presentation.Blobs.Add(sound.Data.Span);
            return Array.Find(assets, asset => asset.Length == sound.Data.Length && TryGetId(asset) == id);
        }

        /// <summary>
        /// Drops the added assets and hyperlink sounds that no frame, no hyperlink and no transition refers to (FR-MED-007). Parts of the loaded file stay, because
        /// content that the model keeps verbatim (timing, transitions, media pictures) can name them.
        /// </summary>
        /// <returns>The number of assets removed.</returns>
        public int RemoveUnused()
        {
            _ = Snapshot();
            var used = new HashSet<BlobId>();
            foreach (HyperlinkSound sound in Sounds())
            {
                _ = used.Add(_presentation.Blobs.Add(sound.Data.Span));
            }

            foreach (SlideBase page in Pictures.ImageUsageTracker.EnumeratePages(_presentation))
            {
                if (Formats.Pptx.Animation.PageAnimationMapper.TransitionOf(page)?.Sound is Transitions.StartTransitionSound start)
                {
                    _ = used.Add(start.Audio);
                }

                if (Formats.Pptx.Animation.PageAnimationMapper.TimingOf(page) is { } timing)
                {
                    used.UnionWith(Formats.Pptx.Animation.TimingReader.SoundsOf(timing));
                }

                foreach (Shape shape in page.Shapes.Descendants())
                {
                    if (shape is IMediaUser user)
                    {
                        used.UnionWith(user.UsedMedia);
                    }
                }
            }

            lock (_gate)
            {
                return _assets.RemoveAll(asset =>
                {
                    if (asset.IsFromPackage || used.Contains(asset.Data))
                    {
                        return false;
                    }

                    asset.Detach();
                    return true;
                });
            }
        }

        /// <summary>Adds media for a frame of one kind, or returns the asset that has the same bytes; nothing is added when it is of the other kind.</summary>
        /// <param name="data">The media.</param>
        /// <param name="contentType">The content type, or <see langword="null"/>.</param>
        /// <param name="kind">The kind.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">The media is of the other kind, or its type is not known.</exception>
        internal MediaAsset Add(ReadOnlyMemory<byte> data, string? contentType, MediaKind kind)
        {
            (string type, string? extension) = Describe(data.Span[..Math.Min(MediaSniffer.PrefixLength, data.Length)], contentType, null);
            CheckKind(type, kind, nameof(data));
            return Register(_presentation.Blobs.Add(data.Span), type, extension);
        }

        /// <summary>Adds media for a frame of one kind from a stream, or returns the asset that has the same bytes; nothing is added when it is of the other kind.</summary>
        /// <param name="data">The media, from the position of the stream.</param>
        /// <param name="contentType">The content type, or <see langword="null"/>.</param>
        /// <param name="kind">The kind.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">The media is of the other kind, or its type is not known, or the stream is not readable.</exception>
        internal MediaAsset Add(Stream data, string? contentType, MediaKind kind)
        {
            ArgumentNullException.ThrowIfNull(data);
            (BlobId id, string type, string? extension) = Ingest(data, contentType, null);
            CheckKind(type, kind, nameof(data));
            return Register(id, type, extension);
        }

        /// <summary>Gets the asset with the bytes of a sound, and adds one when the store has the bytes but no asset does.</summary>
        /// <param name="id">The identity of the bytes.</param>
        /// <returns>The asset.</returns>
        internal MediaAsset FindOrAddAudio(BlobId id)
        {
            long length = _presentation.Blobs.Get(id).Length;
            return Array.Find(Snapshot(), asset => asset.Length == length && TryGetId(asset) == id) ?? Register(id, "audio/wav", "wav");
        }

        /// <summary>Gets the asset for a file that a reader has put into the blob store and identified.</summary>
        /// <param name="id">The identity of the bytes.</param>
        /// <param name="contentType">The content type.</param>
        /// <param name="extension">The file extension without a dot, or <see langword="null"/>.</param>
        /// <returns>The asset; the one there is when another file has the same bytes.</returns>
        internal MediaAsset RegisterLoaded(BlobId id, string contentType, string? extension)
        {
            return Register(id, contentType, extension);
        }

        /// <summary>Gets the asset of a part of the loaded file. A part whose content another part has as well gives the one asset of both.</summary>
        /// <param name="name">The name of the part.</param>
        /// <returns>The asset, or <see langword="null"/> when the file has no such part.</returns>
        internal MediaAsset? GetByPart(PartName name)
        {
            _ = Snapshot();
            lock (_gate)
            {
                if (_byPart.TryGetValue(name, out MediaAsset? known))
                {
                    return known;
                }

                if (_presentation.SourcePackage is not { } source || source.Package.GetPart(name) is not { } part)
                {
                    return null;
                }

                // A media part with a content type of another kind, such as application/octet-stream, is in the collection from its first use on.
                MediaAsset asset;
                if (source.Content.Binaries is { } registrar && registrar.TryGet(name, out RegisteredBinaryPart? registered))
                {
                    asset = AddPartLocked(registrar, registered!, part.Length ?? _presentation.Blobs.Get(registrar.GetBlobId(registered!)).Length);
                }
                else
                {
                    using Stream content = part.OpenRead();
                    asset = AddLocked(_presentation.Blobs.Add(content), part.ContentType, ExtensionOf(name));
                }

                _byPart[name] = asset;
                return asset;
            }
        }

        private static void CheckKind(string contentType, MediaKind kind, string paramName)
        {
            if (MediaAsset.KindOf(contentType) != kind)
            {
                throw new ArgumentException("The media is " + contentType + ", which the frame does not play.", paramName);
            }
        }

        private static string? ExtensionOf(PartName part)
        {
            string name = part.Value;
            int dot = name.LastIndexOf('.');
            return dot > name.LastIndexOf('/') ? name[(dot + 1)..] : null;
        }

        private static (string ContentType, string? Extension) Describe(ReadOnlySpan<byte> prefix, string? contentType, string? fileExtension)
        {
            string? extension = fileExtension is { Length: > 0 } ? fileExtension.TrimStart('.') : null;
            return MediaSniffer.Describe(prefix, contentType, extension)
                ?? throw new ArgumentException("The data is not an audio or video container that is recognized. Give its content type to add it anyway.", nameof(contentType));
        }

        private static BlobId? TryGetId(MediaAsset asset)
        {
            try
            {
                return asset.Data;
            }
            catch (CorruptDocumentException)
            {
                // The package layer has reported the damage; a damaged part is equal to nothing.
                return null;
            }
        }

        private IEnumerable<HyperlinkSound> Sounds()
        {
            return HyperlinkQuery.OfPresentation(_presentation, null).Select(static use => use.Value.Sound).OfType<HyperlinkSound>();
        }

        private MediaAsset Register(BlobId id, string contentType, string? extension)
        {
            _ = Snapshot();
            lock (_gate)
            {
                return AddLocked(id, contentType, extension);
            }
        }

        private MediaAsset AddLocked(BlobId id, string contentType, string? extension)
        {
            long length = _presentation.Blobs.Get(id).Length;
            MediaAsset? existing = _assets.Find(asset => asset.Length == length && TryGetId(asset) == id);
            if (existing is not null)
            {
                return existing;
            }

            var created = new MediaAsset(_presentation, id, length, contentType, extension);
            created.AttachTo(_presentation);
            _assets.Add(created);
            return created;
        }

        // What the assets of a snapshot would add up to, without taking one. Two parts with the same content count twice, as they do in the file.
        internal long SumBytes()
        {
            long bytes = 0;
            var lengths = new HashSet<long>();
            lock (_gate)
            {
                foreach (MediaAsset asset in _assets)
                {
                    bytes += asset.Length;
                    _ = lengths.Add(asset.Length);
                }

                if (!_packageRead)
                {
                    foreach (RegisteredBinaryPart part in PackageMedia())
                    {
                        bytes += part.Length ?? 0;
                        _ = lengths.Add(part.Length ?? 0);
                    }
                }
            }

            // A sound that is an asset already has the length of one; another sound of the same length is not worth reading both.
            return bytes + Sounds().Where(sound => lengths.Add(sound.Data.Length)).Sum(static sound => (long)sound.Data.Length);
        }

        private MediaAsset[] Snapshot()
        {
            _ = _presentation.Blobs;
            lock (_gate)
            {
                if (!_packageRead)
                {
                    ReadPackageLocked();
                    _packageRead = true;
                }

                long version = _presentation.Version;
                if (version != _soundVersion)
                {
                    foreach (HyperlinkSound sound in Sounds())
                    {
                        _ = AddLocked(_presentation.Blobs.Add(sound.Data.Span), "audio/wav", "wav");
                    }

                    _soundVersion = version;
                }

                return [.. _assets];
            }
        }

        // The loader registers every binary part without reading it; only parts of one length are read, to compare them.
        private void ReadPackageLocked()
        {
            if (_presentation.SourcePackage?.Content is not { Binaries: { } registrar })
            {
                return;
            }

            foreach (RegisteredBinaryPart part in PackageMedia())
            {
                long length;
                try
                {
                    length = part.Length ?? _presentation.Blobs.Get(registrar.GetBlobId(part)).Length;
                }
                catch (CorruptDocumentException)
                {
                    continue;
                }

                _byPart[part.Name] = AddPartLocked(registrar, part, length);
            }
        }

        // The audio and video parts of the loaded file that are still in use, in part name order.
        private IEnumerable<RegisteredBinaryPart> PackageMedia()
        {
            if (_presentation.SourcePackage?.Content is not { Binaries: { } registrar } content)
            {
                return [];
            }

            var dropped = content.Dropped.Select(static node => node.Name).ToHashSet();
            return registrar.Parts
                .Where(part => !dropped.Contains(part.Name)
                    && (part.ContentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || part.ContentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase)))
                .OrderBy(static part => part.Name.Value, StringComparer.Ordinal);
        }

        private MediaAsset AddPartLocked(BinaryPartRegistrar registrar, RegisteredBinaryPart part, long length)
        {
            var asset = new MediaAsset(_presentation, registrar, part, length, part.ContentType, ExtensionOf(part.Name));
            if (_assets.Find(other => other.Length == length && TryGetId(other) is { } id && id == TryGetId(asset)) is { } same)
            {
                return same;
            }

            asset.AttachTo(_presentation);
            _assets.Add(asset);
            return asset;
        }
    }
}
