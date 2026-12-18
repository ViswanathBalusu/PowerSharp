// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using Rc4Cipher = PowerSharp.Security.Ciphers.Rc4;

namespace PowerSharp.Security.Rc4;

/// <summary>The RC4 keys of the blocks of one encrypted PPT: the key of a block number is derived from <c>H0</c> on use ([MS-OFFCRYPTO] 2.3.5.2).</summary>
internal interface IRc4BlockKeys
{
    /// <summary>Gets the key size in bits of the session: 40 to 128 in multiples of 8.</summary>
    int KeyBits { get; }

    /// <summary>Derives the key of a block into a buffer.</summary>
    /// <param name="block">The block number.</param>
    /// <param name="destination">Receives the key; it is <see cref="Rc4CryptoApiKeys.KeyLength"/> of <see cref="KeyBits"/> bytes long, and the caller clears it.</param>
    void DeriveKey(uint block, Span<byte> destination);
}

/// <summary>
/// The block keys of a session from the <c>H0</c> of a password, for the writer of an encrypted PPT, which has no verifier to ask (FR-SEC-071).
/// It owns a copy of <c>H0</c> and clears it on <see cref="Dispose"/>.
/// </summary>
internal sealed class Rc4BaseHashKeys : IRc4BlockKeys, IDisposable
{
    private readonly byte[] _baseHash;

    /// <summary>Initializes the keys.</summary>
    /// <param name="baseHash">The 20-byte <c>H0</c> that <see cref="Rc4CryptoApiKeys.DeriveBaseHash"/> returned; it is copied.</param>
    /// <param name="keyBits">The key size in bits: 40 to 128 in multiples of 8.</param>
    /// <exception cref="ArgumentException"><paramref name="baseHash"/> is not 20 bytes long.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keyBits"/> is not 40 to 128 in multiples of 8.</exception>
    internal Rc4BaseHashKeys(ReadOnlySpan<byte> baseHash, int keyBits)
    {
        if (baseHash.Length != Rc4CryptoApiKeys.HashBytes)
        {
            throw new ArgumentException("The base hash must be 20 bytes long.", nameof(baseHash));
        }

        _ = Rc4CryptoApiKeys.KeyLength(keyBits);
        _baseHash = baseHash.ToArray();
        KeyBits = keyBits;
    }

    /// <inheritdoc/>
    public int KeyBits { get; }

    /// <inheritdoc/>
    public void DeriveKey(uint block, Span<byte> destination)
    {
        Rc4CryptoApiKeys.DeriveKey(_baseHash, block, KeyBits, destination);
    }

    /// <summary>Clears the copy of <c>H0</c>.</summary>
    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(_baseHash);
    }
}

/// <summary>The block keys of an accepted password, from the verifier that holds its <c>H0</c> (the reader of an encrypted PPT).</summary>
internal sealed class Rc4VerifierKeys : IRc4BlockKeys
{
    private readonly Rc4PasswordVerifier _verifier;

    /// <summary>Initializes the keys over a verifier that accepted a password; the verifier stays the caller's.</summary>
    /// <param name="verifier">The verifier.</param>
    /// <exception cref="ArgumentNullException"><paramref name="verifier"/> is <see langword="null"/>.</exception>
    internal Rc4VerifierKeys(Rc4PasswordVerifier verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        _verifier = verifier;
    }

    /// <inheritdoc/>
    public int KeyBits => _verifier.KeyBits;

    /// <inheritdoc/>
    public void DeriveKey(uint block, Span<byte> destination)
    {
        _verifier.DeriveKey(block, destination);
    }
}

/// <summary>One stream or storage of an <c>EncryptedSummary</c> stream, decrypted (<c>EncryptedStreamDescriptor</c>, [MS-OFFCRYPTO] 2.3.5.3).</summary>
/// <param name="Name">The name of the stream or storage, for the property sets <c>\u0005SummaryInformation</c> and <c>\u0005DocumentSummaryInformation</c>.</param>
/// <param name="IsStream"><see langword="true"/> for a stream, <see langword="false"/> for a storage (the bytes of a compound file).</param>
/// <param name="Block">The block number whose key encrypted the entry.</param>
/// <param name="Data">The plaintext.</param>
internal sealed record EncryptedSummaryEntry(string Name, bool IsStream, uint Block, byte[] Data);

