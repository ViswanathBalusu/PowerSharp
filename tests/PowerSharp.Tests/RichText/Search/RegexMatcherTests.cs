// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using static PowerSharp.Tests.RichText.EditFixture;

using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText.Search;

[TestClass]
[Requirement("FR-TXT-293")]
public sealed class RegexMatcherTests
{
    [TestMethod]
    public void TheExpressionIsCultureInvariantNeverCompiledAndLinearWhenItCanBe()
    {
        Regex linear = RegexMatcher.Create("a+b", matchCase: false, TimeSpan.FromSeconds(1));
        Regex backtracking = RegexMatcher.Create(@"(a)\1", matchCase: true, TimeSpan.FromSeconds(2));

        Assert.AreEqual(RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking, linear.Options);
        Assert.AreEqual(RegexOptions.CultureInvariant, backtracking.Options);
        Assert.AreEqual(TimeSpan.FromSeconds(2), backtracking.MatchTimeout);
    }

    [TestMethod]
    public void GroupsSpanRunsAndNewLineMatchesALineBreak()
    {
        using Presentation deck = LoadDeck(P(R("Q", "b=\"1\""), R("3 2026"), "<a:br/>", R("end")));
        var options = new TextSearchOptions { UseRegex = true };

        Assert.AreEqual("Q3 2026", deck.FindText(@"Q(\d) (\d+)", options).Single().Value);
        Assert.AreEqual("2026\nend", deck.FindText(@"2026\nend", options).Single().Value);
    }

    [TestMethod]
    public void TimeoutsOutOfRangeAreRefused()
    {
        foreach (TimeSpan timeout in new[] { TimeSpan.Zero, System.Threading.Timeout.InfiniteTimeSpan, TimeSpan.FromSeconds(11) })
        {
            var options = new TextSearchOptions { UseRegex = true, RegexTimeout = timeout };
            _ = Assert.ThrowsExactly<ArgumentException>(options.Validate);
        }

        using Presentation deck = LoadDeck(P(R("a")));
        _ = Assert.ThrowsExactly<RegexParseException>(() => deck.FindText("(", new TextSearchOptions { UseRegex = true }));
    }

    [TestMethod]
    public void CatastrophicBacktrackingStopsWithAPowerSharpException()
    {
        using Presentation deck = LoadDeck(P(R(new string('a', 40) + "b")));

        // The back reference keeps the pattern from running without backtracking.
        var options = new TextSearchOptions { UseRegex = true, RegexTimeout = TimeSpan.FromMilliseconds(50) };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => deck.FindText(@"^(a+)+\1$", options));
    }
}
