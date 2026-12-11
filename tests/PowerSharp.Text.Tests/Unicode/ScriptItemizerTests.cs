// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// Script itemization of UAX #24 with Script_Extensions (T12.03.06, FR-LYT-108): mixed Latin, Greek, Arabic and Han text with
/// brackets, combining marks and shared characters. Non-ASCII text is written as escapes: the Greek word is alpha beta gamma
/// (U+03B1 to U+03B3), the Arabic word is marhaba (U+0645 U+0631 U+062D U+0628 U+0627) and the Han word is two ideographs
/// (U+6F22 U+5B57).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-108")]
public sealed class ScriptItemizerTests
{
    private const string Greek = "\u03B1\u03B2\u03B3";
    private const string Arabic = "\u0645\u0631\u062D\u0628\u0627";
    private const string Han = "\u6F22\u5B57";

    [TestMethod]
    public void EmptyText_HasNoRuns()
    {
        Assert.IsEmpty(ScriptItemizer.Itemize(string.Empty));
    }

    [TestMethod]
    public void NullRunList_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ScriptItemizer.Itemize("a", null!));
    }

    [TestMethod]
    public void RunList_IsClearedAndReused()
    {
        List<ScriptRun> runs = [new ScriptRun(7, 7, UnicodeScript.Han)];
        ScriptItemizer.Itemize("ab", runs);
        Assert.AreEqual(1, runs.Count);
        Assert.AreEqual(new ScriptRun(0, 2, UnicodeScript.Latin), runs[0]);
        Assert.AreEqual(2, runs[0].End);
        ScriptItemizer.Itemize(string.Empty, runs);
        Assert.IsEmpty(runs);
    }

    [TestMethod]
    public void SingleScriptText_IsOneRun()
    {
        AssertRuns("Hello, world!", (UnicodeScript.Latin, "Hello, world!"));
        AssertRuns(Greek, (UnicodeScript.Greek, Greek));
    }

    [TestMethod]
    public void TextWithoutAScript_IsCommon()
    {
        AssertRuns("123 !? \u0301", (UnicodeScript.Common, "123 !? \u0301"));
        AssertRuns("\u00B7", (UnicodeScript.Common, "\u00B7"));
    }

    [TestMethod]
    public void MixedLatinGreekArabicAndHan_SplitsAtTheScriptChanges()
    {
        string text = "Hello " + Greek + " " + Arabic + " " + Han;
        AssertRuns(
            text,
            (UnicodeScript.Latin, "Hello "),
            (UnicodeScript.Greek, Greek + " "),
            (UnicodeScript.Arabic, Arabic + " "),
            (UnicodeScript.Han, Han));
    }

    [TestMethod]
    public void NeutralCharacters_TakeTheScriptBeforeThemExceptAtTheStart()
    {
        AssertRuns("123 abc", (UnicodeScript.Latin, "123 abc"));
        AssertRuns("abc 123 " + Greek, (UnicodeScript.Latin, "abc 123 "), (UnicodeScript.Greek, Greek));
        AssertRuns("abc, " + Greek + ". ", (UnicodeScript.Latin, "abc, "), (UnicodeScript.Greek, Greek + ". "));
        AssertRuns("1 2 3", (UnicodeScript.Common, "1 2 3"));
    }

    [TestMethod]
    public void NeutralCharactersBetweenOneScript_DoNotSplit()
    {
        AssertRuns("one, two\u2014three", (UnicodeScript.Latin, "one, two\u2014three"));
        AssertRuns("a\uE000b", (UnicodeScript.Latin, "a\uE000b"));
    }

    [TestMethod]
    public void CombiningMarks_StayWithTheirBase()
    {
        AssertRuns("e\u0301" + Greek + "\u0301", (UnicodeScript.Latin, "e\u0301"), (UnicodeScript.Greek, Greek + "\u0301"));
        AssertRuns("\u0645\u064E" + Han + "\u0301", (UnicodeScript.Arabic, "\u0645\u064E"), (UnicodeScript.Han, Han + "\u0301"));
        AssertRuns("\u0301abc", (UnicodeScript.Latin, "\u0301abc"));
    }

    [TestMethod]
    public void MarkWithScriptExtensions_StaysWithTheBaseEvenWhenItsSetDoesNotName_ItsScript()
    {
        // U+0951 (Script Inherited, extensions Deva, Latn and others) after Han does not name Han, and after Latin does name it.
        AssertRuns("a\u0951", (UnicodeScript.Latin, "a\u0951"));
        AssertRuns(Han + "\u0951", (UnicodeScript.Han, Han + "\u0951"));
    }

    [TestMethod]
    public void ParenthesesThatOpenBeforeANewScript_CloseInTheScriptOfTheOpeningBracket()
    {
        AssertRuns(
            "abc (" + Greek + ") def",
            (UnicodeScript.Latin, "abc ("),
            (UnicodeScript.Greek, Greek),
            (UnicodeScript.Latin, ") def"));
    }

    [TestMethod]
    public void ParenthesesAtTheStart_StayWithTheText()
    {
        AssertRuns("(" + Greek + ")", (UnicodeScript.Greek, "(" + Greek + ")"));
        AssertRuns("(" + Greek + ") abc", (UnicodeScript.Greek, "(" + Greek + ") "), (UnicodeScript.Latin, "abc"));
    }

    [TestMethod]
    public void NestedBrackets_MatchByKind()
    {
        AssertRuns(
            "a (b [" + Greek + "] c) d",
            (UnicodeScript.Latin, "a (b ["),
            (UnicodeScript.Greek, Greek),
            (UnicodeScript.Latin, "] c) d"));
    }

    [TestMethod]
    public void ClosingBracketWithoutAnOpeningOne_IsNeutral()
    {
        AssertRuns("abc) " + Greek, (UnicodeScript.Latin, "abc) "), (UnicodeScript.Greek, Greek));
        AssertRuns("(a ]" + Greek, (UnicodeScript.Latin, "(a ]"), (UnicodeScript.Greek, Greek));
    }

    [TestMethod]
    public void BracketsMatchByCanonicalEquivalent()
    {
        // U+2329 is canonically equivalent to U+3008 and U+232A to U+3009: an opening U+2329 is closed by U+3009.
        AssertRuns(
            "a \u2329" + Greek + "\u3009 b",
            (UnicodeScript.Latin, "a \u2329"),
            (UnicodeScript.Greek, Greek),
            (UnicodeScript.Latin, "\u3009 b"));
    }

    [TestMethod]
    public void CjkBrackets_JoinTheHanRun()
    {
        // U+300C and U+300D have the extensions Bopo, Hang, Hani, Hira, Kana and Yiii, which name Han but not Latin.
        AssertRuns(
            "Latin \u300C" + Han + "\u300D text",
            (UnicodeScript.Latin, "Latin "),
            (UnicodeScript.Han, "\u300C" + Han + "\u300D "),
            (UnicodeScript.Latin, "text"));
    }

    [TestMethod]
    public void CommonCharacterWithExtensions_JoinsTheFollowingRunOnlyWhenTheSetNamesItAlone()
    {
        // U+3001 names Han (and Hira, Kana, ...) but not Latin: it joins the Han after it, or the Han before it.
        AssertRuns("abc\u3001" + Han, (UnicodeScript.Latin, "abc"), (UnicodeScript.Han, "\u3001" + Han));
        AssertRuns(Han + "\u3001abc", (UnicodeScript.Han, Han + "\u3001"), (UnicodeScript.Latin, "abc"));

        // U+060C (Arabic comma) names Arab but not Latn.
        AssertRuns("abc \u060C" + Arabic, (UnicodeScript.Latin, "abc "), (UnicodeScript.Arabic, "\u060C" + Arabic));
        AssertRuns(Arabic + "\u060C abc", (UnicodeScript.Arabic, Arabic + "\u060C "), (UnicodeScript.Latin, "abc"));

        // Between two runs that both its set names, it stays with the preceding one.
        AssertRuns("\u3072\u30FC\u30AB", (UnicodeScript.Hiragana, "\u3072\u30FC"), (UnicodeScript.Katakana, "\u30AB"));

        // Inside a run that its set names it does not split: U+0640 names Arab but not Latn, between two Latin letters.
        AssertRuns("a\u0640b", (UnicodeScript.Latin, "a\u0640b"));
        AssertRuns("\u0645\u0640\u0645", (UnicodeScript.Arabic, "\u0645\u0640\u0645"));
    }

    [TestMethod]
    public void CommonCharacterWithExtensions_AtTheStart_TakesTheScriptOfTheFirstRun()
    {
        AssertRuns("\u30FC\u30AB", (UnicodeScript.Katakana, "\u30FC\u30AB"));
        AssertRuns("\u3001abc", (UnicodeScript.Latin, "\u3001abc"));
    }

    [TestMethod]
    public void SharedScriptCharacters_NarrowTheScriptOfTheRun()
    {
        // U+0966 (Script Deva) has the extensions Deva, Dogr, Kthi and Mahj.
        AssertRuns("\u0966", (UnicodeScript.Devanagari, "\u0966"));
        AssertRuns("\u0966\u0915", (UnicodeScript.Devanagari, "\u0966\u0915"));
        AssertRuns("\uD806\uDC00\u0966", (UnicodeScript.Dogra, "\uD806\uDC00\u0966"));
        AssertRuns("\u0966\uD806\uDC00", (UnicodeScript.Dogra, "\u0966\uD806\uDC00"));
        AssertRuns("\u0915\u0966\uD806\uDC00", (UnicodeScript.Devanagari, "\u0915\u0966"), (UnicodeScript.Dogra, "\uD806\uDC00"));
    }

    [TestMethod]
    public void SurrogatePairs_AreOneCharacter()
    {
        // U+10330 GOTHIC LETTER AHSA and U+1F600 (Common).
        AssertRuns("a\uD800\uDF30\uD83D\uDE00", (UnicodeScript.Latin, "a"), (UnicodeScript.Gothic, "\uD800\uDF30\uD83D\uDE00"));
    }

    [TestMethod]
    public void LoneSurrogates_AreNeutralAndKeepTheirLength()
    {
        AssertRuns("a\uD800b\uDC00", (UnicodeScript.Latin, "a\uD800b\uDC00"));
        AssertRuns("\uD800", (UnicodeScript.Common, "\uD800"));
        AssertRuns("a\uD800", (UnicodeScript.Latin, "a\uD800"));
    }

    [TestMethod]
    public void DeepBracketNesting_IsBounded()
    {
        string text = new string('(', 100) + Greek + new string(')', 100) + " abc";
        IReadOnlyList<ScriptRun> runs = ScriptItemizer.Itemize(text);
        Assert.AreEqual(text.Length, runs.Sum(run => run.Length));
        Assert.AreEqual(UnicodeScript.Greek, runs[0].Script);
        Assert.AreEqual(UnicodeScript.Latin, runs[^1].Script);
    }

    [TestMethod]
    public void RunsPartitionTheTextAndAdjacentRunsDiffer_ForPseudoRandomText()
    {
        string[] pool =
        [
            "a", "Z", "1", " ", ",", "(", ")", "[", "]", "\u3008", "\u3009", "\u2329", "\u232A", "\u300C", "\u300D", "\u03B1", "\u0645", "\u064E",
            "\u6F22", "\u3072", "\u30AB", "\u30FC", "\u3001", "\u060C", "\u0640", "\u0301", "\u0951", "\u0915", "\u0966", "\uD806\uDC00", "\uD83D\uDE00",
            "\uD800", "\uDC00", "\uE000", "\u0378",
        ];
        uint state = 0x2545F491u;
        for (int round = 0; round < 500; round++)
        {
            StringBuilder builder = new();
            int count = 1 + (int)(Next(ref state) % 40);
            for (int i = 0; i < count; i++)
            {
                builder.Append(pool[(int)(Next(ref state) % (uint)pool.Length)]);
            }

            string text = builder.ToString();
            IReadOnlyList<ScriptRun> runs = ScriptItemizer.Itemize(text);
            int position = 0;
            for (int i = 0; i < runs.Count; i++)
            {
                Assert.AreEqual(position, runs[i].Start, text);
                Assert.IsGreaterThan(0, runs[i].Length, text);
                if (i > 0)
                {
                    Assert.AreNotEqual(runs[i - 1].Script, runs[i].Script, text);
                }

                position = runs[i].End;
            }

            Assert.AreEqual(text.Length, position, text);
            CollectionAssert.AreEqual(runs.ToArray(), ScriptItemizer.Itemize(text).ToArray(), "itemization is deterministic");
        }
    }

    [TestMethod]
    public void UnicodeScriptEnum_FollowsTheGeneratedScriptValues()
    {
        UcdScript[] generated = Enum.GetValues<UcdScript>();
        UnicodeScript[] core = Enum.GetValues<UnicodeScript>();
        Assert.HasCount(core.Length, generated);
        foreach (UcdScript script in generated)
        {
            Assert.AreEqual(script.ToString(), ((UnicodeScript)(byte)script).ToString());
        }
    }

    private static uint Next(ref uint state)
    {
        state = unchecked((state * 1664525u) + 1013904223u);
        return state >> 8;
    }

    private static void AssertRuns(string text, params (UnicodeScript Script, string Text)[] expected)
    {
        IReadOnlyList<ScriptRun> runs = ScriptItemizer.Itemize(text);
        string actualDescription = string.Join(" | ", runs.Select(run => FormattableString.Invariant($"{run.Script}: {Escape(text.Substring(run.Start, run.Length))}")));
        string expectedDescription = string.Join(" | ", expected.Select(run => FormattableString.Invariant($"{run.Script}: {Escape(run.Text)}")));
        Assert.AreEqual(expectedDescription, actualDescription);
    }

    private static string Escape(string text)
    {
        StringBuilder builder = new();
        foreach (char c in text)
        {
            if (c is > ' ' and < '\u007F')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append(FormattableString.Invariant($"\\u{(int)c:X4}"));
            }
        }

        return builder.ToString();
    }
}
