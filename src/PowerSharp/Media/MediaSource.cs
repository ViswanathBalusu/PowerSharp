// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Media;

/// <summary>Where the sound or video of a <see cref="MediaFrame"/> comes from; a frame has exactly one source (spec 15 section 3.3).</summary>
/// <remarks>Maps to the media child of <c>p:nvPr</c> (ECMA-376 Part 1, PresentationML) and to <c>p14:media</c> ([MS-PPTX]).</remarks>
[ModelHierarchy]
public abstract record MediaSource
{
    private protected MediaSource()
    {
    }

    /// <summary>Gets the embedded content of the source, or <see langword="null"/> for a link and for CD audio.</summary>
    internal virtual MediaAsset? EmbeddedAsset => null;
}

/// <summary>Media that is a part of the file (FR-MED-020, FR-MED-021).</summary>
/// <param name="Asset">The content, an item of <see cref="Presentation.Media"/>.</param>
/// <exception cref="ArgumentNullException"><paramref name="Asset"/> is <see langword="null"/>.</exception>
/// <remarks>Maps to <c>p14:media@r:embed</c> ([MS-PPTX]).</remarks>
public sealed record EmbeddedMedia(MediaAsset Asset) : MediaSource
{
    /// <summary>Gets the content, an item of <see cref="Presentation.Media"/>.</summary>
    /// <remarks>Maps to <c>p14:media@r:embed</c> ([MS-PPTX]).</remarks>
    public MediaAsset Asset { get; } = Asset ?? throw new ArgumentNullException(nameof(Asset));

    internal override MediaAsset? EmbeddedAsset => Asset;
}

/// <summary>
/// Media outside the file, including QuickTime files that the file names by <c>a:quickTimeFile</c> (FR-MED-022). The target is kept as it was written, also when it is relative or names no file
/// (<see cref="Uri.OriginalString"/>), and the library never follows it (FR-MED-029).
/// </summary>
/// <param name="Target">The target.</param>
/// <exception cref="ArgumentNullException"><paramref name="Target"/> is <see langword="null"/>.</exception>
public sealed record LinkedMedia(Uri Target) : MediaSource
{
    /// <summary>Gets the target as it was written.</summary>
    /// <remarks>Maps to <c>p14:media@r:link</c> ([MS-PPTX]).</remarks>
    public Uri Target { get; } = Target ?? throw new ArgumentNullException(nameof(Target));

    /// <summary>Compares the targets as they are written, so that links that differ only in their spelling are different.</summary>
    /// <param name="other">The other link.</param>
    /// <returns><see langword="true"/> for the same text.</returns>
    public bool Equals(LinkedMedia? other)
    {
        return other is not null && string.Equals(Target.OriginalString, other.Target.OriginalString, StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return Target.OriginalString.GetHashCode(StringComparison.Ordinal);
    }
}

/// <summary>Tracks of an audio CD in the drive of the computer that shows the presentation (<c>a:audioCd</c>).</summary>
/// <param name="Range">The range.</param>
/// <exception cref="ArgumentOutOfRangeException">A track is not from 0 to 255, or a time is negative or not a whole number of seconds that the file can hold.</exception>
public sealed record CdAudio(AudioCdRange Range) : MediaSource
{
    /// <summary>Gets the range.</summary>
    /// <remarks>Maps to <c>a:audioCd/a:st</c> and <c>a:audioCd/a:end</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public AudioCdRange Range { get; } = Check(Range);

    // a:audioCd: the track is an unsigned byte and the time an unsigned int of seconds.
    private static AudioCdRange Check(AudioCdRange range)
    {
        if (range.StartTrack is < 0 or > byte.MaxValue || range.EndTrack is < 0 or > byte.MaxValue || !IsTime(range.StartTime) || !IsTime(range.EndTime))
        {
            throw new ArgumentOutOfRangeException(nameof(range), range, "A track is from 0 to 255 and a time is a whole number of seconds.");
        }

        return range;
    }

    private static bool IsTime(TimeSpan time)
    {
        return time >= TimeSpan.Zero && time.Ticks % TimeSpan.TicksPerSecond == 0 && time.Ticks / TimeSpan.TicksPerSecond <= uint.MaxValue;
    }
}

/// <summary>A wave sound that is a part of the file and is played by the frame itself (<c>a:wavAudioFile</c>).</summary>
/// <param name="Asset">The sound, an item of <see cref="Presentation.Media"/>.</param>
/// <param name="Name">The name of the sound, or <see langword="null"/>.</param>
/// <exception cref="ArgumentNullException"><paramref name="Asset"/> is <see langword="null"/>.</exception>
/// <exception cref="ArgumentException"><paramref name="Asset"/> is a video.</exception>
public sealed record EmbeddedWave(MediaAsset Asset, string? Name) : MediaSource
{
    /// <summary>Gets the sound, an item of <see cref="Presentation.Media"/>.</summary>
    /// <remarks>Maps to <c>a:wavAudioFile@r:embed</c> (ECMA-376 Part 1, PresentationML).</remarks>
    public MediaAsset Asset { get; } = Check(Asset);