/// <summary>The decrypted content of an <c>EncryptedSummary</c> stream.</summary>
internal sealed class EncryptedSummaryContent
{
    /// <summary>Initializes the content.</summary>
    /// <param name="entries">The decrypted entries in the order of the descriptor array.</param>
    internal EncryptedSummaryContent(IReadOnlyList<EncryptedSummaryEntry> entries)
    {
        Entries = entries;
    }

    /// <summary>Gets the entries in the order of the descriptor array.</summary>
    internal IReadOnlyList<EncryptedSummaryEntry> Entries { get; }

    /// <summary>Gets the plaintext <c>\u0005SummaryInformation</c> stream, or an empty memory when the stream has none.</summary>
    internal ReadOnlyMemory<byte> SummaryInformation => Find(PptStreamSet.SummaryInformationName);

    /// <summary>Gets the plaintext <c>\u0005DocumentSummaryInformation</c> stream, or an empty memory when the stream has none.</summary>
    internal ReadOnlyMemory<byte> DocumentSummaryInformation => Find(PptStreamSet.DocumentSummaryInformationName);

    private ReadOnlyMemory<byte> Find(string name)
    {
        foreach (EncryptedSummaryEntry entry in Entries)
        {
            if (entry.IsStream && string.Equals(entry.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Data;
            }
        }

        return ReadOnlyMemory<byte>.Empty;
    }
}

/// <summary>What goes into the compound file for the document properties of an encrypted PPT (FR-SEC-078).</summary>
/// <param name="SummaryInformation">The <c>\u0005SummaryInformation</c> stream of the root storage, or <see langword="null"/> when the stream must not exist.</param>
/// <param name="DocumentSummaryInformation">The <c>\u0005DocumentSummaryInformation</c> stream of the root storage: the real one, or the placeholder without properties.</param>
/// <param name="EncryptedSummary">The <c>EncryptedSummary</c> stream, or <see langword="null"/> when the properties stay plaintext.</param>
/// <param name="PropertiesEncrypted">
/// <see langword="true"/> when the properties are in <paramref name="EncryptedSummary"/>. The <c>fDocProps</c> flag of the encryption header must be
/// the inverse: <see cref="EncryptedSummaryStream.DocPropsFlag"/> is set when the properties are plaintext.
/// </param>
internal readonly record struct PptSummaryOutput(byte[]? SummaryInformation, byte[] DocumentSummaryInformation, byte[]? EncryptedSummary, bool PropertiesEncrypted);

/// <summary>What <see cref="EncryptedSummaryStream.ReadPlaintextProperties"/> found.</summary>
/// <param name="Readable"><see langword="true"/> when the property sets are plaintext and were read; <see langword="false"/> when they are in the <c>EncryptedSummary</c> stream.</param>
/// <param name="Result">The counts of the mapping; default when <paramref name="Readable"/> is <see langword="false"/>.</param>
internal readonly record struct PptPlaintextProperties(bool Readable, PropertySetMapResult Result);

/// <summary>
/// The <c>EncryptedSummary</c> stream of an RC4 CryptoAPI encrypted PPT: the document properties that PowerPoint moves out of the plaintext property sets
/// (spec 32 section 4.5, FR-SEC-076, FR-SEC-078, FR-SEC-007; [MS-OFFCRYPTO] 2.3.5.3 and 2.3.5.4, [MS-PPT] 2.1.6).
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout</b> (the stream is named <c>EncryptedSummary</c>, [MS-PPT] 2.1.6): 8 bytes, <c>StreamDescriptorArrayOffset</c> and
/// <c>StreamDescriptorArraySize</c> (little-endian 32-bit); the encrypted streams one after the other, each a fresh RC4 stream of the key of its block
/// number; at the array offset, <c>EncryptedStreamDescriptorCount</c> (32 bits) and the descriptors, together one RC4 stream of the key of block 0. A
/// descriptor is <c>StreamOffset</c> (32), <c>StreamSize</c> (32), <c>Block</c> (16), <c>NameSize</c> (8, characters without the terminator), one byte
/// whose lowest bit is <c>fStream</c> (the first-listed bit of a byte is the lowest, as in the flags of <c>EncryptionHeader</c>), 4 reserved bytes and
/// the name as UTF-16LE with a terminator. With no further streams the property streams are <c>\u0005SummaryInformation</c> with block 0 and
/// <c>\u0005DocumentSummaryInformation</c> with block 1 ([MS-OFFCRYPTO] 2.3.5.4 steps 3 and 5: the block number is incremented after each stream).
/// </para>
/// <para>
/// <b>From the standard, fetched from learn.microsoft.com on 2026-12-17:</b> the layout above, the write procedure (steps 1 to 8), that the streams of
/// the property sets are written in that order, and the conditions of [MS-PPT] CryptSession10Container (with <c>fDocProps</c> clear the
/// <c>\u0005SummaryInformation</c> stream must not exist, <c>EncryptedSummary</c> must exist and <c>\u0005DocumentSummaryInformation</c> should exist and
/// be empty; with <c>fDocProps</c> set the two property sets are plaintext and equal to those of the unencrypted file). <b>Not stated by the
/// standard, chosen here:</b> the standard says step 8 initializes "the encryption key ... using a block number of 0" for the two header fields without
/// saying that they are encrypted; the writer encrypts them with a fresh block-0 stream (the key stream reuse that [MS-OFFCRYPTO] 2.3.5 lists as a
/// weakness of this stream is consistent with it), and the reader tries that first and then the header as plaintext, taking the first whose offset and
/// size fit the stream. Step 2.1 says block 0 for every further stream and 2.2 says the running block number; the reader uses the <c>Block</c> of each
/// descriptor, which is what the descriptor is for. The placeholder <c>\u0005DocumentSummaryInformation</c> ("no properties", [MS-OSHARED] 2.3.3.2) is
/// one section of the document summary format with no properties and no code page, in a stream of version 0 and system identifier 0x00020006 as
/// <see cref="PropertySetBuilder"/> writes; whether PowerPoint writes exactly these bytes is not verified against a PowerPoint file.
/// </para>
/// <para>
/// <b>Reading</b> (<see cref="Read"/>) never reads or allocates beyond the stream: the offsets and sizes are checked against it, the number of
/// descriptors against the bytes of the array, and the sum of the sizes of the entries against the stream, so that overlapping descriptors cannot make
/// the work grow with anything but the stream. A damaged stream is reported as PS2224 (the properties are not needed to open the deck) and gives
/// <see langword="null"/>; the placeholder property sets then stay what the caller maps. <b>Writing</b> (<see cref="Prepare"/>) follows
/// <c>EncryptDocumentProperties</c>. <see cref="ReadPlaintextProperties"/> is the part of <c>Inspect</c> that needs no password.
/// </para>
/// </remarks>
internal static class EncryptedSummaryStream
{
    /// <summary>The name of the stream in the root storage ([MS-PPT] 2.1.6).</summary>
    internal const string StreamName = SecurityInspector.EncryptedSummaryName;

