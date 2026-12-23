// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Content;

/// <summary>Tests of <see cref="ContentParser"/> and <see cref="Operators"/> (T31.07.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-120")]
[Requirement("FR-IMP-131")]
public sealed class ContentParserTests
{
    // Every operator of ISO 32000-2 table A.1 with operands that it accepts.
    private const string Standard =
        """
        b|B|b*|B*|/A /P BDC|BI /W 1 /H 1 /BPC 8 /CS /G ID x EI|/A BMC|BT|BX|1 2 3 4 5 6 c|1 0 0 1 0 0 cm|/S CS|/S cs|[1 2] 0 d|1 0 d0|1 0 1 2 3 4 d1|/X Do|/A << /M 1 >> DP|EMC|ET|EX
        f|F|f*|1 G|1 g|/E gs|h|1 i|1 j|1 J|1 0 0 0 K|1 0 0 0 k|1 2 l|1 2 m|10 M|/A MP|n|q|Q|1 2 3 4 re|1 0 0 RG|1 0 0 rg|/Perceptual ri|s|S|1 SC|1 2 3 sc|1 /P SCN|/P scn
        /S sh|T*|0 Tc|1 2 Td|1 2 TD|/F 12 Tf|(a) Tj|[(a) 5 <62>] TJ|1 TL|1 0 0 1 0 0 Tm|0 Tr|0 Ts|0 Tw|100 Tz|1 2 3 4 v|0 w|W|W*|1 2 3 4 y|(a) '|1 2 (a) "
        """;

    private readonly PdfOpenContext _context = new();

    private string Read(string content)
    {
        var parser = new ContentParser(Encoding.Latin1.GetBytes(content), _context.Names, _context.Guard, _context.Limits);
        List<string> result = [];
        while (parser.TryRead(out PdfOperatorInfo info))
        {
            IEnumerable<string> operands = parser.Operands.ToArray()
                .Select(static operand => operand.IsNumber ? operand.Number.ToString(CultureInfo.InvariantCulture) : PdfOpenContext.Text(operand.Value!));
            result.Add(string.Join(' ', operands.Append(info.Name)));
        }

        return string.Join('|', result);
    }

    [TestMethod]
    public void EveryOperator_IsAccepted()
    {
        string[] samples = Standard.Split(['|', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual(Operators.All.Count, samples.Length);
        foreach (string sample in samples)
        {
            string name = sample.StartsWith("BI", StringComparison.Ordinal) ? "BI" : sample[(sample.LastIndexOf(' ') + 1)..];
            string actual = Read(sample);
            Assert.EndsWith(name, actual, sample);
            Assert.DoesNotContain("|", actual, sample);
        }

        // The table has 73 rows; ID and EI are read as parts of BI.
        Assert.AreEqual(73 - 2, Operators.All.Count);
        Assert.AreEqual(0, _context.Aggregator.Counts.Count);
    }

    [TestMethod]
    public void EveryOperator_IsSkippedWithWrongOperands()
    {
        // One name too many is wrong for all but the colors that end in a pattern.
        PdfOperatorInfo[] strict = [.. Operators.All.Where(static info => info.Operands != "*" && info.Operator != PdfOperator.InlineImage)];
        foreach (PdfOperatorInfo info in strict)
        {
            Assert.AreEqual("q", Read("/N /N /N " + info.Name + " q"), info.Name);
        }

        Assert.AreEqual(strict.Length, _context.Count("PS3107"));
    }

    [TestMethod]
    [DataRow("1 2 m", "1 2 m")]
    [DataRow("1 2 3 m", "")]
    [DataRow("1 m", "")]
    [DataRow("1 (2) m", "")]
    [DataRow("null null m", "")]
    [DataRow("SC", "")]
    [DataRow("1 /P SC", "")]
    [DataRow("scn", "")]
    [DataRow("(a) /P scn", "")]
    [DataRow("/P 1 scn", "")]
    [DataRow("[1] Tj", "")]
    [DataRow("/A (b) BDC", "")]
    [DataRow("foo", "")]
    [DataRow("1 2 toolongname", "")]
    public void Operands_AreChecked(string content, string expected)
    {
        Assert.AreEqual(expected.Length == 0 ? "q" : expected + "|q", Read(content + " q"));
        Assert.AreEqual(expected.Length == 0 ? 1 : 0, _context.Count("PS3107"));
    }

    [TestMethod]
    public void TheDiagnostic_NamesTheOperator()
    {
        _ = Read("1 frobnicate");
        _ = _context.Aggregator.Complete();
        Assert.AreEqual("Unknown operator, bad operands or missing resource: frobnicate.", _context.Sink.Diagnostics.Single().Message);
    }

    [TestMethod]
    public void UnknownOperators_AreSilentInCompatibilitySections()
    {
        Assert.AreEqual("BX|q|BX|EX|EX|Q", Read("BX foo q BX 1 bar EX baz EX Q"));
        Assert.AreEqual(0, _context.Count("PS3107"));

        Assert.AreEqual("EX|q", Read("EX foo q"), "A closing operator that closes nothing changes nothing.");
        Assert.AreEqual(1, _context.Count("PS3107"));

        Assert.AreEqual("BX", Read("BX 1 m"), "Known operators with bad operands are reported there too.");
        Assert.AreEqual(2, _context.Count("PS3107"));
    }

    [TestMethod]
    public void MoreOperandsThanTheStackHolds_SkipTheOperator()
    {
        string numbers = string.Concat(Enumerable.Repeat("1 ", ContentParser.MaxOperands));
        Assert.StartsWith("1 1", Read(numbers + "sc"));
        Assert.AreEqual("q", Read(numbers + "1 sc q"));
        Assert.AreEqual("q", Read(string.Concat(Enumerable.Repeat("1 ", 100_000)) + "sc q"));
        Assert.AreEqual(2, _context.Count("PS3107"));
    }

    [TestMethod]
    public void DamagedSyntax_NeverThrows()
    {
        Assert.AreEqual("q|Q", Read("q ] } > ) Q"));
        Assert.AreEqual("1 2 m", Read("1 2 m 3 4"));
        Assert.AreEqual(string.Empty, Read("[1 2"));
        Assert.AreEqual("<<>> /A", Read("(a").Length == 0 ? "<<>> /A" : string.Empty);
        Assert.AreEqual("1 0 0 1 5.5 -3 cm", Read("1 0 0 1 5.5 --3cm"));
        Assert.AreEqual("q", Read("% comment\rq"));
    }
}
