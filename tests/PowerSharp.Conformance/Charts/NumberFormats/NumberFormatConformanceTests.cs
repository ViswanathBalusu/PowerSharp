// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Spreadsheet;
using PowerSharp.Tests.Spreadsheet.NumberFormats;

namespace PowerSharp.Conformance.Charts.NumberFormats;

/// <summary>The number-format suite in the conformance job (T16.03.04, TR-CHM-013): every pair of <c>corpus/charts/numfmt</c>, and a quota for each category.</summary>
[TestClass]
public sealed class NumberFormatConformanceTests
{
    // The number of pairs that each category holds at least; a file that loses pairs fails here.
    private static readonly Dictionary<string, int> s_quotas = new(StringComparer.Ordinal)
    {
        ["numeric"] = 400,
        ["rounding"] = 100,
        ["sections"] = 150,
        ["conditions"] = 100,
        ["colors"] = 50,
        ["general-chart"] = 30,
        ["general-cell"] = 30,
        ["scientific"] = 130,
        ["fractions"] = 150,
        ["dates-1900"] = 300,
        ["dates-1904"] = 40,
        ["elapsed"] = 90,
        ["text"] = 30,
        ["locale"] = 12,
        ["invalid"] = 9,
        ["cells"] = 110,
    };

    // The pairs of the formatter's own tests and the pairs that were measured with Excel.
    private static IReadOnlyList<FormatPair> AllPairs()
    {
        string excel = Path.Combine(FormatPairs.Directory, "excel");
        return [.. FormatPairs.LoadAll(), .. Directory.GetFiles(excel, "*.tsv").Order(StringComparer.Ordinal).SelectMany(FormatPairs.LoadFile)];
    }

    // A Boolean or an error is shown as it is, whatever the code.
    private static string Shown(FormatPair pair)
    {
        return pair.Value.Kind is FormatPairValueKind.Number or FormatPairValueKind.Text ? Format(pair) : pair.Value.Text ?? (pair.Value.Boolean ? "TRUE" : "FALSE");
    }

    // Booleans and errors are shown as they are whatever the code is; the unit tests cover them.
    private static string Format(FormatPair pair)
    {
        var code = NumberFormatCode.Parse(pair.Code);
        NumberFormatCulture culture = pair.Culture == "Invariant" ? NumberFormatCulture.Invariant : NumberFormatCulture.FromLanguageTag(pair.Culture);
        var context = new NumberFormatContext(culture, pair.DateSystem, pair.Mode == "Cell" ? GeneralFormatMode.Cell : GeneralFormatMode.Chart);
        if (pair.Value.Kind == FormatPairValueKind.Number)
        {
            return NumberFormatter.Format(pair.Value.Number, code, context).Text;
        }

        char[] shown = new char[1024];
        Assert.IsTrue(NumberFormatter.TryFormat(pair.Value.Text, code, context, shown, out int written));
        return new string(shown, 0, written);
    }

    [TestMethod]
    public void EveryPair_IsShownAsExpected()
    {
        var failures = new List<string>();
        foreach (FormatPair pair in AllPairs().Where(static pair => pair.Value.Kind is FormatPairValueKind.Number or FormatPairValueKind.Text))
        {
            string actual = Format(pair);
            if (actual != pair.Expected)
            {
                failures.Add(pair.Name + ": expected '" + pair.Expected + "' but was '" + actual + "'");
            }
        }

        Assert.IsEmpty(failures, failures.Count + " pairs differ:" + Environment.NewLine + string.Join(Environment.NewLine, failures.Take(200)));
    }

    [TestMethod]
    public void EveryKnownDifferenceToExcel_StillDiffers()
    {
        IReadOnlyList<FormatPair> pairs = FormatPairs.LoadFile(Path.Combine(FormatPairs.Directory, "differences", "excel-16.tsv"));

        string agreeing = string.Join(Environment.NewLine, pairs.Where(static pair => Shown(pair) == pair.Expected).Select(static pair => pair.Name));
        Assert.AreEqual(string.Empty, agreeing);
        Assert.IsNotEmpty(pairs);
    }

    [TestMethod]
    public void EveryCategory_HasItsQuota()
    {
        IReadOnlyList<FormatPair> pairs = AllPairs();
        var counts = pairs.CountBy(static pair => pair.Category).ToDictionary(StringComparer.Ordinal);

        CollectionAssert.AreEquivalent(s_quotas.Keys.ToArray(), counts.Keys.ToArray());
        string below = string.Join(", ", s_quotas.Where(quota => counts[quota.Key] < quota.Value).Select(quota => $"{quota.Key} has {counts[quota.Key]} of {quota.Value}"));
        Assert.AreEqual(string.Empty, below);
        Assert.IsGreaterThanOrEqualTo(2000, pairs.Count);
    }
}
