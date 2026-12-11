// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of <see cref="MathFluent"/>: each extension wraps its receiver, a node or a zone, in the structure its name says, in the
/// order the formula reads; declares only what its arguments say; refuses a receiver or an argument that has an owner without
/// moving anything; and respects the nesting limit (T19.05.03, FR-MTH-092, FR-MTH-095, FR-MTH-008, chapter 19 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-008")]
[Requirement("FR-MTH-092")]
[Requirement("FR-MTH-095")]
public sealed class MathFluentTests
{
    private const string A = "<m:r><m:t>a</m:t></m:r>";
    private const string B = "<m:r><m:t>b</m:t></m:r>";
    private const string C = "<m:r><m:t>c</m:t></m:r>";
    private const string X = "<m:r><m:t>x</m:t></m:r>";
    private const string Two = "<m:r><m:t>2</m:t></m:r>";

    // ---- Joining ----

    [TestMethod]
    public void Then_OnANode_MakesANewZoneInReadingOrder()
    {
        MathRun a = MathBuilder.Text("a");
        MathZone zone = a.Then("+").Then(MathBuilder.Sqrt("b")).Then(default);

        Assert.IsNull(zone.Parent);
        Assert.AreEqual(3, zone.Nodes.Count);
        Assert.AreSame(a, zone.Nodes[0]);
        Assert.AreEqual(
            "<m:oMath>" + A + "<m:r><m:t>+</m:t></m:r><m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e>" + B + "</m:e></m:rad></m:oMath>",
            MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void Then_OnAZone_AppendsInPlace_AndReturnsTheSameZone()
    {
        MathZone zone = MathBuilder.Zone(MathBuilder.Text("a"));
        MathZone tail = MathBuilder.Zone(MathBuilder.Text("b"), MathBuilder.Text("c"));

        MathZone result = zone.Then(tail).Then("d");

        Assert.AreSame(zone, result);
        Assert.AreEqual(0, tail.Nodes.Count);
        Assert.AreEqual("<m:oMath>" + A + B + C + "<m:r><m:t>d</m:t></m:r></m:oMath>", MathOmmlSketch.Write(zone));
        Assert.IsTrue(zone.Nodes.All(node => ReferenceEquals(node.Parent, zone)));
    }

    [TestMethod]
    public void Then_RefusesAnOwnedNode_AnOwnedZoneAndTheReceiverItself_WithoutMovingAnything()
    {
        var free = new MathRun("free");
        var owned = new MathRun("owned");
        var owner = new MathZone();
        owner.Add(owned);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => free.Then(owned));
        Assert.Contains("MathRun", error.Message);
        Assert.IsNull(free.Parent);
        Assert.AreSame(owner, owned.Parent);

        Assert.ThrowsExactly<InvalidOperationException>(() => owned.Then(free));
        Assert.IsNull(free.Parent);
        Assert.AreSame(owner, owned.Parent);

        MathZone receiver = MathBuilder.Zone(new MathRun("r"));
        var holder = new MathParagraph();
        MathZone attached = MathBuilder.Zone(new MathRun("t"));
        holder.AddZone(attached);
        Assert.ThrowsExactly<InvalidOperationException>(() => receiver.Then(attached));
        Assert.AreEqual(1, receiver.Nodes.Count);
        Assert.AreEqual(1, attached.Nodes.Count);

        Assert.ThrowsExactly<InvalidOperationException>(() => receiver.Then(receiver));
        Assert.AreEqual(1, receiver.Nodes.Count);

        Assert.ThrowsExactly<InvalidOperationException>(() => free.Then(free));
        Assert.IsNull(free.Parent);
    }

    [TestMethod]
    public void Then_OnAZoneThatBelongsToADocument_AddsTheNodesToIt()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();

        AssertOneChange(presentation, body, () => zone.Then(MathBuilder.Text("a")));

        Assert.AreEqual(1, zone.Nodes.Count);
    }

    // ---- Fractions ----

    [TestMethod]
    public void Over_MakesAFractionWithTheReceiverAsNumerator()
    {
        MathFraction fraction = MathBuilder.Text("a").Over("b");

        Assert.IsNull(fraction.Kind);
        Assert.AreEqual("<m:f><m:num>" + A + "</m:num><m:den>" + B + "</m:den></m:f>", MathOmmlSketch.Write(fraction));
    }

