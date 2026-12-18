// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Writer;

/// <summary>The encoding of an image part of an XPS package: the extension and the media type of the part follow from it.</summary>
internal enum XpsImageFormat
{
    /// <summary>PNG: the part ends in <c>.png</c> (media type <c>image/png</c>).</summary>
    Png,

    /// <summary>JPEG: an image part ends in <c>.jpg</c> and the thumbnail in <c>.jpeg</c> (media type <c>image/jpeg</c>).</summary>
    Jpeg,
}

/// <summary>
/// The names of the parts of an XPS package (spec 28 FR-XPS-010, FR-XPS-072, section 6.4): the one place that decides what a part is called,
/// so that the relationships, the content types, the FixedDocument and the package writer read the same name.
/// </summary>
/// <remarks>
/// <para>
/// <b>Fixed names.</b> The content types, the package relationships, the sequence, the document, the document structure and the core
/// properties have one name each; a page is <c>/Documents/1/Pages/&lt;n&gt;.fpage</c> with <c>n</c> from 1 and no padding; the thumbnail is
/// <c>/Metadata/thumbnail.png</c> or <c>/Metadata/thumbnail.jpeg</c>; the relationships of a part are
/// <c>&lt;folder&gt;/_rels/&lt;file&gt;.rels</c>. These are static members.
/// </para>
/// <para>
/// <b>Derived names.</b> Fonts, images and dictionaries are named by an instance, because a name must stay unique inside the package and
/// the instance remembers what it handed out. Asking again for the same thing returns the same name, so a font, an image or a dictionary
/// that two pages use is one part. A font is named by a name-based UUID (RFC 9562 version 5, <see cref="CreateNameBased"/>) of the
/// identity of the face, the instance of a variable face and the glyph set, written with dashes in upper case; an image is named by the
/// first 16 bytes of the SHA-256 digest of its content in lower-case hexadecimal; a dictionary is named by the caller. Nothing here reads a
/// random source or a clock, so the same input in the same order gives the same names on every machine.
/// </para>
/// <para>
/// <b>Collisions.</b> Part names are equal when they are equal ignoring ASCII case (ECMA-376 part 2 section 9.1.1.1 and ECMA-388). When a
/// second, different input would get a name that is already taken, the name is derived again with the number of the attempt: a font hashes
/// the attempt too, an image or a dictionary gets the suffix <c>-2</c>, <c>-3</c>, … before the extension. The attempt is a function of the
/// order of requests, so the names stay deterministic. A hash that collides is not expected; the rule exists so that a collision is
/// handled, not so that it is likely.
/// </para>
/// <para>The instance is not thread-safe; the writer uses one per package from the thread that writes it.</para>
/// </remarks>
internal sealed class XpsPartNames
{
    /// <summary>The name of the content types part.</summary>
    public const string ContentTypes = "/[Content_Types].xml";

    /// <summary>The name of the relationships part of the package itself.</summary>
    public const string PackageRelationships = "/_rels/.rels";

    /// <summary>The name of the FixedDocumentSequence part.</summary>
    public const string FixedDocumentSequence = "/FixedDocumentSequence.fdseq";

    /// <summary>The name of the FixedDocument part; the package has one document (FR-XPS-014).</summary>
    public const string FixedDocument = "/Documents/1/FixedDocument.fdoc";

    /// <summary>The name of the document structure part.</summary>
    public const string DocumentStructure = "/Documents/1/Structure/DocStructure.struct";

    /// <summary>The name of the core properties part.</summary>
    public const string CoreProperties = "/docProps/core.xml";

    /// <summary>The folder of the FixedPage parts, without a trailing slash.</summary>
    public const string PagesFolder = "/Documents/1/Pages";

    /// <summary>The folder of the font parts, without a trailing slash.</summary>
    public const string FontsFolder = "/Documents/1/Resources/Fonts";

    /// <summary>The folder of the image parts, without a trailing slash.</summary>
    public const string ImagesFolder = "/Documents/1/Resources/Images";

    /// <summary>The folder of the resource dictionary parts, without a trailing slash.</summary>
    public const string DictionariesFolder = "/Documents/1/Resources/Dictionaries";

    /// <summary>The longest name of a resource dictionary, in characters.</summary>
    public const int MaxDictionaryNameLength = 64;

