// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the structures accent, bar, border box, box, delimiter, equation array, fraction, function and group character:
/// their arguments, nullable properties with effective defaults, unknown tokens, character and spacing checks, argument
/// invariants, control properties, clones, and versioning (T19.01.04, FR-MTH-004, FR-MTH-006, FR-MTH-009, FR-MTH-010,
/// FR-MTH-020 to FR-MTH-028, FR-MTH-073, chapter 19 sections 3.2, 3.3 and 5.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-004")]
[Requirement("FR-MTH-006")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-010")]
[Requirement("FR-MTH-020")]
[Requirement("FR-MTH-021")]
[Requirement("FR-MTH-022")]
[Requirement("FR-MTH-023")]
[Requirement("FR-MTH-024")]
[Requirement("FR-MTH-025")]
[Requirement("FR-MTH-026")]
[Requirement("FR-MTH-027")]
[Requirement("FR-MTH-028")]
[Requirement("FR-MTH-073")]
public sealed class StructureTestsA
{
    private static readonly string[] s_borderBoxFlags =
    [
        nameof(MathBorderBox.HideTop),
        nameof(MathBorderBox.HideBottom),
        nameof(MathBorderBox.HideLeft),
        nameof(MathBorderBox.HideRight),
        nameof(MathBorderBox.StrikeHorizontal),
        nameof(MathBorderBox.StrikeVertical),
        nameof(MathBorderBox.StrikeBottomLeftToTopRight),
        nameof(MathBorderBox.StrikeTopLeftToBottomRight),
    ];

    // ---- Fixtures ----

    // One new structure of each kind, with the number of arguments the kind owns.
    private static IEnumerable<(MathNode Node, int ArgumentCount)> NewStructures()
    {
        yield return (new MathAccent(), 1);
        yield return (new MathBar(), 1);
        yield return (new MathBorderBox(), 1);
        yield return (new MathBox(), 1);
        yield return (new MathDelimiter(), 1);
        yield return (new MathEquationArray(), 1);
        yield return (new MathFraction(), 2);
        yield return (new MathFunction(), 2);
        yield return (new MathGroupCharacter(), 1);
    }

    // The arguments a structure exposes, found through its public properties of type MathArgument or a list of them.
    private static IEnumerable<MathArgument> ArgumentsOf(MathNode node)
    {
        foreach (PropertyInfo property in node.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            if (property.PropertyType == typeof(MathArgument))
            {
                yield return (MathArgument)property.GetValue(node)!;
            }
            else if (property.PropertyType == typeof(IReadOnlyList<MathArgument>))
            {
                foreach (MathArgument item in (IReadOnlyList<MathArgument>)property.GetValue(node)!)
                {
                    yield return item;
                }
            }
        }
    }

    // A change of one declared property to a value that differs from the default, for each property of the structures.
    private static IEnumerable<(string Name, Func<MathNode> Create, Action<MathNode> Change)> Mutations()
    {
        yield return ("Accent.Character", () => new MathAccent(), n => ((MathAccent)n).Character = "\u0303");
        yield return ("Bar.Position", () => new MathBar(), n => ((MathBar)n).Position = MathVerticalPosition.Top);
        yield return ("BorderBox.HideTop", () => new MathBorderBox(), n => ((MathBorderBox)n).HideTop = true);
        yield return ("BorderBox.HideBottom", () => new MathBorderBox(), n => ((MathBorderBox)n).HideBottom = true);
        yield return ("BorderBox.HideLeft", () => new MathBorderBox(), n => ((MathBorderBox)n).HideLeft = true);
        yield return ("BorderBox.HideRight", () => new MathBorderBox(), n => ((MathBorderBox)n).HideRight = true);
        yield return ("BorderBox.StrikeHorizontal", () => new MathBorderBox(), n => ((MathBorderBox)n).StrikeHorizontal = true);
        yield return ("BorderBox.StrikeVertical", () => new MathBorderBox(), n => ((MathBorderBox)n).StrikeVertical = true);
        yield return ("BorderBox.StrikeBottomLeftToTopRight", () => new MathBorderBox(), n => ((MathBorderBox)n).StrikeBottomLeftToTopRight = true);
        yield return ("BorderBox.StrikeTopLeftToBottomRight", () => new MathBorderBox(), n => ((MathBorderBox)n).StrikeTopLeftToBottomRight = true);
        yield return ("Box.OperatorEmulator", () => new MathBox(), n => ((MathBox)n).OperatorEmulator = true);
        yield return ("Box.NoBreak", () => new MathBox(), n => ((MathBox)n).NoBreak = false);
        yield return ("Box.Differential", () => new MathBox(), n => ((MathBox)n).Differential = true);
        yield return ("Box.Break", () => new MathBox(), n => ((MathBox)n).Break = new MathBreak(3));
        yield return ("Box.AlignmentPoint", () => new MathBox(), n => ((MathBox)n).AlignmentPoint = true);
        yield return ("Delimiter.BeginCharacter", () => new MathDelimiter(), n => ((MathDelimiter)n).BeginCharacter = "[");
        yield return ("Delimiter.SeparatorCharacter", () => new MathDelimiter(), n => ((MathDelimiter)n).SeparatorCharacter = ";");
        yield return ("Delimiter.EndCharacter", () => new MathDelimiter(), n => ((MathDelimiter)n).EndCharacter = "]");
        yield return ("Delimiter.Grow", () => new MathDelimiter(), n => ((MathDelimiter)n).Grow = false);
        yield return ("Delimiter.Shape", () => new MathDelimiter(), n => ((MathDelimiter)n).Shape = MathDelimiterShape.Match);
        yield return ("EquationArray.BaseJustification", () => new MathEquationArray(), n => ((MathEquationArray)n).BaseJustification = MathVerticalAlignment.Top);
        yield return ("EquationArray.MaximumDistribution", () => new MathEquationArray(), n => ((MathEquationArray)n).MaximumDistribution = true);
        yield return ("EquationArray.ObjectDistribution", () => new MathEquationArray(), n => ((MathEquationArray)n).ObjectDistribution = true);
        yield return ("EquationArray.RowSpacingRule", () => new MathEquationArray(), n => ((MathEquationArray)n).RowSpacingRule = MathSpacingRule.Exactly);
        yield return ("EquationArray.RowSpacing", () => new MathEquationArray(), n => ((MathEquationArray)n).RowSpacing = 240);
        yield return ("Fraction.Kind", () => new MathFraction(), n => ((MathFraction)n).Kind = MathFractionKind.Skewed);
        yield return ("GroupCharacter.Character", () => new MathGroupCharacter(), n => ((MathGroupCharacter)n).Character = "\u23DE");
        yield return ("GroupCharacter.Position", () => new MathGroupCharacter(), n => ((MathGroupCharacter)n).Position = MathVerticalPosition.Top);
        yield return ("GroupCharacter.VerticalJustification", () => new MathGroupCharacter(), n => ((MathGroupCharacter)n).VerticalJustification = MathVerticalPosition.Bottom);
    }

    // ---- The closed hierarchy (FR-MTH-003) ----

    [TestMethod]
    public void TheStructuresAndTheRun_AreSealedMathNodes()
    {
        Type[] kinds =
        [
            typeof(MathAccent), typeof(MathBar), typeof(MathBorderBox), typeof(MathBox), typeof(MathDelimiter), typeof(MathEquationArray),
            typeof(MathFraction), typeof(MathFunction), typeof(MathGroupCharacter), typeof(MathLowerLimit), typeof(MathUpperLimit),
            typeof(MathMatrix), typeof(MathNary), typeof(MathPhantom), typeof(MathRadical), typeof(MathPreSubSuperscript),
            typeof(MathSubscript), typeof(MathSuperscript), typeof(MathSubSuperscript), typeof(MathRun),
        ];

        Assert.HasCount(20, kinds, "The 19 structures and the run are the 20 kinds of FR-MTH-003.");
        foreach (Type kind in kinds)
        {
            Assert.IsTrue(kind.IsSealed, kind.Name + " is sealed.");
            Assert.IsTrue(kind.IsSubclassOf(typeof(MathNode)), kind.Name + " derives from MathNode.");
            Assert.AreEqual("PowerSharp.Equations", kind.Namespace);
        }

        var derived = typeof(MathNode).Assembly.GetTypes().Where(static type => type.IsSubclassOf(typeof(MathNode))).ToHashSet();
        Assert.IsTrue(derived.IsSupersetOf(kinds), "Every kind is in the assembly.");
    }

    // ---- Arguments (FR-MTH-004) ----

    [TestMethod]
    public void NewStructure_OwnsItsArguments_NeverNull_AndEmpty()
    {
        foreach ((MathNode node, int count) in NewStructures())
        {
            MathArgument[] arguments = [.. ArgumentsOf(node)];

            Assert.HasCount(count, arguments, node.GetType().Name);
            foreach (MathArgument argument in arguments)
            {
                Assert.IsNotNull(argument);
                Assert.AreSame(node, argument.Parent, node.GetType().Name + " owns its arguments.");
                Assert.IsEmpty(argument.Nodes, "An argument may be empty.");
                Assert.IsNull(argument.ArgumentSize);
            }

            Assert.HasCount(arguments.Length, arguments.Distinct().ToArray(), "The arguments are distinct objects.");
            Assert.IsNull(node.Parent);
            Assert.IsNull(node.Presentation);
        }
    }

    [TestMethod]
    public void Argument_ReadTwice_IsTheSameObject_AndTheStructureNeverReplacesIt()
    {
        var fraction = new MathFraction();
        MathArgument numerator = fraction.Numerator;
        MathArgument denominator = fraction.Denominator;

        fraction.Numerator.Add(new MathRun("a"));
        fraction.Kind = MathFractionKind.Linear;

        Assert.AreSame(numerator, fraction.Numerator);
        Assert.AreSame(denominator, fraction.Denominator);
        Assert.AreNotSame(fraction.Numerator, fraction.Denominator);
        Assert.IsNull(typeof(MathFraction).GetProperty(nameof(MathFraction.Numerator))!.SetMethod, "An argument has no setter.");
    }

    [TestMethod]
    public void ArgumentsOfAStructure_TakeNodes_WithSingleOwnership()
    {
        var accent = new MathAccent();
        var run = new MathRun("x");
        accent.Base.Add(run);
        var other = new MathBar();

        InvalidOperationException owned = Assert.ThrowsExactly<InvalidOperationException>(() => other.Base.Add(run));

        StringAssert.Contains(owned.Message, "MathArgument");
        Assert.AreSame(accent.Base, run.Parent);
        Assert.IsEmpty(other.Base.Nodes);
    }

    [TestMethod]
    public void Structure_CannotBeInsertedTwice_NorIntoItsOwnArgument()
    {
        var zone = new MathZone();
        var fraction = new MathFraction();
        zone.Add(fraction);

        Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(fraction));
        Assert.ThrowsExactly<InvalidOperationException>(() => fraction.Numerator.Add(fraction));
        Assert.ThrowsExactly<InvalidOperationException>(() => new MathBar().Base.Add(fraction));
        Assert.AreSame(zone, fraction.Parent);
        Assert.IsEmpty(fraction.Numerator.Nodes);

        var loose = new MathFraction();
        InvalidOperationException cycle = Assert.ThrowsExactly<InvalidOperationException>(() => loose.Denominator.Add(loose));
        StringAssert.Contains(cycle.Message, "cycle");
        Assert.IsEmpty(loose.Denominator.Nodes);
    }

    // ---- Defaults reported as effective values (FR-MTH-020 to FR-MTH-028, section 5.2) ----

    [TestMethod]
    public void Accent_DeclaresNothing_AndReportsTheDefaultCharacter()
    {
        var accent = new MathAccent();

        Assert.IsNull(accent.Character);
        Assert.AreEqual("\u0302", accent.EffectiveCharacter);

        accent.Character = "\u00B4";
        Assert.AreEqual("\u00B4", accent.EffectiveCharacter, "A spacing accent is allowed as well as a combining one.");

        accent.Character = string.Empty;
        Assert.AreEqual(string.Empty, accent.Character);
        Assert.AreEqual(string.Empty, accent.EffectiveCharacter, "The empty string declares no accent character at all.");

        accent.Character = null;
        Assert.AreEqual("\u0302", accent.EffectiveCharacter);
    }

    [TestMethod]
    public void Bar_DefaultsToBelowTheBase()
    {
        var bar = new MathBar();

        Assert.IsNull(bar.Position);
        Assert.AreEqual(MathVerticalPosition.Bottom, bar.EffectivePosition);
        bar.Position = MathVerticalPosition.Top;
        Assert.AreEqual(MathVerticalPosition.Top, bar.EffectivePosition);
    }

    [TestMethod]
    public void BorderBox_HasEightFlags_AllOffByDefault()
    {
        var box = new MathBorderBox();

        foreach (string flag in s_borderBoxFlags)
        {
            PropertyInfo declared = typeof(MathBorderBox).GetProperty(flag)!;
            PropertyInfo effective = typeof(MathBorderBox).GetProperty("Effective" + flag)!;
            Assert.IsNull(declared.GetValue(box), flag);
            Assert.AreEqual(false, effective.GetValue(box), flag);

            declared.SetValue(box, true);

            Assert.AreEqual(true, declared.GetValue(box), flag);
            Assert.AreEqual(true, effective.GetValue(box), flag);
            Assert.AreEqual(
                s_borderBoxFlags.Count(name => typeof(MathBorderBox).GetProperty(name)!.GetValue(box) is true),
                Array.IndexOf(s_borderBoxFlags, flag) + 1,
                "Each flag is independent of the others.");
        }
    }

    [TestMethod]
    public void Box_NoBreakDefaultsToOn_AndTheOtherFlagsToOff()
    {
        var box = new MathBox();

        Assert.IsNull(box.NoBreak);
        Assert.IsTrue(box.EffectiveNoBreak);
        Assert.IsFalse(box.EffectiveOperatorEmulator);
        Assert.IsFalse(box.EffectiveDifferential);
        Assert.IsFalse(box.EffectiveAlignmentPoint);
        Assert.IsNull(box.Break);

        box.NoBreak = false;
        box.OperatorEmulator = true;
        box.Differential = true;
        box.AlignmentPoint = true;

        Assert.IsFalse(box.EffectiveNoBreak);
        Assert.IsTrue(box.EffectiveOperatorEmulator);
        Assert.IsTrue(box.EffectiveDifferential);
        Assert.IsTrue(box.EffectiveAlignmentPoint);
    }

    [TestMethod]
    public void Box_HoldsAManualBreak_WithAlignAtOneTo255()
    {
        var box = new MathBox();

        box.Break = new MathBreak(255);
        Assert.AreEqual(255, box.Break!.AlignAt);
        box.Break = new MathBreak(null);
        Assert.IsNull(box.Break.AlignAt, "A break without m:alnAt is a break.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathBreak(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new MathBreak(256));
        box.Break = null;
        Assert.IsNull(box.Break);
    }

    [TestMethod]
    public void Delimiter_DefaultsToParenthesesWithABarSeparator_GrowingAndCentered()
    {
        var delimiter = new MathDelimiter();

        Assert.IsNull(delimiter.BeginCharacter);
        Assert.IsNull(delimiter.SeparatorCharacter);
        Assert.IsNull(delimiter.EndCharacter);
        Assert.IsNull(delimiter.Grow);
        Assert.IsNull(delimiter.Shape);
        Assert.AreEqual("(", delimiter.EffectiveBeginCharacter);
        Assert.AreEqual("|", delimiter.EffectiveSeparatorCharacter);
        Assert.AreEqual(")", delimiter.EffectiveEndCharacter);
        Assert.IsTrue(delimiter.EffectiveGrow);
        Assert.AreEqual(MathDelimiterShape.Centered, delimiter.EffectiveShape);
    }

    [TestMethod]
    public void Delimiter_EmptyStringMeansNoCharacter_AndIsNotTheDefault()
    {
        var delimiter = new MathDelimiter { BeginCharacter = string.Empty, EndCharacter = string.Empty, SeparatorCharacter = string.Empty };

        Assert.AreEqual(string.Empty, delimiter.EffectiveBeginCharacter);
        Assert.AreEqual(string.Empty, delimiter.EffectiveSeparatorCharacter);
        Assert.AreEqual(string.Empty, delimiter.EffectiveEndCharacter);

        delimiter.BeginCharacter = null;
        Assert.AreEqual("(", delimiter.EffectiveBeginCharacter);
    }

    [TestMethod]
    public void EquationArray_DefaultsToCenteredSingleSpacing()
    {
        var array = new MathEquationArray();

        Assert.IsNull(array.BaseJustification);
        Assert.IsNull(array.MaximumDistribution);
        Assert.IsNull(array.ObjectDistribution);
        Assert.IsNull(array.RowSpacingRule);
        Assert.IsNull(array.RowSpacing);
        Assert.AreEqual(MathVerticalAlignment.Center, array.EffectiveBaseJustification);
        Assert.IsFalse(array.EffectiveMaximumDistribution);
        Assert.IsFalse(array.EffectiveObjectDistribution);
        Assert.AreEqual(MathSpacingRule.Single, array.EffectiveRowSpacingRule);
        Assert.AreEqual(0, array.EffectiveRowSpacing);
    }

    [TestMethod]
    public void EquationArray_RowSpacing_RefusesNegativeValues()
    {
        var array = new MathEquationArray { RowSpacing = 0 };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RowSpacing = -1);

        Assert.AreEqual(0, array.RowSpacing);
        array.RowSpacing = int.MaxValue;
        Assert.AreEqual(int.MaxValue, array.EffectiveRowSpacing);
    }

    [TestMethod]
    public void Fraction_HasFourKinds_AndDefaultsToBar()
    {
        var fraction = new MathFraction();

        Assert.IsNull(fraction.Kind);
        Assert.AreEqual(MathFractionKind.Bar, fraction.EffectiveKind);
        foreach (MathFractionKind kind in new[] { MathFractionKind.Bar, MathFractionKind.Skewed, MathFractionKind.Linear, MathFractionKind.NoBar })
        {
            fraction.Kind = kind;
            Assert.AreEqual(kind, fraction.Kind);
            Assert.AreEqual(kind, fraction.EffectiveKind);
        }
    }

    [TestMethod]
    public void Function_HasANameAndABase_AndNoProperty()
    {
        var function = new MathFunction();

        function.Name.Add(new MathRun("sin"));
        function.Base.Add(new MathRun("x"));

        Assert.AreEqual("sin", ((MathRun)function.Name.Nodes[0]).Text);
        Assert.AreEqual("x", ((MathRun)function.Base.Nodes[0]).Text);
        Assert.AreNotSame(function.Name, function.Base);
        Assert.IsEmpty(
            typeof(MathFunction).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(static property => property.PropertyType != typeof(MathArgument)),
            "A function declares no property of its own.");
    }

    [TestMethod]
    public void GroupCharacter_DefaultsToABraceBelowWithTheBaseOnTop()
    {
        var group = new MathGroupCharacter();

        Assert.IsNull(group.Character);
        Assert.IsNull(group.Position);
        Assert.IsNull(group.VerticalJustification);
        Assert.AreEqual("\u23DF", group.EffectiveCharacter);
        Assert.AreEqual(MathVerticalPosition.Bottom, group.EffectivePosition);
        Assert.AreEqual(MathVerticalPosition.Top, group.EffectiveVerticalJustification);

        group.Character = "\u23DE";
        group.Position = MathVerticalPosition.Top;
        group.VerticalJustification = MathVerticalPosition.Bottom;

        Assert.AreEqual("\u23DE", group.EffectiveCharacter);
        Assert.AreEqual(MathVerticalPosition.Top, group.EffectivePosition);
        Assert.AreEqual(MathVerticalPosition.Bottom, group.EffectiveVerticalJustification);
    }

    // ---- Unknown tokens of the enumerations ----

    private static void AssertEnumProperty<TEnum>(
        Func<TEnum?> get,
        Action<TEnum?> set,
        Func<string?> token,
        Action<string> setToken,
        Func<TEnum> effective,
        TEnum defaultValue,
        TEnum other)
        where TEnum : struct, Enum
    {
        TEnum unknown = Enum.GetValues<TEnum>().Last();
        Assert.AreEqual("Unknown", unknown.ToString());
        Assert.IsNull(get());
        Assert.IsNull(token());
        Assert.AreEqual(defaultValue, effective());

        set(other);
        Assert.AreEqual(other, get());
        Assert.AreEqual(other, effective());
        Assert.IsNotNull(token(), "A declared member has its schema token.");

        set(null);
        Assert.IsNull(get());
        Assert.IsNull(token());

        Assert.ThrowsExactly<ArgumentException>(() => set(unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => set((TEnum)Enum.ToObject(typeof(TEnum), 99)));
        Assert.IsNull(get(), "A refused value changes nothing.");

        setToken("odd-token");
        Assert.AreEqual(unknown, get());
        Assert.AreEqual("odd-token", token());
        Assert.AreEqual(defaultValue, effective(), "An unknown token is laid out as the default.");

        set(unknown);
        Assert.AreEqual("odd-token", token(), "A copy of the value read from the property can be written back.");

        set(other);
        Assert.AreEqual(other, get());
        Assert.AreNotEqual("odd-token", token());

        Assert.ThrowsExactly<ArgumentException>(() => setToken(string.Empty));
        Assert.ThrowsExactly<ArgumentNullException>(() => setToken(null!));
    }

    [TestMethod]
    public void BarPosition_KeepsAnUnknownToken()
    {
        var bar = new MathBar();

        AssertEnumProperty(() => bar.Position, v => bar.Position = v, () => bar.PositionToken, bar.SetPositionFromToken, () => bar.EffectivePosition, MathVerticalPosition.Bottom, MathVerticalPosition.Top);
    }

    [TestMethod]
    public void DelimiterShape_KeepsAnUnknownToken()
    {
        var delimiter = new MathDelimiter();

        AssertEnumProperty(() => delimiter.Shape, v => delimiter.Shape = v, () => delimiter.ShapeToken, delimiter.SetShapeFromToken, () => delimiter.EffectiveShape, MathDelimiterShape.Centered, MathDelimiterShape.Match);
    }

    [TestMethod]
    public void EquationArrayEnumerations_KeepUnknownTokens()
    {
        var array = new MathEquationArray();

        AssertEnumProperty(() => array.BaseJustification, v => array.BaseJustification = v, () => array.BaseJustificationToken, array.SetBaseJustificationFromToken, () => array.EffectiveBaseJustification, MathVerticalAlignment.Center, MathVerticalAlignment.Bottom);
        AssertEnumProperty(() => array.RowSpacingRule, v => array.RowSpacingRule = v, () => array.RowSpacingRuleToken, array.SetRowSpacingRuleFromToken, () => array.EffectiveRowSpacingRule, MathSpacingRule.Single, MathSpacingRule.Multiple);
    }

    [TestMethod]
    public void FractionKind_KeepsAnUnknownToken()
    {
        var fraction = new MathFraction();

        AssertEnumProperty(() => fraction.Kind, v => fraction.Kind = v, () => fraction.KindToken, fraction.SetKindFromToken, () => fraction.EffectiveKind, MathFractionKind.Bar, MathFractionKind.NoBar);
    }

    [TestMethod]
    public void GroupCharacterPositions_KeepUnknownTokens()
    {
        var group = new MathGroupCharacter();

        AssertEnumProperty(() => group.Position, v => group.Position = v, () => group.PositionToken, group.SetPositionFromToken, () => group.EffectivePosition, MathVerticalPosition.Bottom, MathVerticalPosition.Top);
        AssertEnumProperty(() => group.VerticalJustification, v => group.VerticalJustification = v, () => group.VerticalJustificationToken, group.SetVerticalJustificationFromToken, () => group.EffectiveVerticalJustification, MathVerticalPosition.Top, MathVerticalPosition.Bottom);
    }

    [TestMethod]
    public void Tokens_AreTheSchemaTokens()
    {
        var bar = new MathBar { Position = MathVerticalPosition.Bottom };
        var fraction = new MathFraction { Kind = MathFractionKind.NoBar };
        var delimiter = new MathDelimiter { Shape = MathDelimiterShape.Match };
        var array = new MathEquationArray { BaseJustification = MathVerticalAlignment.Bottom, RowSpacingRule = MathSpacingRule.Exactly };

        Assert.AreEqual("bot", bar.PositionToken);
        Assert.AreEqual("noBar", fraction.KindToken);
        Assert.AreEqual("match", delimiter.ShapeToken);
        Assert.AreEqual("bot", array.BaseJustificationToken);
        Assert.AreEqual("3", array.RowSpacingRuleToken);
    }

    // ---- Characters (ST_Char) ----

    [TestMethod]
    public void Characters_AreOneCodePointOrEmpty()
    {
        var accent = new MathAccent();
        var delimiter = new MathDelimiter();
        var group = new MathGroupCharacter();

        accent.Character = "\U0001D6FC";
        Assert.AreEqual("\U0001D6FC", accent.Character, "A character outside the BMP is one code point.");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "ab");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "a\u0301");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\uD800");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\uDC00x");
        Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "\u0001");
        Assert.AreEqual("\U0001D6FC", accent.Character, "A refused value changes nothing.");

        Assert.ThrowsExactly<ArgumentException>(() => delimiter.BeginCharacter = "((");
        Assert.ThrowsExactly<ArgumentException>(() => delimiter.SeparatorCharacter = "||");
        Assert.ThrowsExactly<ArgumentException>(() => delimiter.EndCharacter = "))");
        Assert.ThrowsExactly<ArgumentException>(() => group.Character = "\u23DF\u23DF");
        Assert.IsNull(delimiter.BeginCharacter);
        Assert.IsNull(group.Character);
    }

    // ---- Delimiter and equation array arguments (FR-MTH-073) ----

    [TestMethod]
    public void Delimiter_AlwaysKeepsOneArgument_AddAndRemoveKeepTheOrder()
    {
        var delimiter = new MathDelimiter();
        MathArgument first = delimiter.Arguments[0];
        first.Add(new MathRun("a"));

        MathArgument second = delimiter.AddArgument();
        MathArgument third = delimiter.AddArgument();
        second.Add(new MathRun("b"));

        CollectionAssert.AreEqual(new[] { first, second, third }, delimiter.Arguments.ToArray());
        Assert.IsTrue(delimiter.Arguments.All(argument => ReferenceEquals(argument.Parent, delimiter)));

        delimiter.RemoveArgumentAt(1);

        CollectionAssert.AreEqual(new[] { first, third }, delimiter.Arguments.ToArray());
        Assert.IsNull(second.Parent, "The removed argument is detached.");
        Assert.HasCount(1, second.Nodes, "It keeps its content.");

        delimiter.RemoveArgumentAt(1);
        InvalidOperationException last = Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0));

        StringAssert.Contains(last.Message, "at least one");
        Assert.HasCount(1, delimiter.Arguments);
        Assert.AreSame(first, delimiter.Arguments[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => delimiter.RemoveArgumentAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => delimiter.RemoveArgumentAt(1));
    }

    [TestMethod]
    public void EquationArray_AlwaysKeepsOneRow_InsertAndRemoveKeepTheOrder()
    {
        var array = new MathEquationArray();
        MathArgument first = array.Rows[0];

        MathArgument last = array.InsertRow(1);
        MathArgument middle = array.InsertRow(1);
        MathArgument top = array.InsertRow(0);

        CollectionAssert.AreEqual(new[] { top, first, middle, last }, array.Rows.ToArray());
        Assert.IsTrue(array.Rows.All(row => ReferenceEquals(row.Parent, array)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(5));

        array.RemoveRowAt(0);
        array.RemoveRowAt(0);
        array.RemoveRowAt(1);

        Assert.HasCount(1, array.Rows);
        Assert.AreSame(middle, array.Rows[0]);
        Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RemoveRowAt(1));
        Assert.IsNull(first.Parent);
    }

    [TestMethod]
    public void DelimiterAndEquationArray_EditingArguments_RecordsOneChangeEach()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var delimiter = new MathDelimiter();
        var array = new MathEquationArray();
        zone.Add(delimiter);
        zone.Add(array);

        AssertOneChange(presentation, body, () => delimiter.AddArgument());
        AssertOneChange(presentation, body, () => delimiter.RemoveArgumentAt(0));
        AssertOneChange(presentation, body, () => array.InsertRow(0));
        AssertOneChange(presentation, body, () => array.RemoveRowAt(1));

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.RemoveArgumentAt(0)));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => array.RemoveRowAt(0)));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.InsertRow(9)));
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
    public void ChangingAnArgument_OfAStructureInABody_RecordsOneChange()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var fraction = new MathFraction();
        zone.Add(fraction);

        AssertOneChange(presentation, body, () => fraction.Numerator.Add(new MathRun("1")));
        AssertOneChange(presentation, body, () => fraction.Denominator.ArgumentSize = -1);
        AssertOneChange(presentation, body, () => fraction.Numerator.RemoveAt(0));
        Assert.AreSame(presentation, fraction.Numerator.Presentation);
    }

    [TestMethod]
    public void RefusedValues_ChangeNothing()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var accent = new MathAccent();
        var array = new MathEquationArray();
        var fraction = new MathFraction();
        zone.Add(accent);
        zone.Add(array);
        zone.Add(fraction);

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => accent.Character = "xy"));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => array.RowSpacing = -5));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentException>(() => fraction.Kind = MathFractionKind.Unknown));
        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fraction.Kind = (MathFractionKind)42));
    }

    // ---- Control properties (FR-MTH-006) ----

    [TestMethod]
    public void ControlProperties_AreCreatedOnDemand_AndStayTheSameObject()
    {
        foreach ((MathNode node, _) in NewStructures())
        {
            Assert.IsNull(node.ControlPropertiesOrNull, node.GetType().Name + " has none until they are read.");

            RunProperties properties = node.ControlProperties!;

            Assert.IsNotNull(properties);
            Assert.AreSame(node, properties.Parent);
            Assert.AreSame(properties, node.ControlProperties);
            Assert.AreSame(properties, node.ControlPropertiesOrNull);
            Assert.IsNull(properties.Bold, "New control properties declare nothing.");
        }
    }

    [TestMethod]
    public void ControlProperties_OfAnAttachedStructure_AreVersionedWithTheBody()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        var delimiter = new MathDelimiter();
        zone.Add(delimiter);

        AssertNoChange(presentation, body, () => _ = delimiter.ControlProperties);
        AssertOneChange(presentation, body, () => delimiter.ControlProperties!.Bold = true);
        AssertOneChange(presentation, body, () => delimiter.ControlProperties!.Latin = new TextFont("Cambria Math"));
        AssertNoChange(presentation, body, () => delimiter.ControlProperties!.Bold = true);
        Assert.AreSame(presentation, delimiter.ControlProperties!.Presentation);
    }

    [TestMethod]
    public void ControlProperties_OfAnArgument_AreCreatedOnDemandToo()
    {
        var accent = new MathAccent();

        Assert.IsNull(accent.Base.ControlPropertiesOrNull);
        RunProperties properties = accent.Base.ControlProperties;

        Assert.AreSame(accent.Base, properties.Parent);
        Assert.AreSame(properties, accent.Base.ControlProperties);
        Assert.IsNull(accent.ControlPropertiesOrNull, "The control properties of the argument are not those of the structure.");
    }

    // ---- Clone (FR-MTH-009) ----

    // Compares the declared values of two nodes of one kind: every property the kind declares that holds a string, a break or a value type.
    private static void AssertSameValues(MathNode original, MathNode copy)
    {
        Assert.AreEqual(original.GetType(), copy.GetType());
        foreach (PropertyInfo property in original.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            Type type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            bool isValue = type == typeof(string) || type == typeof(MathBreak) || type.IsValueType;
            if (!isValue || property.GetIndexParameters().Length > 0)
            {
                continue;
            }

            Assert.AreEqual(property.GetValue(original), property.GetValue(copy), original.GetType().Name + "." + property.Name);
        }
    }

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

        kinds[typeof(MathFunction)] = (new MathFunction(), []);
        Assert.HasCount(9, kinds, "The nine structures of this task.");
        foreach ((MathNode node, List<Action<MathNode>> changes) in kinds.Values)
        {
            foreach (Action<MathNode> change in changes)
            {
                change(node);
            }

            int index = 0;
            foreach (MathArgument argument in ArgumentsOf(node))
            {
                argument.Add(new MathRun("n" + index++));
                argument.ArgumentSize = index % 3;
            }

            node.ControlProperties!.Bold = true;
            node.Preserved.Add(Payload("keep"));

            MathNode copy = node.Clone();

            Assert.AreNotSame(node, copy);
            Assert.AreEqual(node.GetType(), copy.GetType());
            Assert.IsNull(copy.Parent);
            Assert.IsNull(copy.Presentation);
            AssertSameValues(node, copy);

            MathArgument[] originals = [.. ArgumentsOf(node)];
            MathArgument[] copies = [.. ArgumentsOf(copy)];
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
            Assert.AreSame(copy, copy.ControlProperties.Parent);
            Assert.AreEqual(1, copy.Preserved.Count);
            Assert.AreSame(node.Preserved[0], copy.Preserved[0], "Payloads are immutable, so the copy shares them.");

            // The copy is independent of the original.
            copy.ControlProperties.Bold = false;
            copies[0].Add(new MathRun("extra"));
            Assert.IsTrue(node.ControlProperties!.Bold);
            Assert.HasCount(1, originals[0].Nodes);
        }
    }

    [TestMethod]
    public void Clone_OfAStructureWithoutControlProperties_DoesNotCreateThem()
    {
        var bar = new MathBar();

        MathBar copy = bar.Clone();

        Assert.IsNull(bar.ControlPropertiesOrNull);
        Assert.IsNull(copy.ControlPropertiesOrNull);
    }

    [TestMethod]
    public void Clone_KeepsUnknownTokens()
    {
        var fraction = new MathFraction();
        fraction.SetKindFromToken("odd");
        var delimiter = new MathDelimiter();
        delimiter.SetShapeFromToken("oddShape");
        var array = new MathEquationArray();
        array.SetRowSpacingRuleFromToken("9");
        array.SetBaseJustificationFromToken("middle");

        Assert.AreEqual("odd", fraction.Clone().KindToken);
        Assert.AreEqual("oddShape", delimiter.Clone().ShapeToken);
        Assert.AreEqual("9", array.Clone().RowSpacingRuleToken);
        Assert.AreEqual("middle", array.Clone().BaseJustificationToken);
        Assert.AreEqual(MathFractionKind.Unknown, fraction.Clone().Kind);
    }

    [TestMethod]
    public void Clone_OfDelimiterAndEquationArray_CopiesEveryArgument()
    {
        var delimiter = new MathDelimiter();
        delimiter.Arguments[0].Add(new MathRun("a"));
        delimiter.AddArgument().Add(new MathRun("b"));
        delimiter.AddArgument().Add(new MathRun("c"));
        var array = new MathEquationArray();
        array.Rows[0].Add(new MathRun("r1"));
        array.InsertRow(1).Add(new MathRun("r2"));

        MathDelimiter delimiterCopy = delimiter.Clone();
        MathEquationArray arrayCopy = array.Clone();

        Assert.HasCount(3, delimiterCopy.Arguments);
        Assert.AreEqual("c", ((MathRun)delimiterCopy.Arguments[2].Nodes[0]).Text);
        Assert.HasCount(2, arrayCopy.Rows);
        Assert.AreEqual("r2", ((MathRun)arrayCopy.Rows[1].Nodes[0]).Text);
        Assert.IsTrue(delimiterCopy.Arguments.All(argument => ReferenceEquals(argument.Parent, delimiterCopy)));
        Assert.IsTrue(arrayCopy.Rows.All(row => ReferenceEquals(row.Parent, arrayCopy)));
    }

    [TestMethod]
    public void Clone_OfAnAttachedStructure_IsDetached_AndNeedsNoPresentation()
    {
        (Presentation _, TextBody _, MathZone zone) = NewAttachedZone();
        var fraction = new MathFraction { Kind = MathFractionKind.Linear };
        fraction.Numerator.Add(new MathRun("1"));
        zone.Add(fraction);

        MathFraction copy = fraction.Clone();

        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.IsNull(copy.Numerator.Presentation);
        zone.Add(copy);
        Assert.AreSame(zone, copy.Parent);
    }

    [TestMethod]
    public void Clone_ReturnsTheKindOfTheStructure()
    {
        Assert.AreEqual(typeof(MathAccent), typeof(MathAccent).GetMethod(nameof(MathNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(MathFraction), typeof(MathFraction).GetMethod(nameof(MathNode.Clone))!.ReturnType);
        Assert.AreEqual(typeof(MathEquationArray), typeof(MathEquationArray).GetMethod(nameof(MathNode.Clone))!.ReturnType);
    }
}