    /// <summary>The <c>fDocProps</c> bit of the flags of the encryption header and version: set when the document properties are not encrypted ([MS-OFFCRYPTO] 2.3.2, [MS-PPT] CryptSession10Container).</summary>
    internal const uint DocPropsFlag = 0x08;

    private const int HeaderBytes = 8;
    private const int CountBytes = 4;
    private const int DescriptorFixedBytes = 16;
    private const int DescriptorMinimumBytes = DescriptorFixedBytes + 2;
    private const byte StreamFlag = 0x01;
    private const uint SystemIdentifier = 0x0002_0006;

    /// <summary>Gets a value saying whether the properties of a session are in the <c>EncryptedSummary</c> stream: <c>fDocProps</c> is clear.</summary>
    /// <param name="headerFlags">The <c>Flags</c> of the encryption header.</param>
    /// <returns><see langword="true"/> when the document properties are encrypted.</returns>
    internal static bool ArePropertiesEncrypted(uint headerFlags)
    {
        return (headerFlags & DocPropsFlag) == 0;
    }

    /// <summary>
    /// Decides what the compound file holds for the properties of an encrypted PPT (FR-SEC-078): with <paramref name="encryptDocumentProperties"/> the real
    /// property sets are encrypted into <c>EncryptedSummary</c>, the root has no <c>\u0005SummaryInformation</c> and a placeholder
    /// <c>\u0005DocumentSummaryInformation</c>; without it the property sets stay as they are and there is no <c>EncryptedSummary</c>.
    /// </summary>
    /// <param name="streams">The plaintext property sets that <see cref="PropertySetBuilder"/> made.</param>
    /// <param name="encryptDocumentProperties"><c>EncryptDocumentProperties</c> of the save.</param>
    /// <param name="keys">The block keys of the session; not used, and may be <see langword="null"/>, when the properties stay plaintext.</param>
    /// <param name="reporter">The reporter of the save operation.</param>
    /// <returns>The streams for the root storage.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="keys"/> is <see langword="null"/>, or <paramref name="keys"/> is when the properties are encrypted.</exception>
    internal static PptSummaryOutput Prepare(PropertySetStreams streams, bool encryptDocumentProperties, IRc4BlockKeys? keys, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(streams.SummaryInformation);
        ArgumentNullException.ThrowIfNull(streams.DocumentSummaryInformation);
        ArgumentNullException.ThrowIfNull(reporter);
        if (!encryptDocumentProperties)
        {
            return new PptSummaryOutput(streams.SummaryInformation, streams.DocumentSummaryInformation, null, PropertiesEncrypted: false);
        }

        ArgumentNullException.ThrowIfNull(keys);
        byte[] encrypted = Write(streams.SummaryInformation, streams.DocumentSummaryInformation, keys);
        return new PptSummaryOutput(null, CreatePlaceholder(reporter), encrypted, PropertiesEncrypted: true);
    }

