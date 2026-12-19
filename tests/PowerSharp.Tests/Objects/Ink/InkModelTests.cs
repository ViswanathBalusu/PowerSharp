// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects;

/// <summary>
/// Tests of the ink model: ink and ink-actions shapes, traces, points and brushes (T15.12.01, FR-MED-180, FR-MED-184,
/// IR-MED-002, IR-MED-006).
/// </summary>
/// <remarks>Lengths are written as EMU: 1 cm is 360,000 EMU, so 0.5 mm is 18,000 EMU.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-180")]
[Requirement("FR-MED-184")]
[Requirement("IR-MED-002")]
[Requirement("IR-MED-006")]
public sealed class InkModelTests
{
    private const string InkRelationship = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml";
    private const string P14Namespace = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private static readonly float[] s_badPressures = [float.NaN, float.PositiveInfinity, float.NegativeInfinity, -0.001f];
    private static readonly Guid s_seed = new("7c1e4a52-90b3-4d68-b5f1-2a3c4d5e6f70");

    // ---- Fixtures ----

    private static PartReference NewTarget()
    {
        return new PartReference("rId9", InkRelationship, "/ppt/ink/ink1.xml", "application/inkml+xml");
    }

    private static PreservedPayload NewContent()
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            P14Namespace,
            "contentPart",
            "<p14:contentPart xmlns:p14=\"" + P14Namespace + "\"/>",
            prefix: "p14");
    }

    private static InkBrush Pen(
        string? id = "b0",
        byte red = 0,
        long width = 18_000,
        int transparency = 0,
        bool highlighter = false,
        InkEffect effect = InkEffect.None,
        string? rawEffect = null)
    {
        return new InkBrush(
            id,
            ColorSpec.FromSrgb(red, 0, 0),
            new Length(width),
            new Length(width),
            InkTip.Ellipse,
            new Ratio(transparency),
            highlighter,
            IgnorePressure: false,
            FitToCurve: true,
            AntiAliased: true,
            effect,
            rawEffect);
    }

    private static InkPoint[] Points(params (long X, long Y)[] coordinates)
    {
        return [.. coordinates.Select(static c => new InkPoint(new Length(c.X), new Length(c.Y), null, null))];
    }

    private static (Presentation Presentation, ShapeTree Tree) NewTree()
    {
        var presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
        var tree = new ShapeTree();
        tree.AttachTo(presentation);
        return (presentation, tree);
    }

    private static void AssertOneChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before + 1, presentation.Version);
    }

    private static void AssertNoChange(Presentation presentation, Action mutation)
    {
        long before = presentation.Version;
        mutation();
        Assert.AreEqual(before, presentation.Version);
    }

    // ---- Hierarchy (FR-MED-180, IR-MED-002, IR-MED-006) ----

    [TestMethod]
    public void InkShapes_AreSealedContentParts_WithoutPublicConstructors()
    {
        foreach (Type type in new[] { typeof(InkShape), typeof(InkActionsShape) })
        {
            Assert.IsTrue(type.IsPublic, type.Name);
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.AreEqual(typeof(ContentPart), type.BaseType, type.Name);
            Assert.AreEqual(0, type.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Length, type.Name);
            Assert.AreEqual(0, type.GetInterfaces().Length, type.Name);
        }
    }

    [TestMethod]
    public void ValueTypes_AreImmutableRecords()
    {
        Assert.IsTrue(typeof(InkPoint).IsValueType);
        Assert.IsTrue(typeof(InkPoint).IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute), inherit: false));
        Assert.IsTrue(typeof(IEquatable<InkPoint>).IsAssignableFrom(typeof(InkPoint)));

        foreach (Type type in new[] { typeof(InkBrush), typeof(InkTrace) })
        {
            Assert.IsTrue(type.IsSealed, type.Name);
            Assert.IsNotNull(type.GetMethod("<Clone>$"), type.Name + " is a record.");
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static p => p.DeclaringType != null && p.Name != "EqualityContract"))
            {
                // Every property is init-only: its setter carries the IsExternalInit modifier.
                Type[] modifiers = property.SetMethod!.ReturnParameter.GetRequiredCustomModifiers();
                Assert.IsTrue(modifiers.Any(static m => m.Name == "IsExternalInit"), type.Name + "." + property.Name);
            }
        }
    }

    [TestMethod]
    public void Kinds_AreInkAndInkActions()
    {
        PartReference target = NewTarget();
        var ink = new InkShape(target);
        var actions = new InkActionsShape(target, NewContent());

        Assert.AreEqual(ShapeKind.Ink, ink.Kind);
        Assert.AreEqual(ShapeKind.InkActions, actions.Kind);
        Assert.AreSame(target, ink.Target);
        Assert.AreSame(target, actions.Target);
    }

    // ---- Brush (FR-MED-184) ----

    [TestMethod]
    public void Brush_ModelsEveryProperty_AndComparesByValue()
    {
        InkBrush brush = Pen("b7", red: 0xE0, width: 36_000, transparency: 50_000, highlighter: true, effect: InkEffect.Unknown, rawEffect: "glow");

        Assert.AreEqual("b7", brush.Id);
        Assert.AreEqual(ColorSpec.FromSrgb(0xE0, 0, 0), brush.Color);
        Assert.AreEqual(36_000L, brush.Width.Emu);
        Assert.AreEqual(36_000L, brush.Height.Emu);
        Assert.AreEqual(InkTip.Ellipse, brush.Tip);
        Assert.AreEqual(50_000, brush.Transparency.Units);
        Assert.IsTrue(brush.IsHighlighter);
        Assert.IsFalse(brush.IgnorePressure);
        Assert.IsTrue(brush.FitToCurve);
        Assert.IsTrue(brush.AntiAliased);
        Assert.AreEqual(InkEffect.Unknown, brush.Effect);
        Assert.AreEqual("glow", brush.RawEffect);

        Assert.AreEqual(brush, Pen("b7", red: 0xE0, width: 36_000, transparency: 50_000, highlighter: true, effect: InkEffect.Unknown, rawEffect: "glow"));
        Assert.AreEqual(brush.GetHashCode(), Pen("b7", red: 0xE0, width: 36_000, transparency: 50_000, highlighter: true, effect: InkEffect.Unknown, rawEffect: "glow").GetHashCode());
        Assert.AreNotEqual(brush, brush with { Tip = InkTip.Rectangle });
        Assert.AreNotEqual(brush, brush with { Color = ColorSpec.FromSrgb(1, 2, 3) });
    }

    [TestMethod]
    public void Brush_RejectsInvalidValues_InTheConstructorAndInWith()
    {
        InkBrush valid = Pen();

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = valid with { Color = null! });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Width = new Length(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Height = new Length(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Transparency = new Ratio(-1) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Transparency = new Ratio(100_001) });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Tip = (InkTip)7 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = valid with { Effect = (InkEffect)99 });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InkBrush(null, null!, Length.Zero, Length.Zero, InkTip.Ellipse, Ratio.Zero, false, false, false, false, InkEffect.None, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = Pen(width: -5));

        // The edges are valid: zero size, 0 and 100 percent transparency.
        Assert.AreEqual(0L, (valid with { Width = Length.Zero }).Width.Emu);
        Assert.AreEqual(100_000, (valid with { Transparency = Ratio.One }).Transparency.Units);
    }

    [TestMethod]
    public void InkEffect_NamesTheEightOfficeEffects_AndAnUnknownMember()
    {
        string[] expected = ["None", "Bronze", "Galaxy", "Gold", "Lava", "Ocean", "RainbowGlitter", "RoseGold", "Silver", "Unknown"];

        CollectionAssert.AreEqual(expected, Enum.GetNames<InkEffect>());
        string[] tips = ["Ellipse", "Rectangle"];
        CollectionAssert.AreEqual(tips, Enum.GetNames<InkTip>());
    }

    // ---- Trace and points ----

    [TestMethod]
    public void Trace_CopiesItsPoints_AndExposesThemReadOnly()
    {
        InkPoint[] source = [new(new Length(100), new Length(200), 0.5f, TimeSpan.FromMilliseconds(10)), new(new Length(300), new Length(400), null, null)];

        var trace = new InkTrace("t1", Pen(), source, TimeSpan.FromSeconds(1), TimeSpan.FromMilliseconds(250));
        source[0] = default;

        Assert.AreEqual("t1", trace.Id);
        Assert.AreEqual(2, trace.Points.Count);
        Assert.AreEqual(100L, trace.Points[0].X.Emu);
        Assert.AreEqual(200L, trace.Points[0].Y.Emu);
        Assert.AreEqual(0.5f, trace.Points[0].Pressure);
        Assert.AreEqual(TimeSpan.FromMilliseconds(10), trace.Points[0].Time);
        Assert.IsNull(trace.Points[1].Pressure);
        Assert.IsNull(trace.Points[1].Time);
        Assert.AreEqual(TimeSpan.FromSeconds(1), trace.Start);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), trace.Duration);
        Assert.IsTrue(((System.Collections.Generic.ICollection<InkPoint>)trace.Points).IsReadOnly);
        Assert.IsNotInstanceOfType<InkPoint[]>(trace.Points);
    }

    [TestMethod]
    public void Trace_RejectsInvalidArguments()
    {
        InkBrush brush = Pen();
        InkPoint[] one = Points((1, 2));

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InkTrace(null, null!, one, null, null));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InkTrace(null, brush, null!, null, null));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new InkTrace(null, brush, [], null, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new InkTrace(null, brush, one, null, TimeSpan.FromTicks(-1)));
        foreach (float bad in s_badPressures)
        {
            InkPoint[] points = [new InkPoint(Length.Zero, Length.Zero, bad, null)];
            Assert.ThrowsExactly<ArgumentException>(() => _ = new InkTrace(null, brush, points, null, null), bad.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        // Zero pressure and a zero duration are valid.
        Assert.AreEqual(0f, new InkTrace(null, brush, [new InkPoint(Length.Zero, Length.Zero, 0f, null)], null, TimeSpan.Zero).Points[0].Pressure);
        Assert.ThrowsExactly<ArgumentException>(() => _ = new InkTrace(null, brush, one, null, null) with { Points = [] });
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new InkTrace(null, brush, one, null, null) with { Brush = null! });
    }

    [TestMethod]
    public void Trace_ComparesByValue_IncludingThePointsInOrder()
    {
        InkBrush brush = Pen();
        var first = new InkTrace("t", brush, Points((1, 2), (3, 4)), null, null);
        var same = new InkTrace("t", Pen(), Points((1, 2), (3, 4)), null, null);

        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, new InkTrace("t", brush, Points((3, 4), (1, 2)), null, null));
        Assert.AreNotEqual(first, new InkTrace("t", brush, Points((1, 2)), null, null));
        Assert.AreNotEqual(first, new InkTrace("u", brush, Points((1, 2), (3, 4)), null, null));
        Assert.AreNotEqual(first, new InkTrace("t", brush, Points((1, 2), (3, 4)), TimeSpan.FromSeconds(1), null));
        Assert.AreNotEqual(first, first with { Brush = Pen(red: 9) });
        Assert.AreEqual(first, first with { });
    }

    [TestMethod]
    public void Trace_MadeFromAnotherTracesPoints_SharesTheImmutableList()
    {
        var original = new InkTrace(null, Pen(), Points((1, 2), (3, 4)), null, null);

        InkTrace copy = original with { Id = "again" };
        var rebuilt = new InkTrace("x", Pen(), original.Points, null, null);

        Assert.AreSame(original.Points, copy.Points);
        Assert.AreSame(original.Points, rebuilt.Points);
    }

    // ---- InkShape (FR-MED-180) ----

    [TestMethod]
    public void NewInkShape_HasNoTracesAndNoBrushes()
    {
        var ink = new InkShape(NewTarget());

        Assert.AreEqual(0, ink.Traces.Count);
        Assert.AreEqual(0, ink.Brushes.Count);
    }

    [TestMethod]
    public void AddTrace_AppendsACopyOfThePoints_AndRegistersTheBrushOnce()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        tree.Shapes.Add(ink);
        InkBrush pen = Pen();
        InkBrush marker = Pen("b1", red: 200, width: 72_000, highlighter: true);
        InkPoint[] first = Points((10, 20), (30, 40));
        InkTrace? one = null;

        AssertOneChange(presentation, () => one = ink.AddTrace(first, pen));
        first[0] = default;
        InkTrace two = ink.AddTrace(Points((50, 60)), marker);
        InkTrace three = ink.AddTrace(Points((70, 80)), Pen());

        Assert.AreEqual(3, ink.Traces.Count);
        Assert.AreSame(one, ink.Traces[0]);
        Assert.AreSame(two, ink.Traces[1]);
        Assert.AreSame(three, ink.Traces[2]);
        Assert.AreEqual(10L, one!.Points[0].X.Emu, "The points are copied.");
        Assert.IsNull(one.Id);
        Assert.IsNull(one.Start);
        Assert.IsNull(one.Duration);
        Assert.AreSame(pen, one.Brush);
        CollectionAssert.AreEqual(new[] { pen, marker }, ink.Brushes.ToArray(), "An equal brush is listed once.");
    }

    [TestMethod]
    public void AddTrace_WithInvalidArguments_ChangesNothing()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        tree.Shapes.Add(ink);

        AssertNoChange(presentation, () =>
        {
            Assert.ThrowsExactly<ArgumentNullException>(() => ink.AddTrace(null!, Pen()));
            Assert.ThrowsExactly<ArgumentNullException>(() => ink.AddTrace(Points((1, 1)), null!));
            Assert.ThrowsExactly<ArgumentException>(() => ink.AddTrace([], Pen()));
            Assert.ThrowsExactly<ArgumentException>(() => ink.AddTrace([new InkPoint(Length.Zero, Length.Zero, float.NaN, null)], Pen()));
        });
        Assert.AreEqual(0, ink.Traces.Count);
        Assert.AreEqual(0, ink.Brushes.Count);
    }

    [TestMethod]
    public void RemoveTrace_RemovesByReference_AndKeepsTheBrush()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        tree.Shapes.Add(ink);
        InkBrush pen = Pen();
        InkTrace a = ink.AddTrace(Points((1, 1)), pen);
        InkTrace b = ink.AddTrace(Points((2, 2)), pen);
        InkTrace c = ink.AddTrace(Points((3, 3)), pen);
        var equalButForeign = new InkTrace(null, pen, Points((2, 2)), null, null);

        AssertOneChange(presentation, () => ink.RemoveTrace(b));

        CollectionAssert.AreEqual(new[] { a, c }, ink.Traces.ToArray());
        CollectionAssert.AreEqual(new[] { pen }, ink.Brushes.ToArray());
        AssertNoChange(presentation, () =>
        {
            Assert.ThrowsExactly<ArgumentException>(() => ink.RemoveTrace(b));
            Assert.ThrowsExactly<ArgumentException>(() => ink.RemoveTrace(equalButForeign));
            Assert.ThrowsExactly<ArgumentNullException>(() => ink.RemoveTrace(null!));
        });
        Assert.AreEqual(2, ink.Traces.Count);
    }

    [TestMethod]
    public void SetBrush_ReplacesTheTraceInPlace_WithTheNewBrush()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        tree.Shapes.Add(ink);
        InkBrush pen = Pen();
        InkBrush gold = Pen("g", effect: InkEffect.Gold, rawEffect: "gold");
        InkTrace a = ink.AddTrace(Points((1, 1)), pen);
        InkTrace b = ink.AddTrace(Points((2, 2), (3, 3)), pen);
        InkTrace c = ink.AddTrace(Points((4, 4)), pen);

        AssertOneChange(presentation, () => ink.SetBrush(b, gold));

        Assert.AreEqual(3, ink.Traces.Count);
        Assert.AreSame(a, ink.Traces[0]);
        Assert.AreSame(c, ink.Traces[2]);
        Assert.AreNotSame(b, ink.Traces[1]);
        Assert.AreSame(gold, ink.Traces[1].Brush);
        CollectionAssert.AreEqual(b.Points.ToArray(), ink.Traces[1].Points.ToArray());
        Assert.AreEqual(b.Id, ink.Traces[1].Id);
        CollectionAssert.AreEqual(new[] { pen, gold }, ink.Brushes.ToArray());
        Assert.AreSame(pen, b.Brush, "The old trace is immutable.");

        // The replaced trace is no longer in the shape.
        Assert.ThrowsExactly<ArgumentException>(() => ink.SetBrush(b, pen));
    }

    [TestMethod]
    public void SetBrush_WithAnEqualBrush_ChangesNothing_AndInvalidArgumentsThrow()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        tree.Shapes.Add(ink);
        InkTrace a = ink.AddTrace(Points((1, 1)), Pen());

        AssertNoChange(presentation, () =>
        {
            ink.SetBrush(a, Pen());
            Assert.ThrowsExactly<ArgumentNullException>(() => ink.SetBrush(a, null!));
            Assert.ThrowsExactly<ArgumentNullException>(() => ink.SetBrush(null!, Pen()));
            Assert.ThrowsExactly<ArgumentException>(() => ink.SetBrush(new InkTrace(null, Pen(), Points((1, 1)), null, null), Pen(red: 5)));
        });
        Assert.AreSame(a, ink.Traces[0]);
    }

    [TestMethod]
    public void ListsRead_BeforeAChange_KeepTheirContent()
    {
        var ink = new InkShape(NewTarget());
        _ = ink.AddTrace(Points((1, 1)), Pen());
        IReadOnlyList<InkTrace> traces = ink.Traces;
        IReadOnlyList<InkBrush> brushes = ink.Brushes;

        _ = ink.AddTrace(Points((2, 2)), Pen(red: 9));

        Assert.AreEqual(1, traces.Count);
        Assert.AreEqual(1, brushes.Count);
        Assert.AreEqual(2, ink.Traces.Count);
        Assert.AreEqual(2, ink.Brushes.Count);
        Assert.IsNotInstanceOfType<InkTrace[]>(ink.Traces);
        Assert.IsNotInstanceOfType<List<InkTrace>>(ink.Traces);
    }

    // ---- Ink or ink actions (FR-MED-180) ----

    [TestMethod]
    public void Create_WithoutTraces_YieldsAnInkActionsShape_ThatKeepsTheContent()
    {
        PartReference target = NewTarget();
        PreservedPayload content = NewContent();

        ContentPart part = InkShape.Create(target, [], [Pen()], content);

        InkActionsShape actions = Assert.IsInstanceOfType<InkActionsShape>(part);
        Assert.AreEqual(ShapeKind.InkActions, actions.Kind);
        Assert.AreSame(target, actions.Target);
        Assert.AreSame(content, actions.Content);
    }

    [TestMethod]
    public void Create_WithTraces_YieldsAnInkShape_WithTheContextBrushesFirstAndTheTraceBrushesAdded()
    {
        PartReference target = NewTarget();
        InkBrush context = Pen("c0", red: 1);
        InkBrush duplicate = Pen("c0", red: 1);
        InkBrush used = Pen("c1", red: 2);
        var t1 = new InkTrace("t1", used, Points((1, 1)), null, null);
        var t2 = new InkTrace("t2", Pen("c9", red: 3), Points((2, 2)), null, null);

        ContentPart part = InkShape.Create(target, [t1, t2], [context, duplicate], NewContent());

        InkShape ink = Assert.IsInstanceOfType<InkShape>(part);
        Assert.AreEqual(ShapeKind.Ink, ink.Kind);
        Assert.AreSame(target, ink.Target);
        CollectionAssert.AreEqual(new[] { t1, t2 }, ink.Traces.ToArray());
        CollectionAssert.AreEqual(new[] { context, used, t2.Brush }, ink.Brushes.ToArray());
    }

    [TestMethod]
    public void Create_RejectsNullArguments()
    {
        PartReference target = NewTarget();

        Assert.ThrowsExactly<ArgumentNullException>(() => InkShape.Create(null!, [], [], NewContent()));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkShape.Create(target, null!, [], NewContent()));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkShape.Create(target, [], [], null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkShape.Create(target, [new InkTrace(null, Pen(), Points((1, 1)), null, null)], null!, NewContent()));
        Assert.ThrowsExactly<ArgumentNullException>(() => InkShape.Create(target, [null!], [], NewContent()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new InkActionsShape(null!, NewContent()));
        Assert.ThrowsExactly<ArgumentNullException>(() => new InkActionsShape(target, null!));
    }

    // ---- Shape tree ----

    [TestMethod]
    public void InkShapes_AreShapesOfTheTree_WithTheCommonShapeMembers()
    {
        (Presentation presentation, ShapeTree tree) = NewTree();
        var ink = new InkShape(NewTarget());
        var actions = new InkActionsShape(NewTarget(), NewContent());

        tree.Shapes.Add(ink);
        tree.Shapes.Add(actions);
        ink.Name = "Ink 1";

        Assert.AreSame(presentation, ink.Presentation);
        Assert.AreEqual(0, ink.ZIndex);
        Assert.AreEqual(1, actions.ZIndex);
        Assert.AreNotEqual(0u, ink.Id);
        Assert.AreEqual("Ink 1", ink.Name);
    }
}
