// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// The culture and globalization-mode matrix of the codecs of chapter 04 (T04.06.05, FR-CORE-306, TR-CORE-009): every parser and
/// formatter probe of <see cref="CultureMatrixProbes"/> must give the text of <see cref="CultureMatrixGolden"/> under the tr-TR, ar-SA,
/// fa-IR, de-DE and hi-IN cultures and the invariant culture, in an assembly that runs with <c>InvariantGlobalization</c> on
/// (<c>PowerSharp.Primitives.Tests</c>) and in one that runs with it off (<c>PowerSharp.Primitives.Tests.InvariantOff</c>, which compiles this
/// file). With it on the runtime knows only the invariant culture, so that run covers the invariant culture and the golden text; with it
/// off the same golden text meets the real ICU or NLS data of the five cultures. The two runs agree because both are compared with one text.
/// The class changes the culture of the test thread, so it does not run in parallel; every test restores it.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-306")]
[Requirement("TR-CORE-009")]
public sealed class CultureMatrixTests
{
    private const string InvariantName = "invariant";

    private static readonly string[] s_cultureNames = ["tr-TR", "ar-SA", "fa-IR", "de-DE", "hi-IN"];

    private static readonly int[] s_indianGroupSizes = [3, 2];

    /// <summary>Gets the cultures of this run: the invariant culture, and with culture data the five of the matrix.</summary>
    public static IEnumerable<object[]> Cultures
    {
        get
        {
            yield return new object[] { InvariantName };
            if (!TestGlobalization.IsInvariant)
            {
                foreach (string name in s_cultureNames)
                {
                    yield return new object[] { name };
                }
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(Cultures))]
    public void Probes_UnderCulture_GiveTheGoldenText(string cultureName)
    {
        CultureInfo culture = Resolve(cultureName);
        var results = new List<string>();
        UnderCulture(culture, culture, () => results.AddRange(CultureMatrixProbes.RunAll()));
        AssertGolden(results, cultureName + " (current and UI culture)");
    }

    [TestMethod]
    [DynamicData(nameof(Cultures))]
    public void Probes_UnderCurrentCultureOnly_GiveTheGoldenText(string cultureName)
    {
        var results = new List<string>();
        UnderCulture(Resolve(cultureName), CultureInfo.InvariantCulture, () => results.AddRange(CultureMatrixProbes.RunAll()));
        AssertGolden(results, cultureName + " (current culture only)");
    }

    [TestMethod]
    [DynamicData(nameof(Cultures))]
    public void Probes_UnderUiCultureOnly_GiveTheGoldenText(string cultureName)
    {
        var results = new List<string>();
        UnderCulture(CultureInfo.InvariantCulture, Resolve(cultureName), () => results.AddRange(CultureMatrixProbes.RunAll()));
        AssertGolden(results, cultureName + " (UI culture only)");
    }

    [TestMethod]
    [DynamicData(nameof(Cultures))]
    public void Probes_OnAnotherThread_GiveTheGoldenText(string cultureName)
    {
        // A culture reaches the code of a thread-pool thread through the execution context, and a thread that nobody set
        // up reads the process default; the codecs must not care about either.
        CultureInfo culture = Resolve(cultureName);
        var results = new List<string>();
        UnderCulture(culture, culture, () => results.AddRange(Task.Run(CultureMatrixProbes.RunAll).GetAwaiter().GetResult()));
        AssertGolden(results, cultureName + " (thread-pool thread)");
    }

    [TestMethod]
    public void Golden_ListsEveryProbeOnceInOrder()
    {
        IReadOnlyList<KeyValuePair<string, Func<string>>> probes = CultureMatrixProbes.Create();
        string[] names = probes.Select(p => p.Key).ToArray();
        Assert.HasCount(probes.Count, names.Distinct(StringComparer.Ordinal).ToArray(), "a probe name is used twice");
        Assert.HasCount(probes.Count, CultureMatrixGolden.Lines, "the golden text has another number of lines than there are probes");
        for (int i = 0; i < names.Length; i++)
        {
            Assert.IsTrue(CultureMatrixGolden.Lines[i].StartsWith(names[i] + " => ", StringComparison.Ordinal), $"line {i + 1} of the golden text is not the probe '{names[i]}'");
        }
    }

    [TestMethod]
    public void Golden_IsPlainAsciiAndNamesNoFailure()
    {
        foreach (string line in CultureMatrixGolden.Lines)
        {
            Assert.IsTrue(line.All(c => c is >= ' ' and <= '~'), "a non-ASCII or control character in: " + line);
            Assert.IsFalse(line.Contains("THROWS", StringComparison.Ordinal) || line.Contains("MISMATCH", StringComparison.Ordinal), "a probe failed in: " + line);
        }
    }

    [TestMethod]
    public void GlobalizationMode_OfTheTestProject_IsTheOneItClaims()
    {
        string? built = typeof(CultureMatrixTests).Assembly
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "PowerSharp.InvariantGlobalization")?.Value;
        Assert.AreEqual(TestGlobalization.IsInvariant, string.Equals(built, "true", StringComparison.Ordinal), "the runtime mode differs from the build setting " + built);
    }

