// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Builds a small PDF file with object streams and a cross-reference stream for the tests of T27.01.04: the header, objects that go through
/// the packer, and the tail. Every object is a dictionary <c>&lt;&lt;/Type/Test/Value n&gt;&gt;</c> so that its bytes are easy to write down by hand.
/// </summary>
internal sealed class PackedFile : IDisposable
{
    public static readonly byte[] Identifier = [0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF, 0xFE, 0xDC, 0xBA, 0x98, 0x76, 0x54, 0x32, 0x10];

    public const string IdentifierHex = "0123456789ABCDEFFEDCBA9876543210";

    private readonly MemoryStream _memory = new();
    private readonly Stream _destination;

    public PackedFile(int maxPerStream = 100, bool enabled = true, Func<Stream, Stream>? wrap = null, int bufferSize = CountingOutput.DefaultBufferSize)
    {
        _destination = wrap is null ? _memory : wrap(_memory);
        Output = new CountingOutput(_destination, bufferSize);
        Objects = new PdfObjectWriter(Output);
        Streams = new PdfStreamWriter(Objects);
        Packer = new ObjectStreamPacker(Objects, Streams, maxPerStream, enabled);
        PdfFileStructure.WriteHeader(Output, 1, 7);
    }

    public CountingOutput Output { get; }

    public PdfObjectWriter Objects { get; }

    public PdfStreamWriter Streams { get; }

    public ObjectStreamPacker Packer { get; }

    /// <summary>Allocates the numbers up to <paramref name="lastNumber"/> first, then writes the objects <paramref name="firstNumber"/> to <paramref name="lastNumber"/> through the packer, in order.</summary>
    public void WriteObjects(int lastNumber, int firstNumber = 1)
    {
        while (Objects.ObjectCount <= lastNumber)
        {
            _ = Objects.AllocateObjectNumber();
        }

        for (int number = firstNumber; number <= lastNumber; number++)
        {
            WriteTestObject(number);
        }
    }

    /// <summary>Writes <c>&lt;&lt;/Type/Test/Value n&gt;&gt;</c> as object n through the packer.</summary>
    public void WriteTestObject(int number, ObjectStreamExclusion exclusion = ObjectStreamExclusion.None)
    {
        PdfValueWriter values = Packer.BeginObject(number, exclusion);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Test"u8);
        values.WriteName("Value"u8);
        values.WriteInteger(number);
        values.EndDictionary();
        Packer.EndObject();
    }

    /// <summary>Writes an unfiltered stream object of the given data at the top level.</summary>
    public void WriteStream(int number, byte[] data)
    {
        _ = Streams.Write(number, data, PdfStreamFilter.None);
    }

    /// <summary>Flushes the packer, writes the cross-reference stream and returns the bytes of the file.</summary>
    public byte[] Finish(int info = 0, int encrypt = 0)
    {
        Packer.Flush();
        _ = CrossReferenceStream.Write(Objects, Streams, Packer, Identifier, info, encrypt);
        Output.Flush();
        return _memory.ToArray();
    }

    public byte[] Bytes()
    {
        Output.Flush();
        return _memory.ToArray();
    }

    public void Dispose()
    {
        Packer.Dispose();
        Streams.Dispose();
        Output.Dispose();
        _destination.Dispose();
    }
}

/// <summary>An entry of a cross-reference stream as a consumer reads it.</summary>
internal readonly record struct XrefEntry(int Type, long Field2, long Field3);

/// <summary>
/// Reads the cross-reference stream at the end of a file the way a PDF consumer does (ISO 32000-2 section 7.5.8 and the PNG predictors of
/// section 7.4.4.4), with code that is independent of the writer: <c>startxref</c>, the stream object, the Flate data, the Up predictor and
/// the entries.
/// </summary>
internal sealed partial class DecodedXrefStream
{
    private DecodedXrefStream(string text)
    {
        Text = text;
    }

    public string Text { get; }

    public long StartXref { get; private set; }

    public string Dictionary { get; private set; } = "";

    public int Number { get; private set; }

    public int Length { get; private set; }

    public int[] Widths { get; private set; } = [];

    public int Size { get; private set; }

    public int Columns { get; private set; }

    public byte[] RawData { get; private set; } = [];

    public byte[] Decoded { get; private set; } = [];

    public List<XrefEntry> Entries { get; } = [];

