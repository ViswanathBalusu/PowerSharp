// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Equations.MathStructureFixtures;

namespace PowerSharp.Tests.Equations;

/// <summary>
/// Tests of the nesting limit, the preserved node and the effective defaults of the math model (T19.01.06, FR-MTH-003, FR-MTH-008,
/// FR-MTH-009, FR-MTH-012, FR-MTH-013, chapter 19 sections 3.2, 6.1 and 8.2).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-003")]
[Requirement("FR-MTH-008")]
[Requirement("FR-MTH-009")]
[Requirement("FR-MTH-012")]
[Requirement("FR-MTH-013")]
public sealed class MathDefaultsTests
{
    private static readonly Func<MathNode>[] s_structures =
    [
        static () => new MathAccent(), static () => new MathBar(), static () => new MathBorderBox(), static () => new MathBox(),
        static () => new MathDelimiter(), static () => new MathEquationArray(), static () => new MathFraction(), static () => new MathFunction(),
        static () => new MathGroupCharacter(), static () => new MathLowerLimit(), static () => new MathUpperLimit(), static () => new MathMatrix(1, 1),
        static () => new MathNary(), static () => new MathPhantom(), static () => new MathRadical(), static () => new MathPreSubSuperscript(),
        static () => new MathSubscript(), static () => new MathSuperscript(), static () => new MathSubSuperscript(),
    ];

    // ---- Fixtures ----

    private static PreservedMathNode NewPreserved(string name = "unknown")
    {
        return new PreservedMathNode(Payload(name));
    }

    /// <summary>Builds a chain of nested superscripts top-down, each in the base of the previous one; returns the outermost and the innermost.</summary>
    private static (MathSuperscript Outermost, MathSuperscript Innermost) BuildChainTopDown(MathZone zone, int levels)
    {
        var outermost = new MathSuperscript();
        zone.Add(outermost);
        MathSuperscript innermost = outermost;
        for (int i = 1; i < levels; i++)
        {
            var next = new MathSuperscript();
            innermost.Base.Add(next);
            innermost = next;
        }

        return (outermost, innermost);
    }

    /// <summary>Builds a detached chain of nested superscripts bottom-up; the result is <paramref name="levels"/> levels high.</summary>
    private static MathSuperscript BuildChainBottomUp(int levels)
    {
        var node = new MathSuperscript();
        for (int i = 1; i < levels; i++)
        {
            var parent = new MathSuperscript();
            parent.Base.Add(node);
            node = parent;
        }

        return node;
    }

    // The defaults are constants; reading them through a call keeps the assertions about live values.
    private static T Live<T>(T value)
    {
        return value;
    }

    // ---- Nesting limit (FR-MTH-008) ----

    [TestMethod]
    public void Limits_HaveTheDefaultsOfSection8_2()
    {
        Assert.AreEqual(64, MathLimits.MaxNestingDepth);
        Assert.AreEqual(10_000, MathLimits.MaxMatrixCells);
        Assert.AreEqual(Live(MathLimits.MaxMatrixCells), Live(MathMatrix.MaximumCells), "The matrix cap is the limit.");
    }

    [TestMethod]
    public void Nesting_ExactlyTheLimit_IsAccepted_AndOneMoreThrowsNamingTheLimit()
    {
        var zone = new MathZone();
        (_, MathSuperscript innermost) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => innermost.Base.Add(new MathFraction()));

