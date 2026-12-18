// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Syntax;

/// <summary>
/// Tests of <see cref="PdfObjectParser"/> (T31.02.04, FR-IMP-025, FR-IMP-030): direct objects, indirect objects, the nesting limit and the data ranges of
/// streams. Offsets and lengths are counted by hand from the inputs, which are written out in the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-025")]
[Requirement("FR-IMP-030")]
public sealed class PdfObjectParserTests
{
    private static readonly DiagnosticCode s_ps3102 = DiagnosticCode.Parse("PS3102", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3119 = DiagnosticCode.Parse("PS3119", CultureInfo.InvariantCulture);

    private ImportDiagnosticAggregator _aggregator = null!;
    private LimitGuard _guard = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
        _guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = _aggregator };
    }

    private static byte[] Latin1(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private PdfObjectParser Parser(byte[] input, PdfImportLimits? limits = null, long baseOffset = 0, Func<PdfReference, PdfObject?>? resolver = null)
    {
        return new PdfObjectParser(input, new PdfNameTable(limits, _guard), _guard, limits, baseOffset, resolver);
    }

    private PdfObject Read(string text, PdfImportLimits? limits = null)
    {
        PdfObjectParser parser = Parser(Latin1(text), limits);
        return parser.ReadObject();
    }

    private PdfIndirectObject ReadIndirect(string text, long baseOffset = 0, Func<PdfReference, PdfObject?>? resolver = null)
    {
        PdfObjectParser parser = Parser(Latin1(text), baseOffset: baseOffset, resolver: resolver);
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject result));
        return result;
    }

    private int Count(DiagnosticCode code)
    {
        return _aggregator.GetCount(code);
    }

    private static string NameText(PdfObject? value)
    {
        var name = value as PdfName;
        Assert.IsNotNull(name);
        return Encoding.Latin1.GetString(name.Bytes);
    }

    // The depth of nested arrays, counted by walking the result: [[1]] has depth 2.
    private static int ArrayDepth(PdfObject value)
    {
        int depth = 0;
        while (value is PdfArray array)
        {
            depth++;
            if (array.Count == 0)
            {
                break;
            }

            value = array[0]!;
        }

        return depth;
    }

    // ------------------------------------------------------------------ direct objects (section 7.3)

    [TestMethod]
    public void Scalars_ReadAsTheirKinds()
    {
        Assert.AreSame(PdfBoolean.True, Read("true"));
        Assert.AreSame(PdfBoolean.False, Read("false"));
        Assert.AreSame(PdfNull.Instance, Read("null"));
        Assert.AreEqual(123L, Read("123").AsInteger());
        Assert.AreEqual(-4.5, Read("-4.5").AsNumber());
        Assert.IsNull(Read("-4.5").AsInteger());
        CollectionAssert.AreEqual("a(b)c"u8.ToArray(), Read("(a\\(b\\)c)").AsString()!.ToArray());
        Assert.IsFalse(Read("(x)").AsString()!.IsHex);
        CollectionAssert.AreEqual(new byte[] { 0x41, 0x42, 0x40 }, Read("<41 424>").AsString()!.ToArray());
        Assert.IsTrue(Read("<41>").AsString()!.IsHex);
        Assert.AreEqual("A B", NameText(Read("/A#20B")));
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void Arrays_HoldMixedValuesInOrder()
    {
        PdfArray array = Read("[1 2.5 (s) /N [true] << /K 1 >> null]").AsArray()!;

        Assert.AreEqual(7, array.Count);
        Assert.AreEqual(1L, array[0]!.AsInteger());
        Assert.AreEqual(2.5, array[1]!.AsNumber());
        CollectionAssert.AreEqual("s"u8.ToArray(), array[2]!.AsString()!.ToArray());
        Assert.AreEqual("N", NameText(array[3]));
        Assert.AreSame(PdfBoolean.True, array[4]!.AsArray()![0]);
        Assert.AreEqual(1L, array[5]!.AsDictionary()!.Get("K"u8)!.AsInteger());
        Assert.AreSame(PdfNull.Instance, array[6]);
        Assert.AreSame(PdfArray.Empty, Read("[]"));
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void Dictionaries_MapNamesToValues_LastDuplicateWins()
    {
        PdfDictionary dictionary = Read("<< /Type /Page /Count 3 /Kids [4 0 R 5 1 R] /Count 4 /Gone null >>").AsDictionary()!;

        Assert.AreEqual(3, dictionary.Count);
        Assert.AreEqual("Page", NameText(dictionary.Get("Type"u8)));
        Assert.AreEqual(4L, dictionary.Get("Count"u8)!.AsInteger());
        PdfArray kids = dictionary.Get("Kids"u8)!.AsArray()!;
        Assert.AreEqual(new PdfReference(4, 0), kids[0]);
        Assert.AreEqual(new PdfReference(5, 1), kids[1]);
        Assert.IsFalse(dictionary.ContainsKey("Gone"u8));
        Assert.AreEqual(0, Read("<<>>").AsDictionary()!.Count);
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void References_NeedTwoIntegersAndR()
    {
        Assert.AreEqual(new PdfReference(12, 0), Read("12 0 R"));

        PdfArray integers = Read("[1 2 3]").AsArray()!;
        Assert.AreEqual(3, integers.Count);
        Assert.AreEqual(3L, integers[2]!.AsInteger());

        PdfArray mixed = Read("[1 2 R 3]").AsArray()!;
        Assert.AreEqual(2, mixed.Count);
        Assert.AreEqual(new PdfReference(1, 2), mixed[0]);
        Assert.AreEqual(3L, mixed[1]!.AsInteger());

        // Two integers at the top level are two objects.
        PdfObjectParser parser = Parser(Latin1("1 2"));
        Assert.AreEqual(1L, parser.ReadObject().AsInteger());
        Assert.AreEqual(2L, parser.ReadObject().AsInteger());
        Assert.IsTrue(parser.IsAtEnd);
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void References_WithNumbersOutOfRange_ReadAsNull()
    {
        PdfArray array = Read("[-1 0 R 1 -2 R 2147483648 0 R 7]").AsArray()!;

        Assert.AreEqual(4, array.Count);
        Assert.AreSame(PdfNull.Instance, array[0]);
        Assert.AreSame(PdfNull.Instance, array[1]);
        Assert.AreSame(PdfNull.Instance, array[2]);
        Assert.AreEqual(7L, array[3]!.AsInteger());
        Assert.AreEqual(3, Count(s_ps3104));
    }

    [TestMethod]
    public void Position_AdvancesPastEachObject_AndCommentsAreWhiteSpace()
    {
        byte[] input = Latin1("<< /A 1 >> % comment\n[2] /B");
        PdfObjectParser parser = Parser(input);

        Assert.IsNotNull(parser.ReadObject().AsDictionary());
        Assert.AreEqual(10, parser.Position);
        Assert.IsNotNull(parser.ReadObject().AsArray());
        Assert.AreEqual(24, parser.Position);
        Assert.AreEqual("B", NameText(parser.ReadObject()));
        Assert.IsTrue(parser.IsAtEnd);
    }

    // ------------------------------------------------------------------ nesting limit (section 8.2)

    [TestMethod]
    public void Nesting_AtTheDefaultLimit_IsKept()
    {
        int limit = PdfImportLimits.Default.MaxObjectNesting;
        PdfObject value = Read(new string('[', limit) + "1" + new string(']', limit));

        Assert.AreEqual(256, limit);
        Assert.AreEqual(256, ArrayDepth(value));
        Assert.AreEqual(0, Count(s_ps3119));
    }

    [TestMethod]
    public void Nesting_OneAboveTheDefaultLimit_IsTruncatedWithPS3119()
    {
        PdfObjectParser parser = Parser(Latin1(new string('[', 257) + "1" + new string(']', 257) + " 9"));
        PdfObject value = parser.ReadObject();

        // Level 257 reads as null inside level 256, and what follows the object is read normally.
        Assert.AreEqual(256, ArrayDepth(value));
        PdfObject innermost = value;
        for (int i = 0; i < 255; i++)
        {
            innermost = innermost.AsArray()![0]!;
        }

        Assert.AreEqual(1, innermost.AsArray()!.Count);
        Assert.AreSame(PdfNull.Instance, innermost.AsArray()![0]);
        Assert.AreEqual(1, Count(s_ps3119));
        Assert.AreEqual(9L, parser.ReadObject().AsInteger());
    }

    [TestMethod]
    public void Nesting_AboveAConfiguredLimit_DropsTheDictionaryEntry()
    {
        var limits = new PdfImportLimits { MaxObjectNesting = 2 };

        PdfDictionary kept = Read("<< /A << /B 1 >> >>", limits).AsDictionary()!;
        Assert.AreEqual(1L, kept.Get("A"u8)!.AsDictionary()!.Get("B"u8)!.AsInteger());
        Assert.AreEqual(0, Count(s_ps3119));

        PdfDictionary truncated = Read("<< /A << /B << /C [1 [2]] >> /D 3 >> /E 4 >>", limits).AsDictionary()!;
        PdfDictionary a = truncated.Get("A"u8)!.AsDictionary()!;
        Assert.IsFalse(a.ContainsKey("B"u8));
        Assert.AreEqual(3L, a.Get("D"u8)!.AsInteger());
        Assert.AreEqual(4L, truncated.Get("E"u8)!.AsInteger());
        Assert.AreEqual(1, Count(s_ps3119));
    }

    [TestMethod]
    public void Nesting_DeepInputWithoutClosers_DoesNotOverflowTheStack()
    {
        // 100,000 opening brackets: the parser is iterative and the skipped part is only counted.
        PdfObject value = Read(new string('[', 100_000));

        Assert.AreEqual(256, ArrayDepth(value));
        Assert.AreEqual(1, Count(s_ps3119));
        Assert.IsGreaterThanOrEqualTo(1, Count(s_ps3104));
    }

    // ------------------------------------------------------------------ damaged syntax

    [TestMethod]
    public void UnclosedArray_AtTheEnd_IsClosedWithPS3104()
    {
        PdfArray array = Read("[1 [2").AsArray()!;

        Assert.AreEqual(2, array.Count);
        Assert.AreEqual(2L, array[1]!.AsArray()![0]!.AsInteger());
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void ClosingDelimiters_ThatDoNotMatch_AreRecovered()
    {
        // A stray >> inside an array is skipped.
        PdfArray stray = Read("[1 >> 2]").AsArray()!;
        Assert.AreEqual(2, stray.Count);
        Assert.AreEqual(1, Count(s_ps3104));

        // A >> that closes a dictionary closes the array left open inside it.
        PdfDictionary dictionary = Read("<< /A [1 2 >> 5").AsDictionary()!;
        Assert.AreEqual(2, dictionary.Get("A"u8)!.AsArray()!.Count);
        Assert.AreEqual(2, Count(s_ps3104));

        // At the top level a closing delimiter closes nothing and the next object is read.
        Assert.AreEqual(5L, Read("] >> 5").AsInteger());
        Assert.AreEqual(4, Count(s_ps3104));
    }

    [TestMethod]
    public void DictionaryKeys_ThatAreNotNames_AreDropped()
    {
        PdfDictionary dictionary = Read("<< 5 /A 1 (x) /B /C >>").AsDictionary()!;

        // 5 and (x) are dropped; /B /C is an entry, so nothing is left without a value.
        Assert.AreEqual(2, dictionary.Count);
        Assert.AreEqual(1L, dictionary.Get("A"u8)!.AsInteger());
        Assert.AreEqual("C", NameText(dictionary.Get("B"u8)));
        Assert.AreEqual(2, Count(s_ps3104));

        PdfDictionary dangling = Read("<< /A 1 /B >>").AsDictionary()!;
        Assert.AreEqual(1, dangling.Count);
        Assert.AreEqual(3, Count(s_ps3104));
    }

    [TestMethod]
    public void UnknownKeywords_AreSkippedInContainers_AndNullAtTheTop()
    {
        PdfArray array = Read("[1 foo 2 R]").AsArray()!;
        Assert.AreEqual(2, array.Count);
        Assert.AreEqual(2L, array[1]!.AsInteger());
        Assert.AreEqual(2, Count(s_ps3104));

        PdfObjectParser parser = Parser(Latin1("foo 3"));
        Assert.AreSame(PdfNull.Instance, parser.ReadObject());
        Assert.AreEqual(3L, parser.ReadObject().AsInteger());
        Assert.AreEqual(3, Count(s_ps3104));
    }

    [TestMethod]
    public void KeywordsBetweenObjects_EndAnOpenContainer_AndAreLeftUnread()
    {
        byte[] input = Latin1("[1 2 endobj");
        PdfObjectParser parser = Parser(input);

        Assert.AreEqual(2, parser.ReadObject().AsArray()!.Count);
        Assert.AreEqual(5, parser.Position);
        Assert.AreEqual(1, Count(s_ps3104));

        // At the top level the keyword reads as null and stays where it is.
        Assert.AreSame(PdfNull.Instance, parser.ReadObject());
        Assert.AreEqual(5, parser.Position);
        Assert.AreEqual(2, Count(s_ps3104));
    }

    [TestMethod]
    public void EmptyInput_ReadsAsNullWithPS3104()
    {
        PdfObjectParser parser = Parser([]);

        Assert.IsTrue(parser.IsAtEnd);
        Assert.AreSame(PdfNull.Instance, parser.ReadObject());
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void Strings_LongerThanTheLimit_AreCutWithPS3119()
    {
        var limits = new PdfImportLimits { MaxStringBytes = 4 };
        PdfArray array = Read("[(abcdef) <0102030405>]", limits).AsArray()!;

        CollectionAssert.AreEqual("abcd"u8.ToArray(), array[0]!.AsString()!.ToArray());
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, array[1]!.AsString()!.ToArray());
        Assert.AreEqual(2, Count(s_ps3119));
    }

    // ------------------------------------------------------------------ indirect objects (section 7.3.10)

    [TestMethod]
    public void IndirectObject_ReadsHeaderValueAndEndobj()
    {
        // Offsets: "1 0 obj" starts at 2; the object ends after "endobj" at 27.
        PdfIndirectObject result = ReadIndirect("  1 0 obj << /A 1 >> endobj\n2 0 obj", baseOffset: 1000);

        Assert.AreEqual(new PdfReference(1, 0), result.Reference);
        Assert.AreEqual(1L, result.Value.AsDictionary()!.Get("A"u8)!.AsInteger());
        Assert.AreEqual(1002L, result.Offset);
        Assert.AreEqual(1027L, result.EndOffset);
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void IndirectObject_WithoutAHeader_IsNotRead_AndThePositionStays()
    {
        foreach (string text in new[] { "1 0 R", "-1 0 obj 5 endobj", "1 obj", "/A 0 obj", "1 2147483648 obj", "" })
        {
            PdfObjectParser parser = Parser(Latin1(text));

            Assert.IsFalse(parser.TryReadIndirectObject(out _), text);
            Assert.AreEqual(0, parser.Position, text);
        }

        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void IndirectObject_EmptyOrWithoutEndobj_IsRecovered()
    {
        PdfIndirectObject empty = ReadIndirect("3 0 obj endobj");
        Assert.AreSame(PdfNull.Instance, empty.Value);
        Assert.AreEqual(14L, empty.EndOffset);
        Assert.AreEqual(1, Count(s_ps3104));

        // No endobj: the object ends before the next header, which is left for the caller.
        PdfObjectParser parser = Parser(Latin1("4 0 obj 42\n5 0 obj 43 endobj"));
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject first));
        Assert.AreEqual(42L, first.Value.AsInteger());
        Assert.AreEqual(2, Count(s_ps3104));
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject second));
        Assert.AreEqual(new PdfReference(5, 0), second.Reference);
        Assert.AreEqual(43L, second.Value.AsInteger());
        Assert.AreEqual(2, Count(s_ps3104));
    }

    [TestMethod]
    public void IndirectObject_ValueIsAReference()
    {
        PdfIndirectObject result = ReadIndirect("6 0 obj 7 0 R endobj");

        Assert.AreEqual(new PdfReference(7, 0), result.Value);
    }

    // ------------------------------------------------------------------ streams (section 7.3.8, FR-IMP-030)

    [TestMethod]
    public void Stream_WithCrLf_StartsAfterTheEndOfLine()
    {
        // "5 0 obj\n<< /Length 5 >>\nstream\r\n" is 32 bytes, so the data starts at 32.
        const string Text = "5 0 obj\n<< /Length 5 >>\nstream\r\nHello\r\nendstream\nendobj";
        PdfIndirectObject result = ReadIndirect(Text, baseOffset: 100);
        PdfStream stream = result.Value.AsStream()!;

        Assert.AreEqual(32, Text.IndexOf("Hello", StringComparison.Ordinal));
        Assert.AreEqual(132L, stream.DataOffset);
        Assert.AreEqual(5L, stream.DataLength);
        Assert.AreEqual(5L, stream.Dictionary.Get("Length"u8)!.AsInteger());
        Assert.AreEqual(100L + Text.Length, result.EndOffset);
        Assert.AreEqual(0, Count(s_ps3102));
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_WithLf_StartsAfterTheLineFeed()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 3>>stream\nabc\nendstream endobj").Value.AsStream()!;

        Assert.AreEqual(27L, stream.DataOffset);
        Assert.AreEqual(3L, stream.DataLength);
        Assert.AreEqual(0, Count(s_ps3102));
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_WithALoneCr_StartsAfterTheCarriageReturnWithPS3104()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 3>>stream\rabc\rendstream endobj").Value.AsStream()!;

        Assert.AreEqual(27L, stream.DataOffset);
        Assert.AreEqual(3L, stream.DataLength);
        Assert.AreEqual(0, Count(s_ps3102));
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_WithSpacesBeforeTheEndOfLine_IsToleratedWithPS3104()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 3>>stream  \r\nabc\nendstream endobj").Value.AsStream()!;

        Assert.AreEqual(30L, stream.DataOffset);
        Assert.AreEqual(3L, stream.DataLength);
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_WithAnIndirectLength_AsksTheResolver()
    {
        List<PdfReference> asked = [];
        PdfObject? Resolve(PdfReference reference)
        {
            asked.Add(reference);
            return reference.ObjectNumber == 9 ? new PdfInteger(11) : null;
        }

        // The data "x\nendstream" holds the keyword inside its declared length, which only the resolved length gets right.
        const string Text = "1 0 obj<</Length 9 0 R>>stream\nx\nendstream\nendstream\nendobj";
        PdfStream stream = ReadIndirect(Text, resolver: Resolve).Value.AsStream()!;

        CollectionAssert.AreEqual(new[] { new PdfReference(9, 0) }, asked);
        Assert.AreEqual(31L, stream.DataOffset);
        Assert.AreEqual(11L, stream.DataLength);
        Assert.AreEqual(0, Count(s_ps3102));
    }

    [TestMethod]
    public void Stream_WithAnIndirectLengthAndNoResolver_IsCorrectedWithPS3102()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 9 0 R>>stream\nHello\nendstream\nendobj").Value.AsStream()!;

        Assert.AreEqual(31L, stream.DataOffset);
        Assert.AreEqual(5L, stream.DataLength);
        Assert.AreEqual(1, Count(s_ps3102));
    }

    [TestMethod]
    public void Stream_WithAnIndirectLengthThatResolvesToNothing_IsCorrectedWithPS3102()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 9 0 R>>stream\nHello\nendstream\nendobj", resolver: static _ => null).Value.AsStream()!;

        Assert.AreEqual(5L, stream.DataLength);
        Assert.AreEqual(1, Count(s_ps3102));
    }

    [TestMethod]
    [DataRow("/Length 3", DisplayName = "too short")]
    [DataRow("/Length 8", DisplayName = "too long, inside endstream")]
    [DataRow("/Length 1000", DisplayName = "beyond the input")]
    [DataRow("/Length -1", DisplayName = "negative")]
    [DataRow("/Length 5.0", DisplayName = "a real")]
    [DataRow("/Length (5)", DisplayName = "a string")]
    [DataRow("", DisplayName = "missing")]
    public void Stream_WithAWrongLength_IsCorrectedByFindingEndstream(string entry)
    {
        // "1 0 obj<<" is 9 bytes; the data starts after "stream\r\n".
        string text = "1 0 obj<<" + entry + ">>stream\r\nHello\r\nendstream\nendobj 2 0 obj 1 endobj";
        PdfObjectParser parser = Parser(Latin1(text));
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject result));
        PdfStream stream = result.Value.AsStream()!;

        Assert.AreEqual((long)text.IndexOf("Hello", StringComparison.Ordinal), stream.DataOffset);
        Assert.AreEqual(5L, stream.DataLength);
        Assert.AreEqual(1, Count(s_ps3102));

        // The parser continues after endobj.
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject next));
        Assert.AreEqual(new PdfReference(2, 0), next.Reference);
    }

    [TestMethod]
    public void Stream_WithAWrongLengthAndNoEndstream_EndsBeforeEndobj()
    {
        const string Text = "1 0 obj<</Length 99>>stream\nHello\nendobj";
        PdfIndirectObject result = ReadIndirect(Text);
        PdfStream stream = result.Value.AsStream()!;

        Assert.AreEqual(28L, stream.DataOffset);
        Assert.AreEqual(5L, stream.DataLength);
        Assert.AreEqual((long)Text.Length, result.EndOffset);
        Assert.AreEqual(1, Count(s_ps3102));
        Assert.AreEqual(0, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_TruncatedFile_RunsToTheEndOfTheInput()
    {
        const string Text = "1 0 obj<</Length 99>>stream\nHel";
        PdfIndirectObject result = ReadIndirect(Text);
        PdfStream stream = result.Value.AsStream()!;

        Assert.AreEqual(28L, stream.DataOffset);
        Assert.AreEqual(3L, stream.DataLength);
        Assert.AreEqual((long)Text.Length, result.EndOffset);
        Assert.AreEqual(1, Count(s_ps3102));

        // endobj is missing too.
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_WithoutAnEndOfLineAfterTheKeyword_StartsRightAfterIt()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 3>>stream(ab\nendstream endobj").Value.AsStream()!;

        Assert.AreEqual(26L, stream.DataOffset);
        Assert.AreEqual(3L, stream.DataLength);
        Assert.AreEqual(1, Count(s_ps3104));
    }

    [TestMethod]
    public void Stream_EmptyData_HasLengthZero()
    {
        PdfStream stream = ReadIndirect("1 0 obj<</Length 0>>stream\n\nendstream endobj").Value.AsStream()!;

        Assert.AreEqual(27L, stream.DataOffset);
        Assert.AreEqual(0L, stream.DataLength);
        Assert.AreEqual(0, Count(s_ps3102));
    }

    [TestMethod]
    public void Stream_KeywordAfterADirectObject_IsLeftUnread()
    {
        PdfObjectParser parser = Parser(Latin1("<</Length 3>>stream\nabc"));

        Assert.IsNotNull(parser.ReadObject().AsDictionary());
        Assert.AreEqual(13, parser.Position);
    }

    [TestMethod]
    public void Constructor_ValidatesItsArguments()
    {
        var names = new PdfNameTable();
        LimitGuard guard = _guard;

        Assert.ThrowsExactly<ArgumentNullException>(() => { _ = new PdfObjectParser([], null!, guard); });
        Assert.ThrowsExactly<ArgumentNullException>(() => { _ = new PdfObjectParser([], names, null!); });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => { _ = new PdfObjectParser([], names, guard, baseOffset: -1); });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => { _ = new PdfObjectParser([1, 2], names, guard, baseOffset: long.MaxValue - 1); });
    }
}
