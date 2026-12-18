// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Export;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Export;

/// <summary>Tests of <see cref="ExportPageSelection"/> (T27.02.01, FR-PDF-009, FR-PDF-011, FR-PDF-017, FR-PDF-018).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PDF-009")]
[Requirement("FR-PDF-011")]
[Requirement("FR-PDF-017")]
[Requirement("FR-PDF-018")]
public sealed class ExportPageSelectionTests
{
    // ------------------------------------------------------------------ All

    [TestMethod]
    public void All_Resolve_ReturnsEverySlideInDeckOrder()
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.All, deck, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10);
    }

    [TestMethod]
    public void All_PresentationWithoutSlides_ResolvesToNothing()
    {
        Presentation deck = SelectionDeck.WithSlides(0);

        Assert.IsEmpty(ExportPageSelection.All.Resolve(deck));
    }

    [TestMethod]
    public void All_WithIncludeHidden_LeavesTheSharedInstanceUnchanged()
    {
        ExportPageSelection copy = ExportPageSelection.All with { IncludeHidden = true };

        Assert.IsTrue(copy.IncludeHidden);
        Assert.IsFalse(ExportPageSelection.All.IncludeHidden);
        Assert.AreNotEqual(ExportPageSelection.All, copy);
    }

    // ------------------------------------------------------------------ Parse: valid text

    [TestMethod]
    public void Parse_MixedItemsOnTenSlides_ResolvesRangesPositionsAndOpenEnd()
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.Parse("1-3,5,8-"), deck, 1, 2, 3, 5, 8, 9, 10);
    }

    [TestMethod]
    [DataRow(" 1 - 3 , 5 ,8 - ")]
    [DataRow("\t1-3,\r\n5,\u00A08-")]
    [DataRow("1-3,5,8-")]
    public void Parse_Whitespace_IsIgnored(string text)
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.Parse(text), deck, 1, 2, 3, 5, 8, 9, 10);
    }

    [TestMethod]
    public void Parse_ExplicitOrder_IsKept()
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.Parse("5,1"), deck, 5, 1);
        AssertResolves(ExportPageSelection.Parse("8-,2-3"), deck, 8, 9, 10, 2, 3);
    }

    [TestMethod]
    public void Parse_RepeatedPositions_KeepTheFirstOccurrence()
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.Parse("3,1-3,2-4,1"), deck, 3, 1, 2, 4);
    }

    [TestMethod]
    public void Parse_SinglePositionRangeAndOpenEndAtTheLastSlide_SelectOneSlide()
    {
        Presentation deck = SelectionDeck.WithSlides(7);

        AssertResolves(ExportPageSelection.Parse("4-4"), deck, 4);
        AssertResolves(ExportPageSelection.Parse("7-"), deck, 7);
        AssertResolves(ExportPageSelection.Parse("1-"), deck, 1, 2, 3, 4, 5, 6, 7);
    }

    [TestMethod]
    public void Parse_LeadingZeros_AreAcceptedAsDecimalNumbers()
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        AssertResolves(ExportPageSelection.Parse("003-05"), deck, 3, 4, 5);
    }

    [TestMethod]
    public void Parse_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();
        Presentation deck = SelectionDeck.WithSlides(10);

        int[] expectedInCulture = [1, 2, 10];
        int[] resolved = [];
        InCulture("ar-SA", () => resolved = [.. ExportPageSelection.Parse("1-2,10").Resolve(deck)]);

        CollectionAssert.AreEqual(expectedInCulture, resolved);
    }

    // ------------------------------------------------------------------ Parse: invalid text

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("0")]
    [DataRow("0-3")]
    [DataRow("1-0")]
    [DataRow("-1")]
    [DataRow("-")]
    [DataRow("-3-5")]
    [DataRow("1,-2")]
    [DataRow("5-3")]
    [DataRow("10-9")]
    [DataRow("a")]
    [DataRow("1-a")]
    [DataRow("1a")]
    [DataRow("1,,2")]
    [DataRow("1,")]
    [DataRow(",1")]
    [DataRow(",")]
    [DataRow("1 2")]
    [DataRow("1--3")]
    [DataRow("1-3-5")]
    [DataRow("1.5")]
    [DataRow("+1")]
    [DataRow("1;2")]
    [DataRow("2147483647")]
    [DataRow("1-2147483647")]
    [DataRow("99999999999999999999")]
    [DataRow("\u0663")]
    [DataRow("all")]
    public void Parse_InvalidText_ThrowsFormatException(string text)
    {
        Assert.ThrowsExactly<FormatException>(() => ExportPageSelection.Parse(text));
    }

    [TestMethod]
    public void Parse_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ExportPageSelection.Parse(null!));
    }

    [TestMethod]
    [DataRow("1,,2", 2)]
    [DataRow("1,2,x", 4)]
    [DataRow("7-3", 2)]
    [DataRow("1, 0", 3)]
    [DataRow("5-", 0)]
    public void Parse_Error_NamesTheOffsetOfTheProblem(string text, int offset)
    {
        if (offset == 0)
        {
            // "5-" is valid; the same text with a trailing garbage character is not, at offset 2.
            FormatException valid = Assert.ThrowsExactly<FormatException>(() => ExportPageSelection.Parse(text + "x"));
            StringAssert.Contains(valid.Message, "offset 2", StringComparison.Ordinal);
            return;
        }

        FormatException exception = Assert.ThrowsExactly<FormatException>(() => ExportPageSelection.Parse(text));

        StringAssert.Contains(exception.Message, "offset " + offset, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Parse_Error_DoesNotRepeatTheCallersTextInTheMessage()
    {
        FormatException exception = Assert.ThrowsExactly<FormatException>(() => ExportPageSelection.Parse("1,SECRET-NAME\u0001"));

        Assert.DoesNotContain("SECRET-NAME", exception.Message, StringComparison.Ordinal);
    }

    // ------------------------------------------------------------------ positions beyond the deck

    [TestMethod]
    [DataRow("11")]
    [DataRow("9-11")]
    [DataRow("11-")]
    [DataRow("1,2,12")]
    public void Resolve_PositionBeyondTheLastSlide_ThrowsArgumentOutOfRange(string text)
    {
        Presentation deck = SelectionDeck.WithSlides(10);

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportPageSelection.Parse(text).Resolve(deck));

        StringAssert.Contains(exception.Message, "10 slides", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Resolve_PositionBeyondTheLastSlide_NamesThePositionAndTheCount()
    {
        Presentation deck = SelectionDeck.WithSlides(3);

        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportPageSelection.FromPositions(2, 4).Resolve(deck));

        StringAssert.Contains(exception.Message, "slide 4", StringComparison.Ordinal);
        StringAssert.Contains(exception.Message, "3 slides", StringComparison.Ordinal);
        Assert.AreEqual(4, exception.ActualValue);
    }

    [TestMethod]
    public void Resolve_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ExportPageSelection.All.Resolve(null!));
    }

    // ------------------------------------------------------------------ FromPositions

    [TestMethod]
    public void FromPositions_KeepsTheOrderAndDropsRepeats()
    {
        Presentation deck = SelectionDeck.WithSlides(6);

        AssertResolves(ExportPageSelection.FromPositions(5, 1, 5, 3, 1), deck, 5, 1, 3);
    }

    [TestMethod]
    public void FromPositions_NoPositions_SelectsNothing()
    {
        Presentation deck = SelectionDeck.WithSlides(6);

        Assert.IsEmpty(ExportPageSelection.FromPositions().Resolve(deck));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(int.MinValue)]
    [DataRow(int.MaxValue)]
    public void FromPositions_PositionBelowOne_ThrowsArgumentOutOfRange(int position)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ExportPageSelection.FromPositions(2, position));
    }

    [TestMethod]
    public void FromPositions_Null_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ExportPageSelection.FromPositions(null!));
    }

    [TestMethod]
    public void FromPositions_ChangingTheArrayAfterwards_DoesNotChangeTheSelection()
    {
        Presentation deck = SelectionDeck.WithSlides(6);
        int[] positions = [2, 4];
        var selection = ExportPageSelection.FromPositions(positions);

        positions[0] = 6;

        AssertResolves(selection, deck, 2, 4);
    }

    // ------------------------------------------------------------------ hidden slides

    [TestMethod]
    public void IncludeHidden_Default_IsFalse()
    {
        Assert.IsFalse(ExportPageSelection.All.IncludeHidden);
        Assert.IsFalse(ExportPageSelection.Parse("1-3").IncludeHidden);
        Assert.IsFalse(ExportPageSelection.FromPositions(1).IncludeHidden);
    }

    [TestMethod]
    public void Resolve_HiddenSlides_AreLeftOutUnlessIncluded()
    {
        Presentation deck = SelectionDeck.WithSlides(6, hidden: [2, 4]);

        AssertResolves(ExportPageSelection.All, deck, 1, 3, 5, 6);
        AssertResolves((ExportPageSelection.All with { IncludeHidden = true }), deck, 1, 2, 3, 4, 5, 6);
    }

    [TestMethod]
    public void Resolve_HiddenSlidesNamedExplicitly_AreStillLeftOut()
    {
        Presentation deck = SelectionDeck.WithSlides(6, hidden: [2, 4]);

        AssertResolves(ExportPageSelection.Parse("2-4"), deck, 3);
        AssertResolves(ExportPageSelection.FromPositions(4, 3, 2), deck, 3);
        AssertResolves((ExportPageSelection.FromPositions(4, 3, 2) with { IncludeHidden = true }), deck, 4, 3, 2);
    }

    [TestMethod]
    public void Resolve_HiddenSlidesDoNotShiftPositions()
    {
        Presentation deck = SelectionDeck.WithSlides(6, hidden: [1, 2]);

        AssertResolves(ExportPageSelection.FromPositions(3), deck, 3);
    }

    [TestMethod]
    public void Resolve_OnlyHiddenSlides_ReturnsAnEmptyList()
    {
        Presentation deck = SelectionDeck.WithSlides(3, hidden: [1, 2, 3]);

        Assert.IsEmpty(ExportPageSelection.All.Resolve(deck));
        Assert.IsEmpty(ExportPageSelection.Parse("1-3").Resolve(deck));
    }

    // ------------------------------------------------------------------ FromRefs

    [TestMethod]
    public void FromRefs_Resolve_ReturnsThePositionsOfTheSlidesInTheOrderGiven()
    {
        Presentation deck = SelectionDeck.WithSlides(6);
        ElementRef third = SlideRef(deck, 3);
        ElementRef first = SlideRef(deck, 1);
        ElementRef sixth = SlideRef(deck, 6);

        AssertResolves(ExportPageSelection.FromRefs([sixth, first, third]), deck, 6, 1, 3);
    }

    [TestMethod]
    public void FromRefs_RepeatedRef_IsUsedOnceAtItsFirstPlace()
    {
        Presentation deck = SelectionDeck.WithSlides(6);
        ElementRef second = SlideRef(deck, 2);
        ElementRef fifth = SlideRef(deck, 5);

        AssertResolves(ExportPageSelection.FromRefs([fifth, second, fifth]), deck, 5, 2);
    }

    [TestMethod]
    public void FromRefs_FollowMovedSlides_ByIdAndNotByPosition()
    {
        Presentation deck = SelectionDeck.WithSlides(4);
        ElementRef last = SlideRef(deck, 4);

        Assert.AreEqual(4, ExportPageSelection.FromRefs([last]).Resolve(deck)[0]);
        SelectionDeck.MoveFirstSlideToEnd(deck);

        // The slide that was last is now third; the selection finds it by its id.
        Assert.AreEqual(3, ExportPageSelection.FromRefs([last]).Resolve(deck)[0]);
    }

    [TestMethod]
    public void FromRefs_HiddenSlide_IsLeftOutUnlessIncluded()
    {
        Presentation deck = SelectionDeck.WithSlides(4, hidden: [2]);
        var selection = ExportPageSelection.FromRefs([SlideRef(deck, 2), SlideRef(deck, 3)]);

        AssertResolves(selection, deck, 3);
        AssertResolves((selection with { IncludeHidden = true }), deck, 2, 3);
    }

    [TestMethod]
    public void FromRefs_NoRefs_SelectsNothing()
    {
        Presentation deck = SelectionDeck.WithSlides(4);

        Assert.IsEmpty(ExportPageSelection.FromRefs([]).Resolve(deck));
    }

    [TestMethod]
    [DataRow("deck")]
    [DataRow("layout:3")]
    [DataRow("master:4")]
    [DataRow("notes:5")]
    [DataRow("notesMaster")]
    [DataRow("handoutMaster")]
    [DataRow("section:6")]
    [DataRow("image:1a2b3c4d")]
    [DataRow("theme:Office")]
    [DataRow("slide:257/shape:4")]
    [DataRow("slide:257/shape:4/text@1..2")]
    public void FromRefs_RefThatIsNotASlide_ThrowsArgumentExceptionNamingTheRef(string text)
    {
        var reference = ElementRef.Parse(text);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => ExportPageSelection.FromRefs([SlideRef(257), reference]));

        StringAssert.Contains(exception.Message, "'" + text + "'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FromRefs_NullList_ThrowsArgumentNullException()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ExportPageSelection.FromRefs(null!));
    }

    [TestMethod]
    public void FromRefs_NullEntry_ThrowsArgumentException()
    {
        ElementRef?[] refs = [SlideRef(257), null];

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => ExportPageSelection.FromRefs(refs!));

        StringAssert.Contains(exception.Message, "index 1", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Resolve_RefOfASlideThatIsNotInThePresentation_ThrowsArgumentExceptionNamingTheRef()
    {
        Presentation deck = SelectionDeck.WithSlides(3);
        uint missing = deck.Slides.Max(static slide => slide.Id) + 1000;
        var selection = ExportPageSelection.FromRefs([SlideRef(deck, 1), SlideRef(missing)]);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => selection.Resolve(deck));

        StringAssert.Contains(exception.Message, "'slide:" + missing.ToString(CultureInfo.InvariantCulture) + "'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Resolve_RefOfASlideOfAnotherPresentation_ThrowsArgumentException()
    {
        Presentation ours = SelectionDeck.WithSlides(2);
        Presentation theirs = SelectionDeck.WithSlides(5);
        Slide foreign = theirs.Slides.First(slide => ours.Slides.All(own => own.Id != slide.Id));
        var selection = ExportPageSelection.FromRefs([SlideRef(foreign.Id)]);

        Assert.ThrowsExactly<ArgumentException>(() => selection.Resolve(ours));
        Assert.AreEqual(foreign.Index + 1, selection.Resolve(theirs)[0]);
    }

    // ------------------------------------------------------------------ one selection, several presentations

    [TestMethod]
    public void Resolve_SameSelectionOnTwoPresentations_AppliesToEach()
    {
        var selection = ExportPageSelection.Parse("2-");

        AssertResolves(selection, SelectionDeck.WithSlides(3), 2, 3);
        AssertResolves(selection, SelectionDeck.WithSlides(5), 2, 3, 4, 5);
    }

    [TestMethod]
    public void Resolve_DoesNotChangeThePresentation()
    {
        Presentation deck = SelectionDeck.WithSlides(4, hidden: [2]);
        long version = deck.Version;

        _ = ExportPageSelection.Parse("1-").Resolve(deck);

        Assert.AreEqual(version, deck.Version);
    }

    // ------------------------------------------------------------------ equality and text

    [TestMethod]
    public void Equals_SameItemsAndFlag_AreEqual()
    {
        var a = ExportPageSelection.Parse("1-3, 5, 8-");
        var b = ExportPageSelection.Parse("1 - 3,5,8 -");

        Assert.AreEqual(a, b);
        Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
        Assert.IsTrue(a == b);
        Assert.AreEqual(ExportPageSelection.FromPositions(1, 2), ExportPageSelection.FromPositions(1, 2));
    }

    [TestMethod]
    public void Equals_DifferentOrderItemsOrFlag_AreNotEqual()
    {
        var a = ExportPageSelection.Parse("1,2");

        Assert.AreNotEqual(a, ExportPageSelection.Parse("2,1"));
        Assert.AreNotEqual(a, ExportPageSelection.Parse("1-3"));
        Assert.AreNotEqual(a, a with { IncludeHidden = true });
        Assert.AreNotEqual(a, ExportPageSelection.All);
        Assert.IsFalse(a.Equals(null));
    }

    [TestMethod]
    public void Equals_RefSelections_CompareTheRefs()
    {
        ElementRef one = SlideRef(257);
        var same = ElementRef.Parse("slide:257");
        ElementRef other = SlideRef(258);

        Assert.AreEqual(ExportPageSelection.FromRefs([one]), ExportPageSelection.FromRefs([same]));
        Assert.AreNotEqual(ExportPageSelection.FromRefs([one]), ExportPageSelection.FromRefs([other]));
    }

    [TestMethod]
    public void ToString_WritesTheItemsInTheNotationOfParse()
    {
        Assert.AreEqual("all", ExportPageSelection.All.ToString());
        Assert.AreEqual("1-3,5,8-", ExportPageSelection.Parse(" 1 - 3 , 5, 8 - ").ToString());
        Assert.AreEqual("5,1,5", ExportPageSelection.FromPositions(5, 1, 5).ToString());
        Assert.AreEqual("slide:257,slide:258", ExportPageSelection.FromRefs([SlideRef(257), SlideRef(258)]).ToString());
        Assert.AreEqual("2 (hidden included)", (ExportPageSelection.Parse("2-2") with { IncludeHidden = true }).ToString());
    }

    [TestMethod]
    public void ToString_IsCultureInvariant()
    {
        TestGlobalization.RequireCultureData();

        string text = string.Empty;
        InCulture("ar-SA", () => text = ExportPageSelection.Parse("12-14").ToString());

        Assert.AreEqual("12-14", text);
    }

    // ------------------------------------------------------------------ helpers

    private static void AssertResolves(ExportPageSelection selection, Presentation deck, params ReadOnlySpan<int> expected)
    {
        CollectionAssert.AreEqual(expected.ToArray(), selection.Resolve(deck).ToArray());
    }

    private static void InCulture(string name, Action action)
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    private static ElementRef SlideRef(uint id)
    {
        return new ElementRef(RefScope.Slide(id));
    }

    private static ElementRef SlideRef(Presentation deck, int position)
    {
        return SlideRef(deck.Slides[position - 1].Id);
    }

    /// <summary>
    /// Builds decks for these tests. The document model has no public operation yet to add a slide (E07), and this project is not
    /// granted access to the internals of <c>PowerSharp</c>, so the builder reaches the members that the format readers use by
    /// reflection, as the traversal tests of the conversion layer do. When the public operations exist, only this class changes.
    /// </summary>
    private static class SelectionDeck
    {
        private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        internal static Presentation WithSlides(int count, int[]? hidden = null)
        {
            var presentation = Presentation.Create();
            for (int position = 1; position <= count; position++)
            {
                var slide = (Slide)Activator.CreateInstance(typeof(Slide), Any, binder: null, [presentation], culture: null)!;
                object ids = typeof(Presentation).GetProperty("PageIds", Any)!.GetValue(presentation)!;
                _ = ids.GetType().GetMethod("AssignNewId", Any)!.Invoke(ids, [slide]);
                _ = presentation.Slides.GetType().GetMethod("AttachLast", Any)!.Invoke(presentation.Slides, [slide]);
                slide.Hidden = hidden is not null && Array.IndexOf(hidden, position) >= 0;
            }

            return presentation;
        }

        internal static void MoveFirstSlideToEnd(Presentation presentation)
        {
            _ = presentation.Slides.GetType().GetMethod("MoveItem", Any)!.Invoke(presentation.Slides, [0, presentation.Slides.Count - 1]);
        }
    }
}