    /// <summary>The length of the SHA-256 digest that names an image, in bytes.</summary>
    public const int DigestLength = 32;

    // The part of the digest that appears in the name: 16 bytes, 32 hexadecimal digits.
    private const int NameDigestBytes = 16;

    private const string RelationshipsExtension = ".rels";

    private static readonly Guid s_dnsNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

    private static readonly Guid s_namespace = CreateNameBased(s_dnsNamespace, "xps.powersharp.dev"u8);

    // What has been handed out, by what was asked for and by the name without regard to case.
    private readonly Dictionary<string, string> _byKey = new(StringComparer.Ordinal);

    private readonly HashSet<string> _issued = new(StringComparer.OrdinalIgnoreCase);

    // The GUID of each font part handed out, by the name of the part.
    private readonly Dictionary<string, Guid> _fontGuids = new(StringComparer.Ordinal);

    /// <summary>Gets the namespace UUID of the font names: the version 5 UUID of the DNS name <c>xps.powersharp.dev</c> in the DNS namespace of RFC 9562 appendix B.</summary>
    public static Guid Namespace => s_namespace;

    /// <summary>Gets the number of derived names (fonts, images and dictionaries) handed out so far.</summary>
    public int Count => _byKey.Count;

    /// <summary>Computes the UUID version 5 of a name in a namespace (RFC 9562 section 5.5): SHA-1 of the namespace bytes followed by the name, with the version and variant bits set.</summary>
    /// <param name="namespaceId">The namespace UUID.</param>
    /// <param name="name">The bytes of the name.</param>
    /// <returns>The UUID.</returns>
    public static Guid CreateNameBased(Guid namespaceId, ReadOnlySpan<byte> name)
    {
        byte[] data = new byte[16 + name.Length];
        _ = namespaceId.TryWriteBytes(data, bigEndian: true, out _);
        name.CopyTo(data.AsSpan(16));

        Span<byte> hash = stackalloc byte[SHA1.HashSizeInBytes];
#pragma warning disable CA5350 // RFC 9562 defines UUID version 5 as SHA-1 based; this is an identifier, not a security control.
        _ = SHA1.HashData(data, hash);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        return new Guid(hash[..16], bigEndian: true);
    }

