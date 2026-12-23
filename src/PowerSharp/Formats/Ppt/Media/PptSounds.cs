// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Media;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Ppt.Media;

/// <summary>
/// The sounds of the sound collection for everything that names one: audio frames, actions, transitions and animations (FR-PPT-230). A sound becomes a
/// blob when it is first used, and then one blob for all its uses. An identifier that is 0 or unknown gives nothing; nothing is reported here.
/// </summary>
internal sealed class PptSounds
{
    // The first built-in identifier of [MS-PPT] 2.4.16.4 and the instance of the string that has it.
    private const ushort BuiltInIdInstance = 3;

    private readonly SoundCollection _sounds;
    private readonly RecordReader _reader;
    private readonly Presentation _presentation;
    private readonly Dictionary<uint, BlobId> _blobs = [];

    /// <summary>Initializes the sounds.</summary>
    /// <param name="sounds">The sound collection.</param>
    /// <param name="reader">The reader of the document container, which has the decrypted bytes of an encrypted file.</param>
    /// <param name="presentation">The presentation.</param>
    internal PptSounds(SoundCollection sounds, RecordReader reader, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(sounds);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(presentation);
        _sounds = sounds;
        _reader = reader;
        _presentation = presentation;
    }

    /// <summary>Finds a sound.</summary>
    /// <param name="soundIdRef">The identifier.</param>
    /// <param name="sound">The sound.</param>
    /// <returns>Whether there is one.</returns>
    internal bool TryGet(uint soundIdRef, [NotNullWhen(true)] out SoundEntry? sound)
    {
        sound = null;
        return soundIdRef != 0 && _sounds.TryGet(soundIdRef, out sound);
    }

    /// <summary>Gets a sound for a hyperlink or an action.</summary>
    /// <param name="soundIdRef">The identifier.</param>
    /// <returns>The sound, or <see langword="null"/>.</returns>
    internal HyperlinkSound? GetHyperlinkSound(uint soundIdRef)
    {
        return TryGet(soundIdRef, out SoundEntry? sound)
            ? HyperlinkSound.FromWav(sound.Name, Content(sound).ToArray(), IsBuiltIn(sound))
            : null;
    }

    /// <summary>Gets the blob of a sound.</summary>
    /// <param name="soundIdRef">The identifier.</param>
    /// <returns>The blob, or <see langword="null"/>.</returns>
    internal BlobId? GetBlob(uint soundIdRef)
    {
        if (!TryGet(soundIdRef, out SoundEntry? sound))
        {
            return null;
        }

        if (!_blobs.TryGetValue(soundIdRef, out BlobId blob))
        {
            blob = RecordBlobs.Add(_presentation.Blobs, Content(sound));
            _blobs.Add(soundIdRef, blob);
        }

        return blob;
    }

    /// <summary>Gets the media asset of a sound.</summary>
    /// <param name="soundIdRef">The identifier.</param>
    /// <returns>The asset of <see cref="Presentation.Media"/>, or <see langword="null"/>.</returns>
    internal MediaAsset? GetAsset(uint soundIdRef)
    {
        return GetBlob(soundIdRef) is { } blob ? _presentation.Media.FindOrAddAudio(blob) : null;
    }

    /// <summary>Gets the name of a sound.</summary>
    /// <param name="soundIdRef">The identifier.</param>
    /// <returns>The name, or <see langword="null"/>.</returns>
    internal string? GetName(uint soundIdRef)
    {
        return TryGet(soundIdRef, out SoundEntry? sound) ? sound.Name : null;
    }

    /// <summary>Puts every sound of the collection into <see cref="Presentation.Media"/>, also one that nothing uses.</summary>
    internal void RegisterAll()
    {
        foreach (SoundEntry sound in _sounds.Entries)
        {
            _ = GetAsset(sound.SoundId);
        }
    }

    private ReadOnlySequence<byte> Content(SoundEntry sound)
    {
        return _reader.Tail(sound.Data.Offset).Slice(0, sound.Data.Length);
    }

    private bool IsBuiltIn(SoundEntry sound)
    {
        foreach (RecordEntry container in _reader.Walk(sound.Offset, _reader.Length))
        {
            foreach (RecordEntry child in _reader.Children(container))
            {
                if (child.Header.Type == CStringAtom.RecordTypeValue && child.Header.Instance == BuiltInIdInstance)
                {
                    return CStringAtom.TryParseDecimal(CStringAtom.Read(_reader, child, out _), out uint id) && id != 0;
                }
            }

            break;
        }

        return false;
    }
}
