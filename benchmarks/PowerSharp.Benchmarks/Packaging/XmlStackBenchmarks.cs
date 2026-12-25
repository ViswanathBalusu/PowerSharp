// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Benchmarks.Packaging;

/// <summary>
/// T06.14.02: a slide part read with a plain <see cref="XmlReader"/> (raw), with the limits and the normalization of the namespaces on it (safe), and with markup
/// compatibility on that (stack). From safe to stack the time may grow by 10% for a part without compatibility markup and by 25% for one with it (NFR-PKG-005).
/// </summary>
/// <remarks>
/// Every reader is asked for the same: the kind, name, namespace and value of each node and attribute. In the part with markup every tenth shape is an
/// <c>mc:AlternateContent</c> with a choice and a fallback, and the root has ignorable namespaces, of which attributes are on every fourth shape.
/// </remarks>
internal static class XmlStackBenchmarks
{
    private const string PartName = "/ppt/slides/slide1.xml";

    public static IEnumerable<IBenchmark> Create()
    {
        foreach ((string name, bool hasMarkup) in new[] { ("plain", false), ("mce", true) })
        {
            yield return Micro.Of("pkg.xml." + name + ".raw", "packaging", () => new Part(CreatePart(hasMarkup)), static part =>
            {
                using var stream = new MemoryStream(part.Bytes, writable: false);
                using var reader = XmlReader.Create(stream, part.Settings);
                _ = ReadAll(reader);
            }, "NFR-PKG-005");

            yield return Micro.Of("pkg.xml." + name + ".safe", "packaging", () => new Part(CreatePart(hasMarkup)), static part =>
            {
                using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
                using var stream = new MemoryStream(part.Bytes, writable: false);
                using var reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName, part.Resources, part.Bytes.Length));
                _ = ReadAll(reader);
            }, "NFR-PKG-005");

            yield return Micro.Of("pkg.xml." + name + ".stack", "packaging", () => new Part(CreatePart(hasMarkup)), static part =>
            {
                using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
                using var stream = new MemoryStream(part.Bytes, writable: false);
                using var reader = new MceXmlReader(
                    new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName, part.Resources, part.Bytes.Length)), part.Options, null, scope, PartName);
                _ = ReadAll(reader);
            }, "NFR-PKG-005");
        }
    }

    private static long ReadAll(XmlReader reader)
    {
        long sum = 0;
        while (reader.Read())
        {
            sum += (int)reader.NodeType + reader.LocalName.Length + reader.NamespaceURI.Length + reader.Value.Length;
            while (reader.MoveToNextAttribute())
            {
                sum += reader.LocalName.Length + reader.NamespaceURI.Length + reader.Value.Length;
            }
        }

        return sum;
    }

    // The first slide of the generated deck with its shapes many times, so that the opening of the reader does not count.
    private static byte[] CreatePart(bool hasMarkup)
    {
        const int Shapes = 400;
        string slide;
        using (var package = new ZipArchive(new MemoryStream(Input.Deck(SizeClass.XS).Bytes), ZipArchiveMode.Read))
        using (var reader = new StreamReader(package.GetEntry("ppt/slides/slide1.xml")!.Open()))
        {
            slide = reader.ReadToEnd();
        }

        const string End = "</p:sp>";
        int first = slide.IndexOf("<p:sp>", StringComparison.Ordinal);
        int length = slide.IndexOf(End, first, StringComparison.Ordinal) + End.Length - first;
        string shape = slide.Substring(first, length);
        var text = new StringBuilder(
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"");
        if (hasMarkup)
        {
            _ = text.Append(" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" xmlns:x=\"urn:example:unknown\" mc:Ignorable=\"p14 x\"");
        }

        _ = text.Append("><p:cSld><p:spTree>");
        for (int i = 0; i < Shapes; i++)
        {
            if (hasMarkup && i % 10 == 0)
            {
                _ = text.Append("<mc:AlternateContent><mc:Choice Requires=\"p14\">").Append(shape).Append("</mc:Choice><mc:Fallback>").Append(shape).Append("</mc:Fallback></mc:AlternateContent>");
            }
            else if (hasMarkup && i % 4 == 1)
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"<p:sp x:id=\"{i}\">").Append(shape.AsSpan("<p:sp>".Length));
            }
            else
            {
                _ = text.Append(shape);
            }
        }

        return Encoding.UTF8.GetBytes(text.Append("</p:spTree></p:cSld></p:sld>").ToString());
    }

    // The tables that the library keeps for all parts of a file are kept for both.
    private sealed class Part(byte[] bytes)
    {
        public byte[] Bytes { get; } = bytes;

        public XmlReaderSettings Settings { get; } = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, NameTable = new NameTable() };

        public SafeXmlReaderResources Resources { get; } = new();

        public MceOptions Options { get; } = new();
    }
}