    internal override MediaAsset? EmbeddedAsset => Asset;

    private static MediaAsset Check(MediaAsset asset)
    {
        ArgumentNullException.ThrowIfNull(asset, nameof(Asset));
        return asset.Kind == MediaKind.Audio ? asset : throw new ArgumentException("An embedded wave is a sound.", nameof(asset));
    }
}

/// <summary>
/// Media that the file names but does not hold: its relationship or its part is missing (FR-MED-032). The frame shows its picture, and the file is written as it was read. Only a load makes this
/// source; set another one to repair the frame.
/// </summary>
/// <param name="Target">What the file names: the part or the relationship, or <see langword="null"/> when it names nothing.</param>
/// <remarks>Maps to the media child of <c>p:nvPr</c> (ECMA-376 Part 1, PresentationML).</remarks>
public sealed record MissingMedia(string? Target) : MediaSource;

/// <content>The source of the frame (T15.01.04).</content>
public abstract partial class MediaFrame : IMediaUser
{
    // What was read, until another source is set; a frame has one of the two.
    private Lazy<MediaSource>? _read;
    private MediaSource? _source;

    /// <summary>
    /// Gets or sets where the media comes from. Setting it replaces the source as a whole, so a frame that was embedded and gets a <see cref="LinkedMedia"/> no longer refers to the asset (FR-MED-028).
    /// The picture, the playback and the captions stay. When the duration of the new media is known, the trim and the fade are shortened to it, and the bookmarks after its end are removed (FR-MED-027).
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The frame cannot play the source: a video is embedded or linked, and <see cref="MissingMedia"/> is only read. Or the asset belongs to another presentation.
    /// </exception>
    /// <remarks>Maps to the media child of <c>p:nvPr</c> (ECMA-376 Part 1, PresentationML) and to <c>p14:media</c> ([MS-PPTX]).</remarks>
    public MediaSource Source
    {
        get => _source ?? _read!.Value;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value.Equals(Source))
            {
                return;
            }

            CheckSource(value, nameof(value));
            if (Presentation is { } presentation && value.EmbeddedAsset is { } asset && !ReferenceEquals(asset.Home, presentation))
            {
                throw new ArgumentException("The media belongs to another presentation. Add it to Presentation.Media first.", nameof(value));
            }

            Replace(value);
        }
    }

    /// <summary>Gets whether <see cref="Source"/> is not the one that was read: the frame is new, or another source was set.</summary>
    internal bool IsSourceReplaced => _source is not null;

    // The media of the loaded file stays in the collection anyway, and is not looked at here.
    System.Collections.Generic.IEnumerable<BlobId> IMediaUser.UsedMedia
        => (_source ?? (_read is { IsValueCreated: true } read ? read.Value : null))?.EmbeddedAsset is { IsFromPackage: false } asset ? [asset.Data] : [];

    /// <summary>Gives a detached copy the asset of the presentation that it goes to.</summary>
    /// <param name="media">The media of that presentation.</param>
    internal void ImportMedia(MediaAssetCollection media)
    {
        MediaSource own = Source;
        if (own.EmbeddedAsset is { } asset)
        {
            using System.IO.Stream content = asset.OpenRead();
            MediaAsset copy = media.Add(content, asset.ContentType, asset.FileExtension);
            own = own is EmbeddedWave wave && copy.Kind == MediaKind.Audio ? new EmbeddedWave(copy, wave.Name) : new EmbeddedMedia(copy);
        }

        // The frame is still written as it was read; the value only must not hold the other presentation.
        if (_source is null)
        {
            _read = new Lazy<MediaSource>(own);
        }
        else
        {
            _source = own;
        }
    }

    private void CheckSource(MediaSource source, string name)
    {
        ArgumentNullException.ThrowIfNull(source, name);
        if (source is MissingMedia)
        {
            throw new ArgumentException("Missing media is what a load finds; it cannot be set.", name);
        }

        if (MediaKind == MediaKind.Video && source is CdAudio or EmbeddedWave)
        {
            throw new ArgumentException("A video is embedded or linked.", name);
        }
    }
}
