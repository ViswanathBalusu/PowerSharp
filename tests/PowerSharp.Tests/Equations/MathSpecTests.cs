// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of <see cref="MathSpec"/>: it converts implicitly from a string (one math run), from a node and from a zone, every factory
/// of <see cref="MathBuilder"/> accepts all three forms and builds the same equation from each, and a spec takes no ownership until a
/// factory uses it (T19.05.02, FR-MTH-091, chapter 19 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-091")]
public sealed class MathSpecTests
{
    // ---- Strings ----

    [TestMethod]
    public void AString_BecomesOneRunWithThatText()
    {
        MathSpec spec = "x+1";

        MathRun run = Assert.IsInstanceOfType<MathRun>(spec.Node);
        Assert.AreEqual("x+1", run.Text);
        Assert.IsNull(run.Parent);
        Assert.IsNull(spec.Zone);
        Assert.IsFalse(spec.IsEmpty);
        Assert.AreEqual("<m:oMath><m:r><m:t>x+1</m:t></m:r></m:oMath>", MathOmmlSketch.Write(MathBuilder.Zone(run)));
    }

    [TestMethod]
    public void AString_KeepsAnyValidText_IncludingEmptyUnicodeAndWhitespace()
    {
        string[] texts = ["", " ", "  a  b ", "\u03B1\u00B2", "\u2211", "a\tb", "\U0001D44E"];

        foreach (string text in texts)
        {
            MathSpec spec = text;
            MathRun run = Assert.IsInstanceOfType<MathRun>(spec.Node);

            Assert.AreEqual(text, run.Text);
            Assert.IsFalse(spec.IsEmpty, "An empty string is a run without text, not the empty content.");
            Assert.AreEqual(text, MathSpec.FromText(text).Node is MathRun fromText ? fromText.Text : null);
        }
    }

    [TestMethod]
    public void AString_MakesAFreshRunForEachConversion_AndTheSameStringIsNotTheSameSpec()
    {
        MathSpec first = "a";
        MathSpec second = "a";

        Assert.AreNotSame(first.Node, second.Node);
        Assert.AreNotEqual(first, second);
        Assert.IsTrue(first != second);
        Assert.IsFalse(first == second);
    }

