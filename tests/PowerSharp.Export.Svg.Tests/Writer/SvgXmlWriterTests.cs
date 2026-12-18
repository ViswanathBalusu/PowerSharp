// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the SVG XML writer (T29.01.01, FR-SVG-005, FR-SVG-018, FR-SVG-019): the declaration and its toggle, UTF-8 without a byte order
/// mark, LF line ends, escaping, removal of the characters that XML 1.0 does not allow with <c>PS2903</c>, number formatting, prefixed
/// names and non-seekable output.
/// </summary>
/// <remarks>
/// The expected text is written out from the XML 1.0 rules (production Char, section 2.2; attribute value normalization, section 3.3.3) and
/// the spec; where a test reads the output back it does so with <see cref="XDocument"/>, which does not use the writer under test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgXmlWriterTests
{
    private const string SvgNamespace = "http://www.w3.org/2000/svg";

    private const string XlinkNamespace = "http://www.w3.org/1999/xlink";

    private sealed class WriteOnlyStream : Stream
    {
        private readonly MemoryStream _inner = new();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public byte[] Bytes => _inner.ToArray();

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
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
            _inner.Write(buffer, offset, count);
        }
    }

    private static string Write(Action<SvgXmlWriter> body, bool declaration = false, int decimals = 3, DiagnosticsReporter? diagnostics = null)
    {
        using var text = new StringWriter { NewLine = "\r\n" };
        using (var writer = new SvgXmlWriter(text, declaration, decimals, diagnostics))
        {
            body(writer);
            writer.Finish();
        }

        return text.ToString();
    }

    private static byte[] WriteBytes(Action<SvgXmlWriter> body, bool declaration = true, Stream? target = null)
    {
        using var memory = new MemoryStream();
        Stream stream = target ?? memory;
        using (var writer = new SvgXmlWriter(stream, declaration))
        {
            body(writer);
            writer.Finish();
        }

        return target is WriteOnlyStream wo ? wo.Bytes : memory.ToArray();
    }

    private static void Root(SvgXmlWriter writer, Action<SvgXmlWriter>? content = null)
    {
        _ = writer.StartElement("svg", SvgNamespace);
        content?.Invoke(writer);
        _ = writer.EndElement();
    }

    // ------------------------------------------------------------------ declaration, encoding, new lines

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Declaration_IsWrittenInUpperCaseUtf8FormFollowedByOneLineFeed()
    {
        string svg = Write(static w => Root(w), declaration: true);

        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" />", svg);
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", SvgXmlWriter.Declaration);
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Declaration_WhenOmitted_LeavesTheRootElementAsTheFirstCharacter()
    {
        string svg = Write(static w => Root(w), declaration: false);

        Assert.StartsWith("<svg ", svg);
        Assert.DoesNotContain("<?xml", svg);
        Assert.DoesNotContain("DOCTYPE", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Stream_IsUtf8WithoutByteOrderMarkAndWithoutCarriageReturns()
    {
        byte[] bytes = WriteBytes(static w => Root(w, static r => r.StartElement("text").Text("caf\u00E9 \u20AC \U0001F600\r\nline").EndElement()));

        string expected = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\"><text>caf\u00E9 \u20AC \U0001F600\nline</text></svg>";
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), bytes);
        Assert.AreEqual((byte)'<', bytes[0], "No byte order mark.");
        Assert.DoesNotContain((byte)'\r', bytes);
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void TextWriter_WithACrLfNewLine_StillGetsLineFeeds()
    {
        string svg = Write(static w => Root(w, static r => r.StartElement("text").Text("a\r\nb\rc\nd").EndElement()), declaration: true);

        Assert.DoesNotContain('\r', svg);
        Assert.Contains("<text>a\nb\nc\nd</text>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void NonSeekableStream_GivesTheSameBytesAsAMemoryStream()
    {
        static void Body(SvgXmlWriter w)
        {
            Root(w, static r => r.StartElement("rect").Attribute("x", 1.5).Attribute("fill", "#ff0000").EndElement());
        }

        byte[] seekable = WriteBytes(Body);
        byte[] forwardOnly = WriteBytes(Body, target: new WriteOnlyStream());

        CollectionAssert.AreEqual(seekable, forwardOnly);
        Assert.IsNotEmpty(forwardOnly);
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Dispose_LeavesTheStreamOpen_AndFinishHasFlushedIt()
    {
        using var stream = new MemoryStream();
        using (var writer = new SvgXmlWriter(stream))
        {
            Root(writer);
            writer.Finish();
            Assert.IsGreaterThan(0L, stream.Length, "Finish flushes.");
        }

        Assert.IsTrue(stream.CanWrite);
    }

    [TestMethod]
    [Requirement("FR-SVG-004")]
    public void TwoRuns_GiveIdenticalBytes()
    {
        static void Body(SvgXmlWriter w)
        {
            Root(w, static r => r
                .StartElement("g").AttributeMatrix("transform", 1, 0, 0, -1, 0.1 + 0.2, 100.123456789)
                .StartElement("path").Attribute("d", "M0 0L1 1").Attribute("stroke-width", 0.1 + 0.2).EndElement()
                .EndElement());
        }

        CollectionAssert.AreEqual(WriteBytes(Body), WriteBytes(Body));
    }

    // ------------------------------------------------------------------ escaping

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void Text_IsEscaped_AndQuotesStayAsTheyAre()
    {
        string svg = Write(static w => Root(w, static r => r.StartElement("text").Text("a<b&c>d\"e'f").EndElement()));

        Assert.Contains("<text>a&lt;b&amp;c&gt;d\"e'f</text>", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void AttributeValue_IsEscapedForDoubleQuotes()
    {
        string svg = Write(static w => Root(w, static r => r.StartElement("a").Attribute("title", "<&\"'>").EndElement()));

        Assert.Contains("<a title=\"&lt;&amp;&quot;'&gt;\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void AttributeValue_WithTabAndLineEnds_ReadsBackUnchanged()
    {
        const string Value = "a\tb\nc\rd\r\ne";
        string svg = Write(static w => Root(w, static r => r.StartElement("g").Attribute("data-x", Value).EndElement()));

        XElement g = XDocument.Parse(svg).Root!.Elements().Single();

        Assert.AreEqual(Value, (string?)g.Attribute("data-x"), "Character references keep the white space through attribute value normalization.");
        Assert.Contains("&#x9;", svg);
        Assert.Contains("&#xA;", svg);
        Assert.Contains("&#xD;", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void HostileText_ParsesBackAsText()
    {
        const string Hostile = "</text><script>alert(1)</script>]]> &amp; &#x41; <!-- x -->";
        string svg = Write(static w => Root(w, static r => r.StartElement("text").Attribute("aria-label", Hostile).Text(Hostile).EndElement()));

        XElement text = XDocument.Parse(svg).Root!.Elements().Single();

        Assert.AreEqual(Hostile, text.Value);
        Assert.AreEqual(Hostile, (string?)text.Attribute("aria-label"));
        Assert.IsEmpty(text.Elements());
    }

    // ------------------------------------------------------------------ invalid characters

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void InvalidCharacters_AreRemovedFromTextAndAttributes_AndAreReportedAsPS2903()
    {
        var sink = new CollectingDiagnosticsSink();
        string svg = Write(
            static w => Root(w, static r => r.StartElement("text").Attribute("id", "a\u0000b").Text("x\u0001y\u000Bz\u001F\uFFFE\uFFFF!").EndElement()),
            diagnostics: new DiagnosticsReporter(sink));

        XElement text = XDocument.Parse(svg).Root!.Elements().Single();
        Assert.AreEqual("xyz!", text.Value);
        Assert.AreEqual("ab", (string?)text.Attribute("id"));
        Assert.HasCount(1, sink.Diagnostics, "The reporter folds repeats of one problem.");
        Assert.AreEqual("PS2903", sink.Diagnostics[0].Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, sink.Diagnostics[0].Severity);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void ValidCharacters_AreKeptAndNothingIsReported()
    {
        // Tab, LF, CR (as LF), the C1 controls, U+D7FF, U+E000, U+FFFD, a surrogate pair, and the first character of the BMP above the controls.
        const string Valid = "\t\n \u0085\u009F\uD7FF\uE000\uFFFD\U0001F600\U0010FFFF";
        var sink = new CollectingDiagnosticsSink();
        string svg = Write(static w => Root(w, static r => r.StartElement("text").Text(Valid).EndElement()), diagnostics: new DiagnosticsReporter(sink));

        Assert.AreEqual(Valid, XDocument.Parse(svg).Root!.Elements().Single().Value);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void LoneSurrogates_AreRemoved_AndPairsAreKept()
    {
        Assert.AreEqual("xyz", SvgXmlWriter.RemoveInvalidCharacters("x\uD800y\uDC00z", out int removed));
        Assert.AreEqual(2, removed);
        Assert.AreEqual("a\uD83D\uDE00b", SvgXmlWriter.RemoveInvalidCharacters("a\uD83D\uDE00b", out removed));
        Assert.AreEqual(0, removed);
        Assert.AreEqual("\uD83D\uDE00", SvgXmlWriter.RemoveInvalidCharacters("\uDE00\uD83D\uD83D\uDE00\uD83D", out removed), "Reversed pair, a pair, then a lone high surrogate.");
        Assert.AreEqual(3, removed);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void RemoveInvalidCharacters_OfACleanText_ReturnsTheSameInstance()
    {
        string clean = "Slide 1: caf\u00E9";

        Assert.AreSame(clean, SvgXmlWriter.RemoveInvalidCharacters(clean, out int removed));
        Assert.AreEqual(0, removed);
        Assert.AreEqual(string.Empty, SvgXmlWriter.RemoveInvalidCharacters("\u0000\u0001", out removed));
        Assert.AreEqual(2, removed);
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    public void RemovedCharacters_CountsEveryRemovedCodeUnit()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, writeDeclaration: false);

        _ = writer.StartElement("text").Attribute("id", "\u0000").Text("a\u0001\u0002b");

        Assert.AreEqual(3, writer.RemovedCharacters);
    }

    // ------------------------------------------------------------------ numbers

    [TestMethod]
    [Requirement("FR-SVG-018")]
    [DataRow(0.0, 3, "0")]
    [DataRow(1.0, 3, "1")]
    [DataRow(1.5, 3, "1.5")]
    [DataRow(1.23456, 3, "1.235")]
    [DataRow(1.2344, 3, "1.234")]
    [DataRow(100.0, 3, "100")]
    [DataRow(-100.0, 0, "-100")]
    [DataRow(0.1 + 0.2, 3, "0.3")]
    [DataRow(0.0004, 3, "0")]
    [DataRow(-0.0004, 3, "0")]
    [DataRow(-0.0006, 3, "-0.001")]
    [DataRow(-0.0, 3, "0")]
    [DataRow(-0.0, 0, "0")]
    [DataRow(0.5, 0, "1")]
    [DataRow(1.5, 0, "2")]
    [DataRow(2.5, 0, "3")]
    [DataRow(-2.5, 0, "-3")]
    [DataRow(0.125, 2, "0.13")]
    [DataRow(2.675, 2, "2.68")]
    [DataRow(1.005, 2, "1.01")]
    [DataRow(10.0, 0, "10")]
    [DataRow(12345678.9, 0, "12345679")]
    [DataRow(1e21, 2, "1000000000000000000000")]
    [DataRow(1e-7, 6, "0")]
    [DataRow(1.2345675, 6, "1.234568")]
    [DataRow(0.000001, 6, "0.000001")]
    [DataRow(-0.000001, 6, "-0.000001")]
    public void Format_RoundsToTheDigitsAndHasNoExponentOrTrailingZeros(double value, int decimals, string expected)
    {
        Assert.AreEqual(expected, SvgNumberFormat.Format(value, decimals));
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void Format_IsCultureInvariant()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            // A culture that writes numbers differently, made from the invariant culture so that it exists without culture data.
            var odd = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            odd.NumberFormat.NumberDecimalSeparator = ",";
            odd.NumberFormat.NegativeSign = "~";
            odd.NumberFormat.NumberGroupSeparator = " ";
            CultureInfo.CurrentCulture = odd;

            Assert.AreEqual("-1234.5", SvgNumberFormat.Format(-1234.5, 3));
            string svg = Write(static w => Root(w, static r => r.StartElement("g").AttributeMatrix("transform", 1, 0, 0, 1, -1234.5, 0).EndElement()));
            Assert.Contains("matrix(1 0 0 1 -1234.5 0)", svg);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void Format_OfAValueThatIsNotFiniteOrWithBadDecimals_IsRejected()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgNumberFormat.Format(double.NaN, 3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgNumberFormat.Format(double.PositiveInfinity, 3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgNumberFormat.Format(double.NegativeInfinity, 3));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgNumberFormat.Format(1, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SvgNumberFormat.Format(1, SvgNumberFormat.MaxDecimals + 1));
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    [DataRow(0, "12")]
    [DataRow(1, "12.3")]
    [DataRow(3, "12.346")]
    [DataRow(6, "12.345679")]
    public void CoordinateAttribute_UsesTheConfiguredDecimals(int decimals, string expected)
    {
        string svg = Write(w => Root(w, r => r.StartElement("rect").Attribute("x", 12.3456789).EndElement()), decimals: decimals);

        Assert.Contains("x=\"" + expected + "\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void MatrixAttribute_UsesSixDecimalsWhateverTheCoordinateDecimalsAre()
    {
        string svg = Write(static w => Root(w, static r => r.StartElement("g").AttributeMatrix("transform", 1, 0.5, -0.5, 1.3333333333, 12.3456789, -0.0000004).EndElement()), decimals: 0);

        Assert.Contains("transform=\"matrix(1 0.5 -0.5 1.333333 12.345679 0)\"", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void CoordinateDecimals_OutsideZeroToSix_AreRejected()
    {
        using var text = new StringWriter();

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgXmlWriter(text, true, -1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgXmlWriter(text, true, 7));
        using var stream = new MemoryStream();
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new SvgXmlWriter(stream, true, 7));
        Assert.IsTrue(stream.CanWrite, "A stream that the constructor refused is not closed.");
        Assert.AreEqual(6, new SvgXmlWriter(text, false, 6).CoordinateDecimals);
    }

    [TestMethod]
    [Requirement("FR-SVG-018")]
    public void IntegerAttribute_IsWrittenInvariant()
    {
        string svg = Write(static w => Root(w, static r => r.StartElement("g").Attribute("tabindex", -12).Attribute("order", 1234567).EndElement()));

        Assert.Contains("tabindex=\"-12\" order=\"1234567\"", svg);
    }

    // ------------------------------------------------------------------ names and structure

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void PrefixedNames_UseTheDeclarationsOfTheRoot()
    {
        string svg = Write(static w =>
        {
            _ = w.StartElement("svg", SvgNamespace)
                .Attribute("xmlns:xlink", XlinkNamespace)
                .Attribute("xml:lang", "en");
            _ = w.StartElement("use").Attribute("xlink:href", "#im1").EndElement();
            _ = w.EndElement();
        });

        Assert.AreEqual(
            "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" xml:lang=\"en\"><use xlink:href=\"#im1\" /></svg>",
            svg);
        XElement use = XDocument.Parse(svg).Root!.Elements().Single();
        Assert.AreEqual(XName.Get("use", SvgNamespace), use.Name, "Elements without a prefix belong to the default namespace.");
        Assert.AreEqual("#im1", (string?)use.Attribute(XName.Get("href", XlinkNamespace)));
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Attribute_WithAnUndeclaredPrefix_IsRejected()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, false);
        _ = writer.StartElement("svg", SvgNamespace);

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.Attribute("xlink:href", "#a"));
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void DefaultNamespace_IsDeclaredByStartElement_NotByAnAttribute()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, false);
        _ = writer.StartElement("svg");

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.Attribute("xmlns", SvgNamespace));
        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.StartElement("a:b", SvgNamespace));
    }

    [TestMethod]
    [Requirement("FR-SVG-019")]
    [DataRow("1bad")]
    [DataRow("a b")]
    [DataRow("a<b")]
    [DataRow("")]
    public void StartElement_WithAnInvalidName_IsRejected(string name)
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, false);

        _ = Assert.ThrowsExactly<ArgumentException>(() => writer.StartElement(name));
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Depth_TracksOpenElements_AndFinishRequiresThemClosed()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, false);
        Assert.AreEqual(0, writer.Depth);

        _ = writer.StartElement("svg").StartElement("g");
        Assert.AreEqual(2, writer.Depth);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.Finish);

        _ = writer.EndElement().EndElement();
        Assert.AreEqual(0, writer.Depth);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.EndElement());
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Finish_WithoutAnyElement_IsRejected()
    {
        using var text = new StringWriter();
        using var writer = new SvgXmlWriter(text, false);

        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.Finish);
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Constructors_RejectNullAndUnwritableOutput()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgXmlWriter((Stream)null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgXmlWriter((TextWriter)null!));
        using var readOnly = new MemoryStream([], writable: false);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new SvgXmlWriter(readOnly));
    }

    [TestMethod]
    [Requirement("FR-SVG-005")]
    public void Dispose_CanBeCalledTwice()
    {
        var writer = new SvgXmlWriter(new StringWriter());
        writer.Dispose();

        writer.Dispose();
    }
}
