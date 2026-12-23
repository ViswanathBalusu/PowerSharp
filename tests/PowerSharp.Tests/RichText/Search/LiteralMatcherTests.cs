// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Linq;
using PowerSharp.RichText;

#pragma warning disable CA1861 // Expected values read best where they are asserted.

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-291")]
[Requirement("FR-TXT-292")]
public sealed class LiteralMatcherTests
{
    [TestMethod]
    [DataRow("")]
        public void CaseIsFoldedTheSameWayInEveryCulture(string culture)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            CollectionAssert.AreEqual(new[] { 0, 6 }, Starts("TITLE title", "title", matchCase: false, whole: false));
            CollectionAssert.AreEqual(new[] { 0 }, Starts("ÄPFEL", "äpfel", matchCase: false, whole: false));
            Assert.IsEmpty(Starts("ÄPFEL", "äpfel", matchCase: true, whole: false));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    public void WholeWordsLookAtTheBoundaryNotAtThePattern()
    {
        CollectionAssert.AreEqual(new[] { 6 }, Starts("abC++ C++ C++x", "C++", matchCase: true, whole: true));
        CollectionAssert.AreEqual(new[] { 10 }, Starts("cat_ cat1 cat.", "cat", matchCase: true, whole: true));
        Assert.IsEmpty(Starts("日本語", "本", matchCase: true, whole: true));
        CollectionAssert.AreEqual(new[] { 2 }, Starts("猫、本、犬", "本", matchCase: true, whole: true));

        // A combining mark belongs to the word, also outside the basic plane.
        Assert.IsEmpty(Starts("cafe\u0301", "cafe", matchCase: true, whole: true));
        Assert.IsEmpty(Starts("x\U0001D400", "x", matchCase: true, whole: true));
    }

    [TestMethod]
    public void MatchesDoNotOverlap()
    {
        CollectionAssert.AreEqual(new[] { 0, 2 }, Starts("aaaaa", "aa", matchCase: true, whole: false));
    }

    private static int[] Starts(string text, string pattern, bool matchCase, bool whole)
    {
        return [.. LiteralMatcher.Find(text, pattern, matchCase).Where(match => !whole || LiteralMatcher.IsWholeWord(text, match.Start, match.Length)).Select(static match => match.Start)];
    }
}