    [TestMethod]
    public void AString_WithTextTheRunRefuses_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromText(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(string)null!);
        Assert.ThrowsExactly<ArgumentException>(() => MathSpec.FromText("a\u2028b"));
        Assert.ThrowsExactly<ArgumentException>(() => MathSpec.FromText("a\u2029b"));
        Assert.ThrowsExactly<ArgumentException>(() => MathSpec.FromText("a\u0001b"));
        Assert.ThrowsExactly<ArgumentException>(() => MathSpec.FromText("a\uD800b"));
        Assert.ThrowsExactly<ArgumentException>(() => _ = (MathSpec)"a\u2028b");
    }

    // ---- Nodes ----

    [TestMethod]
    public void ANode_IsHeldAsItIs_AndStaysDetached()
    {
        var run = new MathRun("a");
        MathFraction fraction = MathBuilder.Fraction("a", "b");

        MathSpec fromRun = run;
        MathSpec fromFraction = fraction;

        Assert.AreSame(run, fromRun.Node);
        Assert.AreSame(fraction, fromFraction.Node);
        Assert.IsNull(fromRun.Zone);
        Assert.IsNull(run.Parent);
        Assert.IsNull(fraction.Parent);
        Assert.IsFalse(fromRun.IsEmpty);
    }

    [TestMethod]
    public void ANodeThatHasAnOwner_CanBeConverted_ButNoFactoryTakesIt()
    {
        var owned = new MathRun("a");
        MathZone owner = MathBuilder.Zone(owned);

        MathSpec spec = owned;

        Assert.AreSame(owned, spec.Node);
        Assert.AreSame(owner, owned.Parent);
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Sqrt(spec));
        Assert.AreSame(owner, owned.Parent);
        Assert.AreEqual(1, owner.Nodes.Count);
    }

    [TestMethod]
    public void ANullNode_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromNode(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(MathNode)null!);
    }

    // ---- Zones ----

    [TestMethod]
    public void AZone_IsHeldAsItIs_AndKeepsItsNodesUntilAFactoryUsesIt()
    {
        var a = new MathRun("a");
        var b = new MathRun("b");
        MathZone zone = MathBuilder.Zone(a, b);

        MathSpec spec = zone;

        Assert.AreSame(zone, spec.Zone);
        Assert.IsNull(spec.Node);
        Assert.IsFalse(spec.IsEmpty);
        Assert.AreEqual(2, zone.Nodes.Count);
        Assert.AreSame(zone, a.Parent);

        MathRadical radical = MathBuilder.Sqrt(spec);

        CollectionAssert.AreEqual(new MathNode[] { a, b }, radical.Base.Nodes.ToArray());
        Assert.AreSame(radical.Base, a.Parent);
        Assert.AreSame(radical.Base, b.Parent);
        Assert.AreEqual(0, zone.Nodes.Count);
    }

    [TestMethod]
    public void AnEmptyZone_IsNotTheEmptyContent_ButGivesTheSameArgument()
    {
        MathSpec fromZone = MathBuilder.Zone();
        MathSpec empty = default;

        Assert.IsFalse(fromZone.IsEmpty);
        Assert.IsTrue(empty.IsEmpty);
        Assert.AreNotEqual(fromZone, empty);
        Assert.AreEqual(
            MathOmmlSketch.Write(MathBuilder.Sup("a", empty)),
            MathOmmlSketch.Write(MathBuilder.Sup("a", MathBuilder.Zone())));
        Assert.AreEqual("<m:sSup><m:e><m:r><m:t>a</m:t></m:r></m:e><m:sup/></m:sSup>", MathOmmlSketch.Write(MathBuilder.Sup("a", empty)));
    }

    [TestMethod]
    public void ANullZone_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => MathSpec.FromZone(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = (MathSpec)(MathZone)null!);
    }

    // ---- Default and equality ----

    [TestMethod]
    public void TheDefaultSpec_IsEmpty_AndHoldsNothing()
    {
        MathSpec empty = default;

        Assert.IsTrue(empty.IsEmpty);
        Assert.IsNull(empty.Node);
        Assert.IsNull(empty.Zone);
        Assert.AreEqual(0, empty.GetHashCode());
        Assert.AreEqual(empty, new MathSpec());
        Assert.IsTrue(empty == default);
        Assert.IsFalse(empty != default);
    }

    [TestMethod]
    public void Specs_AreEqualWhenTheyHoldTheSameObject()
    {
        var run = new MathRun("a");
        MathZone zone = MathBuilder.Zone();

        Assert.AreEqual((MathSpec)run, MathSpec.FromNode(run));
        Assert.AreEqual(((MathSpec)run).GetHashCode(), MathSpec.FromNode(run).GetHashCode());
        Assert.IsTrue(((MathSpec)run).Equals((object)MathSpec.FromNode(run)));
        Assert.AreEqual((MathSpec)zone, MathSpec.FromZone(zone));
        Assert.AreEqual(((MathSpec)zone).GetHashCode(), MathSpec.FromZone(zone).GetHashCode());
        Assert.AreNotEqual((MathSpec)run, (MathSpec)new MathRun("a"), "Equal text in two nodes is not the same content.");
        Assert.AreNotEqual((MathSpec)run, (MathSpec)zone);
        Assert.AreNotEqual((MathSpec)run, default);
        Assert.IsFalse(((MathSpec)run).Equals("a"));
        Assert.IsFalse(((MathSpec)run).Equals((object?)null));
    }

    // ---- Every factory accepts every form ----

    /// <summary>
    /// The factories under test: each builds a structure from a function that makes the spec for a given letter, so that the same
    /// call can be made with strings, nodes and zones.
    /// </summary>
    private static (string Name, Func<Func<string, MathSpec>, MathNode> Build)[] Factories()
    {
        return
        [
        ("Fraction", make => MathBuilder.Fraction(make("a"), make("b"))),
        ("Fraction skewed", make => MathBuilder.Fraction(make("a"), make("b"), MathFractionKind.Skewed)),
        ("Sqrt", make => MathBuilder.Sqrt(make("a"))),
        ("Root", make => MathBuilder.Root(make("n"), make("a"))),
        ("Sub", make => MathBuilder.Sub(make("a"), make("i"))),
        ("Sup", make => MathBuilder.Sup(make("a"), make("2"))),
        ("SubSup", make => MathBuilder.SubSup(make("a"), make("i"), make("2"))),
        ("PreSubSup", make => MathBuilder.PreSubSup(make("a"), make("i"), make("2"))),
        ("Nary", make => MathBuilder.Nary("\u2211", make("i"), make("n"), make("a"))),
        ("Nary limits", make => MathBuilder.Nary("\u2211", make("i"), make("n"), make("a"), MathLimitLocation.SubSuperscript)),
        ("Integral", make => MathBuilder.Integral(make("0"), make("1"), make("f"))),
        ("Delimited", make => MathBuilder.Delimited("(", ")", make("a"), make("b"), make("c"))),
        ("Function name", make => MathBuilder.Function(make("sin"), make("x"))),
        ("Accent", make => MathBuilder.Accent(make("a"), "\u0302")),
        ("Overbar", make => MathBuilder.Overbar(make("a"))),
        ("Underbar", make => MathBuilder.Underbar(make("a"))),
        ("GroupBelow", make => MathBuilder.GroupBelow(make("a"))),
        ("GroupAbove", make => MathBuilder.GroupAbove(make("a"))),
        ("Below", make => MathBuilder.Below(make("a"), make("b"))),
        ("Above", make => MathBuilder.Above(make("a"), make("b"))),
        ("Matrix", make => MathBuilder.Matrix(2, 2, (row, column) => make("m" + row + column))),
        ("Equations", make => MathBuilder.Equations(make("a"), make("b"))),
        ("Box", make => MathBuilder.Box(make("a"))),
        ("Boxed", make => MathBuilder.Boxed(make("a"))),
        ("Phantom", make => MathBuilder.Phantom(make("a"))),
        ];
    }

    [TestMethod]
    public void EveryFactory_BuildsTheSameEquation_FromStringsNodesAndSingleNodeZones()
    {
        foreach ((string name, Func<Func<string, MathSpec>, MathNode> build) in Factories())
        {
            string fromStrings = MathOmmlSketch.Write(build(letter => letter));
            string fromNodes = MathOmmlSketch.Write(build(letter => new MathRun(letter)));
            string fromZones = MathOmmlSketch.Write(build(letter => MathBuilder.Zone(new MathRun(letter))));
            string fromFactories = MathOmmlSketch.Write(build(letter => MathSpec.FromText(letter)));

            Assert.AreEqual(fromStrings, fromNodes, name);
            Assert.AreEqual(fromStrings, fromZones, name);
            Assert.AreEqual(fromStrings, fromFactories, name);
            Assert.Contains("<m:t>", fromStrings, name);
        }
    }

    [TestMethod]
    public void EveryFactory_TakesTheNodesOfASpec_AndLeavesNoneOfThemDetached()
    {
        foreach ((string name, Func<Func<string, MathSpec>, MathNode> build) in Factories())
        {
            var made = new List<MathRun>();

            MathNode result = build(letter =>
            {
                var run = new MathRun(letter);
                made.Add(run);
                return run;
            });

            Assert.IsNotEmpty(made, name);
            Assert.IsNull(result.Parent, name);
            foreach (MathRun run in made)
            {
                Assert.IsNotNull(run.Parent, name + " " + run.Text);
                Assert.AreNotSame(result, run.Parent, name);
            }
        }
    }

    [TestMethod]
    public void EveryFactory_AcceptsTheEmptyContent_AsAnArgumentWithoutNodes()
    {
        foreach ((string name, Func<Func<string, MathSpec>, MathNode> build) in Factories())
        {
            string empty = MathOmmlSketch.Write(build(_ => default));

            Assert.DoesNotContain("<m:t>", empty, name);
        }
    }

    [TestMethod]
    public void Nary_AcceptsTheNullableForm()
    {
        MathNary hidden = MathBuilder.Nary("\u2211", null, "n", "a");
        MathNary shown = MathBuilder.Nary("\u2211", MathSpec.FromText("i"), (MathSpec?)null, "a");
        MathNary integral = MathBuilder.Integral(null, new MathRun("1"), MathBuilder.Zone(new MathRun("f")));

        Assert.AreEqual(true, hidden.HideSubscript);
        Assert.IsNull(hidden.HideSuperscript);
        Assert.AreEqual(true, shown.HideSuperscript);
        Assert.IsNull(shown.HideSubscript);
        Assert.AreEqual(true, integral.HideSubscript);
        Assert.AreEqual("f", Assert.IsInstanceOfType<MathRun>(integral.Base.Nodes.Single()).Text);
    }

    [TestMethod]
    public void AZoneOfSeveralNodes_GivesTheArgumentAllOfThemInOrder()
    {
        MathFraction fraction = MathBuilder.Fraction(
            MathBuilder.Zone(new MathRun("a"), MathBuilder.Sup("b", "2"), new MathRun("c")),
            "d");

        Assert.AreEqual(
            "<m:f><m:num><m:r><m:t>a</m:t></m:r>"
            + "<m:sSup><m:e><m:r><m:t>b</m:t></m:r></m:e><m:sup><m:r><m:t>2</m:t></m:r></m:sup></m:sSup>"
            + "<m:r><m:t>c</m:t></m:r></m:num><m:den><m:r><m:t>d</m:t></m:r></m:den></m:f>",
            MathOmmlSketch.Write(fraction));
    }

    [TestMethod]
    public void AResultOfAFactory_IsASpecForTheNextFactory()
    {
        MathSuperscript square = MathBuilder.Sup("x", "2");

        MathRadical root = MathBuilder.Sqrt(MathBuilder.Fraction(square, "y"));

        MathFraction fraction = Assert.IsInstanceOfType<MathFraction>(root.Base.Nodes.Single());
        Assert.AreSame(square, fraction.Numerator.Nodes.Single());
        Assert.AreSame(fraction.Numerator, square.Parent);
    }

    // ---- Use of one spec twice ----

    [TestMethod]
    public void ASpec_UsedByASecondFactory_IsRefusedBecauseTheFirstOneTookIt()
    {
        MathSpec spec = new MathRun("a");
        MathRadical first = MathBuilder.Sqrt(spec);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Sqrt(spec));

        Assert.Contains("MathRun", error.Message);
        Assert.AreSame(first.Base, spec.Node!.Parent);
    }

    [TestMethod]
    public void AStringSpec_UsedTwice_FailsOnTheSecondUseOnly_WhileTheStringItselfCanBeUsedAgain()
    {
        MathSpec spec = "a";

        MathBuilder.Sqrt(spec);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Sqrt(spec));
        MathRadical again = MathBuilder.Sqrt("a");
        Assert.AreEqual("a", Assert.IsInstanceOfType<MathRun>(again.Base.Nodes.Single()).Text);
    }

    [TestMethod]
    public void ASpecInTwoArgumentsOfOneCall_IsRefused_AndNothingIsTaken()
    {
        MathSpec spec = new MathRun("a");
        MathSpec other = new MathRun("b");

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.SubSup(other, spec, spec));

        Assert.IsNull(spec.Node!.Parent);
        Assert.IsNull(other.Node!.Parent);
    }

    [TestMethod]
    public void AZoneSpec_UsedAfterAFactoryTookItsNodes_GivesAnEmptyArgument()
    {
        MathZone zone = MathBuilder.Zone(new MathRun("a"));
        MathSpec spec = zone;
        MathBuilder.Sqrt(spec);

        MathRadical second = MathBuilder.Sqrt(spec);

        Assert.AreEqual(0, second.Base.Nodes.Count);
        Assert.AreEqual(0, zone.Nodes.Count);
    }
}
