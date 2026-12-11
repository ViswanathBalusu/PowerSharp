// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="FilterSpec"/> and <see cref="AnimateEffectBehavior"/> (T20.05.04, chapter 20 sections 3.5 and 6.7, FR-ANI-066,
/// FR-ANI-067, FR-ANI-440, SR-ANI-066).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-066")]
[Requirement("FR-ANI-067")]
[Requirement("FR-ANI-440")]
public sealed class FilterSpecTests
{
    private static readonly (string Name, FilterKind Kind)[] s_names =
    [
        ("barn", FilterKind.Barn),
        ("blinds", FilterKind.Blinds),
        ("box", FilterKind.Box),
        ("checkerboard", FilterKind.Checkerboard),
        ("circle", FilterKind.Circle),
        ("diamond", FilterKind.Diamond),
        ("dissolve", FilterKind.Dissolve),
        ("fade", FilterKind.Fade),
        ("image", FilterKind.Image),
        ("pixelate", FilterKind.Pixelate),
        ("plus", FilterKind.Plus),
        ("randombar", FilterKind.RandomBar),
        ("slide", FilterKind.Slide),
        ("stretch", FilterKind.Stretch),
        ("strips", FilterKind.Strips),
        ("wedge", FilterKind.Wedge),
        ("wheel", FilterKind.Wheel),
        ("wipe", FilterKind.Wipe),
    ];

    private static readonly (string Word, FilterParameter Parameter)[] s_words =
    [
        ("across", FilterParameter.Across),
        ("down", FilterParameter.Down),
        ("downLeft", FilterParameter.DownLeft),
        ("downRight", FilterParameter.DownRight),
        ("fromBottom", FilterParameter.FromBottom),
        ("fromLeft", FilterParameter.FromLeft),
        ("fromRight", FilterParameter.FromRight),
        ("fromTop", FilterParameter.FromTop),
        ("horizontal", FilterParameter.Horizontal),
        ("in", FilterParameter.In),
        ("inHorizontal", FilterParameter.InHorizontal),
        ("inVertical", FilterParameter.InVertical),
        ("left", FilterParameter.Left),
        ("out", FilterParameter.Out),
        ("outHorizontal", FilterParameter.OutHorizontal),
        ("outVertical", FilterParameter.OutVertical),
        ("right", FilterParameter.Right),
        ("up", FilterParameter.Up),
        ("upLeft", FilterParameter.UpLeft),
        ("upRight", FilterParameter.UpRight),
        ("vertical", FilterParameter.Vertical),
    ];

