// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Media;

/// <summary>The caption tracks of a video frame (spec 15 section 4.5).</summary>
/// <remarks>Maps to <c>p173:tracksInfo</c> ([MS-PPTX]).</remarks>
public sealed partial class CaptionTrackCollection : ModelCollection<CaptionTrack>
{
    private readonly VideoFrame _video;

    internal CaptionTrackCollection(VideoFrame owner)
        : base(owner)
    {
        _video = owner;
    }

#pragma warning disable RS0026 // The two factories of spec 15 section 3.2.

    /// <summary>Adds a WebVTT file as a track (FR-MED-061).</summary>
    /// <param name="webVtt">The file, read from its position to its end; the stream is not disposed.</param>
    /// <param name="label">The label.</param>
    /// <param name="language">The BCP 47 language, or <see langword="null"/>.</param>
    /// <returns>The track.</returns>
    /// <exception cref="ArgumentException">The file is not valid WebVTT (the message gives the lines), is too large, or the label or language is bad.</exception>
    public CaptionTrack AddWebVtt(Stream webVtt, string label, string? language = null)
    {
        CheckArguments(webVtt, label, language);
        byte[] content = ReadBounded(webVtt, nameof(webVtt));
        var document = WebVttDocument.Parse(content);
        if (!document.IsValid)
        {
            var message = new StringBuilder("The file is not valid WebVTT.");
            for (int i = 0; i < document.Errors.Count && i < 10; i++)
            {
                _ = message.Append(CultureInfo.InvariantCulture, $" Line {document.Errors[i].Line}: {document.Errors[i].Message}");
            }

            throw new ArgumentException(message.ToString(), nameof(webVtt));
        }

        return AddContent(label, language, content);
    }

    /// <summary>Converts a SubRip file to WebVTT and adds it as a track (FR-MED-064).</summary>
    /// <param name="srt">The file, read from its position to its end; the stream is not disposed.</param>
    /// <param name="label">The label.</param>
    /// <param name="language">The BCP 47 language, or <see langword="null"/>.</param>
    /// <returns>The track.</returns>
    /// <exception cref="ArgumentException">The file cannot be converted (the message gives the line), is too large, or the label or language is bad.</exception>
    public CaptionTrack AddSrt(Stream srt, string label, string? language = null)
    {
        CheckArguments(srt, label, language);
        return AddContent(label, language, SrtConverter.Convert(ReadBounded(srt, nameof(srt))));
    }

#pragma warning restore RS0026

    /// <summary>Removes a track.</summary>
    /// <param name="track">The track.</param>
    /// <exception cref="ArgumentException">The track is not one of this collection.</exception>
    /// <remarks>Maps to <c>p173:trackLst</c> ([MS-PPTX]).</remarks>
    public void Remove(CaptionTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (!DetachItem(track))
        {
            throw new ArgumentException("The track is not one of this video.", nameof(track));
        }
    }

    // For tracks that are read from a file, which are kept even when they are invalid (FR-MED-063), and for copies.
    internal CaptionTrack AddContent(string label, string? language, byte[] content, Guid? id = null)
    {
        var track = new CaptionTrack(id ?? CreateId(label, language, content), label, language, content);
        AttachLast(track);
        return track;
    }

    // Deterministic: the same tracks added in the same order get the same identifiers (constraint C8).
    private Guid CreateId(string label, string? language, byte[] content)
    {
        byte[] key = Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{Count}\n{label}\n{language}\n"));
        byte[] data = new byte[key.Length + content.Length];
        key.CopyTo(data, 0);
        content.CopyTo(data, key.Length);
        return new Guid(SHA256.HashData(data).AsSpan(0, 16));
    }

    private static void CheckArguments(Stream data, string label, string? language)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentException.ThrowIfNullOrEmpty(label);
        CaptionTrack.CheckLanguage(language, nameof(language));
    }

    private static byte[] ReadBounded(Stream source, string name)
    {
        using var content = new MemoryStream();
        byte[] buffer = new byte[81920];
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            if (content.Length + read > WebVttParser.MaxBytes)
            {
                throw new ArgumentException("The file is larger than the caption limit of 10 MiB.", name);
            }

            content.Write(buffer, 0, read);
        }

        return content.ToArray();
    }
}
