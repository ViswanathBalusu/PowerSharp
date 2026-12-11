// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the structures lower and upper limit, matrix, n-ary operator, phantom, radical and the four script structures: their
/// arguments, nullable properties with effective defaults, the rectangular matrix grid and its column properties, the limit location
/// that depends on the operator, unknown tokens, clones and versioning (T19.01.05, FR-MTH-004, FR-MTH-007, FR-MTH-009, FR-MTH-010,
/// FR-MTH-029 to FR-MTH-034, FR-MTH-071, chapter 19 sections 3.2, 3.3, 5.2 and 6.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-004")]
[Requirement("FR-MTH-007")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-010")]
[Requirement("FR-MTH-029")]
[Requirement("FR-MTH-030")]
[Requirement("FR-MTH-031")]
[Requirement("FR-MTH-032")]
[Requirement("FR-MTH-033")]
[Requirement("FR-MTH-034")]
[Requirement("FR-MTH-071")]
public sealed class StructureTestsB
{
    // ---- Fixtures ----

    private static IEnumerable<(MathNode Node, string[] ArgumentNames)> NewStructures()
    {
        yield return (new MathLowerLimit(), ["Base", "Limit"]);
        yield return (new MathUpperLimit(), ["Base", "Limit"]);
        yield return (new MathNary(), ["Subscript", "Superscript", "Base"]);
        yield return (new MathPhantom(), ["Base"]);
        yield return (new MathRadical(), ["Degree", "Base"]);
        yield return (new MathPreSubSuperscript(), ["Subscript", "Superscript", "Base"]);
        yield return (new MathSubscript(), ["Base", "Subscript"]);
        yield return (new MathSuperscript(), ["Base", "Superscript"]);
        yield return (new MathSubSuperscript(), ["Base", "Subscript", "Superscript"]);
    }

    private static MathArgument ArgumentNamed(MathNode node, string name)
    {
        return (MathArgument)node.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance)!.GetValue(node)!;
    }

    // A change of one declared property to a value that differs from the default, for each property of the structures.
    private static IEnumerable<(string Name, Func<MathNode> Create, Action<MathNode> Change)> Mutations()
    {
        yield return ("Matrix.BaseJustification", () => new MathMatrix(2, 2), n => ((MathMatrix)n).BaseJustification = MathVerticalAlignment.Top);
        yield return ("Matrix.HidePlaceholders", () => new MathMatrix(2, 2), n => ((MathMatrix)n).HidePlaceholders = true);
        yield return ("Matrix.RowSpacingRule", () => new MathMatrix(2, 2), n => ((MathMatrix)n).RowSpacingRule = MathSpacingRule.Double);
        yield return ("Matrix.RowSpacing", () => new MathMatrix(2, 2), n => ((MathMatrix)n).RowSpacing = 120);
        yield return ("Matrix.ColumnGapRule", () => new MathMatrix(2, 2), n => ((MathMatrix)n).ColumnGapRule = MathSpacingRule.Exactly);
        yield return ("Matrix.ColumnGap", () => new MathMatrix(2, 2), n => ((MathMatrix)n).ColumnGap = 80);
        yield return ("Matrix.MinColumnWidth", () => new MathMatrix(2, 2), n => ((MathMatrix)n).MinColumnWidth = 400);
        yield return ("Matrix.ColumnAlignment", () => new MathMatrix(2, 3), n => ((MathMatrix)n).SetColumnAlignment(1, MathHorizontalAlignment.Left));
        yield return ("Nary.Operator", () => new MathNary(), n => ((MathNary)n).Operator = "\u2211");
        yield return ("Nary.LimitLocation", () => new MathNary(), n => ((MathNary)n).LimitLocation = MathLimitLocation.UnderOver);
        yield return ("Nary.Grow", () => new MathNary(), n => ((MathNary)n).Grow = true);
        yield return ("Nary.HideSubscript", () => new MathNary(), n => ((MathNary)n).HideSubscript = true);
        yield return ("Nary.HideSuperscript", () => new MathNary(), n => ((MathNary)n).HideSuperscript = true);
        yield return ("Phantom.Show", () => new MathPhantom(), n => ((MathPhantom)n).Show = false);
        yield return ("Phantom.ZeroWidth", () => new MathPhantom(), n => ((MathPhantom)n).ZeroWidth = true);
        yield return ("Phantom.ZeroAscent", () => new MathPhantom(), n => ((MathPhantom)n).ZeroAscent = true);
        yield return ("Phantom.ZeroDescent", () => new MathPhantom(), n => ((MathPhantom)n).ZeroDescent = true);
        yield return ("Phantom.Transparent", () => new MathPhantom(), n => ((MathPhantom)n).Transparent = true);
        yield return ("Radical.HideDegree", () => new MathRadical(), n => ((MathRadical)n).HideDegree = true);
        yield return ("SubSuperscript.AlignScripts", () => new MathSubSuperscript(), n => ((MathSubSuperscript)n).AlignScripts = true);
    }

    // ---- Arguments (FR-MTH-004, FR-MTH-029, FR-MTH-033, FR-MTH-034) ----

    [TestMethod]
    public void NewStructure_OwnsItsArguments_NeverNull_AndEmpty()
    {
        foreach ((MathNode node, string[] names) in NewStructures())
        {
            string kind = node.GetType().Name;
            MathArgument[] arguments = [.. names.Select(name => ArgumentNamed(node, name))];

            Assert.HasCount(names.Length, arguments, kind);
            foreach (MathArgument argument in arguments)
            {
                Assert.IsNotNull(argument, kind);
                Assert.AreSame(node, argument.Parent, kind + " owns its arguments.");
                Assert.IsEmpty(argument.Nodes, kind);
                Assert.IsNull(argument.ArgumentSize, kind);
            }

            Assert.HasCount(arguments.Length, arguments.Distinct().ToArray(), kind + ": the arguments are distinct objects.");
            Assert.AreSame(arguments[0], ArgumentNamed(node, names[0]), kind + ": an argument is the same object every time.");
            Assert.IsNull(node.Parent, kind);
        }
    }

    [TestMethod]
    public void EachStructure_DeclaresExactlyItsArguments()
    {
        foreach ((MathNode node, string[] names) in NewStructures())
        {
            string[] declared =
            [
                .. node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                    .Where(static property => property.PropertyType == typeof(MathArgument))
                    .Select(static property => property.Name)
                    .Order(StringComparer.Ordinal),
            ];

            CollectionAssert.AreEqual(names.Order(StringComparer.Ordinal).ToArray(), declared, node.GetType().Name);
        }
    }

    [TestMethod]
    public void Limits_HoldABaseAndALimit_AndDeclareNoProperty()
    {
        var lower = new MathLowerLimit();
        var upper = new MathUpperLimit();

        lower.Base.Add(new MathRun("lim"));
        lower.Limit.Add(new MathRun("n"));
        upper.Base.Add(new MathRun("a"));
        upper.Limit.Add(new MathRun("b"));

        Assert.AreEqual("lim", ((MathRun)lower.Base.Nodes[0]).Text);
        Assert.AreEqual("n", ((MathRun)lower.Limit.Nodes[0]).Text);
        Assert.AreEqual("b", ((MathRun)upper.Limit.Nodes[0]).Text);
        foreach (Type type in new[] { typeof(MathLowerLimit), typeof(MathUpperLimit) })
        {
            Assert.IsEmpty(
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(MathArgument)),
                type.Name);
        }
    }

    [TestMethod]
    public void Scripts_HoldTheirArguments_AndOnlySubSuperscriptHasAFlag()
    {
        var sub = new MathSubscript();
        var sup = new MathSuperscript();
        var pre = new MathPreSubSuperscript();
        var both = new MathSubSuperscript();

        sub.Base.Add(new MathRun("x"));
        sub.Subscript.Add(new MathRun("i"));
        sup.Base.Add(new MathRun("x"));
        sup.Superscript.Add(new MathRun("2"));
        pre.Base.Add(new MathRun("C"));
        pre.Subscript.Add(new MathRun("n"));
        pre.Superscript.Add(new MathRun("m"));
        both.Base.Add(new MathRun("x"));
        both.Subscript.Add(new MathRun("i"));
        both.Superscript.Add(new MathRun("2"));

        Assert.AreEqual("i", ((MathRun)sub.Subscript.Nodes[0]).Text);
        Assert.AreEqual("2", ((MathRun)sup.Superscript.Nodes[0]).Text);
        Assert.AreEqual("m", ((MathRun)pre.Superscript.Nodes[0]).Text);
        Assert.AreEqual("2", ((MathRun)both.Superscript.Nodes[0]).Text);
        Assert.IsNull(both.AlignScripts);
        Assert.IsFalse(both.EffectiveAlignScripts);
        both.AlignScripts = true;
        Assert.IsTrue(both.EffectiveAlignScripts);
        Assert.IsEmpty(typeof(MathSubscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(MathArgument)));
        Assert.IsEmpty(typeof(MathSuperscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(MathArgument)));
        Assert.IsEmpty(typeof(MathPreSubSuperscript).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Where(static property => property.PropertyType != typeof(MathArgument)));
    }

    [TestMethod]
    public void Radical_HasADegreeAndABase_AndTheDegreeFlagDefaultsToOff()
    {
        var radical = new MathRadical();

        Assert.IsNull(radical.HideDegree);
        Assert.IsFalse(radical.EffectiveHideDegree);
        radical.Degree.Add(new MathRun("3"));
        radical.Base.Add(new MathRun("x"));
        radical.HideDegree = true;

        Assert.IsTrue(radical.EffectiveHideDegree);
        Assert.AreEqual("3", ((MathRun)radical.Degree.Nodes[0]).Text, "A hidden degree is kept.");
        radical.HideDegree = null;
        Assert.IsFalse(radical.EffectiveHideDegree);
    }

    [TestMethod]
    public void Phantom_ShowsByDefault_AndTheOtherFlagsAreOff()
    {
        var phantom = new MathPhantom();

        Assert.IsNull(phantom.Show);
        Assert.IsTrue(phantom.EffectiveShow);
        Assert.IsFalse(phantom.EffectiveZeroWidth);
        Assert.IsFalse(phantom.EffectiveZeroAscent);
        Assert.IsFalse(phantom.EffectiveZeroDescent);
        Assert.IsFalse(phantom.EffectiveTransparent);

        phantom.Show = false;
        phantom.ZeroWidth = true;
        phantom.ZeroAscent = true;
        phantom.ZeroDescent = true;
        phantom.Transparent = true;

        Assert.IsFalse(phantom.EffectiveShow);
        Assert.IsTrue(phantom.EffectiveZeroWidth);
        Assert.IsTrue(phantom.EffectiveZeroAscent);
        Assert.IsTrue(phantom.EffectiveZeroDescent);
        Assert.IsTrue(phantom.EffectiveTransparent);
        phantom.Show = null;
        Assert.IsTrue(phantom.EffectiveShow);
    }

    // ---- N-ary operators and the limit location by operator (FR-MTH-031, section 6.1) ----

    [TestMethod]
    public void Nary_DefaultsToTheIntegralWithItsLimitsAsScripts()
    {
        var nary = new MathNary();

        Assert.IsNull(nary.Operator);
        Assert.IsNull(nary.LimitLocation);
        Assert.IsNull(nary.Grow);
        Assert.IsNull(nary.HideSubscript);
        Assert.IsNull(nary.HideSuperscript);
        Assert.AreEqual("\u222B", nary.EffectiveOperator);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, nary.EffectiveLimitLocation);
        Assert.IsFalse(nary.EffectiveGrow);
        Assert.IsFalse(nary.EffectiveHideSubscript);
        Assert.IsFalse(nary.EffectiveHideSuperscript);
    }

    [TestMethod]
    [DataRow("\u222B", MathLimitLocation.SubSuperscript)]
    [DataRow("\u222C", MathLimitLocation.SubSuperscript)]
    [DataRow("\u222D", MathLimitLocation.SubSuperscript)]
    [DataRow("\u222E", MathLimitLocation.SubSuperscript)]
    [DataRow("\u222F", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2230", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2231", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2232", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2233", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2A0B", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2A0F", MathLimitLocation.SubSuperscript)]
    [DataRow("\u2A1C", MathLimitLocation.SubSuperscript)]
    [DataRow("\u222A", MathLimitLocation.UnderOver)]
    [DataRow("\u2234", MathLimitLocation.UnderOver)]
    [DataRow("\u2A0A", MathLimitLocation.UnderOver)]
    [DataRow("\u2A1D", MathLimitLocation.UnderOver)]
    [DataRow("\u2211", MathLimitLocation.UnderOver)]
    [DataRow("\u220F", MathLimitLocation.UnderOver)]
    [DataRow("\u2210", MathLimitLocation.UnderOver)]
    [DataRow("\u22C0", MathLimitLocation.UnderOver)]
    [DataRow("\u22C1", MathLimitLocation.UnderOver)]
    [DataRow("\u22C2", MathLimitLocation.UnderOver)]
    [DataRow("\u22C3", MathLimitLocation.UnderOver)]
    [DataRow("", MathLimitLocation.UnderOver)]
    [DataRow("x", MathLimitLocation.UnderOver)]
    [DataRow("\U0001D6FC", MathLimitLocation.UnderOver)]
    public void Nary_LimitLocation_FollowsTheOperator_WhenNoneIsDeclared(string @operator, MathLimitLocation expected)
    {
        var nary = new MathNary { Operator = @operator };

        Assert.IsNull(nary.LimitLocation);
        Assert.AreEqual(expected, nary.EffectiveLimitLocation);
        Assert.AreEqual(expected, MathNary.DefaultLimitLocation(@operator));
    }

    [TestMethod]
    public void Nary_DeclaredLimitLocation_WinsOverTheOperator()
    {
        var sum = new MathNary { Operator = "\u2211", LimitLocation = MathLimitLocation.SubSuperscript };
        var integral = new MathNary { LimitLocation = MathLimitLocation.UnderOver };

        Assert.AreEqual(MathLimitLocation.SubSuperscript, sum.EffectiveLimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, integral.EffectiveLimitLocation);

        integral.LimitLocation = null;
        Assert.AreEqual(MathLimitLocation.SubSuperscript, integral.EffectiveLimitLocation);
        integral.Operator = "\u2211";
        Assert.AreEqual(MathLimitLocation.UnderOver, integral.EffectiveLimitLocation, "The location follows the operator when it changes.");
    }

    [TestMethod]
    public void Nary_EmptyOperatorIsDeclared_AndIsNotTheDefaultIntegral()
    {
        var nary = new MathNary { Operator = string.Empty };

        Assert.AreEqual(string.Empty, nary.Operator);
        Assert.AreEqual(string.Empty, nary.EffectiveOperator);
        Assert.AreEqual(MathLimitLocation.UnderOver, nary.EffectiveLimitLocation);
        nary.Operator = null;
        Assert.AreEqual("\u222B", nary.EffectiveOperator);
    }

    [TestMethod]
    public void Nary_Operator_IsOneCodePointOrEmpty()
    {
        var nary = new MathNary();

        nary.Operator = "\U0001D6FC";
        Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "\u2211\u2211");
        Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "\uD800");

        Assert.AreEqual("\U0001D6FC", nary.Operator);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathNary.DefaultLimitLocation(null!));
    }

    [TestMethod]
    public void NaryLimitLocation_KeepsAnUnknownToken()
    {
        var nary = new MathNary();

        Assert.ThrowsExactly<ArgumentException>(() => nary.LimitLocation = MathLimitLocation.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => nary.LimitLocation = (MathLimitLocation)9);

        nary.SetLimitLocationFromToken("elsewhere");

        Assert.AreEqual(MathLimitLocation.Unknown, nary.LimitLocation);
        Assert.AreEqual("elsewhere", nary.LimitLocationToken);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, nary.EffectiveLimitLocation, "An unknown location falls back to the operator's default.");

        nary.LimitLocation = MathLimitLocation.Unknown;
        Assert.AreEqual("elsewhere", nary.LimitLocationToken);
        nary.LimitLocation = MathLimitLocation.UnderOver;
        Assert.AreEqual("undOvr", nary.LimitLocationToken);
        nary.LimitLocation = MathLimitLocation.SubSuperscript;
        Assert.AreEqual("subSup", nary.LimitLocationToken);
        nary.LimitLocation = null;
        Assert.IsNull(nary.LimitLocationToken);
        Assert.ThrowsExactly<ArgumentException>(() => nary.SetLimitLocationFromToken(string.Empty));
    }

    // ---- Matrix grid (FR-MTH-007, FR-MTH-030) ----

    [TestMethod]
    public void Matrix_IsARectangularGridOfOwnedEmptyArguments()
    {
        var matrix = new MathMatrix(3, 4);

        Assert.AreEqual(3, matrix.RowCount);
        Assert.AreEqual(4, matrix.ColumnCount);
        var seen = new HashSet<MathArgument>();
        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 4; column++)
            {
                MathArgument cell = matrix[row, column];
                Assert.IsNotNull(cell);
                Assert.AreSame(matrix, cell.Parent);
                Assert.IsEmpty(cell.Nodes);
                Assert.IsTrue(seen.Add(cell), "Every cell is its own argument.");
                Assert.AreSame(cell, matrix[row, column]);
            }
        }

        Assert.HasCount(12, seen);
    }

    [TestMethod]
    public void Matrix_CellsAreAddressedByRowAndColumn()
    {
        var matrix = new MathMatrix(2, 3);
        for (int row = 0; row < 2; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                matrix[row, column].Add(new MathRun(row + "," + column));
            }
        }

        Assert.AreEqual("0,2", ((MathRun)matrix[0, 2].Nodes[0]).Text);
        Assert.AreEqual("1,0", ((MathRun)matrix[1, 0].Nodes[0]).Text);
        Assert.AreEqual("1,2", ((MathRun)matrix[1, 2].Nodes[0]).Text);
    }

    [TestMethod]
    public void Matrix_Size_IsAtLeastOneByOne_AndAtMostTheCellLimit()
    {
        Assert.AreEqual(1, new MathMatrix(1, 1).RowCount);
        Assert.AreEqual(10_000, new MathMatrix(100, 100).RowCount * new MathMatrix(100, 100).ColumnCount);
        Assert.AreEqual(10_000, new MathMatrix(1, 10_000).ColumnCount);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(0, 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(-1, 2));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(2, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(101, 100));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathMatrix(int.MaxValue, int.MaxValue));
    }

    [TestMethod]
    public void Matrix_IndexerRefusesCellsOutsideTheGrid()
    {
        var matrix = new MathMatrix(2, 3);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[-1, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[2, 0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[0, -1]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[0, 3]);
        Assert.IsNotNull(matrix[1, 2]);
    }

    [TestMethod]
    public void Matrix_DeclaresNothing_AndReportsTheDefaults()
    {
        var matrix = new MathMatrix(2, 2);

        Assert.IsNull(matrix.BaseJustification);
        Assert.IsNull(matrix.HidePlaceholders);
        Assert.IsNull(matrix.RowSpacingRule);
        Assert.IsNull(matrix.RowSpacing);
        Assert.IsNull(matrix.ColumnGapRule);
        Assert.IsNull(matrix.ColumnGap);
        Assert.IsNull(matrix.MinColumnWidth);
        Assert.AreEqual(MathVerticalAlignment.Center, matrix.EffectiveBaseJustification);
        Assert.IsFalse(matrix.EffectiveHidePlaceholders);
        Assert.AreEqual(MathSpacingRule.Single, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(0, matrix.EffectiveRowSpacing);
        Assert.AreEqual(MathSpacingRule.Single, matrix.EffectiveColumnGapRule);
        Assert.AreEqual(0, matrix.EffectiveColumnGap);
        Assert.AreEqual(0, matrix.EffectiveMinColumnWidth);
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(1));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
    }

    [TestMethod]
    public void Matrix_Properties_AreStoredAndCleared()
    {
        var matrix = new MathMatrix(2, 2)
        {
            BaseJustification = MathVerticalAlignment.Bottom,
            HidePlaceholders = true,
            RowSpacingRule = MathSpacingRule.Exactly,
            RowSpacing = 280,
            ColumnGapRule = MathSpacingRule.Multiple,
            ColumnGap = 3,
            MinColumnWidth = 600,
        };

        Assert.AreEqual(MathVerticalAlignment.Bottom, matrix.EffectiveBaseJustification);
        Assert.IsTrue(matrix.EffectiveHidePlaceholders);
        Assert.AreEqual(MathSpacingRule.Exactly, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(280, matrix.EffectiveRowSpacing);
        Assert.AreEqual(MathSpacingRule.Multiple, matrix.EffectiveColumnGapRule);
        Assert.AreEqual(3, matrix.EffectiveColumnGap);
        Assert.AreEqual(600, matrix.EffectiveMinColumnWidth);

        matrix.BaseJustification = null;
        matrix.RowSpacing = null;
        matrix.MinColumnWidth = null;

        Assert.AreEqual(MathVerticalAlignment.Center, matrix.EffectiveBaseJustification);
        Assert.AreEqual(0, matrix.EffectiveRowSpacing);
        Assert.AreEqual(0, matrix.EffectiveMinColumnWidth);
    }

    [TestMethod]
    public void Matrix_SpacingValues_RefuseNegativeNumbers()
    {
        var matrix = new MathMatrix(1, 1);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.RowSpacing = -1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.ColumnGap = -1);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.MinColumnWidth = -1);

        Assert.IsNull(matrix.RowSpacing);
        Assert.IsNull(matrix.ColumnGap);
        Assert.IsNull(matrix.MinColumnWidth);
        matrix.RowSpacing = 0;
        Assert.AreEqual(0, matrix.RowSpacing, "Zero is declared, not absent.");
    }

    [TestMethod]
    public void MatrixEnumerations_KeepUnknownTokens()
    {
        var matrix = new MathMatrix(1, 1);

        matrix.SetBaseJustificationFromToken("middle");
        matrix.SetRowSpacingRuleFromToken("7");
        matrix.SetColumnGapRuleFromToken("-1");

        Assert.AreEqual(MathVerticalAlignment.Unknown, matrix.BaseJustification);
        Assert.AreEqual("middle", matrix.BaseJustificationToken);
        Assert.AreEqual(MathVerticalAlignment.Center, matrix.EffectiveBaseJustification);
        Assert.AreEqual(MathSpacingRule.Unknown, matrix.RowSpacingRule);
        Assert.AreEqual("7", matrix.RowSpacingRuleToken);
        Assert.AreEqual(MathSpacingRule.Single, matrix.EffectiveRowSpacingRule);
        Assert.AreEqual(MathSpacingRule.Unknown, matrix.ColumnGapRule);
        Assert.AreEqual("-1", matrix.ColumnGapRuleToken);
        Assert.ThrowsExactly<ArgumentException>(() => new MathMatrix(1, 1).BaseJustification = MathVerticalAlignment.Unknown);

        matrix.BaseJustification = MathVerticalAlignment.Unknown;
        Assert.AreEqual("middle", matrix.BaseJustificationToken);
        matrix.BaseJustification = MathVerticalAlignment.Top;
        Assert.AreEqual("top", matrix.BaseJustificationToken);
        matrix.RowSpacingRule = MathSpacingRule.Double;
        Assert.AreEqual("2", matrix.RowSpacingRuleToken);
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnGapRuleFromToken(string.Empty));
    }

    // ---- Column properties (FR-MTH-030, FR-MTH-071) ----

    [TestMethod]
    public void ColumnAlignment_IsDeclaredPerColumn_AndDefaultsToCenter()
    {
        var matrix = new MathMatrix(2, 4);

        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Left);
        matrix.SetColumnAlignment(3, MathHorizontalAlignment.Right);

        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetColumnAlignment(1));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(2));
        Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetColumnAlignment(3));
        Assert.IsNull(matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(1));
    }

    [TestMethod]
    public void ColumnAlignment_RangeSetsConsecutiveColumns_AndNullDeclaresNone()
    {
        var matrix = new MathMatrix(1, 6);

        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Right, 3);

        MathHorizontalAlignment?[] declared = [.. Enumerable.Range(0, 6).Select(matrix.GetDeclaredColumnAlignment)];
        CollectionAssert.AreEqual(
            new MathHorizontalAlignment?[] { null, MathHorizontalAlignment.Right, MathHorizontalAlignment.Right, MathHorizontalAlignment.Right, null, null },
            declared);

        matrix.SetColumnAlignment(2, MathHorizontalAlignment.Left, 2);
        matrix.SetColumnAlignment(0, null, 2);

        declared = [.. Enumerable.Range(0, 6).Select(matrix.GetDeclaredColumnAlignment)];
        CollectionAssert.AreEqual(
            new MathHorizontalAlignment?[] { null, null, MathHorizontalAlignment.Left, MathHorizontalAlignment.Left, null, null },
            declared);
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Center, 6);
        Assert.IsTrue(Enumerable.Range(0, 6).All(column => matrix.GetDeclaredColumnAlignment(column) == MathHorizontalAlignment.Center), "Center is declared when it is set.");
    }

    [TestMethod]
    public void ColumnAlignment_RefusesRangesOutsideTheColumns_AndChangesNothing()
    {
        var matrix = new MathMatrix(2, 3);
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, 3);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(-1, MathHorizontalAlignment.Right));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(3, MathHorizontalAlignment.Right));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Right, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(1, MathHorizontalAlignment.Right, 3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, (MathHorizontalAlignment)8));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetColumnAlignment(3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetColumnAlignment(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetDeclaredColumnAlignment(3));

        Assert.IsTrue(Enumerable.Range(0, 3).All(column => matrix.GetColumnAlignment(column) == MathHorizontalAlignment.Left));
    }

    [TestMethod]
    public void ColumnAlignment_UnknownToken_IsKeptPerColumn_AndSetsAsAWholeOrNotAtAll()
    {
        var matrix = new MathMatrix(1, 3);
        matrix.SetColumnAlignmentFromToken(1, "justify");

        Assert.AreEqual(MathHorizontalAlignment.Unknown, matrix.GetDeclaredColumnAlignment(1));
        Assert.AreEqual(MathHorizontalAlignment.Center, matrix.GetColumnAlignment(1), "An unknown alignment is laid out as the default.");
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));
        Assert.IsNull(matrix.GetColumnAlignmentToken(0));

        // Unknown is accepted only for columns that hold an unknown token, and a refused range changes nothing.
        matrix.SetColumnAlignment(1, MathHorizontalAlignment.Unknown);
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left);
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Unknown, 2));
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0));
        Assert.AreEqual("justify", matrix.GetColumnAlignmentToken(1));

        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Right, 3);
        Assert.IsNull(matrix.GetColumnAlignmentToken(1) is { } token && token == "justify" ? token : null);
        Assert.AreEqual("right", matrix.GetColumnAlignmentToken(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignmentFromToken(3, "left"));
        Assert.ThrowsExactly<ArgumentException>(() => matrix.SetColumnAlignmentFromToken(0, string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => matrix.SetColumnAlignmentFromToken(0, null!));
    }

    [TestMethod]
    public void ColumnProperties_CoverExactlyTheColumnCount()
    {
        var matrix = new MathMatrix(4, 5);

        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Right, 5);

        for (int column = 0; column < matrix.ColumnCount; column++)
        {
            Assert.AreEqual(MathHorizontalAlignment.Right, matrix.GetDeclaredColumnAlignment(column));
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.GetDeclaredColumnAlignment(matrix.ColumnCount));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, matrix.ColumnCount + 1));
    }

    [TestMethod]
    public void ColumnAlignment_RecordsOneChangePerCall_OnlyWhenItDiffers()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var matrix = new MathMatrix(2, 5);
        zone.Add(matrix);

        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(1, MathHorizontalAlignment.Left, 3));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignment(1, MathHorizontalAlignment.Left, 3));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(2, MathHorizontalAlignment.Left, 3));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignment(0, null, 5));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignment(0, null, 5));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.SetColumnAlignment(4, MathHorizontalAlignment.Right, 2)));
        AssertOneChange(presentation, body, () => matrix.SetColumnAlignmentFromToken(0, "odd"));
        AssertNoChange(presentation, body, () => matrix.SetColumnAlignmentFromToken(0, "odd"));
    }

    // ---- Versioning (FR-MTH-010) ----

    [TestMethod]
    public void EveryProperty_RecordsOneChange_AndMarksTheBodyLayoutDirty()
    {
        foreach ((string name, Func<MathNode> create, Action<MathNode> change) in Mutations())
        {
            (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
            MathNode node = create();
            zone.Add(node);

            AssertOneChange(presentation, body, () => change(node));

            // The same value again is not a change.
            AssertNoChange(presentation, body, () => change(node));
            Assert.IsNotNull(name);
        }
    }

    [TestMethod]
    public void EveryProperty_OfADetachedStructure_ChangesWithoutAPresentation()
    {
        foreach ((string name, Func<MathNode> create, Action<MathNode> change) in Mutations())
        {
            MathNode node = create();

            change(node);

            Assert.IsNull(node.Presentation, name);
        }
    }

    [TestMethod]
    public void ChangingACell_OfAMatrixInABody_RecordsOneChange()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var matrix = new MathMatrix(2, 2);
        zone.Add(matrix);

        AssertOneChange(presentation, body, () => matrix[1, 0].Add(new MathRun("a")));
        AssertOneChange(presentation, body, () => matrix[1, 0].Clear());
        Assert.AreSame(presentation, matrix[0, 1].Presentation);
    }

    [TestMethod]
    public void RefusedValues_ChangeNothing()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var nary = new MathNary();
        var matrix = new MathMatrix(1, 2);
        zone.Add(nary);
        zone.Add(matrix);

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => nary.Operator = "ab"));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => nary.LimitLocation = MathLimitLocation.Unknown));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix.ColumnGap = -2));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => matrix[5, 5].Add(new MathRun("x"))));
    }

    // ---- Control properties (FR-MTH-006) ----

    [TestMethod]
    public void ControlProperties_OfAMatrixAndANary_AreVersionedWithTheBody()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var nary = new MathNary();
        var matrix = new MathMatrix(1, 1);
        zone.Add(nary);
        zone.Add(matrix);

        AssertNoChange(presentation, body, () => _ = nary.ControlProperties);
        AssertOneChange(presentation, body, () => nary.ControlProperties!.Bold = true);
        AssertOneChange(presentation, body, () => matrix.ControlProperties!.Italic = true);
        Assert.AreSame(nary, nary.ControlProperties!.Parent);
        Assert.AreSame(matrix, matrix.ControlProperties!.Parent);
    }

    // ---- Clone (FR-MTH-009) ----

    [TestMethod]
    public void Clone_OfEveryStructure_IsADeepDetachedCopy()
    {
        var kinds = new Dictionary<Type, (MathNode Node, List<Action<MathNode>> Changes)>();
        foreach ((string _, Func<MathNode> create, Action<MathNode> change) in Mutations())
        {
            MathNode probe = create();
            if (!kinds.TryGetValue(probe.GetType(), out (MathNode Node, List<Action<MathNode>> Changes) entry))
            {
                entry = (probe, []);
                kinds[probe.GetType()] = entry;
            }

            entry.Changes.Add(change);
        }

        foreach ((MathNode node, string[] _) in NewStructures())
        {
            if (!kinds.ContainsKey(node.GetType()))
            {
                kinds[node.GetType()] = (node, []);
            }
        }

        Assert.HasCount(10, kinds, "The ten structures of this task (the two limits count as two).");
        foreach ((MathNode node, List<Action<MathNode>> changes) in kinds.Values)
        {
            foreach (Action<MathNode> change in changes)
            {
                change(node);
            }

            MathArgument[] originals = ArgumentsOfAny(node);
            for (int i = 0; i < originals.Length; i++)
            {
                originals[i].Add(new MathRun("n" + i));
                originals[i].ArgumentSize = (i % 5) - 2;
            }

            node.ControlProperties!.Bold = true;
            node.Preserved.Add(Payload("keep"));

            MathNode copy = node.Clone();

            Assert.AreNotSame(node, copy);
            Assert.AreEqual(node.GetType(), copy.GetType());
            Assert.IsNull(copy.Parent);
            Assert.IsNull(copy.Presentation);
            AssertSameValues(node, copy);

            MathArgument[] copies = ArgumentsOfAny(copy);
            Assert.HasCount(originals.Length, copies, node.GetType().Name);
            for (int i = 0; i < originals.Length; i++)
            {
                Assert.AreNotSame(originals[i], copies[i]);
                Assert.AreSame(copy, copies[i].Parent);
                Assert.AreEqual(originals[i].ArgumentSize, copies[i].ArgumentSize);
                Assert.HasCount(1, copies[i].Nodes);
                Assert.AreNotSame(originals[i].Nodes[0], copies[i].Nodes[0]);
                Assert.AreEqual(((MathRun)originals[i].Nodes[0]).Text, ((MathRun)copies[i].Nodes[0]).Text);
            }

            Assert.IsTrue(copy.ControlProperties!.Bold);
            Assert.AreNotSame(node.ControlProperties, copy.ControlProperties);
            Assert.AreEqual(1, copy.Preserved.Count);
            Assert.AreSame(node.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

            copy.ControlProperties.Bold = false;
            copies[0].Add(new MathRun("extra"));
            Assert.IsTrue(node.ControlProperties!.Bold);
            Assert.HasCount(1, originals[0].Nodes);
        }
    }

    private static MathArgument[] ArgumentsOfAny(MathNode node)
    {
        if (node is MathMatrix matrix)
        {
            return
            [
                .. Enumerable.Range(0, matrix.RowCount)
                    .SelectMany(row => Enumerable.Range(0, matrix.ColumnCount).Select(column => matrix[row, column])),
            ];
        }

        return
        [
            .. node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static property => property.PropertyType == typeof(MathArgument))
                .Select(property => (MathArgument)property.GetValue(node)!),
        ];
    }

    private static void AssertSameValues(MathNode original, MathNode copy)
    {
        foreach (PropertyInfo property in original.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            bool isValue = type == typeof(string) || type.IsValueType;
            if (!isValue || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            Assert.AreEqual(property.GetValue(original), property.GetValue(copy), original.GetType().Name + "." + property.Name);
        }
    }

    [TestMethod]
    public void Clone_OfAMatrix_CopiesTheGridTheColumnAlignmentsAndUnknownTokens()
    {
        var matrix = new MathMatrix(2, 3);
        matrix[1, 2].Add(new MathRun("z"));
        matrix.SetColumnAlignment(0, MathHorizontalAlignment.Left, 2);
        matrix.SetColumnAlignmentFromToken(2, "odd");
        matrix.SetRowSpacingRuleFromToken("9");

        MathMatrix copy = matrix.Clone();

        Assert.AreEqual(2, copy.RowCount);
        Assert.AreEqual(3, copy.ColumnCount);
        Assert.AreEqual("z", ((MathRun)copy[1, 2].Nodes[0]).Text);
        Assert.AreNotSame(matrix[1, 2], copy[1, 2]);
        Assert.AreSame(copy, copy[0, 0].Parent);
        Assert.AreEqual(MathHorizontalAlignment.Left, copy.GetDeclaredColumnAlignment(1));
        Assert.AreEqual("odd", copy.GetColumnAlignmentToken(2));
        Assert.AreEqual("9", copy.RowSpacingRuleToken);

        copy.SetColumnAlignment(0, MathHorizontalAlignment.Right);
        Assert.AreEqual(MathHorizontalAlignment.Left, matrix.GetDeclaredColumnAlignment(0), "The copy's alignments are its own.");
    }

    [TestMethod]
    public void Clone_KeepsTheUnknownLimitLocation()
    {
        var nary = new MathNary();
        nary.SetLimitLocationFromToken("elsewhere");

        MathNary copy = nary.Clone();

        Assert.AreEqual("elsewhere", copy.LimitLocationToken);
        Assert.AreEqual(MathLimitLocation.Unknown, copy.LimitLocation);
    }

    [TestMethod]
    public void Clone_ReturnsTheKindOfTheStructure()
    {
        Assert.AreEqual(typeof(MathMatrix), typeof(MathMatrix).GetMethod(nameof(MathNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(MathNary), typeof(MathNary).GetMethod(nameof(MathNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(MathSubSuperscript), typeof(MathSubSuperscript).GetMethod(nameof(MathNode.Clone))!.ReturnType);
    }
}
