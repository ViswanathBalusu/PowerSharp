// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA5351 // The tests compute the /ID independently with the platform MD5 (RFC 1321); /ID is not a security control.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Debug;

namespace PowerSharp.Export.Pdf.Tests.EndToEnd;

/// <summary>
/// Exports display lists through <see cref="BackendRunner"/> and <see cref="PdfDocumentWriter"/>, and reads the parts of the result that the
/// end-to-end tests check. The readers work on the bytes with their own regular expressions and <see cref="ZLibStream"/>, not with the
/// writer's types, so the checks do not trust the code under test.
/// </summary>
internal static partial class ExportedPdf
{
    /// <summary>Uncompressed content streams in a classic file: the settings under which every content operator is on its own line.</summary>
    public static readonly PdfDocumentWriterSettings PlainClassic = new() { ObjectStreams = false, CompressContentStreams = false };

    /// <summary>Compressed content streams in a classic file.</summary>
    public static readonly PdfDocumentWriterSettings CompressedClassic = new() { ObjectStreams = false };

    /// <summary>Compressed content streams, object streams and a cross-reference stream.</summary>
    public static readonly PdfDocumentWriterSettings Packed = new();

    public static byte[] Export(IEnumerable<DisplayList> pages, PdfDocumentWriterSettings settings)
    {
        using MemoryStream output = new();
        Export(pages, settings, output);
        return output.ToArray();
    }

    public static void Export(IEnumerable<DisplayList> pages, PdfDocumentWriterSettings settings, Stream output)
    {
        using PdfDocumentWriter writer = new(output, settings);
        BackendRunner.Render(writer, DocumentInfo.Default, pages);
    }

    public static DisplayList Read(string text)
    {
        return DisplayListTextReader.Read(text.ReplaceLineEndings("\n"));
    }

    public static string Latin1(byte[] file)
    {
        return Encoding.Latin1.GetString(file);
    }

    /// <summary>Gets the offset after the last <c>startxref</c>: the cross-reference table or stream.</summary>
    public static long StartXref(byte[] file)
    {
        MatchCollection matches = StartXrefPattern().Matches(Latin1(file));
        Assert.IsNotEmpty(matches, "The file has no startxref.");
        return long.Parse(matches[^1].Groups[1].Value, CultureInfo.InvariantCulture);
    }

    /// <summary>Gets the two strings of the <c>/ID</c> array in hexadecimal.</summary>
    public static (string First, string Second) FileIds(byte[] file)
    {
        Match match = IdPattern().Match(Latin1(file), (int)StartXref(file));
        Assert.IsTrue(match.Success, "The trailer or the cross-reference stream has no /ID of two 16-byte strings.");
        return (match.Groups[1].Value, match.Groups[2].Value);
    }

    /// <summary>Gets the MD5 of every byte before the cross-reference section, in upper-case hexadecimal (FR-PDF-029).</summary>
    public static string ExpectedFileId(byte[] file)
    {
        return Convert.ToHexString(System.Security.Cryptography.MD5.HashData(file.AsSpan(0, (int)StartXref(file))));
    }

    /// <summary>Gets every top-level stream of the file with its object number and the decoded data.</summary>
    public static List<(int Number, string Dictionary, byte[] Data)> TopLevelStreams(byte[] file)
    {
        string text = Latin1(file);
        List<(int, string, byte[])> streams = [];
        foreach (Match match in StreamPattern().Matches(text))
        {
            string dictionary = match.Groups[2].Value;
            int length = int.Parse(LengthPattern().Match(dictionary).Groups[1].Value, CultureInfo.InvariantCulture);
            int start = match.Index + match.Length;
            byte[] data = file.AsSpan(start, length).ToArray();
            Assert.AreEqual("endstream", Latin1(file.AsSpan(start + length).TrimStart("\r\n"u8)[..9].ToArray()));
            if (dictionary.Contains("/FlateDecode", StringComparison.Ordinal))
            {
                using ZLibStream inflate = new(new MemoryStream(data), CompressionMode.Decompress);
                using MemoryStream decoded = new();
                inflate.CopyTo(decoded);
                data = decoded.ToArray();
            }

            streams.Add((int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), dictionary, data));
        }

        return streams;
    }

    /// <summary>Gets the decoded content streams of the file in object-number order: the streams that a page names in <c>/Contents</c>.</summary>
    public static List<string> ContentStreams(byte[] file)
    {
        List<(int Number, string Dictionary, byte[] Data)> streams = TopLevelStreams(file);
        StringBuilder objects = new(Latin1(file));
        foreach ((int _, string dictionary, byte[] data) in streams.Where(static s => s.Dictionary.Contains("/Type/ObjStm", StringComparison.Ordinal)))
        {
            _ = objects.Append('\n').Append(Encoding.Latin1.GetString(data));
        }

        HashSet<int> contents = [.. ContentsPattern().Matches(objects.ToString()).Select(static m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))];
        return [.. streams.Where(s => contents.Contains(s.Number)).OrderBy(static s => s.Number).Select(static s => Encoding.ASCII.GetString(s.Data))];
    }

    /// <summary>Gets the body of a top-level object of a classic file.</summary>
    public static string ObjectBody(byte[] file, int number)
    {
        string text = Latin1(file);
        Match match = Regex.Match(text, "(?:^|\\n)" + number.ToString(CultureInfo.InvariantCulture) + " 0 obj\\s*(.*?)\\s*endobj", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, "Object " + number.ToString(CultureInfo.InvariantCulture) + " is not a top-level object.");
        return match.Groups[1].Value;
    }

    [GeneratedRegex("startxref\\s+(\\d+)\\s+%%EOF", RegexOptions.CultureInvariant)]
    private static partial Regex StartXrefPattern();

    [GeneratedRegex("/ID\\s*\\[\\s*<([0-9A-Fa-f]{32})>\\s*<([0-9A-Fa-f]{32})>\\s*\\]", RegexOptions.CultureInvariant)]
    private static partial Regex IdPattern();

    [GeneratedRegex("(\\d+) 0 obj\\s*<<((?:(?!>>\\s*stream|endobj).)*?)>>\\s*stream\\r?\\n", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex StreamPattern();

    [GeneratedRegex("/Length (\\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex LengthPattern();

    [GeneratedRegex("/Contents (\\d+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex ContentsPattern();
}
