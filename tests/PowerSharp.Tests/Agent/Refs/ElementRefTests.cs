// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Refs;

/// <summary>
/// The value API of <see cref="ElementRef"/>, <see cref="RefScope"/>, <see cref="RefStep"/> and <see cref="RefRange"/> (T38.01.01): building,
/// equality, parents and the argument checks of the factories.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-001")]
public sealed class ElementRefTests
{
    [TestMethod]
    public void Deck_IsTheScopeOnlyRef()
    {
        Assert.AreEqual("deck", ElementRef.Deck.ToString());
        Assert.AreEqual(RefScope.Deck, ElementRef.Deck.Scope);
        Assert.AreEqual(default(RefScope), RefScope.Deck);
        Assert.AreEqual(ElementRef.Deck, ElementRef.Parse("deck"));
        Assert.AreEqual(ElementRef.Deck, new ElementRef(default));
        Assert.IsNull(ElementRef.Deck.Parent);
    }

    [TestMethod]
    public void Build_FromParts_FormatsCanonically()
    {
        var value = new ElementRef(RefScope.Slide(257), RefStep.Shape(4), RefStep.Text, RefStep.Paragraph(1), RefStep.Run(0));

        Assert.AreEqual("slide:257/shape:4/text/para:1/run:0", value.ToString());
        Assert.AreSame(value.ToString(), value.ToString(), "The text is computed once.");
        Assert.HasCount(4, value.Steps);
    }

    [TestMethod]
    public void Build_EveryScopeFactory_FormatsItsKind()
    {
        Assert.AreEqual("layout:2147483649", RefScope.Layout(2147483649).ToString());
        Assert.AreEqual("master:2147483648", RefScope.Master(2147483648).ToString());
        Assert.AreEqual("notes:257", RefScope.Notes(257).ToString());
        Assert.AreEqual("section:0", RefScope.Section(0).ToString());
        Assert.AreEqual("notesMaster", RefScope.NotesMaster.ToString());
        Assert.AreEqual("handoutMaster", RefScope.HandoutMaster.ToString());
        Assert.AreEqual("image:1a2b3c4d", RefScope.Image("1a2b3c4d").ToString());
        Assert.AreEqual("theme:Office", RefScope.Theme("Office").ToString());
        Assert.AreEqual(RefScopeKind.Section, RefScope.Section(9).Kind);
    }

    [TestMethod]
    public void Build_StepFactories_FormatEveryArgumentForm()
    {
        Assert.AreEqual("chart", RefStep.Create(RefStepKind.Chart).ToString());
        Assert.AreEqual("comment:3", RefStep.WithId(RefStepKind.Comment, 3).ToString());
        Assert.AreEqual("effect:2", RefStep.WithIndex(RefStepKind.Effect, 2).ToString());
        Assert.AreEqual("cell:r0c2", RefStep.Cell(0, 2).ToString());
        Assert.AreEqual("node:{AB-12}", RefStep.WithKey(RefStepKind.Node, "{AB-12}").ToString());
        Assert.AreEqual("axis:series", RefStep.WithKey(RefStepKind.Axis, "series").ToString());
        Assert.AreEqual("errorBars:x", RefStep.WithKey(RefStepKind.ErrorBars, "x").ToString());
        Assert.AreEqual("shape:0", default(RefStep).ToString());
        Assert.AreEqual("legendEntry", RefStep.WithIndex(RefStepKind.LegendEntry, 0).Name);
    }

