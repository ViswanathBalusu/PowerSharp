// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Packaging.Tests.Xml;

/// <summary>
/// The reader over a scanned part (<see cref="PlainXmlDocument"/>, <see cref="PlainXmlReader"/>) against the framework reader that it stands in for: the same nodes, names, values, positions, raw XML, diagnostics and errors
/// for parts as programs write them, for everything that a part may have beyond that, and for damaged parts.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-440")]
[Requirement("FR-PKG-445")]
[Requirement("NFR-ANI-001")]
public sealed class PlainXmlReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";

    private const string Slide =
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
        + "<p:sld xmlns:a=\"urn:a\" xmlns:r=\"urn:r\" xmlns:p=\"urn:p\" show='0'>\n  <p:cSld name=\"x &gt; y\"><a:t>text &amp; \"more\" &apos;x&apos;</a:t><a:t/><a:t></a:t><a:t> </a:t></p:cSld>"
        + "<p:ext uri=\"{1}\"><p14:id xmlns:p14=\"urn:p14\" val=\"1\"/><p14:id xmlns:p14=\"urn:other\" p14:val=\"&quot;\" /></p:ext >\r\n"
        + "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\"/></p:par></p:tnLst></p:timing><q xmlns=\"urn:q\" b=\"\u00E9\"><z>\u4F60 \U0001F600</z></q></p:sld>\n";

    private const int CorpusParts = 8;

    private static readonly string[] s_pieces =
    [
        "&", "&amp;", "&#65;", "&#0;", "&x;", "<", ">", "\"", "'", "=", " ", "\t", "\r", "\n", "\r\n", "/", "/>", "</a:t>", "<a:t>", "<b/>", "<!-- c -->", "<![CDATA[x]]>", "<?pi x?>", "]]>", "<!DOCTYPE a>",
        "xmlns:a=\"urn:b\"", " xmlns=\"\"", " xmlns:a=\"\"", " xmlns:xml=\"urn:x\"", " xmlns:q=\"urn:a\" q:x=\"1\" a:x=\"2\"", " xml:space=\"preserve\"", " xml:lang=\"en\"", " id=\"1\" id=\"2\"", "a:", ":", "-", "1", "\0", "\u0001",
        "\u00E9", "\uFFFE", "\uFFFF", "\u007F", "\uFEFF", " a = \"1\"", " a='&quot;\"'", "xmlns", "<xmlns:a/>", "<xml:a/>", "<a:b:c/>",
    ];

    public TestContext TestContext { get; set; } = null!;

    /// <summary>Documents that the scan has to take, so that the gain is not lost.</summary>
    /// <param name="xml">The document.</param>
    [TestMethod]
    [DataRow(Slide)]
    [DataRow("<a/>")]
    [DataRow("\uFEFF<a></a>")]
    [DataRow("<?xml version=\"1.0\"?><a b=\"1\" c=\"2\"  d=\"3\" ><!-- --></a>", false)]
    [DataRow("<?xml version=\"1.0\" encoding=\"utf-8\"?>\n<a>\r\n<b>x\r\ny</b>\n</a>\r\n")]
    [DataRow("<a xmlns=\"urn:a\"><b xmlns=\"\"><c xmlns=\"urn:a\"/><c/></b><b/></a>")]
    [DataRow("<x:a xmlns:x=\"urn:a\" xmlns:y=\"urn:a\"><y:b x:c=\"1\" d=\"1\"/><x:b xmlns:x=\"urn:b\" x:c=\"1\"/><x:b/></x:a>")]
    [DataRow("<x:a xmlns:x=\"urn:a\" xmlns:y=\"urn:a\"><y:b x:c=\"1\" y:c=\"1\"/></x:a>", false)]
    [DataRow("<a><b></a></b>", false)]
    [DataRow("<a/><b/>", false)]
    [DataRow("<a>", false)]
    [DataRow("<x:a/>", false)]
    [DataRow("", false)]
    [DataRow("<a b=\"\t\"/>", false)]
    [DataRow("<?xml version=\"1.1\"?><a/>", false)]
    [DataRow("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><a/>", false)]
    [DataRow("<!DOCTYPE a [<!ENTITY x \"y\">]><a>&x;</a>", false)]
    public void Document_ReadsAsWithTheFrameworkReader(string xml, bool isPlain = true)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);

        Compare(bytes, xml);
        Assert.AreEqual(isPlain, IsPlain(bytes), xml);
    }

    [TestMethod]
    public void OtherEncodings_ReadAsWithTheFrameworkReader()
    {
        foreach (Encoding encoding in new[] { Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF32, Encoding.Latin1 })
        {
            foreach (string name in new[] { "UTF-8", "utf-16", "ISO-8859-1", "windows-1252", "nothing" })
            {
                byte[] bytes = [.. encoding.GetPreamble(), .. encoding.GetBytes(Slide.Replace("UTF-8", name, StringComparison.Ordinal))];
                Compare(bytes, encoding.WebName + " as " + name);
            }
        }
    }

    [TestMethod]
    public void Limits_AreThoseOfTheFrameworkReader()
    {
        ResourceLimits server = ResourceLimits.Server;
        string deep = string.Concat(Enumerable.Repeat("<a>", 30)) + string.Concat(Enumerable.Repeat("</a>", 30));
        string wide = "<a " + string.Join(' ', Enumerable.Range(0, 60).Select(static i => "b" + i.ToString(CultureInfo.InvariantCulture) + "=\"1\"")) + "/>";
        string longName = "<a><" + new string('n', 70) + "/></a>";
        string longValue = "<a><b c=\"" + new string('v', 700) + "\"/></a>";
        for (int limit = 1; limit < 80; limit++)
        {
            Compare(Encoding.UTF8.GetBytes(deep), "depth " + limit, server with { MaxXmlDepth = limit });
            Compare(Encoding.UTF8.GetBytes(wide), "attributes " + limit, server with { MaxXmlAttributesPerElement = limit });
            Compare(Encoding.UTF8.GetBytes(longName), "name " + limit, server with { MaxXmlNameLength = limit });
            Compare(Encoding.UTF8.GetBytes(longValue), "value " + (limit * 10), server with { MaxXmlAttributeValueLength = limit * 10 });
            Compare(Encoding.UTF8.GetBytes(longValue), "part " + (limit * 10), server with { MaxXmlPartBytes = limit * 10 });
        }
    }

    [TestMethod]
    public void WrongLength_ReadsAsWithTheFrameworkReader()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Slide);
        string expected = Trace(bytes, ResourceLimits.Server, null, isRaw: false);
        foreach (long length in new long[] { 0, 1, 100, bytes.Length - 1, bytes.Length, bytes.Length + 1, 1 << 20, long.MaxValue })
        {
            Assert.AreEqual(expected, Trace(bytes, ResourceLimits.Server, new SafeXmlReaderResources(), isRaw: false, length), length.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void StreamThatFails_FailsAtTheSameNode()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Slide + new string(' ', 9000));
        foreach (int place in new[] { 0, 10, 200, 1000, 5000, bytes.Length })
        {
            Assert.AreEqual(
                Trace(new FailingStream(bytes, place), ResourceLimits.Server, null, isRaw: false, null),
                Trace(new FailingStream(bytes, place), ResourceLimits.Server, new SafeXmlReaderResources(), isRaw: false, bytes.Length),
                place.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void DamagedDocuments_ReadAsWithTheFrameworkReader(int part)
    {
        // Five parts of 4,000 documents, so that each has room in the time limit on a slow computer.
        var random = new Random(20261224 + part);
        byte[] original = Encoding.UTF8.GetBytes(Slide);
        int plain = 0;
        const int Count = 4_000;
        for (int i = 0; i < Count; i++)
        {
            List<byte> bytes = [.. original];
            for (int change = random.Next(1, 3); change > 0; change--)
            {
                int place = random.Next(bytes.Count);
                switch (random.Next(5))
                {
                    case 0:
                        bytes[place] = (byte)random.Next(256);
                        break;
                    case 1:
                        bytes.RemoveRange(place, Math.Min(random.Next(1, 12), bytes.Count - place));
                        break;
                    case 2:
                        int from = random.Next(bytes.Count);
                        bytes.InsertRange(place, bytes.GetRange(from, Math.Min(random.Next(1, 40), bytes.Count - from)));
                        break;
                    default:
                        bytes.InsertRange(place, Encoding.UTF8.GetBytes(s_pieces[random.Next(s_pieces.Length)]));
                        break;
                }
            }

            byte[] damaged = [.. bytes];
            Compare(damaged, "change " + i.ToString(CultureInfo.InvariantCulture));
            plain += IsPlain(damaged) ? 1 : 0;
        }

        // Some changes leave a plain part, so that the comparison is one of two readers and not of the framework reader with itself.
        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{plain} of {Count} damaged documents are plain"));
        Assert.IsGreaterThan(Count / 20, plain);
    }

    // The corpus grows, so its files are read in parts: together they are all of them.
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void Corpus_ReadsAsWithTheFrameworkReader(int part)
    {
        CorpusFile[] files = CorpusFiles();
        for (int i = part; i < files.Length; i += CorpusParts)
        {
            foreach ((string name, byte[] content) in PartsOf(files[i].ReadAllBytes()))
            {
                Compare(content, files[i].Id + " " + name);
            }
        }
    }

    [TestMethod]
    public void Corpus_IsMostlyPlain()
    {
        int parts = 0;
        long bytes = 0;
        long plain = 0;
        foreach (CorpusFile file in CorpusFiles())
        {
            foreach ((_, byte[] content) in PartsOf(file.ReadAllBytes()))
            {
                parts++;
                bytes += content.Length;
                plain += IsPlain(content) ? content.Length : 0;
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{parts} parts, {bytes} bytes, {100.0 * plain / bytes:F1} % of them in plain parts"));
        Assert.IsGreaterThan(bytes * 8 / 10, plain);
    }

    [TestMethod]
    public void Part_ThatWasChecked_IsNotOpenedAgain()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Slide);
        var resources = new SafeXmlReaderResources();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        int opened = 0;
        object part = new();
        Stream Open()
        {
            opened++;
            return new MemoryStream(bytes);
        }

        for (int round = 1; round <= 2; round++)
        {
            using (XmlReader check = SafeXml.CreatePartReader(part, Open, SafeXmlReaderOptions.Default, scope, PartName, resources, bytes.Length, isCheck: true, out Stream? first))
            {
                Assert.IsNotNull(first);
                Assert.IsTrue(check.Read());
            }

            using XmlReader reader = SafeXml.CreatePartReader(part, Open, SafeXmlReaderOptions.Default, scope, PartName, resources, bytes.Length, isCheck: false, out Stream? second);
            Assert.IsNull(second);
            Assert.AreEqual(Trace(bytes, ResourceLimits.Server, null, isRaw: false), TraceNodes(reader));
            Assert.AreEqual(round, opened);
        }
    }

    [TestMethod]
    public void NamesOfManyParts_DoNotFillTheTable()
    {
        var resources = new SafeXmlReaderResources();
        for (int part = 0; part < 60; part++)
        {
            string prefix = "p" + part.ToString(CultureInfo.InvariantCulture);
            string xml = "<" + prefix + ":r xmlns:" + prefix + "=\"urn:" + prefix + "\">"
                + string.Concat(Enumerable.Range(0, 90).Select(i => string.Create(CultureInfo.InvariantCulture, $"<{prefix}:n{i} a{part}x{i}=\"1\"/>"))) + "</" + prefix + ":r>";
            byte[] bytes = Encoding.UTF8.GetBytes(xml);
            Assert.AreEqual(Trace(bytes, ResourceLimits.Server, null, isRaw: false), Trace(bytes, ResourceLimits.Server, resources, isRaw: false, bytes.Length));
            Assert.IsTrue(IsPlain(bytes));
        }
    }

    private static IEnumerable<(string Name, byte[] Content)> PartsOf(byte[] file)
    {
        if (!file.AsSpan().StartsWith("PK"u8))
        {
            yield break;
        }

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            yield break;
        }

        using (archive)
        {
            foreach (ZipArchiveEntry entry in archive.Entries.Where(static entry => entry.Length is > 0 and < 4_000_000 && (entry.Name.EndsWith(".xml", StringComparison.Ordinal) || entry.Name.EndsWith(".rels", StringComparison.Ordinal))))
            {
                byte[] content;
                try
                {
                    using Stream stream = entry.Open();
                    using var copy = new MemoryStream();
                    stream.CopyTo(copy);
                    content = copy.ToArray();
                }
                catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
                {
                    continue;
                }

                yield return (entry.FullName, content);
            }
        }
    }

    private static bool IsPlain(byte[] bytes)
    {
        using var document = PlainXmlDocument.TryScan(bytes, bytes.Length, isPooled: false, new PlainXmlNames(new NameTable()), ResourceLimits.Server);
        return document is not null;
    }

    private static void Compare(byte[] bytes, string what, ResourceLimits? limits = null)
    {
        limits ??= ResourceLimits.Server;
        for (int i = 0; i < 2; i++)
        {
            string expected = Trace(bytes, limits, null, isRaw: i == 1);
            string actual = Trace(bytes, limits, new SafeXmlReaderResources(), isRaw: i == 1, bytes.Length);
            if (expected != actual)
            {
                int at = 0;
                while (at < expected.Length && at < actual.Length && expected[at] == actual[at])
                {
                    at++;
                }

                int start = Math.Max(0, at - 160);
                Assert.Fail(what + (i == 1 ? " (raw)" : string.Empty) + "\nexpected ..." + expected[start..Math.Min(expected.Length, at + 160)] + "\nactual   ..." + actual[start..Math.Min(actual.Length, at + 160)]);
            }
        }
    }

    private static string Trace(byte[] bytes, ResourceLimits limits, SafeXmlReaderResources? resources, bool isRaw, long? length = null)
    {
        return Trace(new MemoryStream(bytes), limits, resources, isRaw, length);
    }

    private static string Trace(Stream stream, ResourceLimits limits, SafeXmlReaderResources? resources, bool isRaw, long? length)
    {
        var sink = new CollectingDiagnosticsSink();
        var scope = new OperationScope(limits, new DiagnosticsReporter(sink));
        var builder = new StringBuilder();
        try
        {
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, PartName, resources, length);
            if (isRaw)
            {
                TraceRaw(reader, scope, builder);
            }
            else
            {
                TraceNodes(reader, builder);
            }
        }
        catch (Exception exception) when (exception is XmlException or PowerSharpException or IOException or ArgumentException)
        {
            builder.Append("\nfails with ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);
        }

        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            builder.Append('\n').Append(diagnostic.Code).Append(' ').Append(diagnostic.Message).Append(' ').Append(diagnostic.Location);
        }

        return builder.ToString();
    }

    private static string TraceNodes(XmlReader reader)
    {
        var builder = new StringBuilder();
        TraceNodes(reader, builder);
        return builder.ToString();
    }

    private static void TraceNodes(XmlReader reader, StringBuilder builder)
    {
        char[] chunk = new char[7];
        int number = 0;
        AppendState(reader, builder);
        while (reader.Read())
        {
            number++;
            AppendState(reader, builder);
            builder.Append(reader.LookupNamespace(string.Empty)).Append(' ').Append(reader.LookupNamespace("a") ?? "none").Append(' ').Append(reader.LookupNamespace("p14") ?? "none").Append(' ').Append(reader.LookupNamespace("xml"));
            if (reader.HasValue && number % 2 == 0)
            {
                AppendChunks(reader, chunk, builder);
            }

            for (int i = 0; i < reader.AttributeCount; i++)
            {
                string value = reader.GetAttribute(i);
                reader.MoveToAttribute(i);
                AppendState(reader, builder);
                string local = reader.LocalName;
                string uri = reader.NamespaceURI;
                string name = reader.Name;
                if (number % 2 == 0)
                {
                    AppendChunks(reader, chunk, builder);
                    builder.Append(reader.MoveToElement()).Append(reader.MoveToAttribute(local, uri)).Append(reader.Value);
                }
                else
                {
                    builder.Append(reader.ReadAttributeValue());
                    AppendState(reader, builder);
                    builder.Append(reader.ReadAttributeValue());
                }

                builder.Append(reader.MoveToElement()).Append(value == reader.GetAttribute(name)).Append(value == reader.GetAttribute(local, uri)).Append(value);
            }

            if (reader.MoveToFirstAttribute())
            {
                do
                {
                    builder.Append('(').Append(reader.Name).Append(')');
                }
                while (reader.MoveToNextAttribute());

                if (number % 3 != 0)
                {
                    _ = reader.MoveToElement();
                }
            }

            builder.Append(reader.GetAttribute("missing") ?? "none").Append(reader.MoveToAttribute("missing")).Append(reader.MoveToAttribute("val", "urn:p14"));
        }

        builder.Append("\nend ").Append(reader.EOF).Append(reader.NodeType).Append(reader.Depth).Append(reader.ReadState).Append(reader.Read());
    }

    private static void AppendChunks(XmlReader reader, char[] chunk, StringBuilder builder)
    {
        for (int read = reader.ReadValueChunk(chunk, 1, 5); read > 0; read = reader.ReadValueChunk(chunk, 1, 5))
        {
            builder.Append('~').Append(chunk, 1, read);
        }
    }

    private static void AppendState(XmlReader reader, StringBuilder builder)
    {
        var info = (IXmlLineInfo)reader;
        builder.Append('\n').Append(reader.NodeType).Append(' ').Append(reader.Prefix).Append('|').Append(reader.LocalName).Append('|').Append(reader.Name).Append('|').Append(reader.NamespaceURI).Append(' ')
            .Append(reader.Depth).Append(' ').Append(info.LineNumber).Append(',').Append(info.LinePosition).Append(' ').Append(reader.IsEmptyElement).Append(reader.HasValue).Append(reader.HasAttributes).Append(reader.IsDefault)
            .Append(reader.AttributeCount).Append(reader.XmlSpace).Append(reader.XmlLang).Append(reader.QuoteChar).Append(reader.ReadState).Append(reader.EOF).Append(reader.BaseURI).Append('=').Append(reader.Value);
    }

    // The raw XML of an element at each depth, through the layers that a part is read with.
    private static CorpusFile[] CorpusFiles()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static file => file.IsCached && file.Size < 20_000_000)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus is not in the cache: " + Corpus.FetchCommand);
        }

        return files;
    }

    private static void TraceRaw(XmlReader reader, OperationScope scope, StringBuilder builder)
    {
        using var mce = new MceXmlReader(new NamespaceNormalizingReader(reader), new MceOptions(), null, scope, PartName);
        int number = 0;
        while (mce.Read())
        {
            builder.Append('\n').Append(mce.NodeType).Append(' ').Append(mce.Name).Append(mce.Depth);
            if (mce.NodeType == XmlNodeType.Element && ++number % 3 == 0)
            {
                if (number % 2 == 0)
                {
                    builder.Append(mce.ReadRawElement(out _));
                }
                else
                {
                    using var output = new MemoryStream();
                    mce.ReadRawElement(output, out _);
                    builder.Append(Encoding.UTF8.GetString(output.ToArray()));
                }

                builder.Append(mce.NodeType).Append(mce.Name).Append(mce.Depth);
            }
        }
    }

    private sealed class FailingStream(byte[] bytes, int place) : Stream
    {
        private int _position;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => _position; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = Math.Min(count, place - _position);
            if (read == 0 && count > 0)
            {
                throw new IOException("The stream fails.");
            }

            bytes.AsSpan(_position, read).CopyTo(buffer.AsSpan(offset));
            _position += read;
            return read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
