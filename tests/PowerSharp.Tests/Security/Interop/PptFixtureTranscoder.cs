// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Tests.Security.Interop;

/// <summary>
/// Turns a PPT that PowerPoint saved without a password into the same presentation encrypted by PowerSharp's own writers (T32.02.06). There is no PPT
/// presentation writer yet, so the persist objects of the PowerPoint file are copied record by record through the real <see cref="RecordWriter"/> and
/// <see cref="PersistWriter"/>, the encryption session is added as the last persist object, and <see cref="PptPersistEncryptor"/> encrypts the objects and
/// the <c>Pictures</c> stream; the property sets are copied as they are (they stay plaintext, <c>fDocProps</c> set, as PowerPoint wrote its own encrypted
/// files). The copy is checked to be lossless before anything is encrypted.
/// </summary>
internal static class PptFixtureTranscoder
{
    /// <summary>Encrypts the presentation with RC4 CryptoAPI.</summary>
    /// <param name="plainPpt">The bytes of a PPT without a password whose persist identifiers are 1 to N without gaps and that has a single user edit.</param>
    /// <param name="password">The test password.</param>
    /// <param name="keyBits">The RC4 key size, 40 to 128 in multiples of 8.</param>
    /// <param name="seed">The seed of the deterministic random source that draws the salt and the verifier.</param>
    /// <param name="scope">The operation scope; it owns the compound file of the source until it is disposed.</param>
    /// <param name="blobs">A blob store for the parts that the package writer takes as blobs.</param>
    /// <returns>The encrypted PPT.</returns>
    internal static byte[] Encrypt(byte[] plainPpt, string password, int keyBits, ulong seed, OperationScope scope, BlobStore blobs)
    {
        using var input = new MemoryStream(plainPpt, writable: false);
        var reader = PptReader.Open(input, "twin.ppt", new PptLoadOptions(), scope);
        PersistDirectory directory = reader.Directory;
        Assert.AreEqual(1, directory.UserEditCount, "The source has one user edit.");
        Assert.AreEqual(PersistWriter.DocumentPersistId, directory.DocumentPersistId);
        uint[] ids = [.. directory.PersistIds];
        Array.Sort(ids);
        for (int i = 0; i < ids.Length; i++)
        {
            Assert.AreEqual((uint)(i + 1), ids[i], "The persist identifiers have no gaps.");
        }

        long[] offsets = new long[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            Assert.IsTrue(directory.TryGetOffset(ids[i], out offsets[i]));
        }

        long[] ordered = [.. offsets.Order()];
        long directoryOffset = directory.CurrentEdit.OffsetPersistDirectory;
        ReadOnlyMemory<byte> document = reader.Document;

        var destination = new MemoryStream();
        var records = new RecordWriter(destination, scope.Diagnostics);
        var persist = new PersistWriter(records, scope.Diagnostics);
        for (int i = 1; i < ids.Length; i++)
        {
            _ = persist.Allocate(PersistObjectKind.ExternalObjectStorage);
        }

        uint session = persist.Allocate(PersistObjectKind.EncryptionSession);
        using var secret = SecretValue.FromChars(password.AsSpan());
        using var encryptor = PptPersistEncryptor.Create(
            secret,
            new EncryptionSettings { Rc4KeyBits = keyBits },
            RandomSource.CreateDeterministic(seed),
            scope,
            requireStrongEncryption: false,
            encryptDocumentProperties: false);

        var copied = new List<(long Offset, int Length, long Source)>();
        for (int i = 0; i < ids.Length; i++)
        {
            int next = Array.IndexOf(ordered, offsets[i]) + 1;
            long end = next < ordered.Length ? ordered[next] : directoryOffset;
            ReadOnlySpan<byte> bytes = document.Span[(int)offsets[i]..(int)end];
            long start = persist.BeginObject(ids[i]);
            CopyRecords(bytes, records);
            copied.Add((start, bytes.Length, offsets[i]));
        }

        _ = persist.BeginObject(session);
        encryptor.WriteSession(records);
        PersistWriteResult written = persist.Complete(directory.CurrentEdit.LastSlideIdRef, directory.CurrentEdit.LastView);

        // The copy is lossless: every object is the bytes of the source at its new place.
        byte[] plain = destination.ToArray();
        foreach ((long offset, int length, long source) in copied)
        {
            CollectionAssert.AreEqual(document.Span.Slice((int)source, length).ToArray(), plain.AsSpan((int)offset, length).ToArray(), "The object at " + source + " was copied unchanged.");
        }

        encryptor.EncryptPersistObjects(destination, written);
        byte[] currentUser = PptPersistEncryptor.BuildCurrentUser(null, written.UserEditOffset);

        IBlobSource? pictures = null;
        if (reader.Streams.Pictures is not null)
        {
            using var pictureStream = new MemoryStream(ReadAll(reader.Streams.Pictures));
            encryptor.EncryptPicturesStream(pictureStream);
            pictures = blobs.Get(blobs.Add(pictureStream.ToArray()));
        }

        var parts = new PptPackageParts(
            blobs.Get(blobs.Add(destination.ToArray())),
            currentUser,
            pictures,
            reader.Streams.SummaryInformation is null ? null : ReadAll(reader.Streams.SummaryInformation),
            reader.Streams.DocumentSummaryInformation is null ? null : ReadAll(reader.Streams.DocumentSummaryInformation));
        using var output = new MemoryStream();
        PptPackageWriter.Write(parts, DocumentFormat.Ppt, reader.Streams.RootClassId, output, scope);
        return output.ToArray();
    }

    private static byte[] ReadAll(CfbStreamEntry entry)
    {
        using Stream stream = entry.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static void CopyRecords(ReadOnlySpan<byte> data, RecordWriter writer)
    {
        int position = 0;
        while (position < data.Length)
        {
            position = CopyRecord(data, position, writer);
        }
    }

    private static int CopyRecord(ReadOnlySpan<byte> data, int position, RecordWriter writer)
    {
        Assert.IsGreaterThanOrEqualTo(position + 8, data.Length, "A record header fits.");
        ushort versionAndInstance = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
        ushort type = BinaryPrimitives.ReadUInt16LittleEndian(data[(position + 2)..]);
        long length = BinaryPrimitives.ReadUInt32LittleEndian(data[(position + 4)..]);
        int bodyStart = position + 8;
        Assert.IsLessThanOrEqualTo((long)data.Length, bodyStart + length, "The record " + type.ToString("X4", System.Globalization.CultureInfo.InvariantCulture) + " ends inside its object.");
        int end = bodyStart + (int)length;
        byte version = (byte)(versionAndInstance & 0xF);
        ushort instance = (ushort)(versionAndInstance >> 4);
        if (version == 0xF)
        {
            writer.BeginContainer(type, instance);
            int child = bodyStart;
            while (child < end)
            {
                child = CopyRecord(data[..end], child, writer);
            }

            writer.EndContainer();
        }
        else
        {
            writer.WriteAtom(type, data[bodyStart..end], version, instance);
        }

        return end;
    }
}
