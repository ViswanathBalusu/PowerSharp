// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of <see cref="MathNaryOperator"/>, <see cref="MathIntegralKind"/> and <see cref="MathFunctionName"/> and of the builder
/// overloads that take them: every member maps to the character or the text of FR-MTH-093 and FR-MTH-094, and the overloads declare
/// the same as the ones that take a string (T19.05.04, spec 19 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-093")]
[Requirement("FR-MTH-094")]
public sealed class MathCatalogueTests
{
    // ---- FR-MTH-093: operators and integrals ----

    [TestMethod]
    public void NaryOperators_MapToTheirCharacters()
    {
        (MathNaryOperator Operator, string Character)[] expected =
        [
            (MathNaryOperator.Sum, "∑"),
            (MathNaryOperator.Product, "∏"),
            (MathNaryOperator.Coproduct, "∐"),
            (MathNaryOperator.Intersection, "⋂"),
            (MathNaryOperator.Union, "⋃"),
            (MathNaryOperator.LogicalAnd, "⋀"),
            (MathNaryOperator.LogicalOr, "⋁"),
        ];

        foreach ((MathNaryOperator op, string character) in expected)
        {
            Assert.AreEqual(character, op.ToCharacter(), op.ToString());
        }

        // The catalogue lists exactly these seven operators, each with its own character.
        MathNaryOperator[] members = Enum.GetValues<MathNaryOperator>();
        Assert.HasCount(7, members);
        Assert.HasCount(7, members.Select(static m => m.ToCharacter()).Distinct(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void IntegralKinds_MapToTheirCharacters()
    {
        (MathIntegralKind Kind, string Character)[] expected =
        [
            (MathIntegralKind.Single, "∫"),
            (MathIntegralKind.Double, "∬"),
            (MathIntegralKind.Triple, "∭"),
            (MathIntegralKind.Contour, "∮"),
            (MathIntegralKind.Surface, "∯"),
            (MathIntegralKind.Volume, "∰"),
        ];

        foreach ((MathIntegralKind kind, string character) in expected)
        {
            Assert.AreEqual(character, kind.ToCharacter(), kind.ToString());
        }

        Assert.HasCount(6, Enum.GetValues<MathIntegralKind>());
    }

    [TestMethod]
    public void EveryCharacter_IsOneCodePoint()
    {
        foreach (MathNaryOperator op in Enum.GetValues<MathNaryOperator>())
        {
            Assert.AreEqual(1, op.ToCharacter().Length, op.ToString());
        }

        foreach (MathIntegralKind kind in Enum.GetValues<MathIntegralKind>())
        {
            Assert.AreEqual(1, kind.ToCharacter().Length, kind.ToString());
        }
    }

    [TestMethod]
    public void UndefinedMembers_Throw()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathNaryOperator)7).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathNaryOperator)(-1)).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathIntegralKind)6).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathIntegralKind)(-1)).ToCharacter());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathFunctionName)47).ToText());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathFunctionName)(-1)).ToText());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathFunctionName)47).IsLimitTaking());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((MathFunctionName)47).TakesLimitBelow());
    }

    [TestMethod]
    public void NaryOverload_DeclaresTheCharacter_LikeTheStringOverload()
    {
        MathNary sum = MathBuilder.Nary(MathNaryOperator.Sum, "i=1", "n", "a");

        const string Expected =
            "<m:nary><m:naryPr><m:chr m:val=\"∑\"/></m:naryPr>"
            + "<m:sub><m:r><m:t>i=1</m:t></m:r></m:sub><m:sup><m:r><m:t>n</m:t></m:r></m:sup>"
            + "<m:e><m:r><m:t>a</m:t></m:r></m:e></m:nary>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(sum));
        Assert.AreEqual(MathOmmlSketch.Write(MathBuilder.Nary("∑", "i=1", "n", "a")), MathOmmlSketch.Write(sum));
    }

    [TestMethod]
    public void NaryOverload_PassesTheLimitsAndTheHiddenFlagsThrough()
    {
        MathNary union = MathBuilder.Nary(MathNaryOperator.Union, null, "n", "A", MathLimitLocation.SubSuperscript);

        Assert.AreEqual("⋃", union.Operator);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, union.LimitLocation);
        Assert.AreEqual(true, union.HideSubscript);
        Assert.IsNull(union.HideSuperscript);
        Assert.AreEqual(0, union.Subscript.Nodes.Count);

        Assert.ThrowsExactly<ArgumentException>(() => MathBuilder.Nary(MathNaryOperator.Sum, "i", "n", "a", MathLimitLocation.Unknown));
    }

    [TestMethod]
    public void IntegralOverload_DeclaresTheCharacterOfTheKind_AndLeavesTheLimitsToTheOperator()
    {
        (MathIntegralKind Kind, string Character)[] expected =
        [
            (MathIntegralKind.Single, "∫"),
            (MathIntegralKind.Double, "∬"),
            (MathIntegralKind.Triple, "∭"),
            (MathIntegralKind.Contour, "∮"),
            (MathIntegralKind.Surface, "∯"),
            (MathIntegralKind.Volume, "∰"),
        ];

        foreach ((MathIntegralKind kind, string character) in expected)
        {
            MathNary integral = MathBuilder.Integral(kind, "S", null, "f");

            Assert.AreEqual(character, integral.Operator, kind.ToString());
            Assert.IsNull(integral.LimitLocation, kind.ToString());
            Assert.AreEqual(MathLimitLocation.SubSuperscript, integral.EffectiveLimitLocation, kind.ToString());
            Assert.IsNull(integral.HideSubscript, kind.ToString());
            Assert.AreEqual(true, integral.HideSuperscript, kind.ToString());
        }

        MathNary under = MathBuilder.Integral(MathIntegralKind.Contour, "C", "D", "f", MathLimitLocation.UnderOver);
        Assert.AreEqual(MathLimitLocation.UnderOver, under.LimitLocation);
    }

    [TestMethod]
    public void IntegralOverload_ForTheSingleIntegral_BuildsWhatTheShortOverloadBuilds()
    {
        MathNary withKind = MathBuilder.Integral(MathIntegralKind.Single, "0", "1", "x");
        MathNary withoutKind = MathBuilder.Integral("0", "1", "x");

        Assert.AreEqual(MathOmmlSketch.Write(withoutKind), MathOmmlSketch.Write(withKind));
    }

    [TestMethod]
    public void NaryAndIntegralOverloads_WithAnUndefinedMember_ThrowBeforeAnythingMoves()
    {
        MathRun owned = new("a");
        MathRun lower = new("i");
        MathZone holder = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Nary((MathNaryOperator)99, lower, "n", owned));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Integral((MathIntegralKind)99, lower, "n", owned));

        Assert.AreSame(holder, owned.Parent);
        Assert.IsNull(lower.Parent);
    }

    [TestMethod]
    public void NaryOverload_RefusesAnAttachedBody_LikeTheStringOverload()
    {
        MathRun owned = new("a");
        _ = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Nary(MathNaryOperator.Product, "i", "n", owned));
        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Integral(MathIntegralKind.Double, "i", "n", owned));
    }

    // ---- FR-MTH-094: function names ----

    [TestMethod]
    public void FunctionNames_CoverTheOneArgumentAndTheLimitTakingFunctionsOfTheRequirement()
    {
        // The names of FR-MTH-094 in the order of the enumeration.
        (MathFunctionName Name, string Text)[] expected =
        [
            (MathFunctionName.Sin, "sin"), (MathFunctionName.Cos, "cos"), (MathFunctionName.Tan, "tan"),
            (MathFunctionName.Csc, "csc"), (MathFunctionName.Sec, "sec"), (MathFunctionName.Cot, "cot"),
            (MathFunctionName.Sinh, "sinh"), (MathFunctionName.Cosh, "cosh"), (MathFunctionName.Tanh, "tanh"),
            (MathFunctionName.Csch, "csch"), (MathFunctionName.Sech, "sech"), (MathFunctionName.Coth, "coth"),
            (MathFunctionName.Arcsin, "arcsin"), (MathFunctionName.Arccos, "arccos"), (MathFunctionName.Arctan, "arctan"),
            (MathFunctionName.Arccsc, "arccsc"), (MathFunctionName.Arcsec, "arcsec"), (MathFunctionName.Arccot, "arccot"),
            (MathFunctionName.Arcsinh, "arcsinh"), (MathFunctionName.Arccosh, "arccosh"), (MathFunctionName.Arctanh, "arctanh"),
            (MathFunctionName.Arccsch, "arccsch"), (MathFunctionName.Arcsech, "arcsech"), (MathFunctionName.Arccoth, "arccoth"),
            (MathFunctionName.Arsinh, "arsinh"), (MathFunctionName.Arcosh, "arcosh"), (MathFunctionName.Artanh, "artanh"),
            (MathFunctionName.Arcsch, "arcsch"), (MathFunctionName.Arsech, "arsech"), (MathFunctionName.Arcoth, "arcoth"),
            (MathFunctionName.Lg, "lg"), (MathFunctionName.Ln, "ln"), (MathFunctionName.Exp, "exp"),
            (MathFunctionName.Det, "det"), (MathFunctionName.Dim, "dim"), (MathFunctionName.Ker, "ker"),
            (MathFunctionName.Arg, "arg"), (MathFunctionName.Deg, "deg"), (MathFunctionName.Gcd, "gcd"),
            (MathFunctionName.Hom, "hom"), (MathFunctionName.Pr, "Pr"),
            (MathFunctionName.Log, "log"), (MathFunctionName.Lim, "lim"), (MathFunctionName.Min, "min"),
            (MathFunctionName.Max, "max"), (MathFunctionName.Sup, "sup"), (MathFunctionName.Inf, "inf"),
        ];

        foreach ((MathFunctionName name, string text) in expected)
        {
            Assert.AreEqual(text, name.ToText(), name.ToString());
        }

        // No member is missing from the table above and no two members share a text.
        MathFunctionName[] members = Enum.GetValues<MathFunctionName>();
        Assert.HasCount(47, members);
        Assert.HasCount(expected.Length, members);
        CollectionAssert.AreEqual(expected.Select(static e => e.Name).ToArray(), members);
        Assert.HasCount(47, expected.Select(static e => e.Text).Distinct(StringComparer.Ordinal).ToArray());
    }

    [TestMethod]
    public void LimitTakingNames_AreLogLimMinMaxSupInf()
    {
        MathFunctionName[] limitTaking = [MathFunctionName.Log, MathFunctionName.Lim, MathFunctionName.Min, MathFunctionName.Max, MathFunctionName.Sup, MathFunctionName.Inf];
        MathFunctionName[] limitBelow = [MathFunctionName.Lim, MathFunctionName.Min, MathFunctionName.Max, MathFunctionName.Sup, MathFunctionName.Inf];

        foreach (MathFunctionName name in Enum.GetValues<MathFunctionName>())
        {
            Assert.AreEqual(limitTaking.Contains(name), name.IsLimitTaking(), name.ToString());
            Assert.AreEqual(limitBelow.Contains(name), name.TakesLimitBelow(), name.ToString());
        }
    }

    [TestMethod]
    public void FunctionOverload_SetsTheNameAsOneUndeclaredRun()
    {
        MathFunction sin = MathBuilder.Function(MathFunctionName.Sin, "x");

        Assert.AreEqual(
            "<m:func><m:fName><m:r><m:t>sin</m:t></m:r></m:fName><m:e><m:r><m:t>x</m:t></m:r></m:e></m:func>",
            MathOmmlSketch.Write(sin));
        Assert.AreEqual(MathOmmlSketch.Write(MathBuilder.Function("sin", "x")), MathOmmlSketch.Write(sin));

        var run = (MathRun)sin.Name.Nodes[0];
        Assert.IsNull(run.Properties.Style);
        Assert.IsNull(run.Properties.NormalText);
    }

    [TestMethod]
    public void FunctionOverload_WithAMixedCaseName_KeepsTheCase()
    {
        MathFunction probability = MathBuilder.Function(MathFunctionName.Pr, "A");

        Assert.AreEqual("<m:func><m:fName><m:r><m:t>Pr</m:t></m:r></m:fName><m:e><m:r><m:t>A</m:t></m:r></m:e></m:func>", MathOmmlSketch.Write(probability));
    }

    [TestMethod]
    public void LimitTakingName_GetsItsLimitWithBelow_AndIsPassedToTheNameOverload()
    {
        // lim_{x -> 0} f(x)
        MathLowerLimit name = MathBuilder.Below(MathFunctionName.Lim.ToText(), "x→0");
        MathFunction limit = MathBuilder.Function(name, "f(x)");

        const string Expected =
            "<m:func><m:fName><m:limLow><m:e><m:r><m:t>lim</m:t></m:r></m:e><m:lim><m:r><m:t>x→0</m:t></m:r></m:lim></m:limLow></m:fName>"
            + "<m:e><m:r><m:t>f(x)</m:t></m:r></m:e></m:func>";
        Assert.AreEqual(Expected, MathOmmlSketch.Write(limit));
    }

    [TestMethod]
    public void FunctionOverload_WithAnUndefinedName_ThrowsBeforeTheArgumentMoves()
    {
        MathRun owned = new("x");
        MathZone holder = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MathBuilder.Function((MathFunctionName)99, owned));

        Assert.AreSame(holder, owned.Parent);
    }

    [TestMethod]
    public void FunctionOverload_RefusesAnAttachedArgument()
    {
        MathRun owned = new("x");
        _ = MathBuilder.Zone(owned);

        Assert.ThrowsExactly<InvalidOperationException>(() => MathBuilder.Function(MathFunctionName.Cos, owned));
    }
}
