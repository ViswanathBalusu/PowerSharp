// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using System.Text.Unicode;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// An embedded file in JUMBF: a superbox of content type <see cref="JumbfContentTypes.EmbeddedFile"/> that holds an
/// embedded file description box (<c>bfdb</c>: media type, optional file name) and a binary data box (<c>bidb</c>).
/// </summary>
public sealed class JumbfEmbeddedFile
{
    private const byte FileNameToggle = 0x01;
    private const byte ExternalToggle = 0x02;
    private const byte ReservedToggles = 0xFC;

    /// <summary>Initializes an embedded file.</summary>
    /// <param name="mediaType">The media type, for example <c>image/jpeg</c>. It must not be empty or contain U+0000.</param>
    /// <param name="data">The file content, or for an external reference the bytes of its URI.</param>
    /// <param name="fileName">The file name, or <see langword="null"/> for none. It must not contain U+0000.</param>
    /// <param name="isExternal">Whether <paramref name="data"/> is a reference to an external file.</param>
    /// <exception cref="ArgumentException">The media type is empty, or a string contains U+0000 or invalid Unicode.</exception>
    public JumbfEmbeddedFile(string mediaType, ReadOnlyMemory<byte> data, string? fileName = null, bool isExternal = false)
    {
        ArgumentNullException.ThrowIfNull(mediaType);
        if (mediaType.Length == 0)
        {
            throw new ArgumentException("A media type must not be empty.", nameof(mediaType));
        }

        ValidateText(mediaType, nameof(mediaType));
        if (fileName is not null)
        {
            ValidateText(fileName, nameof(fileName));
        }

        MediaType = mediaType;
        FileName = fileName;
        Data = data;
        IsExternal = isExternal;
    }

    /// <summary>Gets the media type.</summary>
    public string MediaType { get; }

    /// <summary>Gets the file name, or <see langword="null"/>.</summary>
    public string? FileName { get; }

    /// <summary>Gets the file content (or the URI bytes of an external reference).</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets a value indicating whether <see cref="Data"/> references an external file.</summary>
    public bool IsExternal { get; }

    /// <summary>Builds the superbox for this file.</summary>
    /// <param name="label">The label of the superbox, or <see langword="null"/>.</param>
    /// <returns>A superbox with a <c>bfdb</c> box and a <c>bidb</c> box.</returns>
    public JumbfBox ToBox(string? label = null)
    {
        byte toggles = 0;
        if (FileName is not null)
        {
            toggles |= FileNameToggle;
        }

        if (IsExternal)
        {
            toggles |= ExternalToggle;
        }

        int mediaTypeLength = JumbfWriter.StrictUtf8.GetByteCount(MediaType);
        int fileNameLength = FileName is null ? 0 : JumbfWriter.StrictUtf8.GetByteCount(FileName) + 1;
        byte[] description = new byte[1 + mediaTypeLength + 1 + fileNameLength];
        description[0] = toggles;
        int offset = 1;
        offset += JumbfWriter.StrictUtf8.GetBytes(MediaType, description.AsSpan(offset));
        description[offset++] = 0;
        if (FileName is not null)
        {
            offset += JumbfWriter.StrictUtf8.GetBytes(FileName, description.AsSpan(offset));
            description[offset] = 0;
        }

        return JumbfBox.CreateSuperbox(
            new JumbfDescription(JumbfContentTypes.EmbeddedFile, label),
            [
                JumbfBox.CreateContent(JumbfBoxTypes.EmbeddedFileDescription, description),
                JumbfBox.CreateContent(JumbfBoxTypes.BinaryData, Data),
            ]);
    }

    /// <summary>Reads an embedded file from a superbox.</summary>
    /// <param name="box">A superbox of content type <see cref="JumbfContentTypes.EmbeddedFile"/>.</param>
    /// <param name="file">The embedded file when the box is well-formed.</param>
    /// <returns><see langword="true"/> when the box holds exactly a well-formed <c>bfdb</c> box followed by a <c>bidb</c> box.</returns>
    public static bool TryParse(JumbfBox box, out JumbfEmbeddedFile? file)
    {
        ArgumentNullException.ThrowIfNull(box);
        file = null;
        if (!box.IsSuperbox
            || box.Description is null
            || box.Description.TypeUuid != JumbfContentTypes.EmbeddedFile
            || box.Children.Count != 2
            || box.Children[0].Type != JumbfBoxTypes.EmbeddedFileDescription
            || box.Children[1].Type != JumbfBoxTypes.BinaryData)
        {
            return false;
        }

        ReadOnlySpan<byte> description = box.Children[0].Payload.Span;
        if (description.Length < 2 || (description[0] & ReservedToggles) != 0)
        {
            return false;
        }

        byte toggles = description[0];
        ReadOnlySpan<byte> rest = description[1..];
        int mediaTypeEnd = rest.IndexOf((byte)0);
        if (mediaTypeEnd <= 0 || !Utf8.IsValid(rest[..mediaTypeEnd]))
        {
            return false;
        }

        string mediaType = Encoding.UTF8.GetString(rest[..mediaTypeEnd]);
        rest = rest[(mediaTypeEnd + 1)..];
        string? fileName = null;
        if ((toggles & FileNameToggle) != 0)
        {
            int fileNameEnd = rest.IndexOf((byte)0);
            if (fileNameEnd < 0 || !Utf8.IsValid(rest[..fileNameEnd]))
            {
                return false;
            }

            fileName = Encoding.UTF8.GetString(rest[..fileNameEnd]);
            rest = rest[(fileNameEnd + 1)..];
        }

        if (!rest.IsEmpty)
        {
            return false;
        }

        file = new JumbfEmbeddedFile(mediaType, box.Children[1].Payload, fileName, (toggles & ExternalToggle) != 0);
        return true;
    }

    private static void ValidateText(string value, string paramName)
    {
        if (value.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("The text must not contain U+0000.", paramName);
        }

        try
        {
            _ = JumbfWriter.StrictUtf8.GetByteCount(value);
        }
        catch (EncoderFallbackException ex)
        {
            throw new ArgumentException("The text must be well-formed Unicode.", paramName, ex);
        }
    }
}