    [TestMethod]
    public void Over_DeclaresAKindOtherThanBar_AndRefusesAnInvalidKind()
    {
        Assert.AreEqual(
            "<m:f><m:fPr><m:type m:val=\"lin\"/></m:fPr><m:num>" + A + "</m:num><m:den>" + B + "</m:den></m:f>",
            MathOmmlSketch.Write(MathBuilder.Text("a").Over("b", MathFractionKind.Linear)));
        Assert.AreEqual(MathFractionKind.NoBar, MathBuilder.Text("a").Over("b", MathFractionKind.NoBar).Kind);
        Assert.AreEqual(MathFractionKind.Skewed, MathBuilder.Zone(MathBuilder.Text("a")).Over("b", MathFractionKind.Skewed).Kind);
        Assert.IsNull(MathBuilder.Text("a").Over("b", MathFractionKind.Bar).Kind);

        var a = new MathRun("a");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.Over("b", (MathFractionKind)99));
        Assert.ThrowsExactly<ArgumentException>(() => a.Over("b", MathFractionKind.Unknown));
        Assert.IsNull(a.Parent);
    }

    // ---- Delimiters ----

    [TestMethod]
    public void InParentheses_AndInDelimiters_PutTheReceiverBetweenTheCharacters()
    {
        Assert.AreEqual(
            "<m:d><m:dPr><m:begChr m:val=\"(\"/><m:endChr m:val=\")\"/></m:dPr><m:e>" + A + "</m:e></m:d>",
            MathOmmlSketch.Write(MathBuilder.Text("a").InParentheses()));
        Assert.AreEqual(
            "<m:d><m:dPr><m:begChr m:val=\"[\"/><m:endChr m:val=\"]\"/></m:dPr><m:e>" + A + "</m:e></m:d>",
            MathOmmlSketch.Write(MathBuilder.Text("a").InDelimiters("[", "]")));
        Assert.AreEqual(
            "<m:d><m:dPr><m:begChr m:val=\"‖\"/><m:endChr m:val=\"\"/></m:dPr><m:e>" + A + "</m:e></m:d>",
            MathOmmlSketch.Write(MathBuilder.Text("a").InDelimiters("‖", string.Empty)));
        Assert.AreEqual(1, MathBuilder.Text("a").InParentheses().Arguments.Count);
    }

    [TestMethod]
    public void InDelimiters_RefusesBadCharacters_WithoutTakingTheReceiver()
    {
        var a = new MathRun("a");

        Assert.ThrowsExactly<ArgumentNullException>(() => a.InDelimiters(null!, ")"));
        Assert.ThrowsExactly<ArgumentNullException>(() => a.InDelimiters("(", null!));
        Assert.ThrowsExactly<ArgumentException>(() => a.InDelimiters("ab", ")"));
        Assert.IsNull(a.Parent);
    }

    // ---- Functions ----

    [TestMethod]
    public void AsArgumentOf_ApplyTheNamedFunction_WithTheNameAsOneUnstyledRun()
    {
        MathFunction sin = MathBuilder.Text("x").AsArgumentOf(MathFunctionName.Sin);

        Assert.AreEqual(
            "<m:func><m:fName><m:r><m:t>sin</m:t></m:r></m:fName><m:e>" + X + "</m:e></m:func>",
            MathOmmlSketch.Write(sin));
        Assert.IsNull(((MathRun)sin.Name.Nodes.Single()).Properties.Style);
        Assert.AreEqual(
            "<m:func><m:fName><m:r><m:t>f</m:t></m:r></m:fName><m:e>" + X + "</m:e></m:func>",
            MathOmmlSketch.Write(MathBuilder.Text("x").AsArgumentOf("f")));
        Assert.AreEqual(
            "<m:func><m:fName>" + A + "</m:fName><m:e>" + X + "</m:e></m:func>",
            MathOmmlSketch.Write(MathBuilder.Zone(MathBuilder.Text("x")).AsArgumentOf(MathBuilder.Text("a"))));
        Assert.AreEqual(
            "<m:func><m:fName><m:r><m:t>Pr</m:t></m:r></m:fName><m:e>" + X + "</m:e></m:func>",
            MathOmmlSketch.Write(MathBuilder.Zone(MathBuilder.Text("x")).AsArgumentOf(MathFunctionName.Pr)));
    }

    [TestMethod]
    public void AsArgumentOf_WithALimit_PutsTheBaseOfLogInASubscript_AndTheOthersBelowTheName()
    {
        Assert.AreEqual(
            "<m:func><m:fName><m:sSub><m:e><m:r><m:t>log</m:t></m:r></m:e><m:sub>" + Two + "</m:sub></m:sSub></m:fName><m:e>" + X + "</m:e></m:func>",
            MathOmmlSketch.Write(MathBuilder.Text("x").AsArgumentOf(MathFunctionName.Log, "2")));

        (MathFunctionName Name, string Text)[] below =
        [
            (MathFunctionName.Lim, "lim"),
            (MathFunctionName.Min, "min"),
            (MathFunctionName.Max, "max"),
            (MathFunctionName.Sup, "sup"),
            (MathFunctionName.Inf, "inf"),
        ];
        foreach ((MathFunctionName name, string text) in below)
        {
            string expected = "<m:func><m:fName><m:limLow><m:e><m:r><m:t>" + text + "</m:t></m:r></m:e><m:lim>" + A + "</m:lim></m:limLow></m:fName><m:e>"
                + X + "</m:e></m:func>";
            Assert.AreEqual(expected, MathOmmlSketch.Write(MathBuilder.Text("x").AsArgumentOf(name, "a")), text);
            Assert.AreEqual(expected, MathOmmlSketch.Write(MathBuilder.Zone(MathBuilder.Text("x")).AsArgumentOf(name, "a")), text);
        }
    }

    [TestMethod]
    public void AsArgumentOf_WithALimit_RefusesANameWithoutLimit_AndMovesNothing()
    {
        var x = new MathRun("x");
        var limit = new MathRun("n");

        Assert.ThrowsExactly<ArgumentException>(() => x.AsArgumentOf(MathFunctionName.Sin, limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => x.AsArgumentOf((MathFunctionName)999, limit));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => x.AsArgumentOf((MathFunctionName)999));
        Assert.IsNull(x.Parent);
        Assert.IsNull(limit.Parent);

        var owned = new MathRun("owned");
        var owner = new MathZone();
        owner.Add(owned);
        Assert.ThrowsExactly<InvalidOperationException>(() => owned.AsArgumentOf(MathFunctionName.Lim, limit));
        Assert.ThrowsExactly<InvalidOperationException>(() => x.AsArgumentOf(MathFunctionName.Lim, owned));
        Assert.ThrowsExactly<InvalidOperationException>(() => x.AsArgumentOf(MathFunctionName.Log, x));
        Assert.AreSame(owner, owned.Parent);
        Assert.IsNull(x.Parent);
        Assert.IsNull(limit.Parent);
    }

    // ---- Scripts ----

    [TestMethod]
    public void Scripts_PutTheReceiverAsTheBase()
    {
        MathRun x = MathBuilder.Text("x");
        Assert.AreEqual("<m:sSub><m:e>" + X + "</m:e><m:sub>" + A + "</m:sub></m:sSub>", MathOmmlSketch.Write(x.Sub("a")));
        Assert.AreEqual("<m:sSup><m:e>" + A + "</m:e><m:sup>" + Two + "</m:sup></m:sSup>", MathOmmlSketch.Write(MathBuilder.Text("a").Sup("2")));
        MathSubSuperscript subSup = MathBuilder.Text("b").SubSup("a", "2");
        Assert.AreEqual(
            "<m:sSubSup><m:e>" + B + "</m:e><m:sub>" + A + "</m:sub><m:sup>" + Two + "</m:sup></m:sSubSup>",
            MathOmmlSketch.Write(subSup));
        Assert.IsNull(subSup.AlignScripts);
        Assert.AreEqual(
            "<m:sPre><m:sub>" + A + "</m:sub><m:sup>" + Two + "</m:sup><m:e>" + B + "</m:e></m:sPre>",
            MathOmmlSketch.Write(MathBuilder.Text("b").PreSubSup("a", "2")));
    }

    [TestMethod]
    public void Scripts_OnAZone_TakeAllItsNodesAsTheBase()
    {
        MathZone zone = MathBuilder.Zone(MathBuilder.Text("a"), MathBuilder.Text("b"));

        MathSuperscript sup = zone.Sup("2");

        Assert.AreEqual(0, zone.Nodes.Count);
        Assert.AreEqual("<m:sSup><m:e>" + A + B + "</m:e><m:sup>" + Two + "</m:sup></m:sSup>", MathOmmlSketch.Write(sup));
    }

    // ---- Radicals ----

    [TestMethod]
    public void Sqrt_HidesTheDegree_AndRootShowsIt()
    {
        MathRadical sqrt = MathBuilder.Text("x").Sqrt();
        MathRadical root = MathBuilder.Text("x").Root("3");

        Assert.IsTrue(sqrt.HideDegree);
        Assert.AreEqual(
            "<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e>" + X + "</m:e></m:rad>",
            MathOmmlSketch.Write(sqrt));
        Assert.IsNull(root.HideDegree);
        Assert.AreEqual(
            "<m:rad><m:deg><m:r><m:t>3</m:t></m:r></m:deg><m:e>" + X + "</m:e></m:rad>",
            MathOmmlSketch.Write(root));
    }

    // ---- Limits ----

    [TestMethod]
    public void WithLimitBelow_AndAbove_PutTheLimitOnTheReceiver()
    {
        Assert.AreEqual(
            "<m:limLow><m:e>" + A + "</m:e><m:lim>" + B + "</m:lim></m:limLow>",
            MathOmmlSketch.Write(MathBuilder.Text("a").WithLimitBelow("b")));
        Assert.AreEqual(
            "<m:limUpp><m:e>" + A + "</m:e><m:lim>" + B + "</m:lim></m:limUpp>",
            MathOmmlSketch.Write(MathBuilder.Text("a").WithLimitAbove("b")));
    }

    // ---- N-ary operators and integrals ----

    [TestMethod]
    public void Nary_MakesTheReceiverTheBody_WithTheOperatorOfTheCatalogue()
    {
        MathNary sum = MathBuilder.Text("a").Nary(MathNaryOperator.Sum, "i=1", "n");

        Assert.AreEqual(
            "<m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr><m:sub><m:r><m:t>i=1</m:t></m:r></m:sub><m:sup><m:r><m:t>n</m:t></m:r></m:sup><m:e>"
            + A + "</m:e></m:nary>",
            MathOmmlSketch.Write(sum));
        Assert.IsNull(sum.LimitLocation);
        Assert.IsNull(sum.HideSubscript);
        Assert.IsNull(sum.HideSuperscript);
        Assert.AreEqual("∏", MathBuilder.Text("a").Nary(MathNaryOperator.Product, "i", "n").Operator);
        Assert.AreEqual("⋃", MathBuilder.Zone(MathBuilder.Text("a")).Nary(MathNaryOperator.Union, "i", "n").Operator);
    }

    [TestMethod]
    public void Nary_WithACharacter_DeclaresItAsGiven_AndHidesLimitsThatAreNull()
    {
        MathNary custom = MathBuilder.Text("a").Nary("⨁", null, "n", MathLimitLocation.SubSuperscript);

        Assert.AreEqual("⨁", custom.Operator);
        Assert.IsTrue(custom.HideSubscript);
        Assert.IsNull(custom.HideSuperscript);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, custom.LimitLocation);
        Assert.AreEqual(
            MathLimitLocation.UnderOver,
            MathBuilder.Zone(MathBuilder.Text("a")).Nary("∑", "i", "n", MathLimitLocation.UnderOver).LimitLocation);
        Assert.AreEqual(
            MathLimitLocation.SubSuperscript,
            MathBuilder.Text("a").Nary(MathNaryOperator.Sum, "i", "n", MathLimitLocation.SubSuperscript).LimitLocation);

        var a = new MathRun("a");
        Assert.ThrowsExactly<ArgumentException>(() => a.Nary("ab", "i", "n"));
        Assert.ThrowsExactly<ArgumentNullException>(() => a.Nary((string)null!, "i", "n"));
        Assert.ThrowsExactly<ArgumentException>(() => a.Nary(MathNaryOperator.Sum, "i", "n", MathLimitLocation.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => a.Nary(MathNaryOperator.Sum, "i", "n", (MathLimitLocation)99));
        Assert.IsNull(a.Parent);
    }

    [TestMethod]
    public void Integral_MakesTheReceiverTheIntegrand_WithTheLimitLocationOnlyWhenGiven()
    {
        MathNary integral = MathBuilder.Text("x").Integral("0", "1");

        Assert.AreEqual(
            "<m:nary><m:naryPr><m:chr m:val=\"∫\"/></m:naryPr><m:sub><m:r><m:t>0</m:t></m:r></m:sub><m:sup><m:r><m:t>1</m:t></m:r></m:sup><m:e>"
            + X + "</m:e></m:nary>",
            MathOmmlSketch.Write(integral));
        Assert.IsNull(integral.LimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, MathBuilder.Text("x").Integral("0", "1", MathLimitLocation.UnderOver).LimitLocation);
        Assert.IsTrue(MathBuilder.Text("x").Integral(null, null).HideSubscript);
        Assert.IsTrue(MathBuilder.Zone(MathBuilder.Text("x")).Integral(null, "1").HideSubscript);
    }

    [TestMethod]
    public void Integral_OfAKind_MapsTheKindToItsCharacter()
    {
        (MathIntegralKind Kind, string Character)[] kinds =
        [
            (MathIntegralKind.Single, "∫"),
            (MathIntegralKind.Double, "∬"),
            (MathIntegralKind.Triple, "∭"),
            (MathIntegralKind.Contour, "∮"),
            (MathIntegralKind.Surface, "∯"),
            (MathIntegralKind.Volume, "∰"),
        ];
        foreach ((MathIntegralKind kind, string character) in kinds)
        {
            Assert.AreEqual(character, MathBuilder.Text("x").Integral(kind, "0", "1").Operator, kind.ToString());
            Assert.AreEqual(character, MathBuilder.Zone(MathBuilder.Text("x")).Integral(kind, "0", "1", MathLimitLocation.UnderOver).Operator, kind.ToString());
        }

        var x = new MathRun("x");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => x.Integral((MathIntegralKind)99, "0", "1"));
        Assert.IsNull(x.Parent);
    }

    // ---- Accents, bars and grouping characters ----

    [TestMethod]
    public void Accent_AndBars_PutTheReceiverAsTheBase()
    {
        MathAccent hat = MathBuilder.Text("a").Accent("̂");
        Assert.AreEqual("̂", hat.Character);
        Assert.AreEqual(1, hat.Base.Nodes.Count);
        Assert.AreEqual("<m:acc><m:accPr><m:chr m:val=\"̂\"/></m:accPr><m:e>" + A + "</m:e></m:acc>", MathOmmlSketch.Write(hat));

        MathBar over = MathBuilder.Text("a").Overbar();
        MathBar under = MathBuilder.Text("a").Underbar();
        Assert.AreEqual(MathVerticalPosition.Top, over.Position);
        Assert.IsNull(under.Position);
        Assert.AreEqual("<m:bar><m:barPr><m:pos m:val=\"top\"/></m:barPr><m:e>" + A + "</m:e></m:bar>", MathOmmlSketch.Write(over));
        Assert.AreEqual("<m:bar><m:e>" + A + "</m:e></m:bar>", MathOmmlSketch.Write(under));
    }

    [TestMethod]
    public void GroupBelow_AndAbove_DeclareOnlyWhatDiffersFromTheDefaults()
    {
        MathGroupCharacter below = MathBuilder.Text("a").GroupBelow();
        Assert.IsNull(below.Character);
        Assert.IsNull(below.Position);
        Assert.AreEqual("<m:groupChr><m:e>" + A + "</m:e></m:groupChr>", MathOmmlSketch.Write(below));

        MathGroupCharacter above = MathBuilder.Text("a").GroupAbove();
        Assert.AreEqual("⏞", above.Character);
        Assert.AreEqual(MathVerticalPosition.Top, above.Position);

        Assert.AreEqual("←", MathBuilder.Text("a").GroupBelow("←").Character);
        Assert.AreEqual("→", MathBuilder.Zone(MathBuilder.Text("a")).GroupAbove("→").Character);
        Assert.IsNull(MathBuilder.Zone(MathBuilder.Text("a")).GroupBelow().Character);

        var a = new MathRun("a");
        Assert.ThrowsExactly<ArgumentNullException>(() => a.GroupBelow(null!));
        Assert.ThrowsExactly<ArgumentException>(() => a.GroupAbove("ab"));
        Assert.IsNull(a.Parent);
    }

    // ---- Boxes and arrays ----

    [TestMethod]
    public void Boxed_AndBox_EncloseTheReceiverWithoutDeclaringAnything()
    {
        MathBorderBox boxed = MathBuilder.Text("a").Boxed();
        MathBox box = MathBuilder.Text("a").Box();

        Assert.AreEqual("<m:borderBox><m:e>" + A + "</m:e></m:borderBox>", MathOmmlSketch.Write(boxed));
        Assert.AreEqual("<m:box><m:e>" + A + "</m:e></m:box>", MathOmmlSketch.Write(box));
    }

    [TestMethod]
    public void ToEquationArray_MakesTheReceiverTheFirstRow_AndAddsTheOtherRowsInOrder()
    {
        Assert.AreEqual("<m:eqArr><m:e>" + A + "</m:e></m:eqArr>", MathOmmlSketch.Write(MathBuilder.Text("a").ToEquationArray()));
        MathEquationArray array = MathBuilder.Text("a").ToEquationArray("b", MathBuilder.Zone(MathBuilder.Text("c"), MathBuilder.Text("x")));

        Assert.AreEqual(3, array.Rows.Count);
        Assert.AreEqual("<m:eqArr><m:e>" + A + "</m:e><m:e>" + B + "</m:e><m:e>" + C + X + "</m:e></m:eqArr>", MathOmmlSketch.Write(array));
        Assert.AreEqual(
            "<m:eqArr><m:e>" + A + B + "</m:e><m:e>" + C + "</m:e></m:eqArr>",
            MathOmmlSketch.Write(MathBuilder.Zone(MathBuilder.Text("a"), MathBuilder.Text("b")).ToEquationArray("c")));
        Assert.ThrowsExactly<ArgumentNullException>(() => new MathRun("a").ToEquationArray((MathSpec[])null!));
    }

    // ---- Composition ----

    [TestMethod]
    public void Chains_BuildTheQuadraticFormulaAsItReads()
    {
        // x = (-b +- sqrt(b^2 - 4ac)) / 2a
        MathZone zone = MathBuilder.Text("x")
            .Then("=")
            .Then(
                MathBuilder.Text("−b±")
                    .Then(MathBuilder.Text("b").Sup("2").Then("−4ac").Sqrt())
                    .Over("2a"));

        const string Expected =
            "<m:oMath><m:r><m:t>x</m:t></m:r><m:r><m:t>=</m:t></m:r>"
            + "<m:f><m:num><m:r><m:t>−b±</m:t></m:r>"
            + "<m:rad><m:radPr><m:degHide m:val=\"1\"/></m:radPr><m:deg/><m:e>"
            + "<m:sSup><m:e><m:r><m:t>b</m:t></m:r></m:e><m:sup>" + Two + "</m:sup></m:sSup><m:r><m:t>−4ac</m:t></m:r></m:e></m:rad></m:num>"
            + "<m:den><m:r><m:t>2a</m:t></m:r></m:den></m:f></m:oMath>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(zone));
    }

    [TestMethod]
    public void Chains_BuildASumOfFractionsAsItReads()
    {
        // sum from i=1 to n of (1/i)^2
        MathNary sum = MathBuilder.Text("1").Over("i").InParentheses().Sup("2").Nary(MathNaryOperator.Sum, "i=1", "n");

        const string Expected =
            "<m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr><m:sub><m:r><m:t>i=1</m:t></m:r></m:sub><m:sup><m:r><m:t>n</m:t></m:r></m:sup><m:e>"
            + "<m:sSup><m:e><m:d><m:dPr><m:begChr m:val=\"(\"/><m:endChr m:val=\")\"/></m:dPr><m:e>"
            + "<m:f><m:num><m:r><m:t>1</m:t></m:r></m:num><m:den><m:r><m:t>i</m:t></m:r></m:den></m:f></m:e></m:d></m:e>"
            + "<m:sup>" + Two + "</m:sup></m:sSup></m:e></m:nary>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(sum));
    }

    // ---- A zone as the receiver gives the same result as a node ----

    [TestMethod]
    public void EveryExtension_OnAZoneOfOneNode_EqualsTheExtensionOnThatNode()
    {
        (string Name, Func<MathNode, MathNode> OnNode, Func<MathZone, MathNode> OnZone)[] cases =
        [
            ("Over", n => n.Over("b"), z => z.Over("b")),
            ("InParentheses", n => n.InParentheses(), z => z.InParentheses()),
            ("InDelimiters", n => n.InDelimiters("[", "]"), z => z.InDelimiters("[", "]")),
            ("AsArgumentOf", n => n.AsArgumentOf(MathFunctionName.Cos), z => z.AsArgumentOf(MathFunctionName.Cos)),
            ("AsArgumentOf name", n => n.AsArgumentOf("f"), z => z.AsArgumentOf("f")),
            ("AsArgumentOf limit", n => n.AsArgumentOf(MathFunctionName.Lim, "k"), z => z.AsArgumentOf(MathFunctionName.Lim, "k")),
            ("Sub", n => n.Sub("b"), z => z.Sub("b")),
            ("Sup", n => n.Sup("b"), z => z.Sup("b")),
            ("SubSup", n => n.SubSup("b", "c"), z => z.SubSup("b", "c")),
            ("PreSubSup", n => n.PreSubSup("b", "c"), z => z.PreSubSup("b", "c")),
            ("Sqrt", n => n.Sqrt(), z => z.Sqrt()),
            ("Root", n => n.Root("3"), z => z.Root("3")),
            ("WithLimitBelow", n => n.WithLimitBelow("b"), z => z.WithLimitBelow("b")),
            ("WithLimitAbove", n => n.WithLimitAbove("b"), z => z.WithLimitAbove("b")),
            ("Nary", n => n.Nary(MathNaryOperator.Product, "i", "n"), z => z.Nary(MathNaryOperator.Product, "i", "n")),
            ("Nary char", n => n.Nary("⨁", "i", "n"), z => z.Nary("⨁", "i", "n")),
            ("Integral", n => n.Integral("0", "1"), z => z.Integral("0", "1")),
            ("Integral kind", n => n.Integral(MathIntegralKind.Contour, "0", "1"), z => z.Integral(MathIntegralKind.Contour, "0", "1")),
            ("Accent", n => n.Accent("́"), z => z.Accent("́")),
            ("Overbar", n => n.Overbar(), z => z.Overbar()),
            ("Underbar", n => n.Underbar(), z => z.Underbar()),
            ("GroupBelow", n => n.GroupBelow(), z => z.GroupBelow()),
            ("GroupAbove", n => n.GroupAbove(), z => z.GroupAbove()),
            ("Boxed", n => n.Boxed(), z => z.Boxed()),
            ("Box", n => n.Box(), z => z.Box()),
            ("ToEquationArray", n => n.ToEquationArray("b"), z => z.ToEquationArray("b")),
        ];

        foreach ((string name, Func<MathNode, MathNode> onNode, Func<MathZone, MathNode> onZone) in cases)
        {
            MathNode fromNode = onNode(MathBuilder.Text("a"));
            MathZone zone = MathBuilder.Zone(MathBuilder.Text("a"));
            MathNode fromZone = onZone(zone);

            Assert.AreEqual(MathOmmlSketch.Write(fromNode), MathOmmlSketch.Write(fromZone), name);
            Assert.AreEqual(0, zone.Nodes.Count, name);
            Assert.IsNull(fromZone.Parent, name);
        }
    }

    // ---- Refusals ----

    [TestMethod]
    public void EveryExtension_RefusesAReceiverThatHasAnOwner_AndAReceiverThatIsNull()
    {
        (string Name, Action<MathNode> OnNode, Action<MathZone> OnZone)[] cases = Cases();

        foreach ((string name, Action<MathNode> onNode, Action<MathZone> onZone) in cases)
        {
            var owned = new MathRun("owned");
            var owner = new MathZone();
            owner.Add(owned);
            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => onNode(owned), name);
            Assert.Contains("MathRun", error.Message, name);
            Assert.AreSame(owner, owned.Parent, name);

            // Then grows a zone in place, whoever owns it; every other extension moves the nodes of the zone into a structure.
            if (name != "Then")
            {
                var inner = new MathRun("inner");
                MathZone attached = MathBuilder.Zone(inner);
                var paragraph = new MathParagraph();
                paragraph.AddZone(attached);
                Assert.ThrowsExactly<InvalidOperationException>(() => onZone(attached), name);
                Assert.AreSame(attached, inner.Parent, name);
                Assert.AreSame(paragraph, attached.Parent, name);
            }

            Assert.ThrowsExactly<ArgumentNullException>(() => onNode(null!), name);
            Assert.ThrowsExactly<ArgumentNullException>(() => onZone(null!), name);
        }
    }

    [TestMethod]
    public void EveryExtension_RefusesAnArgumentThatHasAnOwner_AndTheReceiverStaysFree()
    {
        (string Name, Func<MathNode, MathNode, object> Build)[] cases =
        [
            ("Over", (receiver, other) => receiver.Over(other)),
            ("Sub", (receiver, other) => receiver.Sub(other)),
            ("Sup", (receiver, other) => receiver.Sup(other)),
            ("SubSup", (receiver, other) => receiver.SubSup("i", other)),
            ("PreSubSup", (receiver, other) => receiver.PreSubSup(other, "i")),
            ("Root", (receiver, other) => receiver.Root(other)),
            ("WithLimitBelow", (receiver, other) => receiver.WithLimitBelow(other)),
            ("WithLimitAbove", (receiver, other) => receiver.WithLimitAbove(other)),
            ("Nary", (receiver, other) => receiver.Nary(MathNaryOperator.Sum, other, "n")),
            ("Integral", (receiver, other) => receiver.Integral("0", other)),
            ("AsArgumentOf name", (receiver, other) => receiver.AsArgumentOf(other)),
            ("ToEquationArray", (receiver, other) => receiver.ToEquationArray(other)),
            ("Then", (receiver, other) => receiver.Then(other)),
        ];

        foreach ((string name, Func<MathNode, MathNode, object> build) in cases)
        {
            var free = new MathRun("free");
            var owned = new MathRun("owned");
            var owner = new MathZone();
            owner.Add(owned);

            Assert.ThrowsExactly<InvalidOperationException>(() => build(free, owned), name);

            Assert.IsNull(free.Parent, name);
            Assert.AreSame(owner, owned.Parent, name);
        }
    }

    [TestMethod]
    public void TheSameNodeAsReceiverAndArgument_IsRefused()
    {
        (string Name, Func<MathNode, object> Build)[] cases =
        [
            ("Over", n => n.Over(n)),
            ("Sup", n => n.Sup(n)),
            ("Root", n => n.Root(n)),
            ("WithLimitBelow", n => n.WithLimitBelow(n)),
            ("Nary", n => n.Nary(MathNaryOperator.Sum, n, "n")),
            ("AsArgumentOf name", n => n.AsArgumentOf(n)),
            ("AsArgumentOf limit", n => n.AsArgumentOf(MathFunctionName.Lim, n)),
            ("Then", n => n.Then(n)),
        ];

        foreach ((string name, Func<MathNode, object> build) in cases)
        {
            var node = new MathRun("a");

            InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => build(node), name);

            Assert.IsNotNull(error);
            Assert.IsNull(node.Parent, name);
        }
    }

    [TestMethod]
    public void Nesting_StopsAtTheLimit_ForTheFluentExtensionsToo()
    {
        MathNode deepest = new MathRun("x");
        for (int level = 1; level <= 64; level++)
        {
            deepest = deepest.Sup("1");
        }

        var fresh = new MathRun("y");

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => fresh.Over(deepest));
        Assert.Contains("Math.MaxNestingDepth", error.Message);
        Assert.IsNull(deepest.Parent);
        Assert.IsNull(fresh.Parent);

        // The receiver is the deepest tree itself: wrapping it once more is one level too many.
        Assert.ThrowsExactly<InvalidOperationException>(() => deepest.Sqrt());
        Assert.ThrowsExactly<InvalidOperationException>(() => deepest.AsArgumentOf(MathFunctionName.Lim, "x"));
        Assert.IsNull(deepest.Parent);

        // A zone is the root of the tree, so the deepest equation fits into it, also by Then.
        MathZone zone = fresh.Then(deepest);
        Assert.AreEqual(2, zone.Nodes.Count);
    }

    // One call of every extension that takes a receiver, with the other arguments valid and free.
    private static (string Name, Action<MathNode> OnNode, Action<MathZone> OnZone)[] Cases()
    {
        return
        [
            ("Then", n => n.Then("b"), z => z.Then("b")),
            ("Over", n => n.Over("b"), z => z.Over("b")),
            ("InParentheses", n => n.InParentheses(), z => z.InParentheses()),
            ("InDelimiters", n => n.InDelimiters("[", "]"), z => z.InDelimiters("[", "]")),
            ("AsArgumentOf", n => n.AsArgumentOf(MathFunctionName.Sin), z => z.AsArgumentOf(MathFunctionName.Sin)),
            ("AsArgumentOf name", n => n.AsArgumentOf("f"), z => z.AsArgumentOf("f")),
            ("AsArgumentOf limit", n => n.AsArgumentOf(MathFunctionName.Log, "2"), z => z.AsArgumentOf(MathFunctionName.Log, "2")),
            ("Sub", n => n.Sub("b"), z => z.Sub("b")),
            ("Sup", n => n.Sup("b"), z => z.Sup("b")),
            ("SubSup", n => n.SubSup("b", "c"), z => z.SubSup("b", "c")),
            ("PreSubSup", n => n.PreSubSup("b", "c"), z => z.PreSubSup("b", "c")),
            ("Sqrt", n => n.Sqrt(), z => z.Sqrt()),
            ("Root", n => n.Root("3"), z => z.Root("3")),
            ("WithLimitBelow", n => n.WithLimitBelow("b"), z => z.WithLimitBelow("b")),
            ("WithLimitAbove", n => n.WithLimitAbove("b"), z => z.WithLimitAbove("b")),
            ("Nary", n => n.Nary(MathNaryOperator.Sum, "i", "n"), z => z.Nary(MathNaryOperator.Sum, "i", "n")),
            ("Nary char", n => n.Nary("∑", "i", "n"), z => z.Nary("∑", "i", "n")),
            ("Integral", n => n.Integral("0", "1"), z => z.Integral("0", "1")),
            ("Integral kind", n => n.Integral(MathIntegralKind.Double, "0", "1"), z => z.Integral(MathIntegralKind.Double, "0", "1")),
            ("Accent", n => n.Accent("̂"), z => z.Accent("̂")),
            ("Overbar", n => n.Overbar(), z => z.Overbar()),
            ("Underbar", n => n.Underbar(), z => z.Underbar()),
            ("GroupBelow", n => n.GroupBelow(), z => z.GroupBelow()),
            ("GroupAbove", n => n.GroupAbove(), z => z.GroupAbove()),
            ("Boxed", n => n.Boxed(), z => z.Boxed()),
            ("Box", n => n.Box(), z => z.Box()),
            ("ToEquationArray", n => n.ToEquationArray("b"), z => z.ToEquationArray("b")),
        ];
    }
}
