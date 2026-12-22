

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Media;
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
        private static readonly (string ContentType, string Extension)[] s_types =
        [
            ("video/mp4", "mp4"), ("video/quicktime", "mov"), ("video/x-ms-wmv", "wmv"), ("video/avi", "avi"), ("video/mpeg", "mpeg"),
            ("audio/mpeg", "mp3"), ("audio/mp4", "m4a"), ("audio/wav", "wav"), ("audio/x-ms-wma", "wma"), ("audio/midi", "mid"), ("audio/aiff", "aiff"),
        ];

        private readonly Presentation _presentation;
        private readonly Lock _gate = new();
        private readonly List<MediaAsset> _assets = [];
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
        /// <param name="contentType">The content type, or <see langword="null"/> to take it from <paramref name="fileExtension"/>.</param>
        /// <param name="fileExtension">The extension, with or without the dot, or <see langword="null"/> to take it from <paramref name="contentType"/>.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">No content type is given and the extension does not name one, or the stream is not readable.</exception>
        public MediaAsset Add(Stream data, string? contentType = null, string? fileExtension = null)
        {
            ArgumentNullException.ThrowIfNull(data);
            (string type, string? extension) = Describe(contentType, fileExtension);
            BlobStore store = _presentation.Blobs;
            return Register(MediaIngestion.Ingest(store, data, StreamAccess.CopyAndRelease), type, extension);
        }

        /// <summary>Adds media from memory, or returns the asset that has the same bytes.</summary>
        /// <param name="data">The media; it is copied.</param>
        /// <param name="contentType">The content type, or <see langword="null"/> to take it from <paramref name="fileExtension"/>.</param>
        /// <param name="fileExtension">The extension, with or without the dot, or <see langword="null"/> to take it from <paramref name="contentType"/>.</param>
        /// <returns>The asset.</returns>
        /// <exception cref="ArgumentException">No content type is given and the extension does not name one.</exception>
        public MediaAsset Add(ReadOnlyMemory<byte> data, string? contentType = null, string? fileExtension = null)
        {
            (string type, string? extension) = Describe(contentType, fileExtension);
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
        /// Drops the added assets and hyperlink sounds that no frame and no hyperlink refers to (FR-MED-007). Parts of the loaded file stay, because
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

        private static (string ContentType, string? Extension) Describe(string? contentType, string? fileExtension)
        {
            string? extension = fileExtension is { Length: > 0 } ? fileExtension.TrimStart('.') : null;
            if (string.IsNullOrEmpty(contentType))
            {
                contentType = Array.Find(s_types, type => string.Equals(type.Extension, extension, StringComparison.OrdinalIgnoreCase)).ContentType
                    ?? throw new ArgumentException("Give the content type of the media, or a file extension that names one.", nameof(contentType));
            }

            extension ??= Array.Find(s_types, type => string.Equals(type.ContentType, contentType, StringComparison.OrdinalIgnoreCase)).Extension;
            return (contentType, extension);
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
            if (_presentation.SourcePackage?.Content is not { Binaries: { } registrar } content)
            {
                return;
            }

            var dropped = content.Dropped.Select(static node => node.Name).ToHashSet();
            foreach (RegisteredBinaryPart part in registrar.Parts.OrderBy(static part => part.Name.Value, StringComparer.Ordinal))
            {
                string type = part.ContentType;
                if (dropped.Contains(part.Name)
                    || !(type.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) || type.StartsWith("video/", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                long length;
                try
                {
                    length = part.Length ?? _presentation.Blobs.Get(registrar.GetBlobId(part)).Length;
                }
                catch (CorruptDocumentException)
                {
                    continue;
                }

                string name = part.Name.Value;
                int dot = name.LastIndexOf('.');
                var asset = new MediaAsset(_presentation, registrar, part, length, type, dot > name.LastIndexOf('/') ? name[(dot + 1)..] : null);
                if (_assets.Exists(other => other.Length == length && TryGetId(other) is { } id && id == TryGetId(asset)))
                {
                    continue;
                }

                asset.AttachTo(_presentation);
                _assets.Add(asset);
            }
        }
    }
}
