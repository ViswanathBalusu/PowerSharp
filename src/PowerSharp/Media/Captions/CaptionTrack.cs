// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Media;

/// <summary>A closed caption track of a video: a label, a language and a WebVTT file (spec 15 section 4.5, FR-MED-060).</summary>
public sealed class CaptionTrack : ModelNode
{
    private readonly byte[] _content;
    private string _label;
    private string? _language;

    // The bytes are kept by the track, so that a copy of a frame into another presentation needs no store of the source.
    internal CaptionTrack(Guid id, string label, string? language, byte[] content)
    {
        Id = id;
        _label = label;
        _language = language;
        _content = content;
    }

    /// <summary>Gets the identifier of the track.</summary>
    /// <remarks>Maps to <c>p173:trackLst</c> ([MS-PPTX]).</remarks>
    public Guid Id { get; }

    /// <summary>Gets or sets the label that a player shows.</summary>
    /// <exception cref="ArgumentException">The value is empty.</exception>
    /// <remarks>Maps to <c>p173:trackLst</c> ([MS-PPTX]).</remarks>
    public string Label
    {
        get => _label;
        set
        {
            ArgumentException.ThrowIfNullOrEmpty(value);
            ModelProperty.Set(this, ref _label, value);
        }
    }

    /// <summary>Gets or sets the language as a BCP 47 tag, or <see langword="null"/> (FR-MED-067).</summary>
    /// <exception cref="ArgumentException">The value is not a well-formed tag.</exception>
    public string? Language
    {
        get => _language;
        set
        {
            CheckLanguage(value, nameof(value));
            ModelProperty.Set(this, ref _language, value);
        }
    }

    /// <summary>Gets the SHA-256 identity of the WebVTT file.</summary>
    public BlobId Data => BlobId.Compute(_content);

    /// <summary>Gets the bytes of the file.</summary>
    internal ReadOnlyMemory<byte> Content => _content;

    /// <summary>Opens the WebVTT file as it is stored, byte for byte (FR-MED-063).</summary>
    /// <returns>A read-only stream.</returns>
    public Stream OpenRead()
    {
        return new MemoryStream(_content, writable: false);
    }

    /// <summary>Parses the file. A file read from a presentation may have errors (<see cref="WebVttDocument.Errors"/>).</summary>
    /// <returns>The document.</returns>
    /// <remarks>Follows W3C WebVTT, the rules for parsing a file.</remarks>
    public WebVttDocument Parse()
    {
        return WebVttDocument.Parse(_content);
    }

    /// <summary>Gets the cue text without markup, for search and agents (FR-MED-066).</summary>
    /// <returns>The text, one cue after the other, separated by <c>\n</c>.</returns>
    /// <remarks>Follows W3C WebVTT, the cue text.</remarks>
    public string GetPlainText()
    {
        return Parse().GetPlainText();
    }

    internal static void CheckLanguage(string? language, string name)
    {
        if (language is not null && !LanguageTag.IsWellFormed(language))
        {
            throw new ArgumentException("The language is not a well-formed BCP 47 tag.", name);
        }
    }
}
