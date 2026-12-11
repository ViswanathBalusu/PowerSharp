// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// The content of a JUMBF description box (<c>jumd</c>): the content type UUID, toggles and the optional label,
/// numeric ID, SHA-256 digest and private box.
/// </summary>
public sealed class JumbfDescription
{
    /// <summary>Length in bytes of the optional SHA-256 field.</summary>
    public const int Sha256Length = 32;

    /// <summary>Toggle bit: the box can be requested by label.</summary>
    internal const byte RequestableToggle = 0x01;

    /// <summary>Toggle bit: a null-terminated label follows.</summary>
    internal const byte LabelToggle = 0x02;

    /// <summary>Toggle bit: a four-byte ID follows.</summary>
    internal const byte IdToggle = 0x04;

    /// <summary>Toggle bit: a 32-byte SHA-256 digest follows.</summary>
    internal const byte Sha256Toggle = 0x08;

    /// <summary>Toggle bit: a private box follows.</summary>
    internal const byte PrivateToggle = 0x10;

    /// <summary>Toggle bits that carry no meaning in ISO/IEC 19566-5 and must be zero.</summary>
    internal const byte ReservedToggles = 0xE0;

    private readonly byte[] _sha256;

    /// <summary>Initializes a description.</summary>
    /// <param name="typeUuid">The content type UUID.</param>
    /// <param name="label">The label, or <see langword="null"/> for none. It must not contain U+0000.</param>
    /// <param name="requestable">Whether the box is requestable by label.</param>
    /// <param name="id">The numeric ID, or <see langword="null"/> for none.</param>
    /// <param name="sha256">The 32-byte SHA-256 digest, or an empty span for none.</param>
    /// <param name="privateBox">A private box stored inside the description box, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The label contains U+0000 or is not well-formed UTF-16, or the digest is neither empty nor 32 bytes.</exception>
    public JumbfDescription(
        Guid typeUuid,
        string? label = null,
        bool requestable = false,
        uint? id = null,
        ReadOnlySpan<byte> sha256 = default,
        JumbfBox? privateBox = null)
    {
        if (label is not null)
        {
            if (label.Contains('\0', StringComparison.Ordinal))
            {
                throw new ArgumentException("A label must not contain U+0000.", nameof(label));
            }

            try
            {
                _ = JumbfWriter.StrictUtf8.GetByteCount(label);
            }
            catch (System.Text.EncoderFallbackException ex)
            {
                throw new ArgumentException("A label must be well-formed Unicode text.", nameof(label), ex);
            }
        }

        if (!sha256.IsEmpty && sha256.Length != Sha256Length)
        {
            throw new ArgumentException("A SHA-256 digest is exactly 32 bytes.", nameof(sha256));
        }

        TypeUuid = typeUuid;
        Label = label;
        Requestable = requestable;
        Id = id;
        _sha256 = sha256.IsEmpty ? [] : sha256.ToArray();
        PrivateBox = privateBox;
    }

    /// <summary>Gets the content type UUID.</summary>
    public Guid TypeUuid { get; }

    /// <summary>Gets the label, or <see langword="null"/> when the description has none.</summary>
    public string? Label { get; }

    /// <summary>Gets a value indicating whether the box is requestable by label.</summary>
    public bool Requestable { get; }

    /// <summary>Gets the numeric ID, or <see langword="null"/> when the description has none.</summary>
    public uint? Id { get; }

    /// <summary>Gets the SHA-256 digest, empty when the description has none.</summary>
    public ReadOnlyMemory<byte> Sha256 => _sha256;

    /// <summary>Gets a value indicating whether a SHA-256 digest is present.</summary>
    public bool HasSha256 => _sha256.Length != 0;

    /// <summary>Gets the private box stored inside the description box, or <see langword="null"/>.</summary>
    public JumbfBox? PrivateBox { get; }

    /// <summary>Gets the toggles byte that the writer emits for this description.</summary>
    public byte Toggles
    {
        get
        {
            byte toggles = 0;
            if (Requestable)
            {
                toggles |= RequestableToggle;
            }

            if (Label is not null)
            {
                toggles |= LabelToggle;
            }

            if (Id is not null)
            {
                toggles |= IdToggle;
            }

            if (HasSha256)
            {
                toggles |= Sha256Toggle;
            }

            if (PrivateBox is not null)
            {
                toggles |= PrivateToggle;
            }

            return toggles;
        }
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Label is null ? TypeUuid.ToString("D") : $"{TypeUuid:D} '{Label}'";
    }
}