    /// <summary>
    /// Takes a part name that the writer chose itself, so that no derived name equals it. A part name is the same ignoring ASCII case.
    /// </summary>
    /// <param name="partName">The name of the part.</param>
    /// <returns><see langword="true"/> when the name was free; <see langword="false"/> when it was already taken.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    public bool Reserve(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        return _issued.Add(partName);
    }

    /// <summary>Gets the name of the FixedPage part of a page (FR-XPS-010).</summary>
    /// <param name="number">The number of the page, from 1.</param>
    /// <returns>For example <c>/Documents/1/Pages/3.fpage</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is below 1.</exception>
    public static string Page(int number)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        return PagesFolder + "/" + number.ToString(CultureInfo.InvariantCulture) + ".fpage";
    }

    /// <summary>Gets the name of the thumbnail part (FR-XPS-010).</summary>
    /// <param name="format">The encoding of the thumbnail.</param>
    /// <returns><c>/Metadata/thumbnail.png</c> or <c>/Metadata/thumbnail.jpeg</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined format.</exception>
    public static string Thumbnail(XpsImageFormat format)
    {
        return format switch
        {
            XpsImageFormat.Png => "/Metadata/thumbnail.png",
            XpsImageFormat.Jpeg => "/Metadata/thumbnail.jpeg",
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    /// <summary>Gets the name of the relationships part of a part: <c>&lt;folder&gt;/_rels/&lt;file&gt;.rels</c> (ECMA-376 part 2 section 9.3.2).</summary>
    /// <param name="partName">The name of the part; it starts with <c>/</c> and names a file, so it does not end in <c>/</c>.</param>
    /// <returns>For example <c>/Documents/1/Pages/_rels/1.fpage.rels</c>; for <c>/FixedDocumentSequence.fdseq</c> it is <c>/_rels/FixedDocumentSequence.fdseq.rels</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="partName"/> is not the name of a part, or is already a relationships part.</exception>
    public static string RelationshipsOf(string partName)
    {
        ArgumentNullException.ThrowIfNull(partName);
        int slash = partName.LastIndexOf('/');
        if (partName.Length < 2 || partName[0] != '/' || slash == partName.Length - 1)
        {
            throw new ArgumentException("A part name starts with '/' and names a file.", nameof(partName));
        }

        if (partName.EndsWith(RelationshipsExtension, StringComparison.OrdinalIgnoreCase) && partName.Contains("/_rels/", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A relationships part has no relationships part of its own.", nameof(partName));
        }

        return string.Concat(partName.AsSpan(0, slash), "/_rels/", partName.AsSpan(slash + 1), RelationshipsExtension);
    }

    /// <summary>Computes the digest that names an image: SHA-256 of its content (the encoded bytes, or for a raster island the pixels).</summary>
    /// <param name="content">The bytes to hash.</param>
    /// <returns>The 32 bytes of the digest.</returns>
    public static byte[] ContentDigest(ReadOnlySpan<byte> content)
    {
        return SHA256.HashData(content);
    }

    /// <summary>Gets the name of the font part of a face and glyph set (FR-XPS-010, FR-XPS-072, section 6.4), and the GUID that obfuscates it.</summary>
    /// <param name="identity">The identity of the face: its content hash and face index enter the GUID.</param>
    /// <param name="variation">The location of the instance; <see cref="VariationCoordinates.Default"/> for a static face.</param>
    /// <param name="glyphs">The glyph IDs that the document shows with the font, in any order and with repeats; the GUID is that of the sorted set.</param>
    /// <param name="obfuscated"><see langword="true"/> for an obfuscated font (<c>.odttf</c>), <see langword="false"/> for a plain one (<c>.ttf</c>).</param>
    /// <param name="fontGuid">The GUID of the part, which is also the obfuscation key of section 6.4; the part name carries it in upper case.</param>
    /// <returns>For example <c>/Documents/1/Resources/Fonts/0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="identity"/> is <see langword="null"/>.</exception>
    public string Font(FontFaceIdentity identity, in VariationCoordinates variation, ReadOnlySpan<ushort> glyphs, bool obfuscated, out Guid fontGuid)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ReadOnlySpan<ushort> set = CanonicalGlyphs(glyphs);
        string extension = obfuscated ? ".odttf" : ".ttf";

        // The key says what was asked for; the same request yields the same part (and the same GUID).
        byte[] input = FontInput(identity, variation, set, attempt: 0);
        string key = "font:" + extension + ":" + Convert.ToHexString(SHA256.HashData(input));
        if (_byKey.TryGetValue(key, out string? known))
        {
            fontGuid = _fontGuids[known];
            return known;
        }

        for (int attempt = 0; ; attempt++)
        {
            Guid candidate = CreateNameBased(s_namespace, FontInput(identity, variation, set, attempt));
            string name = FontsFolder + "/" + FormatGuid(candidate) + extension;
            if (_issued.Add(name))
            {
                _byKey[key] = name;
                _fontGuids[name] = candidate;
                fontGuid = candidate;
                return name;
            }
        }
    }

    /// <summary>Gets the name of the image part of a content digest (FR-XPS-010): <c>/Documents/1/Resources/Images/&lt;hash&gt;.png</c> or <c>.jpg</c>.</summary>
    /// <param name="digest">The SHA-256 digest of the content (<see cref="ContentDigest"/>); 32 bytes. The name holds its first 16 bytes in lower-case hexadecimal.</param>
    /// <param name="format">The encoding of the image.</param>
    /// <returns>The name; the same digest and format give the same name, and a different digest that shares the first 16 bytes gets <c>-2</c>, <c>-3</c>, … before the extension.</returns>
    /// <exception cref="ArgumentException"><paramref name="digest"/> is not 32 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="format"/> is not a defined format.</exception>
    public string Image(ReadOnlySpan<byte> digest, XpsImageFormat format)
    {
        if (digest.Length != DigestLength)
        {
            throw new ArgumentException("An image digest is 32 bytes (SHA-256).", nameof(digest));
        }

        string extension = format switch
        {
            XpsImageFormat.Png => ".png",
            XpsImageFormat.Jpeg => ".jpg",
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
        string hash = Convert.ToHexStringLower(digest[..NameDigestBytes]);
        string key = "image:" + extension + ":" + Convert.ToHexStringLower(digest);
        return Claim(key, ImagesFolder + "/" + hash, extension);
    }

    /// <summary>Gets the name of a resource dictionary part (FR-XPS-010): <c>/Documents/1/Resources/Dictionaries/&lt;name&gt;.dict</c>.</summary>
    /// <param name="name">The name chosen by the writer: 1 to <see cref="MaxDictionaryNameLength"/> ASCII letters, digits, <c>-</c> and <c>_</c>, starting with a letter or digit.</param>
    /// <returns>The name; the same <paramref name="name"/> gives the same part, and a name that differs only in case gets <c>-2</c>, <c>-3</c>, … before the extension.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> breaks the rules above.</exception>
    public string ResourceDictionary(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsDictionaryName(name))
        {
            throw new ArgumentException("A dictionary name is 1 to 64 ASCII letters, digits, '-' and '_', and starts with a letter or digit.", nameof(name));
        }

        return Claim("dictionary:" + name, DictionariesFolder + "/" + name, ".dict");
    }

    // Formats a GUID the way the part name and the obfuscation key use it (section 6.4): 32 hexadecimal digits in 8-4-4-4-12 groups, upper case.
    private static string FormatGuid(Guid guid)
    {
        return guid.ToString("D", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    private static bool IsDictionaryName(string name)
    {
        if (name.Length is 0 or > MaxDictionaryNameLength || !char.IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    // The glyph IDs ascending without repeats: the span itself when it already is, a sorted copy otherwise.
    private static ReadOnlySpan<ushort> CanonicalGlyphs(ReadOnlySpan<ushort> glyphs)
    {
        bool ordered = true;
        for (int i = 1; i < glyphs.Length && ordered; i++)
        {
            ordered = glyphs[i] > glyphs[i - 1];
        }

        if (ordered)
        {
            return glyphs;
        }

        ushort[] sorted = glyphs.ToArray();
        Array.Sort(sorted);
        int count = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            if (i == 0 || sorted[i] != sorted[i - 1])
            {
                sorted[count++] = sorted[i];
            }
        }

        return sorted.AsSpan(0, count);
    }

    // The bytes that the font GUID is derived from, all numbers big-endian: the content hash (32), the face index (4), the number of
    // variation coordinates (2) and each coordinate (4), the number of glyphs (4) and each glyph ID (2), and the attempt (4). The counts make
    // the input prefix-free, so no two different requests give the same bytes.
    private static byte[] FontInput(FontFaceIdentity identity, in VariationCoordinates variation, ReadOnlySpan<ushort> glyphs, int attempt)
    {
        ReadOnlySpan<byte> hash = identity.ContentHash;
        ReadOnlySpan<int> coordinates = variation.Normalized;
        byte[] input = new byte[hash.Length + 4 + 2 + (4 * coordinates.Length) + 4 + (2 * glyphs.Length) + 4];
        Span<byte> rest = input;
        hash.CopyTo(rest);
        rest = rest[hash.Length..];
        BinaryPrimitives.WriteInt32BigEndian(rest, identity.FaceIndex);
        rest = rest[4..];
        BinaryPrimitives.WriteUInt16BigEndian(rest, (ushort)coordinates.Length);
        rest = rest[2..];
        foreach (int coordinate in coordinates)
        {
            BinaryPrimitives.WriteInt32BigEndian(rest, coordinate);
            rest = rest[4..];
        }

        BinaryPrimitives.WriteInt32BigEndian(rest, glyphs.Length);
        rest = rest[4..];
        foreach (ushort glyph in glyphs)
        {
            BinaryPrimitives.WriteUInt16BigEndian(rest, glyph);
            rest = rest[2..];
        }

        BinaryPrimitives.WriteInt32BigEndian(rest, attempt);
        return input;
    }

    // Returns the name handed out for a key, or claims the first free one of stem + suffix + extension: no suffix, then -2, -3, ...
    private string Claim(string key, string stem, string extension)
    {
        if (_byKey.TryGetValue(key, out string? known))
        {
            return known;
        }

        for (int attempt = 0; ; attempt++)
        {
            var name = new StringBuilder(stem);
            if (attempt > 0)
            {
                _ = name.Append('-').Append((attempt + 1).ToString(CultureInfo.InvariantCulture));
            }

            string candidate = name.Append(extension).ToString();
            if (_issued.Add(candidate))
            {
                _byKey[key] = candidate;
                return candidate;
            }
        }
    }
}