    private static void AssertMalformed(string text, int position)
    {
        Assert.IsFalse(FilterSpec.TryParse(text, out FilterSpec? spec, out FilterParseError error), text);
        Assert.IsNull(spec);
        Assert.AreEqual(position, error.Position, $"{text}: {error.Message}");
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.Message));
        Assert.IsFalse(FilterSpec.TryParse(text, out _));
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => FilterSpec.Parse(text));
        StringAssert.Contains(exception.Message, "position " + position.ToString(CultureInfo.InvariantCulture));
    }

    // ---- Names and parameters of the grammar ----

    [TestMethod]
    public void EveryName_IsRecognized_WithoutAParameter()
    {
        foreach ((string name, FilterKind kind) in s_names)
        {
            var spec = FilterSpec.Parse(name);

            Assert.AreEqual(kind, spec.Kind, name);
            Assert.IsNull(spec.Parameter, name);
            Assert.IsNull(spec.Spokes, name);
            Assert.IsTrue(spec.IsSupported, name);
            Assert.AreEqual(name, spec.RawText);
            Assert.AreEqual(name, spec.ToString());
            Assert.HasCount(1, spec.Items);
            Assert.AreEqual(kind, spec.Items[0].Kind);
        }
    }

    [TestMethod]
    public void EveryName_IsRecognized_WhateverTheCase()
    {
        foreach ((string name, FilterKind kind) in s_names)
        {
            foreach (string spelling in new[] { name.ToUpperInvariant(), char.ToUpperInvariant(name[0]) + name[1..], name.ToLowerInvariant() })
            {
                var spec = FilterSpec.Parse(spelling);

                Assert.AreEqual(kind, spec.Kind, spelling);
                Assert.IsTrue(spec.IsSupported, spelling);
                Assert.AreEqual(spelling, spec.ToString(), "The text of a parsed filter is kept as written.");
                Assert.AreEqual(name, spec.ToCanonicalString());
                Assert.AreEqual(FilterSpec.Parse(name), spec, "The spelling does not matter to equality.");
            }
        }
    }

    [TestMethod]
    public void EveryParameter_IsRecognized_OnEveryName_WhateverTheCase()
    {
        foreach ((string name, FilterKind kind) in s_names)
        {
            foreach ((string word, FilterParameter parameter) in s_words)
            {
                foreach (string text in new[] { name + "(" + word + ")", name.ToUpperInvariant() + "(" + word.ToUpperInvariant() + ")", name + "(" + word.ToLowerInvariant() + ")" })
                {
                    var spec = FilterSpec.Parse(text);

                    Assert.AreEqual(kind, spec.Kind, text);
                    Assert.AreEqual(parameter, spec.Parameter, text);
                    Assert.IsNull(spec.Spokes, text);
                    Assert.IsTrue(spec.IsSupported, text);
                    Assert.AreEqual(text, spec.ToString());
                    Assert.AreEqual(name + "(" + word + ")", spec.ToCanonicalString());
                }
            }
        }
    }

    [TestMethod]
    [DataRow("wipe(down)", FilterKind.Wipe, FilterParameter.Down)]
    [DataRow("blinds(horizontal)", FilterKind.Blinds, FilterParameter.Horizontal)]
    [DataRow("box(out)", FilterKind.Box, FilterParameter.Out)]
    [DataRow("barn(inVertical)", FilterKind.Barn, FilterParameter.InVertical)]
    [DataRow("strips(downLeft)", FilterKind.Strips, FilterParameter.DownLeft)]
    [DataRow("slide(fromTop)", FilterKind.Slide, FilterParameter.FromTop)]
    [DataRow("checkerboard(across)", FilterKind.Checkerboard, FilterParameter.Across)]
    [DataRow("randombar(vertical)", FilterKind.RandomBar, FilterParameter.Vertical)]
    public void FiltersAsPowerPointWritesThem_ParseAndFormatBack(string text, FilterKind kind, FilterParameter parameter)
    {
        var spec = FilterSpec.Parse(text);

        Assert.AreEqual(kind, spec.Kind);
        Assert.AreEqual(parameter, spec.Parameter);
        Assert.IsTrue(spec.IsSupported);
        Assert.AreEqual(text, spec.ToString());
        Assert.AreEqual(text, spec.ToCanonicalString());
        Assert.AreEqual(FilterSpec.Create(kind, parameter), spec);
    }

    [TestMethod]
    [DataRow("wheel(1)", 1)]
    [DataRow("wheel(2)", 2)]
    [DataRow("wheel(3)", 3)]
    [DataRow("wheel(4)", 4)]
    [DataRow("wheel(8)", 8)]
    [DataRow("WHEEL(8)", 8)]
    [DataRow("wheel(04)", 4)]
    [DataRow("wheel(0008)", 8)]
    public void WheelSpokes_AreANumberNotAWord(string text, int spokes)
    {
        var spec = FilterSpec.Parse(text);

        Assert.AreEqual(FilterKind.Wheel, spec.Kind);
        Assert.AreEqual(spokes, spec.Spokes);
        Assert.IsNull(spec.Parameter);
        Assert.IsTrue(spec.IsSupported);
        Assert.AreEqual(text, spec.ToString());
        Assert.AreEqual("wheel(" + spokes.ToString(CultureInfo.InvariantCulture) + ")", spec.ToCanonicalString());
        Assert.AreEqual(FilterSpec.Create(FilterKind.Wheel, spokes: spokes), spec);
    }

    [TestMethod]
    [DataRow("wheel(0)")]
    [DataRow("wheel(5)")]
    [DataRow("wheel(6)")]
    [DataRow("wheel(7)")]
    [DataRow("wheel(9)")]
    [DataRow("wheel(16)")]
    [DataRow("wheel(99999999999999999999)")]
    [DataRow("wipe(4)")]
    [DataRow("fade(1)")]
    [DataRow("foo(4)")]
    public void ANumberThatIsNoSpokeCountOfAWheel_IsAnUnsupportedParameter(string text)
    {
        var spec = FilterSpec.Parse(text);

        Assert.IsFalse(spec.IsSupported);
        Assert.AreEqual(FilterParameter.Unknown, spec.Parameter);
        Assert.IsNull(spec.Spokes);
        Assert.AreEqual(text[(text.IndexOf('(') + 1)..^1], spec.Items[0].UnknownParameter);
        Assert.AreEqual(text, spec.ToString());
        Assert.AreEqual(text, spec.ToCanonicalString());
    }

    // ---- Unsupported filters ----

    [TestMethod]
    public void UnknownName_IsKeptAndMarkedUnsupported()
    {
        var spec = FilterSpec.Parse("Swirl(down)");

        Assert.AreEqual(FilterKind.Unknown, spec.Kind);
        Assert.AreEqual("Swirl", spec.Items[0].UnknownName);
        Assert.AreEqual(FilterParameter.Down, spec.Parameter, "A parameter of the grammar is still read.");
        Assert.IsFalse(spec.IsSupported);
        Assert.IsFalse(spec.Items[0].IsSupported);
        Assert.AreEqual("Swirl(down)", spec.ToString());
        Assert.AreEqual("Swirl(down)", spec.ToCanonicalString(), "An unknown name keeps its spelling.");
    }

    [TestMethod]
    public void UnknownParameter_IsKeptAndMarkedUnsupported()
    {
        var spec = FilterSpec.Parse("WIPE(Diagonal)");

        Assert.AreEqual(FilterKind.Wipe, spec.Kind);
        Assert.AreEqual(FilterParameter.Unknown, spec.Parameter);
        Assert.AreEqual("Diagonal", spec.Items[0].UnknownParameter);
        Assert.IsNull(spec.Items[0].UnknownName);
        Assert.IsFalse(spec.IsSupported);
        Assert.AreEqual("WIPE(Diagonal)", spec.ToString());
        Assert.AreEqual("wipe(Diagonal)", spec.ToCanonicalString());
    }

    [TestMethod]
    public void UnknownNamesWithOddCharacters_AreStillUnsupportedFilters_NotErrors()
    {
        foreach (string text in new[] { "progid:DXImageTransform.Microsoft.Wipe", "wipe-2", "wipe.down", "\u00FCber", "fade\u00A0", "a=b(c=d)", "-" })
        {
            if (text.EndsWith('\u00A0'))
            {
                AssertMalformed(text, text.Length - 1);
                continue;
            }

            var spec = FilterSpec.Parse(text);

            Assert.IsFalse(spec.IsSupported, text);
            Assert.AreEqual(text, spec.ToString());
        }
    }

    [TestMethod]
    public void KnownAndUnknownNames_AreNotConfused()
    {
        foreach (string text in new[] { "wip", "wipee", "w", "blind", "boxes", "checkerboards", "randombars", "wheel2" })
        {
            Assert.AreEqual(FilterKind.Unknown, FilterSpec.Parse(text).Kind, text);
        }

        foreach (string text in new[] { "wipe(dow)", "wipe(downn)", "wipe(Down2)", "wipe(frm)" })
        {
            Assert.AreEqual(FilterParameter.Unknown, FilterSpec.Parse(text).Parameter, text);
        }
    }

    [TestMethod]
    public void EmptyText_IsTheFilterNone_AndSupported()
    {
        var spec = FilterSpec.Parse(string.Empty);

        Assert.AreEqual(FilterKind.None, spec.Kind);
        Assert.IsNull(spec.Parameter);
        Assert.IsNull(spec.Spokes);
        Assert.IsTrue(spec.IsSupported);
        Assert.IsEmpty(spec.Items);
        Assert.AreEqual(string.Empty, spec.RawText);
        Assert.AreEqual(string.Empty, spec.ToString());
        Assert.AreEqual(string.Empty, spec.ToCanonicalString());
        Assert.AreSame(FilterSpec.None, spec);
        Assert.AreEqual(FilterSpec.None, FilterSpec.Create(FilterKind.None));
    }

    // ---- Several items ----

    [TestMethod]
    public void SeveralItems_AreKept_AndTheFirstOneDescribesTheFilter()
    {
        const string Text = "wipe(down);FADE;wheel(4)";

        var spec = FilterSpec.Parse(Text);

        Assert.AreEqual(FilterKind.Wipe, spec.Kind);
        Assert.AreEqual(FilterParameter.Down, spec.Parameter);
        Assert.IsNull(spec.Spokes);
        Assert.HasCount(3, spec.Items);
        Assert.AreEqual(FilterKind.Fade, spec.Items[1].Kind);
        Assert.AreEqual(FilterKind.Wheel, spec.Items[2].Kind);
        Assert.AreEqual(4, spec.Items[2].Spokes);
        Assert.IsTrue(spec.IsSupported);
        Assert.AreEqual(Text, spec.ToString());
        Assert.AreEqual("wipe(down);fade;wheel(4)", spec.ToCanonicalString());
    }

    [TestMethod]
    public void SeveralItems_OneUnsupportedItem_MakesTheFilterUnsupported()
    {
        var spec = FilterSpec.Parse("fade;spin;wipe(left)");

        Assert.AreEqual(FilterKind.Fade, spec.Kind);
        Assert.IsFalse(spec.IsSupported);
        Assert.IsTrue(spec.Items[0].IsSupported);
        Assert.IsFalse(spec.Items[1].IsSupported);
        Assert.IsTrue(spec.Items[2].IsSupported);
    }

    // ---- Malformed text ----

    [TestMethod]
    public void MalformedText_IsRejected_WithThePositionOfTheProblem()
    {
        AssertMalformed("(", 0);
        AssertMalformed("(down)", 0);
        AssertMalformed("wipe(", 5);
        AssertMalformed("wipe()", 5);
        AssertMalformed("wipe(down", 9);
        AssertMalformed("wipe(down))", 10);
        AssertMalformed("wipe(down)x", 10);
        AssertMalformed("wipe((down)", 5);
        AssertMalformed("wipe(down(up))", 9);
        AssertMalformed("wipe(down);", 11);
        AssertMalformed(";wipe", 0);
        AssertMalformed("wipe;;fade", 5);
        AssertMalformed("wipe;", 5);
        AssertMalformed("wipe down", 4);
        AssertMalformed("wipe (down)", 4);
        AssertMalformed("wipe( down)", 5);
        AssertMalformed("wipe(down )", 9);
        AssertMalformed(" wipe", 0);
        AssertMalformed("wipe ", 4);
        AssertMalformed("wipe\n", 4);
        AssertMalformed("wipe\0", 4);
        AssertMalformed("wipe(a;b)", 6);
        AssertMalformed("wipe(a)(b)", 7);
        AssertMalformed("   ", 0);
        AssertMalformed(")", 0);
    }

    [TestMethod]
    public void NullText_IsRejected()
    {
        Assert.IsFalse(FilterSpec.TryParse(null, out FilterSpec? spec));
        Assert.IsNull(spec);
        Assert.IsFalse(FilterSpec.TryParse(null, out spec, out FilterParseError error));
        Assert.AreEqual(0, error.Position);
        Assert.ThrowsExactly<ArgumentNullException>(() => FilterSpec.Parse(null!));
    }

    [TestMethod]
    public void SuccessfulTryParse_ReportsNoError()
    {
        Assert.IsTrue(FilterSpec.TryParse("fade", out FilterSpec? spec, out FilterParseError error));
        Assert.IsNotNull(spec);
        Assert.AreEqual(default, error);
    }

    // ---- Round trips and the canonical form ----

    [TestMethod]
    public void EveryCombination_ParsesTheCanonicalFormToAnEqualFilter()
    {
        foreach ((string name, FilterKind kind) in s_names)
        {
            foreach (FilterSpec original in new[] { FilterSpec.Create(kind), FilterSpec.Create(kind, FilterParameter.InVertical) })
            {
                var reparsed = FilterSpec.Parse(original.ToCanonicalString());

                Assert.AreEqual(original, reparsed, name);
                Assert.AreEqual(original.GetHashCode(), reparsed.GetHashCode());
                Assert.AreEqual(original.ToCanonicalString(), reparsed.ToCanonicalString());
                Assert.AreEqual(original.RawText, original.ToCanonicalString(), "A filter built in code is written in the canonical form.");
            }
        }

        foreach (int spokes in new[] { 1, 2, 3, 4, 8 })
        {
            var wheel = FilterSpec.Create(FilterKind.Wheel, spokes: spokes);
            Assert.AreEqual(wheel, FilterSpec.Parse(wheel.ToCanonicalString()));
        }
    }

    [TestMethod]
    public void ParsedText_RoundTripsByteForByte_AndNonCanonicalSpellingsAreEqual()
    {
        string[] texts = ["wipe(down)", "WIPE(DOWN)", "Wipe(Down)", "wipe(DoWn)", "wheel(004)", "x(y);z", "fade;fade"];

        foreach (string text in texts)
        {
            var spec = FilterSpec.Parse(text);
            Assert.AreEqual(text, spec.ToString());
            Assert.AreEqual(text, spec.RawText);
            Assert.AreEqual(spec, FilterSpec.Parse(spec.ToCanonicalString()));
        }

        Assert.AreEqual(FilterSpec.Parse("wipe(down)"), FilterSpec.Parse("WIPE(DOWN)"));
        Assert.AreEqual(FilterSpec.Parse("wipe(down)").GetHashCode(), FilterSpec.Parse("WIPE(DOWN)").GetHashCode());
        Assert.AreNotEqual(FilterSpec.Parse("wipe(down)"), FilterSpec.Parse("wipe(up)"));
        Assert.AreNotEqual(FilterSpec.Parse("fade"), FilterSpec.Parse("fade;fade"));
        Assert.AreNotEqual(FilterSpec.Parse("Spin"), FilterSpec.Parse("spin"), "Unknown names are compared as written.");
        Assert.AreNotEqual(FilterSpec.Parse("wheel(1)"), FilterSpec.Parse("wheel(2)"));
        Assert.IsFalse(FilterSpec.Parse("fade").Equals(null));
        Assert.IsFalse(FilterSpec.Parse("fade").Equals((object)"fade"));
    }

    [TestMethod]
    public void Create_ChecksItsArguments()
    {
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.Unknown));
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.Wipe, FilterParameter.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FilterSpec.Create((FilterKind)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FilterSpec.Create(FilterKind.Wipe, (FilterParameter)(-3)));
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.None, FilterParameter.Down));
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.None, spokes: 4));
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.Wipe, spokes: 4));
        Assert.ThrowsExactly<ArgumentException>(() => FilterSpec.Create(FilterKind.Wheel, FilterParameter.Down, 4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FilterSpec.Create(FilterKind.Wheel, spokes: 5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FilterSpec.Create(FilterKind.Wheel, spokes: -4));
        Assert.AreEqual("wheel(down)", FilterSpec.Create(FilterKind.Wheel, FilterParameter.Down).RawText, "The grammar does not tie parameter words to names.");
    }

    [TestMethod]
    public void FilterItems_AreValuesWithACanonicalText()
    {
        FilterItem item = FilterSpec.Parse("Wipe(DOWN)").Items[0];

        Assert.AreEqual("wipe(down)", item.ToString());
        Assert.AreEqual(FilterSpec.Parse("wipe(down)").Items[0], item);
        Assert.AreNotEqual(FilterSpec.Parse("wipe(up)").Items[0], item);
        Assert.IsNull(item.UnknownName);
        Assert.IsNull(item.UnknownParameter);
        Assert.IsTrue(item.IsSupported);
    }

    // ---- Culture and size ----

    [TestMethod]
    public void Parsing_DoesNotDependOnTheCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            foreach (string name in new[] { "tr-TR", "az-Latn-AZ", "ar-SA", "de-DE" })
            {
                CultureInfo.CurrentCulture = TestGlobalization.IsInvariant ? CultureInfo.InvariantCulture : new CultureInfo(name);

                Assert.AreEqual(FilterKind.Blinds, FilterSpec.Parse("BLINDS(HORIZONTAL)").Kind, name);
                Assert.AreEqual(FilterParameter.InHorizontal, FilterSpec.Parse("blinds(INHORIZONTAL)").Parameter, name);
                Assert.AreEqual(FilterKind.Image, FilterSpec.Parse("IMAGE").Kind, name);
                Assert.AreEqual(FilterKind.Unknown, FilterSpec.Parse("\u0130MAGE").Kind, "A dotted capital I is not an ASCII I.");
                Assert.AreEqual(FilterKind.Unknown, FilterSpec.Parse("\u0131mage").Kind);
                Assert.AreEqual(FilterKind.Unknown, FilterSpec.Parse("chec\u212Aerboard").Kind, "The Kelvin sign is not a k.");
                Assert.AreEqual(8, FilterSpec.Parse("wheel(8)").Spokes);
                Assert.AreEqual("wheel(8)", FilterSpec.Create(FilterKind.Wheel, spokes: 8).ToString());
                Assert.IsFalse(FilterSpec.Parse("wheel(\u0668)").IsSupported, "Arabic-Indic digits are no digits of the grammar.");
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [TestMethod]
    public void Parsing_IsLinearInTheLengthOfTheText()
    {
        // Many items, one long parameter and one long name: none of them may take more than a moment, which a quadratic parser would.
        string manyItems = string.Join(';', Enumerable.Repeat("wipe(down)", 200_000));
        string longName = new('a', 2_000_000);
        string longWord = "wipe(" + new string('b', 2_000_000) + ")";
        var watch = Stopwatch.StartNew();

        var items = FilterSpec.Parse(manyItems);
        var name = FilterSpec.Parse(longName);
        var word = FilterSpec.Parse(longWord);

        Assert.HasCount(200_000, items.Items);
        Assert.AreEqual(FilterKind.Unknown, name.Kind);
        Assert.AreEqual(FilterParameter.Unknown, word.Parameter);
        Assert.IsLessThan(5_000, watch.ElapsedMilliseconds);
        Assert.AreEqual(manyItems, items.ToString());
    }

    [TestMethod]
    public void Parsing_NeverThrowsForAnyShortText()
    {
        // Every text of up to four characters out of the characters that matter to the grammar either parses or is rejected cleanly.
        const string Alphabet = "w(;)4 \u00E9";
        var queue = new Queue<string>();
        queue.Enqueue(string.Empty);
        int count = 0;
        while (queue.Count > 0)
        {
            string text = queue.Dequeue();
            count++;
            if (FilterSpec.TryParse(text, out FilterSpec? spec, out FilterParseError error))
            {
                Assert.AreEqual(text, spec.ToString());
                Assert.IsTrue(FilterSpec.TryParse(spec.ToCanonicalString(), out FilterSpec? again), text);
                Assert.AreEqual(spec, again);
            }
            else
            {
                Assert.IsTrue(error.Position >= 0 && error.Position <= text.Length, text);
            }

            if (text.Length < 4)
            {
                foreach (char c in Alphabet)
                {
                    queue.Enqueue(text + c);
                }
            }
        }

        Assert.IsGreaterThan(1_000, count);
    }

    // ---- The effect behavior ----

    [TestMethod]
    public void NewEffectBehavior_DeclaresNothing_AndIsALeafBehavior()
    {
        var behavior = new AnimateEffectBehavior();

        Assert.IsNull(behavior.Transition);
        Assert.IsNull(behavior.TransitionToken);
        Assert.IsNull(behavior.Filter);
        Assert.IsNull(behavior.PropertyList);
        Assert.IsNull(behavior.Progress);
        Assert.IsInstanceOfType<BehaviorNode>(behavior);
        Assert.IsFalse(behavior.IsContainer);
        Assert.AreEqual(TimeValue.Indefinite, behavior.DefaultDuration);
    }

    [TestMethod]
    [DataRow(FilterTransition.In, "in")]
    [DataRow(FilterTransition.Out, "out")]
    [DataRow(FilterTransition.None, "none")]
    public void Transition_MapsToItsToken(FilterTransition value, string token)
    {
        var behavior = new AnimateEffectBehavior { Transition = value };

        Assert.AreEqual(value, behavior.Transition);
        Assert.AreEqual(token, behavior.TransitionToken);

        var fromFile = new AnimateEffectBehavior();
        fromFile.SetTransitionFromToken(token);

        Assert.AreEqual(value, fromFile.Transition);
        Assert.AreEqual(token, fromFile.TransitionToken);
    }

    [TestMethod]
    public void Transition_UnknownTokensAreKept_AndUnknownCannotBeAssigned()
    {
        var behavior = new AnimateEffectBehavior();

        behavior.SetTransitionFromToken("In");

        Assert.AreEqual(FilterTransition.Unknown, behavior.Transition);
        Assert.AreEqual("In", behavior.TransitionToken);
        behavior.Transition = FilterTransition.Unknown;
        Assert.AreEqual("In", behavior.TransitionToken);
        behavior.Transition = FilterTransition.Out;
        Assert.ThrowsExactly<ArgumentException>(() => behavior.Transition = FilterTransition.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => behavior.Transition = (FilterTransition)17);
        Assert.ThrowsExactly<ArgumentNullException>(() => behavior.SetTransitionFromToken(null!));
        behavior.Transition = null;
        Assert.IsNull(behavior.TransitionToken);
    }

    [TestMethod]
    public void EffectBehavior_HoldsTheFilterThePropertyListAndTheProgress()
    {
        var filter = FilterSpec.Parse("WIPE(down)");
        var behavior = new AnimateEffectBehavior
        {
            Transition = FilterTransition.In,
            Filter = filter,
            PropertyList = "x=1",
            Progress = new FloatVariant(0.5f),
        };

        Assert.AreSame(filter, behavior.Filter);
        Assert.AreEqual("WIPE(down)", behavior.Filter.ToString());
        Assert.AreEqual("x=1", behavior.PropertyList);
        Assert.AreEqual(new FloatVariant(0.5f), behavior.Progress);

        behavior.Filter = null;
        behavior.PropertyList = null;
        behavior.Progress = null;

        Assert.IsNull(behavior.Filter);
        Assert.IsNull(behavior.PropertyList);
        Assert.IsNull(behavior.Progress);
    }

    [TestMethod]
    public void EffectBehavior_ReplacingTheFilterWithAnEqualOneKeepsTheNewText_AndChangesArePresentationMutations()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        var behavior = new AnimateEffectBehavior { Filter = FilterSpec.Parse("wipe(down)") };
        slide.GetOrCreateTiming().Root.Timing.Children.Add(behavior);

        long version = presentation.Version;
        FilterSpec same = behavior.Filter!;
        behavior.Filter = same;
        Assert.AreEqual(version, presentation.Version, "Assigning the same filter changes nothing.");
        behavior.Filter = FilterSpec.Parse("WIPE(DOWN)");
        Assert.AreEqual(version + 1, presentation.Version, "An equal filter with other text is still a different text to write.");
        Assert.AreEqual("WIPE(DOWN)", behavior.Filter.ToString());
        behavior.Transition = FilterTransition.Out;
        behavior.Progress = new IntVariant(1);
        behavior.Progress = new IntVariant(1);
        behavior.PropertyList = "a";
        Assert.AreEqual(version + 4, presentation.Version);
    }
}