    [TestMethod]
    public void Matrix_InTheInvariantMode_KnowsOnlyTheInvariantCulture()
    {
        if (!TestGlobalization.IsInvariant)
        {
            return;
        }

        Assert.HasCount(1, Cultures.ToArray());
        foreach (string name in s_cultureNames)
        {
            Assert.Throws<CultureNotFoundException>(() => CultureInfo.GetCultureInfo(name));
        }
    }

    [TestMethod]
    public void Matrix_WithCultureData_RunsTheFiveCulturesAndTheyReallyDiffer()
    {
        if (TestGlobalization.IsInvariant)
        {
            return;
        }

        CollectionAssert.AreEqual(new[] { InvariantName }.Concat(s_cultureNames).ToArray(), Cultures.Select(c => (string)c[0]).ToArray());

        // The matrix only means something when the cultures disagree with the invariant culture about exactly the things
        // that a culture-sensitive codec would trip over: separators, signs, digits, casing and calendars.
        var turkish = CultureInfo.GetCultureInfo("tr-TR");
        Assert.AreEqual("İ", "i".ToUpper(turkish), "tr-TR must map i to the dotted capital I");
        Assert.AreEqual("ı", "I".ToLower(turkish), "tr-TR must map I to the dotless small i");

        var german = CultureInfo.GetCultureInfo("de-DE");
        Assert.AreEqual(",", german.NumberFormat.NumberDecimalSeparator);

        var hindi = CultureInfo.GetCultureInfo("hi-IN");
        CollectionAssert.AreEqual(s_indianGroupSizes, hindi.NumberFormat.NumberGroupSizes, "hi-IN groups the digits 3;2");

        CultureInfo arabic = Resolve("ar-SA");
        Assert.IsInstanceOfType<UmAlQuraCalendar>(arabic.DateTimeFormat.Calendar, "ar-SA must use the Um al-Qura calendar");
        Assert.AreEqual("٫", arabic.NumberFormat.NumberDecimalSeparator);
        Assert.AreEqual("١", arabic.NumberFormat.NativeDigits[1]);

        var persian = CultureInfo.GetCultureInfo("fa-IR");
        Assert.IsInstanceOfType<PersianCalendar>(persian.DateTimeFormat.Calendar, "fa-IR must use the Persian calendar");
        Assert.AreEqual("۱", persian.NumberFormat.NativeDigits[1]);
        Assert.Contains("−", persian.NumberFormat.NegativeSign, "fa-IR writes a Unicode minus sign");
    }

    private static CultureInfo Resolve(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName == InvariantName ? string.Empty : cultureName);
        if (cultureName != "ar-SA" || culture.DateTimeFormat.Calendar is UmAlQuraCalendar)
        {
            return culture;
        }

        // Which calendar is the first of Saudi Arabia depends on the version of ICU: Um al-Qura, or the Gregorian one with the other as an option.
        // The matrix needs a calendar that counts other years, so it chooses it, as a user of that culture can.
        culture = (CultureInfo)culture.Clone();
        culture.DateTimeFormat.Calendar = culture.OptionalCalendars.OfType<UmAlQuraCalendar>().First();
        return culture;
    }

    private static void UnderCulture(CultureInfo culture, CultureInfo uiCulture, Action action)
    {
        CultureInfo savedCulture = CultureInfo.CurrentCulture;
        CultureInfo savedUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = savedCulture;
            CultureInfo.CurrentUICulture = savedUiCulture;
        }
    }

    private static void AssertGolden(List<string> actual, string scenario)
    {
        string[] expected = CultureMatrixGolden.Lines;
        var report = new StringBuilder();
        int differences = 0;
        int count = Math.Max(expected.Length, actual.Count);
        for (int i = 0; i < count; i++)
        {
            string want = i < expected.Length ? expected[i] : "(no line)";
            string got = i < actual.Count ? actual[i] : "(no line)";
            if (!string.Equals(want, got, StringComparison.Ordinal))
            {
                differences++;
                if (differences <= 10)
                {
                    report.Append("\n  expected: ").Append(want).Append("\n  actual:   ").Append(got);
                }
            }
        }

        Assert.AreEqual(0, differences, $"{differences} of {count} probes differ under {scenario}; the first ones:{report}");
    }
}