    public static DecodedXrefStream Read(byte[] file)
    {
        string text = Encoding.Latin1.GetString(file);
        DecodedXrefStream result = new(text);
        Assert.IsTrue(text.EndsWith("\n%%EOF\n", StringComparison.Ordinal), "The file must end with %%EOF and one line feed.");
        int startxref = text.LastIndexOf("startxref\n", StringComparison.Ordinal);
        Assert.IsGreaterThanOrEqualTo(0, startxref, "No startxref found.");
        int offsetStart = startxref + "startxref\n".Length;
        int offsetEnd = text.IndexOf('\n', offsetStart);
        result.StartXref = long.Parse(text.AsSpan(offsetStart, offsetEnd - offsetStart), CultureInfo.InvariantCulture);

        Match header = ObjectHeader().Match(text, (int)result.StartXref);
        Assert.IsTrue(header.Success && header.Index == result.StartXref, "startxref must point at an object header.");
        result.Number = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
        int dictionaryStart = header.Index + header.Length;
        int streamKeyword = text.IndexOf("\nstream\n", dictionaryStart, StringComparison.Ordinal);
        result.Dictionary = text[dictionaryStart..streamKeyword];
        Assert.IsTrue(result.Dictionary.StartsWith("<<", StringComparison.Ordinal) && result.Dictionary.EndsWith(">>", StringComparison.Ordinal));
        Assert.Contains("/Type/XRef", result.Dictionary);

        result.Length = Integer(result.Dictionary, "Length");
        int dataStart = streamKeyword + "\nstream\n".Length;
        Assert.AreEqual("\nendstream\nendobj\n", text.Substring(dataStart + result.Length, "\nendstream\nendobj\n".Length), "/Length must be exact.");
        result.RawData = file[dataStart..(dataStart + result.Length)];
        int afterObject = dataStart + result.Length + "\nendstream\nendobj\n".Length;
        Assert.AreEqual("startxref\n" + result.StartXref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n", text[afterObject..], "The stream is followed by startxref, its offset and %%EOF only: there is no trailer keyword.");

        Match widths = Regex.Match(result.Dictionary, @"/W\[(\d+) (\d+) (\d+)\]");
        Assert.IsTrue(widths.Success, "/W missing.");
        result.Widths = [int.Parse(widths.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(widths.Groups[2].Value, CultureInfo.InvariantCulture), int.Parse(widths.Groups[3].Value, CultureInfo.InvariantCulture)];
        result.Size = Integer(result.Dictionary, "Size");
        Assert.IsTrue(Regex.IsMatch(result.Dictionary, @"/Index\[0 " + result.Size.ToString(CultureInfo.InvariantCulture) + @"\]"), "/Index must cover every object in one subsection.");
        Assert.IsTrue(Regex.IsMatch(result.Dictionary, @"/Filter/FlateDecode"), "The stream must be Flate compressed.");
        Assert.IsTrue(Regex.IsMatch(result.Dictionary, @"/DecodeParms<<(/Columns \d+/Predictor 12|/Predictor 12/Columns \d+)>>"), "Expected /Predictor 12 with /Columns.");
        result.Columns = Integer(result.Dictionary, "Columns");
        Assert.AreEqual(result.Widths.Sum(), result.Columns, "/Columns is the length of one entry.");

        using (MemoryStream compressed = new(result.RawData))
        using (ZLibStream inflate = new(compressed, CompressionMode.Decompress))
        using (MemoryStream decoded = new())
        {
            inflate.CopyTo(decoded);
            byte[] predicted = decoded.ToArray();
            Assert.AreEqual(0, predicted.Length % (result.Columns + 1), "The data is a whole number of rows.");
            result.Decode(predicted);
        }

        return result;
    }

    /// <summary>Gets the integer that follows a key in a dictionary text.</summary>
    public static int Integer(string dictionary, string key)
    {
        Match match = Regex.Match(dictionary, "/" + key + @" (\d+)");
        Assert.IsTrue(match.Success, "/" + key + " missing in " + dictionary);
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>The predicted data that the reader inflated, before the Up predictor is undone.</summary>
    public byte[] Predicted { get; private set; } = [];

    private void Decode(byte[] predicted)
    {
        Predicted = predicted;
        int rowLength = Columns + 1;
        int rows = predicted.Length / rowLength;
        byte[] previous = new byte[Columns];
        List<byte> plain = [];
        for (int row = 0; row < rows; row++)
        {
            Assert.AreEqual((byte)2, predicted[row * rowLength], "Row " + row.ToString(CultureInfo.InvariantCulture) + " must carry the Up tag.");
            byte[] current = new byte[Columns];
            for (int column = 0; column < Columns; column++)
            {
                current[column] = (byte)(predicted[(row * rowLength) + 1 + column] + previous[column]);
            }

            plain.AddRange(current);
            Entries.Add(new XrefEntry(
                (int)ReadBigEndian(current, 0, Widths[0]),
                ReadBigEndian(current, Widths[0], Widths[1]),
                ReadBigEndian(current, Widths[0] + Widths[1], Widths[2])));
            previous = current;
        }

        Decoded = [.. plain];
        Assert.AreEqual(Size, Entries.Count, "One entry per object.");
    }

    private static long ReadBigEndian(byte[] data, int offset, int width)
    {
        long value = 0;
        for (int index = 0; index < width; index++)
        {
            value = (value << 8) | data[offset + index];
        }

        return value;
    }

    [GeneratedRegex(@"(\d+) 0 obj\n")]
    private static partial Regex ObjectHeader();
}

/// <summary>An object stream as a consumer reads it.</summary>
internal sealed class DecodedObjectStream
{
    public string Dictionary { get; private init; } = "";

    public int Count { get; private init; }

    public int First { get; private init; }

    public int Length { get; private init; }

    public List<(int Number, int Offset)> Pairs { get; } = [];

    public string Data { get; private init; } = "";

    /// <summary>Gets the text of the object at an index: from its offset to the next object or the end of the data.</summary>
    public string Body(int index)
    {
        int start = First + Pairs[index].Offset;
        int end = index + 1 < Pairs.Count ? First + Pairs[index + 1].Offset : Data.Length;
        return Data[start..end];
    }

    /// <summary>Reads the object stream that starts at an offset of the file.</summary>
    public static DecodedObjectStream ReadAt(byte[] file, long offset, int expectedNumber)
    {
        string text = Encoding.Latin1.GetString(file);
        string header = expectedNumber.ToString(CultureInfo.InvariantCulture) + " 0 obj\n";
        Assert.IsTrue(text.AsSpan((int)offset).StartsWith(header), "No object " + expectedNumber.ToString(CultureInfo.InvariantCulture) + " at " + offset.ToString(CultureInfo.InvariantCulture));
        int dictionaryStart = (int)offset + header.Length;
        int streamKeyword = text.IndexOf("\nstream\n", dictionaryStart, StringComparison.Ordinal);
        string dictionary = text[dictionaryStart..streamKeyword];
        int length = DecodedXrefStream.Integer(dictionary, "Length");
        int dataStart = streamKeyword + "\nstream\n".Length;
        Assert.AreEqual("\nendstream\nendobj\n", text.Substring(dataStart + length, "\nendstream\nendobj\n".Length), "/Length must be exact.");
        Assert.Contains("/Type/ObjStm", dictionary);
        Assert.Contains("/Filter/FlateDecode", dictionary);

        using MemoryStream compressed = new(file[dataStart..(dataStart + length)]);
        using ZLibStream inflate = new(compressed, CompressionMode.Decompress);
        using MemoryStream plain = new();
        inflate.CopyTo(plain);
        string data = Encoding.Latin1.GetString(plain.ToArray());

        int count = DecodedXrefStream.Integer(dictionary, "N");
        int first = DecodedXrefStream.Integer(dictionary, "First");
        DecodedObjectStream result = new() { Dictionary = dictionary, Count = count, First = first, Length = length, Data = data };
        string[] numbers = data[..first].Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(count * 2, numbers.Length, "The header holds N pairs.");
        for (int index = 0; index < count; index++)
        {
            result.Pairs.Add((int.Parse(numbers[2 * index], CultureInfo.InvariantCulture), int.Parse(numbers[(2 * index) + 1], CultureInfo.InvariantCulture)));
        }

        return result;
    }
}

/// <summary>An encryption hook that records the streams it is asked to encrypt and leaves the data unchanged.</summary>
internal sealed class RecordingEncryptionHook : IPdfEncryptionHook
{
    public List<int> ObjectNumbers { get; } = [];

    public void EncryptStreamData(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
    {
        ObjectNumbers.Add(objectNumber);
        plain.CopyTo(destination.GetSpan(plain.Length));
        destination.Advance(plain.Length);
    }
}
