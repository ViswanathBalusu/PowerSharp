// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.IO.Compression;
using System.Text;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Tests of the object layer (T27.01.02): object numbering, the <c>n 0 obj</c> framing with LF only, stream lengths after Flate and
/// after the encryption hook, and identical bytes for seekable and non-seekable output. Expected texts are written by hand from ISO 32000-2
/// section 7.3.8 and spec 27 FR-PDF-021 to FR-PDF-023; Flate data is checked by inflating it with the framework's decoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfObjectWriterTests
{
    private const string StreamTail = "\nendstream\nendobj\n";

    private static byte[] PatternData(int length)
    {
        byte[] data = new byte[length];
        for (int index = 0; index < length; index++)
        {
            data[index] = (byte)((index % 17) + (index / 400 % 5));
        }

        return data;
    }

    private static byte[] Inflate(byte[] zlib)
    {
        using MemoryStream source = new(zlib);
        using ZLibStream stream = new(source, CompressionMode.Decompress);
        using MemoryStream result = new();
        stream.CopyTo(result);
        return result.ToArray();
    }

    // Splits "n 0 obj\n<<dict>>\nstream\n" + data + StreamTail into the dictionary text and the data bytes.
    private static (string Dictionary, byte[] Data) SplitStreamObject(byte[] file)
    {
        string text = Encoding.Latin1.GetString(file);
        int dictionaryEnd = text.IndexOf(">>\nstream\n", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, dictionaryEnd, "No dictionary followed by stream was found.");
        Assert.IsTrue(text.EndsWith(StreamTail, StringComparison.Ordinal), "The object does not end with endstream, endobj and LF.");
        int dataStart = dictionaryEnd + ">>\nstream\n".Length;
        return (text[..(dictionaryEnd + 2)], file[dataStart..^StreamTail.Length]);
    }

    private static int ReadLength(string dictionary)
    {
        int at = dictionary.LastIndexOf("/Length ", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, at, "No /Length found in " + dictionary);
        string digits = new([.. dictionary[(at + 8)..].TakeWhile(char.IsAsciiDigit)]);
        return int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Run(Action<PdfObjectWriter, PdfStreamWriter> write, Stream? destination = null, int bufferSize = CountingOutput.DefaultBufferSize)
    {
        MemoryStream memory = new();
        using CountingOutput output = new(destination ?? memory, bufferSize);
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);
        write(objects, streams);
        output.Flush();
        return memory.ToArray();
    }

    // Numbering ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void AllocateObjectNumber_FromANewWriter_StartsAfterTheReservedCatalogAndPageTree()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);

        Assert.AreEqual(1, PdfObjectWriter.CatalogObjectNumber);
        Assert.AreEqual(2, PdfObjectWriter.PageTreeRootObjectNumber);
        Assert.AreEqual(3, objects.ObjectCount);
        Assert.AreEqual(3, objects.AllocateObjectNumber());
        Assert.AreEqual(4, objects.AllocateObjectNumber());
        Assert.AreEqual(5, objects.AllocateObjectNumber());
        Assert.AreEqual(6, objects.ObjectCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void FirstUnwrittenObject_UntilEveryAllocatedObjectIsWritten_NamesTheLowestOne()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        int first = objects.AllocateObjectNumber();
        int second = objects.AllocateObjectNumber();

        Assert.AreEqual(1, objects.FirstUnwrittenObject());

        foreach (int number in new[] { second, 1, 2 })
        {
            objects.BeginObject(number).WriteNull();
            objects.EndObject();
        }

        Assert.AreEqual(first, objects.FirstUnwrittenObject());
        Assert.IsFalse(objects.IsWritten(first));
        Assert.IsTrue(objects.IsWritten(second));
        Assert.AreEqual(PdfObjectWriter.NotWritten, objects.GetOffset(first));

        objects.BeginObject(first).WriteNull();
        objects.EndObject();

        Assert.AreEqual(0, objects.FirstUnwrittenObject());
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void BeginObject_InAnyOrder_RecordsTheOffsetOfTheFirstDigit()
    {
        MemoryStream memory = new();
        using CountingOutput output = new(memory, bufferSize: 8);
        PdfObjectWriter objects = new(output);
        int third = objects.AllocateObjectNumber();
        int fourth = objects.AllocateObjectNumber();
        output.Write("%PDF-1.7\n"u8);

        foreach (int number in new[] { fourth, 2, third, 1 })
        {
            PdfValueWriter values = objects.BeginObject(number);
            values.BeginDictionary();
            values.WriteName("N"u8);
            values.WriteInteger(number);
            values.EndDictionary();
            objects.EndObject();
        }

        output.Flush();
        string text = Encoding.Latin1.GetString(memory.ToArray());
        foreach (int number in new[] { 1, 2, third, fourth })
        {
            long offset = objects.GetOffset(number);
            Assert.IsTrue(
                text.AsSpan((int)offset).StartsWith(number.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 0 obj\n"),
                "Object " + number + " does not start at its recorded offset " + offset);
        }

        Assert.AreEqual(9, objects.GetOffset(fourth));
        Assert.AreEqual(text.Length, output.Position);
    }

    // Framing ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-021")]
    [Requirement("FR-PDF-022")]
    public void WriteObject_Dictionary_FramesWithLfOnly()
    {
        byte[] file = Run(static (objects, _) =>
        {
            int number = objects.AllocateObjectNumber();
            objects.WriteObject(number, 5, static (values, state) =>
            {
                values.BeginDictionary();
                values.WriteName("Type"u8);
                values.WriteName("Foo"u8);
                values.WriteName("N"u8);
                values.WriteInteger(state);
                values.EndDictionary();
            });
        });

        Assert.AreEqual("3 0 obj\n<</Type/Foo/N 5>>\nendobj\n", Encoding.Latin1.GetString(file));
        Assert.DoesNotContain((byte)'\r', file);
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void WriteObject_NonDictionaryBodies_AreSeparatedFromTheKeywords()
    {
        byte[] file = Run(static (objects, _) =>
        {
            int number = objects.AllocateObjectNumber();
            objects.WriteObject(number, 0, static (values, _) => values.WriteInteger(42));
        });

        Assert.AreEqual("3 0 obj\n42\nendobj\n", Encoding.Latin1.GetString(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void BeginObject_WrongUse_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        int number = objects.AllocateObjectNumber();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => objects.BeginObject(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => objects.BeginObject(number + 1));
        Assert.ThrowsExactly<InvalidOperationException>(objects.EndObject);

        objects.BeginObject(number).WriteNull();
        Assert.AreEqual(number, objects.OpenObjectNumber);
        Assert.ThrowsExactly<InvalidOperationException>(() => objects.BeginObject(1));
        objects.EndObject();
        Assert.AreEqual(0, objects.OpenObjectNumber);

        Assert.ThrowsExactly<InvalidOperationException>(() => objects.BeginObject(number));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => objects.GetOffset(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => objects.GetOffset(number + 1));
    }

    [TestMethod]
    [Requirement("FR-PDF-022")]
    public void EndObject_WithAnOpenDictionary_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        objects.BeginObject(1).BeginDictionary();

        Assert.ThrowsExactly<InvalidOperationException>(objects.EndObject);
    }

    // Streams ---------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_Unfiltered_WritesTheExactDirectLength()
    {
        byte[] file = Run(static (objects, streams) =>
        {
            int number = objects.AllocateObjectNumber();
            int length = streams.Write(number, "BT\n"u8, PdfStreamFilter.None);
            Assert.AreEqual(3, length);
        });

        Assert.AreEqual("3 0 obj\n<</Length 3>>\nstream\nBT\n\nendstream\nendobj\n", Encoding.Latin1.GetString(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_EmptyData_WritesLengthZero()
    {
        byte[] file = Run(static (objects, streams) => streams.Write(objects.AllocateObjectNumber(), default, PdfStreamFilter.None));

        Assert.AreEqual("3 0 obj\n<</Length 0>>\nstream\n\nendstream\nendobj\n", Encoding.Latin1.GetString(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_ExtraEntries_PrecedeFilterAndLength()
    {
        byte[] file = Run(static (objects, streams) =>
        {
            int number = objects.AllocateObjectNumber();
            streams.Write(
                number,
                "q Q"u8,
                PdfStreamFilter.None,
                "Form",
                static (values, subtype) =>
                {
                    values.WriteName("Type"u8);
                    values.WriteName("XObject"u8);
                    values.WriteName("Subtype"u8);
                    values.WriteName(subtype);
                    values.WriteName("Width"u8);
                    values.WriteInteger(100);
                });
        });

        Assert.AreEqual("3 0 obj\n<</Type/XObject/Subtype/Form/Width 100/Length 3>>\nstream\nq Q\nendstream\nendobj\n", Encoding.Latin1.GetString(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_BinaryDataWithLineEndings_IsWrittenUntouched()
    {
        byte[] data = [0x0D, 0x0A, 0x00, 0xFF, 0x0A, 0x0D];
        byte[] file = Run((objects, streams) => streams.Write(objects.AllocateObjectNumber(), data, PdfStreamFilter.None));

        (string dictionary, byte[] payload) = SplitStreamObject(file);

        Assert.AreEqual("3 0 obj\n<</Length 6>>", dictionary);
        CollectionAssert.AreEqual(data, payload);
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    [Requirement("FR-PDF-042")]
    public void WriteStream_Flate_LengthIsTheCompressedSizeAndTheDataInflatesToTheInput()
    {
        byte[] data = PatternData(20_000);
        int reported = 0;
        byte[] file = Run((objects, streams) => reported = streams.Write(objects.AllocateObjectNumber(), data, PdfStreamFilter.Flate));

        (string dictionary, byte[] payload) = SplitStreamObject(file);

        Assert.StartsWith("3 0 obj\n<</Filter/FlateDecode/Length ", dictionary);
        Assert.AreEqual(payload.Length, ReadLength(dictionary));
        Assert.AreEqual(payload.Length, reported);
        Assert.IsLessThan(data.Length, payload.Length, "Repetitive data should shrink.");
        Assert.AreEqual((byte)0x78, payload[0], "A zlib stream starts with the CMF byte 0x78 for a 32 KiB window.");
        CollectionAssert.AreEqual(data, Inflate(payload));
    }

    [TestMethod]
    [Requirement("FR-PDF-042")]
    public void WriteStream_FlateOfEmptyData_IsAValidEmptyZlibStream()
    {
        byte[] file = Run(static (objects, streams) => streams.Write(objects.AllocateObjectNumber(), default, PdfStreamFilter.Flate));

        (_, byte[] payload) = SplitStreamObject(file);

        Assert.IsEmpty(Inflate(payload));
    }

    [TestMethod]
    [Requirement("FR-PDF-042")]
    public void WriteStream_FlateTwice_GivesIdenticalBytes()
    {
        byte[] data = PatternData(5_000);
        static void Write(PdfObjectWriter objects, PdfStreamWriter streams, byte[] bytes)
        {
            streams.Write(objects.AllocateObjectNumber(), bytes, PdfStreamFilter.Flate);
            streams.Write(objects.AllocateObjectNumber(), bytes, PdfStreamFilter.Flate);
        }

        byte[] first = Run((objects, streams) => Write(objects, streams, data));
        byte[] second = Run((objects, streams) => Write(objects, streams, data));

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-PDF-042")]
    public void WriteStream_FlateWithEntryCallback_KeepsEntriesFirst()
    {
        byte[] file = Run(static (objects, streams) =>
        {
            streams.Write(
                objects.AllocateObjectNumber(),
                "0 0 m"u8,
                PdfStreamFilter.Flate,
                0,
                static (values, _) =>
                {
                    values.WriteName("Subtype"u8);
                    values.WriteName("Form"u8);
                });
        });

        (string dictionary, _) = SplitStreamObject(file);

        Assert.StartsWith("3 0 obj\n<</Subtype/Form/Filter/FlateDecode/Length ", dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_CallbackLeavesAKeyWithoutValue_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);
        int number = objects.AllocateObjectNumber();

        Assert.ThrowsExactly<InvalidOperationException>(() => streams.Write(
            number,
            "x"u8,
            PdfStreamFilter.None,
            0,
            static (values, _) => values.WriteName("Type"u8)));
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_UndefinedFilter_ThrowsBeforeAnythingIsWritten()
    {
        MemoryStream memory = new();
        using CountingOutput output = new(memory);
        PdfObjectWriter objects = new(output);
        using PdfStreamWriter streams = new(objects);
        int number = objects.AllocateObjectNumber();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => streams.Write(number, "x"u8, (PdfStreamFilter)9));

        Assert.AreEqual(0, output.Position);
        Assert.IsFalse(objects.IsWritten(number));
    }

    [TestMethod]
    [Requirement("FR-PDF-042")]
    public void Constructor_UndefinedCompressionLevel_Throws()
    {
        using CountingOutput output = new(new MemoryStream());
        PdfObjectWriter objects = new(output);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfStreamWriter(objects, (CompressionLevel)42));
    }

    // Encryption hook ---------------------------------------------------------------------------------------------------------------

    private sealed class XorHook : IPdfEncryptionHook
    {
        public List<int> Objects { get; } = [];

        public void EncryptStreamData(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
        {
            Objects.Add(objectNumber);
            Span<byte> span = destination.GetSpan(plain.Length + 2);
            for (int index = 0; index < plain.Length; index++)
            {
                span[index] = (byte)(plain[index] ^ 0x5A);
            }

            span[plain.Length] = (byte)'Z';
            span[plain.Length + 1] = (byte)'Z';
            destination.Advance(plain.Length + 2);
        }
    }

    private static byte[] Decrypt(byte[] payload)
    {
        Assert.IsGreaterThanOrEqualTo(2, payload.Length);
        byte[] plain = new byte[payload.Length - 2];
        for (int index = 0; index < plain.Length; index++)
        {
            plain[index] = (byte)(payload[index] ^ 0x5A);
        }

        return plain;
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_WithHook_LengthCountsTheEncryptedBytes()
    {
        XorHook hook = new();
        byte[] file = Run((objects, streams) =>
        {
            objects.EncryptionHook = hook;
            streams.Write(objects.AllocateObjectNumber(), "hello"u8, PdfStreamFilter.None);
        });

        (string dictionary, byte[] payload) = SplitStreamObject(file);

        Assert.AreEqual("3 0 obj\n<</Length 7>>", dictionary);
        Assert.AreEqual(7, payload.Length);
        CollectionAssert.AreEqual("hello"u8.ToArray(), Decrypt(payload));
        Assert.HasCount(1, hook.Objects);
        Assert.AreEqual(3, hook.Objects[0]);
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_FlateWithHook_EncryptsTheCompressedBytes()
    {
        byte[] data = PatternData(3_000);
        XorHook hook = new();
        byte[] file = Run((objects, streams) =>
        {
            objects.EncryptionHook = hook;
            streams.Write(objects.AllocateObjectNumber(), data, PdfStreamFilter.Flate);
        });

        (string dictionary, byte[] payload) = SplitStreamObject(file);

        Assert.AreEqual(payload.Length, ReadLength(dictionary));
        CollectionAssert.AreEqual(data, Inflate(Decrypt(payload)));
    }

    [TestMethod]
    [Requirement("FR-PDF-023")]
    public void WriteStream_EncryptFalse_SkipsTheHook()
    {
        XorHook hook = new();
        byte[] file = Run((objects, streams) =>
        {
            objects.EncryptionHook = hook;
            streams.Write(objects.AllocateObjectNumber(), "hello"u8, PdfStreamFilter.None, encrypt: false);
        });

        Assert.AreEqual("3 0 obj\n<</Length 5>>\nstream\nhello\nendstream\nendobj\n", Encoding.Latin1.GetString(file));
        Assert.IsEmpty(hook.Objects);
    }

    // Non-seekable output --------------------------------------------------------------------------------------------------------------

    private static void WriteSampleFile(PdfObjectWriter objects, PdfStreamWriter streams)
    {
        objects.Output.Write("%PDF-1.7\n%âãÏÓ\n"u8);
        int content = objects.AllocateObjectNumber();
        int font = objects.AllocateObjectNumber();
        streams.Write(content, PatternData(60_000), PdfStreamFilter.Flate);
        streams.Write(
            font,
            PatternData(300),
            PdfStreamFilter.None,
            0,
            static (values, _) =>
            {
                values.WriteName("Type"u8);
                values.WriteName("Font"u8);
            });
        objects.WriteObject(
            1,
            content,
            static (values, number) =>
            {
                values.BeginDictionary();
                values.WriteName("Contents"u8);
                values.WriteReference(number);
                values.EndDictionary();
            });
        objects.WriteObject(2, 0, static (values, _) => values.WriteNull());
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    public void NonSeekableOutput_GivesTheSameBytesAsASeekableOne()
    {
        byte[] seekable = Run(static (objects, streams) => WriteSampleFile(objects, streams));

        using MemoryStream sink = new();
        using NonSeekableStream nonSeekable = new(sink);
        byte[] viaPipe = Run(static (objects, streams) => WriteSampleFile(objects, streams), nonSeekable);

        // Run returns the bytes of its own memory stream, so compare with what reached the non-seekable sink.
        CollectionAssert.AreEqual(seekable, sink.ToArray());
        Assert.IsEmpty(viaPipe);
        Assert.IsGreaterThan(0, nonSeekable.WriteCalls);
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(64)]
    [DataRow(4096)]
    public void SmallBuffer_GivesTheSameBytesAsTheDefaultBuffer(int bufferSize)
    {
        byte[] reference = Run(static (objects, streams) => WriteSampleFile(objects, streams));

        byte[] small = Run(static (objects, streams) => WriteSampleFile(objects, streams), bufferSize: bufferSize);

        CollectionAssert.AreEqual(reference, small);
    }
}