    [TestMethod]
    public void StepFactories_WrongKindOrArgument_Throw()
    {
        Assert.Throws<ArgumentException>(() => RefStep.Create(RefStepKind.Shape));
        Assert.Throws<ArgumentException>(() => RefStep.WithId(RefStepKind.Paragraph, 1));
        Assert.Throws<ArgumentException>(() => RefStep.WithIndex(RefStepKind.Shape, 1));
        Assert.Throws<ArgumentException>(() => RefStep.WithKey(RefStepKind.Text, "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefStep.Create((RefStepKind)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefStep.WithKey((RefStepKind)(-1), "x"));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefStep.WithIndex(RefStepKind.Paragraph, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefStep.Cell(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefStep.Cell(0, -1));
        Assert.Throws<ArgumentException>(() => RefStep.WithKey(RefStepKind.Node, string.Empty));
        Assert.Throws<ArgumentException>(() => RefStep.WithKey(RefStepKind.Node, "a/b"));
        Assert.Throws<ArgumentException>(() => RefStep.WithKey(RefStepKind.Axis, "Value"));
        Assert.Throws<ArgumentException>(() => RefStep.WithKey(RefStepKind.ErrorBars, "z"));
        Assert.Throws<ArgumentNullException>(() => RefStep.WithKey(RefStepKind.Node, null!));
    }

    [TestMethod]
    public void ScopeFactories_InvalidNames_Throw()
    {
        Assert.Throws<ArgumentException>(() => RefScope.Image("1a2b3c4"));
        Assert.Throws<ArgumentException>(() => RefScope.Image("1A2B3C4D"));
        Assert.Throws<ArgumentException>(() => RefScope.Image(new string('a', 65)));
        Assert.Throws<ArgumentException>(() => RefScope.Theme(string.Empty));
        Assert.Throws<ArgumentException>(() => RefScope.Theme("Office Theme"));
        Assert.Throws<ArgumentException>(() => RefScope.Theme("a/b"));
        Assert.Throws<ArgumentNullException>(() => RefScope.Image(null!));
        Assert.Throws<ArgumentNullException>(() => RefScope.Theme(null!));
    }

    [TestMethod]
    public void Range_ChecksItsBounds()
    {
        var range = new RefRange(10, 25);

        Assert.AreEqual(15, range.Length);
        Assert.AreEqual("@10..25", range.ToString());
        Assert.AreEqual(0, new RefRange(4, 4).Length);
        Assert.Throws<ArgumentOutOfRangeException>(() => new RefRange(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new RefRange(5, 4));
    }

    [TestMethod]
    public void WithRange_AddsReplacesAndRemoves()
    {
        var text = ElementRef.Parse("slide:257/shape:4/text");

        ElementRef ranged = text.WithRange(new RefRange(10, 25));

        Assert.AreEqual("slide:257/shape:4/text@10..25", ranged.ToString());
        Assert.AreEqual("slide:257/shape:4/text@1..2", ranged.WithRange(new RefRange(1, 2)).ToString());
        Assert.AreEqual(text, ranged.WithRange(null));
        Assert.AreSame(text, text.WithRange(null));
        Assert.AreSame(ranged, ranged.WithRange(new RefRange(10, 25)));
    }

    [TestMethod]
    public void Append_AddsAStep_AndRefusesAfterARange()
    {
        var shape = ElementRef.Parse("slide:257/shape:4");

        Assert.AreEqual("slide:257/shape:4/text", shape.Append(RefStep.Text).ToString());
        Assert.AreEqual("slide:257/shape:4", shape.ToString(), "The original is unchanged.");
        Assert.Throws<InvalidOperationException>(() => shape.Append(RefStep.Text).WithRange(new RefRange(0, 1)).Append(RefStep.Paragraph(0)));
    }

    [TestMethod]
    public void Parent_DropsTheRangeThenOneStepAtATime()
    {
        var value = ElementRef.Parse("slide:257/shape:4/text/para:1@3..8");
        var chain = new List<string>();
        while (value is not null)
        {
            chain.Add(value.ToString());
            value = value.Parent;
        }

        string[] expected = ["slide:257/shape:4/text/para:1@3..8", "slide:257/shape:4/text/para:1", "slide:257/shape:4/text", "slide:257/shape:4", "slide:257"];
        CollectionAssert.AreEqual(expected, chain);
    }

    [TestMethod]
    public void Equality_IsByCanonicalText()
    {
        var parsed = ElementRef.Parse("slide:257/shape:9/cell:r0c2");
        var built = new ElementRef(RefScope.Slide(257), RefStep.Shape(9), RefStep.Cell(0, 2));

        Assert.AreEqual(parsed, built);
        Assert.IsTrue(parsed == built);
        Assert.IsFalse(parsed != built);
        Assert.AreEqual(parsed.GetHashCode(), built.GetHashCode());
        Assert.AreNotEqual(parsed, ElementRef.Parse("slide:257/shape:9/cell:r2c0"));
        Assert.AreNotEqual(parsed, ElementRef.Parse("notes:257/shape:9/cell:r0c2"));
        Assert.IsFalse(parsed.Equals(null));
        Assert.IsFalse(parsed.Equals((object)"slide:257/shape:9/cell:r0c2"));
        Assert.IsTrue((ElementRef?)null == null);
        Assert.IsFalse(parsed == null);
    }

    [TestMethod]
    public void ValueParts_CompareByValue()
    {
        Assert.AreEqual(RefScope.Theme("Office"), RefScope.Theme(new string("Office".AsSpan())));
        Assert.AreNotEqual(RefScope.Slide(1), RefScope.Notes(1));
        Assert.IsTrue(RefScope.Slide(1) == RefScope.Slide(1));
        Assert.IsTrue(RefScope.Slide(1) != RefScope.Slide(2));
        Assert.AreEqual(RefStep.WithKey(RefStepKind.Node, "4").GetHashCode(), RefStep.WithKey(RefStepKind.Node, new string('4', 1)).GetHashCode());
        Assert.IsTrue(RefStep.Cell(1, 2) == RefStep.Cell(1, 2));
        Assert.IsTrue(RefStep.Cell(1, 2) != RefStep.Cell(2, 1));
        Assert.AreNotEqual(RefStep.WithIndex(RefStepKind.Series, 1), RefStep.WithIndex(RefStepKind.Point, 1));
        Assert.IsTrue(new RefRange(1, 2) == new RefRange(1, 2));
        Assert.IsTrue(new RefRange(1, 2) != new RefRange(1, 3));
        Assert.IsFalse(RefScope.Deck.Equals((object)ElementRef.Deck));
    }

    [TestMethod]
    public void Steps_AreReadOnly()
    {
        var value = ElementRef.Parse("slide:257/shape:4/text");

        Assert.IsFalse(value.Steps is RefStep[], "The steps are not exposed as the internal array.");
        Assert.Throws<NotSupportedException>(() => ((IList<RefStep>)value.Steps)[0] = RefStep.Text);
    }
}