    /// <summary>Creates the placeholder <c>\u0005DocumentSummaryInformation</c> stream that stands in for the encrypted one: a property set without properties.</summary>
    /// <param name="reporter">The reporter of the save operation.</param>
    /// <returns>The 56 bytes of the stream.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static byte[] CreatePlaceholder(DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        var section = new OlePropertySection(PropertySetMapper.DocumentSummaryInformationFormatId, 0, PropertySetReader.DefaultCodePage, hasCodePage: false, dictionary: null);
        var stream = new OlePropertySetStream(0, SystemIdentifier, Guid.Empty, [section]);
        return PropertySetWriter.Write(stream, reporter, PptStreamSet.DocumentSummaryInformationName);
    }

    /// <summary>
    /// Writes the <c>EncryptedSummary</c> stream with the two property sets as [MS-OFFCRYPTO] 2.3.5.4 specifies: the header, the summary information with
    /// block 0, the document summary information with block 1, then the descriptor count and array with block 0.
    /// </summary>
    /// <param name="summaryInformation">The plaintext <c>\u0005SummaryInformation</c> stream.</param>
    /// <param name="documentSummaryInformation">The plaintext <c>\u0005DocumentSummaryInformation</c> stream.</param>
    /// <param name="keys">The block keys of the session.</param>
    /// <returns>The stream.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The streams are too large for the 32-bit offsets of the format.</exception>
    internal static byte[] Write(byte[] summaryInformation, byte[] documentSummaryInformation, IRc4BlockKeys keys)
    {
        ArgumentNullException.ThrowIfNull(summaryInformation);
        ArgumentNullException.ThrowIfNull(documentSummaryInformation);
        ArgumentNullException.ThrowIfNull(keys);
        string[] names = [PptStreamSet.SummaryInformationName, PptStreamSet.DocumentSummaryInformationName];
        byte[][] plain = [summaryInformation, documentSummaryInformation];

        int arrayBytes = CountBytes;
        long dataBytes = 0;
        for (int i = 0; i < names.Length; i++)
        {
            arrayBytes += DescriptorFixedBytes + ((names[i].Length + 1) * 2);
            dataBytes += plain[i].Length;
        }

        if (HeaderBytes + dataBytes + arrayBytes > int.MaxValue)
        {
            throw new ArgumentException("The property sets are too large for an EncryptedSummary stream.", nameof(summaryInformation));
        }

        int arrayOffset = HeaderBytes + (int)dataBytes;
        byte[] output = new byte[arrayOffset + arrayBytes];
        byte[] key = new byte[Rc4CryptoApiKeys.KeyLength(keys.KeyBits)];
        try
        {
            byte[] descriptors = new byte[arrayBytes];
            BinaryPrimitives.WriteUInt32LittleEndian(descriptors, (uint)names.Length);
            int offset = HeaderBytes;
            int at = CountBytes;
            for (int i = 0; i < names.Length; i++)
            {
                keys.DeriveKey((uint)i, key);
                Rc4Cipher.Transform(key, plain[i], output.AsSpan(offset, plain[i].Length));
                Span<byte> descriptor = descriptors.AsSpan(at);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor, (uint)offset);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor[4..], (uint)plain[i].Length);
                BinaryPrimitives.WriteUInt16LittleEndian(descriptor[8..], (ushort)i);
                descriptor[10] = (byte)names[i].Length;
                descriptor[11] = StreamFlag;
                _ = Encoding.Unicode.GetBytes(names[i], descriptor[DescriptorFixedBytes..]);
                at += DescriptorFixedBytes + ((names[i].Length + 1) * 2);
                offset += plain[i].Length;
            }