        StringAssert.Contains(exception.Message, "Math.MaxNestingDepth");
        StringAssert.Contains(exception.Message, "64");
        Assert.IsEmpty(innermost.Base.Nodes, "A refused insertion changes nothing.");
    }

    [TestMethod]
    public void Nesting_ARunAddsNoLevel()
    {
        var zone = new MathZone();
        (_, MathSuperscript innermost) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth);

        innermost.Base.Add(new MathRun("x"));
        innermost.Superscript.Insert(0, new MathRun("y"));

        Assert.HasCount(1, innermost.Base.Nodes);
        Assert.HasCount(1, innermost.Superscript.Nodes);
    }

    [TestMethod]
    public void Nesting_EveryKindOfStructure_CountsOneLevel_OnEveryInsertionPath()
    {
        foreach (Func<MathNode> create in s_structures)
        {
            // Depth 63 leaves room for exactly one more level.
            var open = new MathZone();
            (_, MathSuperscript room) = BuildChainTopDown(open, MathLimits.MaxNestingDepth - 1);
            MathNode accepted = create();
            room.Base.Add(accepted);
            Assert.AreSame(room.Base, accepted.Parent, accepted.GetType().Name);

            var full = new MathZone();
            (_, MathSuperscript none) = BuildChainTopDown(full, MathLimits.MaxNestingDepth);
            Assert.ThrowsExactly<InvalidOperationException>(() => none.Base.Add(create()), create().GetType().Name);
            Assert.ThrowsExactly<InvalidOperationException>(() => none.Superscript.Insert(0, create()), create().GetType().Name);
        }
    }

    [TestMethod]
    public void Nesting_APreservedNode_CountsOneLevel()
    {
        var open = new MathZone();
        (_, MathSuperscript room) = BuildChainTopDown(open, MathLimits.MaxNestingDepth - 1);
        room.Base.Add(NewPreserved());

        var full = new MathZone();
        (_, MathSuperscript none) = BuildChainTopDown(full, MathLimits.MaxNestingDepth);
        Assert.ThrowsExactly<InvalidOperationException>(() => none.Base.Add(NewPreserved()));
    }

    [TestMethod]
    public void Nesting_StructuresWithManyArguments_CheckTheirCells()
    {
        var zone = new MathZone();
        (_, MathSuperscript room) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth - 1);
        var matrix = new MathMatrix(2, 2);
        room.Base.Add(matrix);
        var delimiter = new MathDelimiter();
        room.Superscript.Add(delimiter);
        // The matrix and the delimiter sit at depth 64: their arguments take runs but no structure.
        matrix[1, 1].Add(new MathRun("a"));
        delimiter.Arguments[0].Add(new MathRun("b"));
        Assert.ThrowsExactly<InvalidOperationException>(() => matrix[1, 1].Add(new MathBar()));
        Assert.ThrowsExactly<InvalidOperationException>(() => matrix[0, 0].Insert(0, new MathFraction()));
        Assert.ThrowsExactly<InvalidOperationException>(() => delimiter.Arguments[0].Add(new MathBar()));
        var rows = new MathEquationArray();
        zone.Clear();
        (_, MathSuperscript room2) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth - 1);
        room2.Base.Add(rows);
        rows.Rows[0].Add(new MathRun("c"));
        MathArgument second = rows.InsertRow(1);
        Assert.ThrowsExactly<InvalidOperationException>(() => second.Add(new MathBar()));
        Assert.ThrowsExactly<InvalidOperationException>(() => rows.Rows[0].Add(new MathBar()));
    }

    [TestMethod]
    public void Nesting_BuiltBottomUp_RefusesTheSameInsertionAsBuiltTopDown()
    {
        MathSuperscript full = BuildChainBottomUp(MathLimits.MaxNestingDepth);
        Assert.AreEqual(MathLimits.MaxNestingDepth, MathNesting.HeightOf(full));

        var wrapper = new MathSuperscript();
        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => wrapper.Base.Add(full));

        StringAssert.Contains(exception.Message, "Math.MaxNestingDepth");
        Assert.IsNull(full.Parent, "A refused subtree stays detached and can be inserted elsewhere.");
        var zone = new MathZone();
        zone.Add(full);
        Assert.AreSame(zone, full.Parent);
    }

    [TestMethod]
    public void Nesting_ASubtreeIsCheckedAgainstTheDepthOfItsOwner()
    {
        var zone = new MathZone();
        (_, MathSuperscript at10) = BuildChainTopDown(zone, 10);
        MathSuperscript fits = BuildChainBottomUp(MathLimits.MaxNestingDepth - 10);
        MathSuperscript tooTall = BuildChainBottomUp(MathLimits.MaxNestingDepth - 9);

        Assert.ThrowsExactly<InvalidOperationException>(() => at10.Base.Add(tooTall));
        at10.Base.Add(fits);

        Assert.AreEqual(MathLimits.MaxNestingDepth, MathNesting.DepthOf(MostNested(fits).Base));
    }

    [TestMethod]
    public void Nesting_RemovingAStructure_FreesItsLevels()
    {
        var zone = new MathZone();
        (_, MathSuperscript innermost) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth);
        Assert.ThrowsExactly<InvalidOperationException>(() => innermost.Base.Add(new MathBar()));

        innermost.Base.Add(new MathRun("x"));
        innermost.Base.RemoveAt(0);
        var parent = (MathSuperscript)innermost.Parent!.Parent!;
        parent.Base.RemoveAt(0);
        parent.Base.Add(new MathBar());

        Assert.HasCount(1, parent.Base.Nodes);
    }

    [TestMethod]
    public void Nesting_JoinMovesNodesOnlyWithinTheLimit()
    {
        var target = new MathZone();
        MathSuperscript full = BuildChainBottomUp(MathLimits.MaxNestingDepth);
        var source = new MathZone();
        source.Add(full);

        _ = target.Join(source);

        Assert.AreSame(target, full.Parent);
        Assert.IsEmpty(source.Nodes);
    }

    [TestMethod]
    public void Nesting_ARefusedInsertion_RecordsNothing_AndDoesNotMarkTheBodyDirty()
    {
        (Presentation presentation, TextBody body, MathZone zone) = NewAttachedZone();
        (_, MathSuperscript innermost) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth);

        AssertNoChange(presentation, body, () => Assert.ThrowsExactly<InvalidOperationException>(() => innermost.Base.Add(new MathBar())));
        AssertOneChange(presentation, body, () => innermost.Base.Add(new MathRun("x")));
    }

    [TestMethod]
    public void Nesting_AClone_OfTheDeepestTree_IsWithinTheLimit_AndDetached()
    {
        var zone = new MathZone();
        (MathSuperscript outermost, _) = BuildChainTopDown(zone, MathLimits.MaxNestingDepth);

        MathNode clone = outermost.Clone();

        Assert.IsNull(clone.Parent);
        Assert.AreEqual(MathLimits.MaxNestingDepth, MathNesting.HeightOf(clone));
        MathZone copy = zone.Clone();
        Assert.AreEqual(MathLimits.MaxNestingDepth, MathNesting.HeightOf(copy.Nodes[0]));
    }

    [TestMethod]
    public void Nesting_AHundredThousandLevelsOfInput_IsRefusedWithoutRecursion()
    {
        // A document that nests far beyond the limit is refused at level 65 without a stack that grows with the input.
        Exception? failure = null;
        int accepted = 0;
        var thread = new Thread(
            () =>
            {
                try
                {
                    var zone = new MathZone();
                    MathSuperscript current = new();
                    zone.Add(current);
                    accepted = 1;
                    for (int i = 0; i < 100_000; i++)
                    {
                        var next = new MathSuperscript();
                        try
                        {
                            current.Base.Add(next);
                        }
                        catch (InvalidOperationException)
                        {
                            return;
                        }

                        current = next;
                        accepted++;
                    }
                }
                catch (Exception exception)
                {
                    failure = exception;
                }
            },
            maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        Assert.IsNull(failure);
        Assert.AreEqual(MathLimits.MaxNestingDepth, accepted);
    }

    [TestMethod]
    public void Nesting_SingleOwnership_IsCheckedBeforeTheLimit()
    {
        var zone = new MathZone();
        var fraction = new MathFraction();
        zone.Add(fraction);

        InvalidOperationException exception = Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(fraction));

        StringAssert.Contains(exception.Message, "owned by");
    }

    private static MathSuperscript MostNested(MathSuperscript outer)
    {
        MathSuperscript current = outer;
        while (current.Base.Nodes.Count > 0)
        {
            current = (MathSuperscript)current.Base.Nodes[0];
        }

        return current;
    }

    // ---- Preserved node (FR-MTH-003, FR-MTH-009, FR-MTH-012) ----

    [TestMethod]
    public void PreservedNode_HoldsItsPayload_AndHasNoControlProperties()
    {
        PreservedPayload payload = Payload("future");

        var node = new PreservedMathNode(payload);

        Assert.AreSame(payload, node.Payload);
        Assert.AreEqual("<x:future xmlns:x=\"urn:example:math\"/>", node.Payload.Text, "The content is the XML exactly as read.");
        Assert.IsNull(node.ControlProperties);
        Assert.IsNull(node.Parent);
        Assert.IsFalse(node.HasPreserved);
    }

    [TestMethod]
    public void PreservedNode_RefusesBinaryAttributeAndMissingPayloads()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => new PreservedMathNode(null!));
        var binary = PreservedPayload.CreateRecord(PreservedAnchor.BeforeChild(0), "record", new byte[] { 1, 2, 3 });
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedMathNode(binary));
        var attribute = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Attribute,
            PreservedAnchor.Attributes,
            "urn:example:math",
            "flag",
            "1",
            prefix: "x");
        Assert.ThrowsExactly<ArgumentException>(() => new PreservedMathNode(attribute));
    }

    [TestMethod]
    public void PreservedNode_CannotBeCreatedOutsideTheAssembly_AndIsSealed()
    {
        Type type = typeof(PreservedMathNode);

        Assert.IsTrue(type.IsSealed);
        Assert.IsTrue(type.IsSubclassOf(typeof(MathNode)));
        Assert.IsEmpty(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance), "Only format readers create preserved nodes.");
    }

    [TestMethod]
    public void MathNode_IsClosedToTheTwentyKindsAndThePreservedNode()
    {
        Type[] kinds =
        [
            .. typeof(MathNode).Assembly.GetTypes()
                .Where(static t => t != typeof(MathNode) && typeof(MathNode).IsAssignableFrom(t))
                .OrderBy(static t => t.Name, StringComparer.Ordinal),
        ];

        Assert.HasCount(21, kinds, "19 structures, the run and the preserved node (FR-MTH-003).");
        Assert.Contains(typeof(PreservedMathNode), kinds);
        Assert.IsTrue(kinds.All(static t => t.IsSealed));
    }

    [TestMethod]
    public void PreservedNode_InAZoneAndAnArgument_KeepsItsPosition_AndFollowsSingleOwnership()
    {
        var zone = new MathZone();
        var first = new MathRun("a");
        PreservedMathNode preserved = NewPreserved();
        var fraction = new MathFraction();
        zone.Add(first);
        zone.Add(preserved);
        zone.Add(fraction);
        PreservedMathNode inArgument = NewPreserved("inner");
        fraction.Numerator.Add(new MathRun("n"));
        fraction.Numerator.Insert(0, inArgument);

        CollectionAssert.AreEqual(new MathNode[] { first, preserved, fraction }, zone.Nodes.ToArray());
        Assert.AreSame(fraction.Numerator, inArgument.Parent);
        Assert.IsInstanceOfType<PreservedMathNode>(fraction.Numerator.Nodes[0]);
        Assert.ThrowsExactly<InvalidOperationException>(() => zone.Add(preserved));
        Assert.ThrowsExactly<InvalidOperationException>(() => fraction.Denominator.Add(inArgument));
    }

    [TestMethod]
    public void PreservedNode_Clone_IsDetached_SharesThePayload_AndKeepsPreservedContent()
    {
        var node = new PreservedMathNode(Payload("first"));
        node.Preserved.Add(Payload("note"));
        var zone = new MathZone();
        zone.Add(node);

        PreservedMathNode clone = node.Clone();

        Assert.AreNotSame(node, clone);
        Assert.IsNull(clone.Parent);
        Assert.AreSame(node.Payload, clone.Payload, "Payloads are immutable, so a copy shares them.");
        Assert.IsTrue(clone.HasPreserved);
        Assert.HasCount(1, clone.Preserved);
        MathZone zoneCopy = zone.Clone();
        Assert.IsInstanceOfType<PreservedMathNode>(zoneCopy.Nodes[0]);
        Assert.AreNotSame(node, zoneCopy.Nodes[0]);
    }

    [TestMethod]
    public void PreservedNode_ClonedWithItsStructure_RoundTripsTheRawContent()
    {
        var fraction = new MathFraction();
        PreservedMathNode inner = NewPreserved("x");
        fraction.Denominator.Add(inner);

        MathFraction clone = fraction.Clone();

        var copied = (PreservedMathNode)clone.Denominator.Nodes[0];
        Assert.AreEqual(inner.Payload.Text, copied.Payload.Text);
        Assert.AreEqual(inner.Payload.NamespaceUri, copied.Payload.NamespaceUri);
        Assert.AreEqual(inner.Payload.LocalName, copied.Payload.LocalName);
    }

    // ---- Effective defaults (FR-MTH-013, section 6.1) ----

    [TestMethod]
    public void Defaults_AreTheValuesOfSection6_1()
    {
        Assert.AreEqual("Cambria Math", MathDefaults.MathFont);
        Assert.AreEqual(MathBinaryBreak.Before, Live(MathDefaults.BreakOnBinaryOperator));
        Assert.IsFalse(Live(MathDefaults.SmallFractions));
        Assert.AreEqual(0, MathDefaults.LeftMargin);
        Assert.AreEqual(0, MathDefaults.RightMargin);
        Assert.AreEqual(0, MathDefaults.PreSpacing);
        Assert.AreEqual(0, MathDefaults.PostSpacing);
        Assert.AreEqual(0, MathDefaults.InterSpacing);
        Assert.AreEqual(0, MathDefaults.IntraSpacing);
        Assert.IsTrue(Live(MathDefaults.DisplayDefault));
        Assert.AreEqual(MathJustification.CenterGroup, Live(MathDefaults.Justification));
        Assert.AreEqual(1440, MathDefaults.WrapIndent);
        Assert.AreEqual(0, MathDefaults.ArgumentSize);
    }

    [TestMethod]
    public void Paragraph_EffectiveJustification_IsCenterGroup_UnlessDeclared()
    {
        var paragraph = new MathParagraph();

        Assert.IsNull(paragraph.Justification);
        Assert.AreEqual(MathJustification.CenterGroup, paragraph.EffectiveJustification);

        paragraph.Justification = MathJustification.Right;
        Assert.AreEqual(MathJustification.Right, paragraph.EffectiveJustification);

        paragraph.Justification = null;
        Assert.AreEqual(MathJustification.CenterGroup, paragraph.EffectiveJustification);

        paragraph.SetJustificationFromToken("sideways");
        Assert.AreEqual(MathJustification.Unknown, paragraph.Justification);
        Assert.AreEqual(MathJustification.CenterGroup, paragraph.EffectiveJustification, "An unknown token resolves to the default.");
    }

    [TestMethod]
    public void Argument_EffectiveArgumentSize_IsZero_UnlessDeclared()
    {
        var fraction = new MathFraction();

        Assert.IsNull(fraction.Numerator.ArgumentSize);
        Assert.AreEqual(0, fraction.Numerator.EffectiveArgumentSize);

        fraction.Numerator.ArgumentSize = -1;
        Assert.AreEqual(-1, fraction.Numerator.EffectiveArgumentSize);
        Assert.AreEqual(0, fraction.Denominator.EffectiveArgumentSize);
    }

    [TestMethod]
    public void NaryLimitLocation_DependsOnTheOperator()
    {
        // The integral operators U+222B to U+2233 and U+2A0B to U+2A1C take sub and superscript limits, every other one under and over.
        for (int c = 0x2200; c <= 0x2A30; c++)
        {
            string text = char.ConvertFromUtf32(c);
            bool integral = (c >= 0x222B && c <= 0x2233) || (c >= 0x2A0B && c <= 0x2A1C);
            MathLimitLocation expected = integral ? MathLimitLocation.SubSuperscript : MathLimitLocation.UnderOver;

            Assert.AreEqual(expected, MathDefaults.NaryLimitLocation(text), "U+" + c.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            Assert.AreEqual(expected, new MathNary { Operator = text }.EffectiveLimitLocation);
        }

        Assert.AreEqual(MathLimitLocation.SubSuperscript, MathDefaults.NaryLimitLocation(null), "The default operator is an integral.");
        Assert.AreEqual(MathLimitLocation.UnderOver, MathDefaults.NaryLimitLocation(string.Empty), "No glyph is no integral.");
        Assert.AreEqual(MathLimitLocation.SubSuperscript, new MathNary().EffectiveLimitLocation);
        Assert.AreEqual(MathLimitLocation.UnderOver, new MathNary { Operator = "\u2211" }.EffectiveLimitLocation);
        Assert.AreEqual(MathLimitLocation.SubSuperscript, new MathNary { Operator = "\u2211", LimitLocation = MathLimitLocation.SubSuperscript }.EffectiveLimitLocation);
    }

    [TestMethod]
    public void EveryDeclaredNullableProperty_OfAStructure_HasAnEffectiveValue()
    {
        var context = new NullabilityInfoContext();
        var missing = new List<string>();
        foreach (Func<MathNode> create in s_structures)
        {
            Type type = create().GetType();
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                bool nullableValue = Nullable.GetUnderlyingType(property.PropertyType) is not null;
                bool nullableString = property.PropertyType == typeof(string) && context.Create(property).WriteState == NullabilityState.Nullable;
                if (property.GetSetMethod() is null || !(nullableValue || nullableString))
                {
                    continue;
                }

                PropertyInfo? effective = type.GetProperty("Effective" + property.Name, BindingFlags.Public | BindingFlags.Instance);
                Type expected = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                if (effective is null || effective.PropertyType != expected)
                {
                    missing.Add(type.Name + "." + property.Name);
                }
            }
        }

        Assert.IsEmpty(missing, "Declared properties without an effective value: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void RunFormatting_ARunCreatedByTheApplication_UsesTheMathFont()
    {
        var run = new MathRun("x");

        MathRunFormatting formatting = MathDefaults.ResolveRunFormatting(run, new InheritedRunFormatting("Calibri", Length.FromPoints(18), true, true));

        Assert.AreEqual("Cambria Math", formatting.Typeface, "The run declares the math font, which wins over the chain.");
        Assert.AreEqual(Length.FromPoints(18), formatting.Size);
        Assert.IsTrue(formatting.Bold);
        Assert.IsTrue(formatting.Italic);
    }

    [TestMethod]
    public void RunFormatting_ARunFromAFileWithoutProperties_TakesEverythingFromTheChain()
    {
        var run = MathRun.CreateFromFile("x", null);

        MathRunFormatting formatting = MathDefaults.ResolveRunFormatting(run, new InheritedRunFormatting("Calibri", Length.FromPoints(14), false, true));

        Assert.AreEqual(new MathRunFormatting("Calibri", Length.FromPoints(14), false, true), formatting);
    }

    [TestMethod]
    public void RunFormatting_TheRunsOwnProperties_AreTheDeclaredLevel_AndWinPerProperty()
    {
        var declared = new RunProperties { Size = Length.FromPoints(24), Bold = false, Latin = new TextFont("STIX Two Math") };
        var run = MathRun.CreateFromFile("x", declared);

        MathRunFormatting formatting = MathDefaults.ResolveRunFormatting(run, new InheritedRunFormatting("Calibri", Length.FromPoints(14), true, true));

        Assert.AreEqual("STIX Two Math", formatting.Typeface);
        Assert.AreEqual(Length.FromPoints(24), formatting.Size);
        Assert.IsFalse(formatting.Bold, "A declared false is not inherited.");
        Assert.IsTrue(formatting.Italic, "Italic is not declared, so the chain decides.");
    }

    [TestMethod]
    public void RunFormatting_WithoutAnyValue_FallsBackToTheMathFont_AndPlainText()
    {
        var run = MathRun.CreateFromFile("x", new RunProperties { Latin = new TextFont(string.Empty) });

        MathRunFormatting formatting = MathDefaults.ResolveRunFormatting(run, default);

        Assert.AreEqual("Cambria Math", formatting.Typeface, "An empty typeface names no font.");
        Assert.IsNull(formatting.Size);
        Assert.IsFalse(formatting.Bold);
        Assert.IsFalse(formatting.Italic);
        Assert.ThrowsExactly<ArgumentNullException>(() => MathDefaults.ResolveRunFormatting(null!, default));
    }
}