            keys.DeriveKey(0, key);
            Rc4Cipher.Transform(key, descriptors, output.AsSpan(arrayOffset));

            byte[] header = new byte[HeaderBytes];
            BinaryPrimitives.WriteUInt32LittleEndian(header, (uint)arrayOffset);
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)arrayBytes);
            Rc4Cipher.Transform(key, header, output.AsSpan(0, HeaderBytes));
            return output;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>Reads and decrypts an <c>EncryptedSummary</c> stream (FR-SEC-076).</summary>
    /// <param name="stream">The whole stream.</param>
    /// <param name="keys">The block keys of the session whose password was accepted.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2224.</param>
    /// <param name="partName">The name of the stream, for diagnostics.</param>
    /// <returns>The entries, or <see langword="null"/> when the stream is damaged (PS2224 was reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="keys"/>, <paramref name="reporter"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    internal static EncryptedSummaryContent? Read(ReadOnlyMemory<byte> stream, IRc4BlockKeys keys, DiagnosticsReporter reporter, string partName = StreamName)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(partName);
        ReadOnlySpan<byte> bytes = stream.Span;
        if (bytes.Length < HeaderBytes + CountBytes)
        {
            Skip(reporter, partName, 0, "the stream is too short");
            return null;
        }

        byte[] key = new byte[Rc4CryptoApiKeys.KeyLength(keys.KeyBits)];
        try
        {
            keys.DeriveKey(0, key);
            Span<byte> header = stackalloc byte[HeaderBytes];
            Rc4Cipher.Transform(key, bytes[..HeaderBytes], header);
            if (!TryGetArray(header, bytes.Length, out int arrayOffset, out int arraySize)
                && !TryGetArray(bytes[..HeaderBytes], bytes.Length, out arrayOffset, out arraySize))
            {
                Skip(reporter, partName, 0, "the descriptor array lies outside the stream");
                return null;
            }

            byte[] array = new byte[arraySize];
            Rc4Cipher.Transform(key, bytes.Slice(arrayOffset, arraySize), array);
            return ReadEntries(bytes, array, arrayOffset, keys, key, reporter, partName);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Reads the document properties of a PPT without a password, as far as the file allows (FR-SEC-007): the plaintext property sets when the file has no
    /// <c>EncryptedSummary</c> stream, and nothing when it has one, whose content, and the placeholder next to it, no password-less reader can use.
    /// </summary>
    /// <param name="file">The opened compound file.</param>
    /// <param name="target">The document properties to fill.</param>
    /// <param name="reporter">The reporter of the operation.</param>
    /// <param name="limits">The limits of the operation; the defaults when <see langword="null"/>.</param>
    /// <returns>Whether the properties are readable and what was mapped.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="file"/>, <paramref name="target"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The file has no <c>PowerPoint Document</c> stream.</exception>
    internal static PptPlaintextProperties ReadPlaintextProperties(CompoundFile file, DocumentProperties target, DiagnosticsReporter reporter, PptLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reporter);
        if (file.Root.GetStream(StreamName) is not null)
        {
            return new PptPlaintextProperties(Readable: false, default);
        }

        var streams = PptStreamSet.Open(file, DocumentFormat.Ppt, reporter);
        return new PptPlaintextProperties(Readable: true, PropertySetMapper.MapStreams(streams, target, reporter, limits));
    }

    /// <summary>Maps the property sets of a decrypted <c>EncryptedSummary</c> stream into the document properties (FR-SEC-076).</summary>
    /// <param name="content">The decrypted content.</param>
    /// <param name="target">The document properties to fill.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limits">The limits of the load; the defaults when <see langword="null"/>.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="content"/>, <paramref name="target"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static PropertySetMapResult MapProperties(EncryptedSummaryContent content, DocumentProperties target, DiagnosticsReporter reporter, PptLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(content);
        return PropertySetMapper.Map(content.SummaryInformation, content.DocumentSummaryInformation, target, reporter, limits);
    }

    private static bool TryGetArray(ReadOnlySpan<byte> header, int length, out int offset, out int size)
    {
        uint statedOffset = BinaryPrimitives.ReadUInt32LittleEndian(header);
        uint statedSize = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        offset = 0;
        size = 0;
        if (statedOffset < HeaderBytes || statedSize < CountBytes || (long)statedOffset + statedSize > length)
        {
            return false;
        }

        offset = (int)statedOffset;
        size = (int)statedSize;
        return true;
    }

    private static EncryptedSummaryContent? ReadEntries(
        ReadOnlySpan<byte> bytes,
        ReadOnlySpan<byte> array,
        int arrayOffset,
        IRc4BlockKeys keys,
        byte[] key,
        DiagnosticsReporter reporter,
        string partName)
    {
        uint count = BinaryPrimitives.ReadUInt32LittleEndian(array);
        if (count > (uint)((array.Length - CountBytes) / DescriptorMinimumBytes))
        {
            Skip(reporter, partName, arrayOffset, "the descriptor count does not fit the array");
            return null;
        }

        var entries = new List<EncryptedSummaryEntry>((int)count);
        long decrypted = 0;
        int position = CountBytes;
        for (uint index = 0; index < count; index++)
        {
            long at = (long)arrayOffset + position;
            if (array.Length - position < DescriptorMinimumBytes)
            {
                Skip(reporter, partName, at, "a descriptor is cut short");
                break;
            }

            ReadOnlySpan<byte> descriptor = array[position..];
            uint offset = BinaryPrimitives.ReadUInt32LittleEndian(descriptor);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(descriptor[4..]);
            ushort block = BinaryPrimitives.ReadUInt16LittleEndian(descriptor[8..]);
            int nameLength = descriptor[10];
            bool isStream = (descriptor[11] & StreamFlag) != 0;
            int descriptorLength = DescriptorFixedBytes + ((nameLength + 1) * 2);
            if (descriptor.Length < descriptorLength)
            {
                Skip(reporter, partName, at, "a descriptor name is cut short");
                break;
            }

            string name = Encoding.Unicode.GetString(descriptor.Slice(DescriptorFixedBytes, nameLength * 2));
            position += descriptorLength;
            if (offset < HeaderBytes || (long)offset + size > bytes.Length || decrypted + size > bytes.Length)
            {
                Skip(reporter, partName, at, "an entry lies outside the stream");
                continue;
            }

            decrypted += size;

            byte[] data = new byte[size];
            keys.DeriveKey(block, key);
            Rc4Cipher.Transform(key, bytes.Slice((int)offset, (int)size), data);
            entries.Add(new EncryptedSummaryEntry(name, isStream, block, data));
        }

        return new EncryptedSummaryContent(entries);
    }

    private static void Skip(DiagnosticsReporter reporter, string partName, long offset, string reason)
    {
        if (!reporter.IsEnabled(DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped))
        {
            return;
        }

        reporter.Report(
            DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped,
            new DiagnosticLocation(PartName: partName, ByteOffset: offset),
            default,
            string.Create(CultureInfo.InvariantCulture, $"{partName}@{offset}:{reason}"));
    }
}
