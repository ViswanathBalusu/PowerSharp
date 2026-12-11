// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// Tests of the guide evaluation pipeline (T09.03.04, FR-SHP-118 to FR-SHP-121, TR-SHP-003): the built-in guides of spec 09
/// section 6.6 at three sizes, the order adjust values then guides, self and forward references and cycles in custom geometry
/// (PS0907, value 0, the rest usable), unknown names, shadowing of built-ins and earlier guides, declared adjust values, the guide
/// limit, values that are not finite, caching of compiled programs and the pooled buffers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-118")]
[Requirement("FR-SHP-119")]
[Requirement("FR-SHP-120")]
[Requirement("FR-SHP-121")]
[Requirement("TR-SHP-003")]
public sealed class EvaluationOrderTests
{
    private const string InvalidGeometry = "PS0907";

    // Section 6.6, written out independently of BuiltInGuides: name and value for a width and height.
    private static readonly (string Name, Func<double, double, double> Value)[] s_builtIns =
    [
        ("l", static (w, h) => 0), ("t", static (w, h) => 0), ("r", static (w, h) => w), ("b", static (w, h) => h),
        ("w", static (w, h) => w), ("h", static (w, h) => h), ("hc", static (w, h) => w / 2), ("vc", static (w, h) => h / 2),
        ("ls", static (w, h) => Math.Max(w, h)), ("ss", static (w, h) => Math.Min(w, h)),
        ("wd2", static (w, h) => w / 2), ("wd3", static (w, h) => w / 3), ("wd4", static (w, h) => w / 4), ("wd5", static (w, h) => w / 5),
        ("wd6", static (w, h) => w / 6), ("wd8", static (w, h) => w / 8), ("wd10", static (w, h) => w / 10), ("wd12", static (w, h) => w / 12),
        ("wd32", static (w, h) => w / 32),
        ("hd2", static (w, h) => h / 2), ("hd3", static (w, h) => h / 3), ("hd4", static (w, h) => h / 4), ("hd5", static (w, h) => h / 5),
        ("hd6", static (w, h) => h / 6), ("hd8", static (w, h) => h / 8), ("hd10", static (w, h) => h / 10),
        ("ssd2", static (w, h) => Math.Min(w, h) / 2), ("ssd4", static (w, h) => Math.Min(w, h) / 4), ("ssd6", static (w, h) => Math.Min(w, h) / 6),
        ("ssd8", static (w, h) => Math.Min(w, h) / 8), ("ssd16", static (w, h) => Math.Min(w, h) / 16), ("ssd32", static (w, h) => Math.Min(w, h) / 32),
        ("cd2", static (w, h) => 10_800_000), ("cd4", static (w, h) => 5_400_000), ("cd8", static (w, h) => 2_700_000),
        ("3cd4", static (w, h) => 16_200_000), ("3cd8", static (w, h) => 8_100_000), ("5cd8", static (w, h) => 13_500_000),
        ("7cd8", static (w, h) => 18_900_000),
    ];

    private static GeometryGuide Gd(string name, string fmla)
    {
        return new GeometryGuide(name, GuideFormula.Parse(fmla, name));
    }

    private sealed record Result(GuideProgram Program, Dictionary<string, double> Scope, double[] Slots, bool LimitExceeded, IReadOnlyList<Diagnostic> Diagnostics)
    {
        public double this[string name] => Scope[name];

        public double Formula(int index)
        {
            return Slots[BuiltInGuides.Count + index];
        }

        public IReadOnlyList<Diagnostic> Invalid => [.. Diagnostics.Where(static d => d.Code.Value == InvalidGeometry)];
    }

    private static Result Run(GuideProgram program, double width, double height, IReadOnlyList<GeometryGuide>? declared = null, ResourceLimits? limits = null)
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using GuideValues values = GeometryEvaluator.EvaluateGuides(program, width, height, declared, new GeometryEvaluationContext(reporter, elementRef: "/slides/1/shapes/2", limits: limits));
        var scope = new Dictionary<string, double>(StringComparer.Ordinal);
        for (int slot = 0; slot < BuiltInGuides.Count; slot++)
        {
            scope[BuiltInGuides.GetName(slot)] = values[slot];
        }

        for (int i = 0; i < program.FormulaCount; i++)
        {
            scope[program.GetName(i)] = values[BuiltInGuides.Count + i];
        }

        return new Result(program, scope, values.Slots.ToArray(), values.LimitExceeded, sink.Diagnostics);
    }

    private static Result RunCustom(GeometryGuide[] adjustValues, GeometryGuide[] guides, double width = 914_400, double height = 457_200, ResourceLimits? limits = null)
    {
        return Run(GuideProgram.Compile(adjustValues, guides), width, height, limits: limits);
    }

    private static string Argument(Diagnostic diagnostic, string name)
    {
        return diagnostic.Arguments.Single(pair => pair.Key == name).Value;
    }

    private static string Text(double value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    // ------------------------------------------------------------------ built-in guides

    [TestMethod]
    public void BuiltIns_AreNumberedAsTheTablesNumberThemAndFoundByName()
    {
        Assert.HasCount(BuiltInGuides.Count, s_builtIns);
        for (int slot = 0; slot < BuiltInGuides.Count; slot++)
        {
            string name = PresetGeometryBuiltIns.GetName(slot);
            Assert.AreEqual(name, BuiltInGuides.GetName(slot));
            Assert.IsTrue(BuiltInGuides.TryFind(name, out int found), name);
            Assert.AreEqual(slot, found, name);
        }

        foreach (string name in (string[])["", "W", "wd7", "hd12", "ssd3", "cd3", "cd", "adj", "l "])
        {
            Assert.IsFalse(BuiltInGuides.TryFind(name, out int slot), name);
            Assert.AreEqual(-1, slot);
        }
    }

    [TestMethod]
    [DataRow(914_400.0, 914_400.0)]
    [DataRow(2_743_200.0, 914_400.0)]
    [DataRow(914_400.0, 2_743_200.0)]
    [DataRow(0.0, 914_400.0)]
    [DataRow(1_234_567.0, 7_654_321.0)]
    public void BuiltIns_HaveTheValuesOfSection66(double width, double height)
    {
        Span<double> slots = stackalloc double[BuiltInGuides.Count];
        BuiltInGuides.Seed(slots, width, height);

        foreach ((string name, Func<double, double, double> value) in s_builtIns)
        {
            Assert.IsTrue(BuiltInGuides.TryFind(name, out int slot), name);
            Assert.AreEqual(value(width, height), slots[slot], name);
        }
    }

    [TestMethod]
    public void BuiltIns_NegativeZeroSize_GivesPositiveZeros()
    {
        Span<double> slots = stackalloc double[BuiltInGuides.Count];
        BuiltInGuides.Seed(slots, -0.0, -0.0);

        for (int slot = 0; slot < 32; slot++)
        {
            Assert.AreEqual(0L, BitConverter.DoubleToInt64Bits(slots[slot]), BuiltInGuides.GetName(slot));
        }
    }

    [TestMethod]
    [DataRow(914_400.0, 914_400.0)]
    [DataRow(2_743_200.0, 914_400.0)]
    [DataRow(914_400.0, 2_743_200.0)]
    public void BuiltIns_AreAvailableToFormulasOfCustomGuides(double width, double height)
    {
        // FR-SHP-119: every built-in can be an operand; each guide copies one with val, and one uses three in one formula.
        GeometryGuide[] guides = [.. s_builtIns.Select(static b => Gd("g_" + b.Name, "val " + b.Name)), Gd("mix", "+- wd2 hd4 ssd8")];

        Result result = RunCustom([], guides, width, height);

        Assert.IsEmpty(result.Diagnostics);
        foreach ((string name, Func<double, double, double> value) in s_builtIns)
        {
            Assert.AreEqual(value(width, height), result["g_" + name], name);
        }

        Assert.AreEqual((width / 2) + (height / 4) - (Math.Min(width, height) / 8), result["mix"]);
    }

    [TestMethod]
    public void BuiltIns_AreInTheFinalScopeForPathsHandlesSitesAndTheTextRectangle()
    {
        var program = GuideProgram.Compile([], [Gd("x", "val 1")]);
        using GuideValues values = GeometryEvaluator.EvaluateGuides(program, 600, 300, null, default);

        Assert.IsTrue(values.TryGetGuide("ss", out double ss));
        Assert.AreEqual(300.0, ss);
        Assert.IsTrue(values.TryGetGuide("7cd8", out double angle));
        Assert.AreEqual(18_900_000.0, angle);
        Assert.IsTrue(values.TryGetGuide("x", out double x));
        Assert.AreEqual(1.0, x);
        Assert.IsFalse(values.TryGetGuide("y", out double missing));
        Assert.AreEqual(0.0, missing);
    }

    // ------------------------------------------------------------------ order

    [TestMethod]
    public void Order_AdjustValuesThenGuidesEachSeeingEarlierOnes()
    {
        Result result = RunCustom(
            [Gd("adj1", "val 25000"), Gd("adj2", "*/ w 1 4")],
            [Gd("a", "*/ ss adj1 100000"), Gd("b", "+- a adj2 0"), Gd("c", "?: b a 7"), Gd("d", "*/ c 3 2")],
            width: 800_000,
            height: 400_000);

        Assert.IsEmpty(result.Diagnostics);
        Assert.AreEqual(25_000.0, result["adj1"]);
        Assert.AreEqual(200_000.0, result["adj2"]);
        Assert.AreEqual(100_000.0, result["a"]);
        Assert.AreEqual(300_000.0, result["b"]);
        Assert.AreEqual(100_000.0, result["c"]);
        Assert.AreEqual(150_000.0, result["d"]);
        Assert.AreEqual(2, result.Program.AdjustCount);
        Assert.AreEqual(4, result.Program.GuideCount);
        Assert.AreEqual(BuiltInGuides.Count + 6, result.Program.SlotCount);
        Assert.AreEqual(BuiltInGuides.Count + 1, GuideProgram.AdjustSlot(1));
        Assert.AreEqual(BuiltInGuides.Count + 2 + 3, result.Program.GuideSlot(3));
    }

    [TestMethod]
    public void Order_NoIntermediateRounding()
    {
        // FR-SHP-118: 1/3 is kept as a double, so 3 * (1/3) is 1 and not 0 or 0.999.
        Result result = RunCustom([], [Gd("third", "*/ 1 1 3"), Gd("one", "*/ third 3 1"), Gd("big", "*/ 1099511627776 1099511627776 1")]);

        Assert.AreEqual(1.0 / 3.0, result["third"]);
        Assert.AreEqual(1.0, result["one"]);
        Assert.AreEqual(1_099_511_627_776.0 * 1_099_511_627_776.0, result["big"]);
    }

    // ------------------------------------------------------------------ invalid references (FR-SHP-120, TR-SHP-003)

    [TestMethod]
    public void SelfReference_IsReportedAndEvaluatesToZeroWhileTheRestIsUsable()
    {
        Result result = RunCustom([], [Gd("a", "val 5"), Gd("loop", "+- loop 1 0"), Gd("after", "+- loop a 0")]);

        Assert.AreEqual(5.0, result["a"]);
        Assert.AreEqual(0.0, result["loop"]);
        Assert.AreEqual(5.0, result["after"]);
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.AreEqual("loop", Argument(diagnostic, "guide"));
        Assert.AreEqual("loop", Argument(diagnostic, "reference"));
        Assert.Contains("itself", Argument(diagnostic, "reason"));
        Assert.AreEqual("/slides/1/shapes/2", diagnostic.ElementRef);
        Assert.IsTrue(result.Program.IsInvalid(1));
        Assert.IsFalse(result.Program.IsInvalid(0));
    }

    [TestMethod]
    public void ForwardReference_IsReportedAndEvaluatesToZero()
    {
        Result result = RunCustom([], [Gd("early", "*/ late 2 1"), Gd("late", "val 7"), Gd("sum", "+- early late 0")]);

        Assert.AreEqual(0.0, result["early"]);
        Assert.AreEqual(7.0, result["late"]);
        Assert.AreEqual(7.0, result["sum"]);
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual("early", Argument(diagnostic, "guide"));
        Assert.AreEqual("late", Argument(diagnostic, "reference"));
        Assert.Contains("after it", Argument(diagnostic, "reason"));
    }

    [TestMethod]
    public void Cycle_IsBrokenAtItsForwardReference()
    {
        // a -> b -> c -> a: in definition order only a refers forward; b and c are computed from a = 0.
        Result result = RunCustom([], [Gd("a", "+- c 1 0"), Gd("b", "+- a 10 0"), Gd("c", "+- b 100 0"), Gd("d", "val 3")]);

        Assert.AreEqual(0.0, result["a"]);
        Assert.AreEqual(10.0, result["b"]);
        Assert.AreEqual(110.0, result["c"]);
        Assert.AreEqual(3.0, result["d"]);
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual("a", Argument(diagnostic, "guide"));
        Assert.AreEqual("c", Argument(diagnostic, "reference"));
    }

    [TestMethod]
    public void UnknownGuide_IsReportedAndEvaluatesToZero()
    {
        Result result = RunCustom([], [Gd("a", "*/ w nothing 2"), Gd("b", "+- a 4 0")]);

        Assert.AreEqual(0.0, result["a"]);
        Assert.AreEqual(4.0, result["b"]);
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual("nothing", Argument(diagnostic, "reference"));
        Assert.Contains("neither built in nor defined", Argument(diagnostic, "reason"));
    }

    [TestMethod]
    public void EveryInvalidReference_IsReportedOncePerGuideAndReference()
    {
        Result result = RunCustom([], [Gd("a", "+- x y x"), Gd("b", "+- x 0 0")]);

        Assert.HasCount(3, result.Invalid);
        CollectionAssert.AreEquivalent(
            (string[])["a:x", "a:y", "b:x"],
            result.Invalid.Select(static d => Argument(d, "guide") + ":" + Argument(d, "reference")).ToArray());
    }

    [TestMethod]
    public void InvalidReferences_AreReportedOnEveryEvaluationOfACachedProgram()
    {
        GeometryGuide[] guides = [Gd("p", "val q"), Gd("q", "val 1")];
        var program = GuideProgram.ForCustom([], guides);

        Assert.HasCount(1, Run(program, 10, 10).Invalid);
        Assert.HasCount(1, Run(program, 20, 20).Invalid);
    }

    [TestMethod]
    public void AdjustValue_SeesBuiltInsOnly()
    {
        // An adjust value that refers to an earlier adjust value or to a guide is invalid; one that uses built-ins is not.
        Result result = RunCustom(
            [Gd("adj1", "*/ w 1 2"), Gd("adj2", "+- adj1 1 0"), Gd("adj3", "val g")],
            [Gd("g", "+- adj1 adj2 0")],
            width: 1000,
            height: 10);

        Assert.AreEqual(500.0, result["adj1"]);
        Assert.AreEqual(0.0, result["adj2"]);
        Assert.AreEqual(0.0, result["adj3"]);
        Assert.AreEqual(500.0, result["g"]);
        CollectionAssert.AreEquivalent(
            (string[])["adj2:adj1", "adj3:g"],
            result.Invalid.Select(static d => Argument(d, "guide") + ":" + Argument(d, "reference")).ToArray());
    }

    [TestMethod]
    public void NoReporter_EvaluatesTheSameWithoutDiagnostics()
    {
        var program = GuideProgram.Compile([], [Gd("a", "val missing"), Gd("b", "val 2")]);
        using GuideValues values = GeometryEvaluator.EvaluateGuides(program, 1, 1, null, default);

        Assert.AreEqual(0.0, values[program.GuideSlot(0)]);
        Assert.AreEqual(2.0, values[program.GuideSlot(1)]);
    }

    // ------------------------------------------------------------------ shadowing (FR-SHP-121)

    [TestMethod]
    public void CustomGuide_ShadowsABuiltInForLaterFormulas()
    {
        // The formula of "w" still sees the built-in w; the formulas after it and the final scope see the guide.
        Result result = RunCustom([], [Gd("before", "val w"), Gd("w", "*/ w 1 2"), Gd("after", "val w"), Gd("ssCopy", "val ss")], width: 1000, height: 800);

        Assert.IsEmpty(result.Diagnostics);
        Assert.AreEqual(1000.0, result.Formula(0));
        Assert.AreEqual(500.0, result.Formula(1));
        Assert.AreEqual(500.0, result.Formula(2));
        Assert.AreEqual(800.0, result.Formula(3), "Built-ins derived from the width keep the shape's width.");
        Assert.IsTrue(result.Program.TryGetSlot("w", out int slot));
        Assert.AreEqual(result.Program.GuideSlot(1), slot);
    }

    [TestMethod]
    public void RepeatedName_LaterDefinitionShadowsTheEarlierOne()
    {
        Result result = RunCustom([Gd("v", "val 3")], [Gd("x", "val 1"), Gd("y", "+- x v 0"), Gd("x", "+- x 10 0"), Gd("z", "+- x 0 0"), Gd("v", "val 9"), Gd("u", "val v")]);

        Assert.IsEmpty(result.Diagnostics);
        Assert.AreEqual(4.0, result.Formula(2), "y sees the first x and the adjust value v.");
        Assert.AreEqual(11.0, result.Formula(3), "The second x refers to the first one, not to itself.");
        Assert.AreEqual(11.0, result.Formula(4));
        Assert.AreEqual(9.0, result.Formula(6));
        Assert.AreEqual(11.0, result["x"]);
        Assert.IsTrue(result.Program.TryGetSlot("v", out int slot));
        Assert.AreEqual(result.Program.GuideSlot(4), slot);
    }

    [TestMethod]
    public void AdjustValue_ShadowsABuiltInForGuides()
    {
        Result result = RunCustom([Gd("h", "val 42")], [Gd("copy", "val h"), Gd("hd2Copy", "val hd2")], width: 10, height: 20);

        Assert.AreEqual(42.0, result["copy"]);
        Assert.AreEqual(10.0, result["hd2Copy"]);
    }

    // ------------------------------------------------------------------ declared adjust values

    [TestMethod]
    public void DeclaredAdjustValues_OverrideByNameAndUnknownNamesAreIgnored()
    {
        var program = GuideProgram.Compile([Gd("adj", "val 10"), Gd("other", "val 20")], [Gd("sum", "+- adj other 0")]);

        Result result = Run(program, 100, 100, [Gd("nope", "val 1"), Gd("adj", "val 1"), Gd("adj", "*/ w 1 4")]);

        Assert.IsEmpty(result.Diagnostics);
        Assert.AreEqual(25.0, result["adj"], "The last declaration of a name wins and may use built-ins.");
        Assert.AreEqual(20.0, result["other"]);
        Assert.AreEqual(45.0, result["sum"]);
        Assert.IsFalse(result.Scope.ContainsKey("nope"));
    }

    [TestMethod]
    public void DeclaredAdjustValue_ThatRefersToAGuide_IsReportedAndZero()
    {
        var program = GuideProgram.ForPreset(PresetShape.RoundRectangle);

        Result result = Run(program, 1000, 1000, [Gd("adj", "val x1")]);

        Assert.AreEqual(0.0, result["adj"]);
        Assert.AreEqual(0.0, result["x1"]);
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual("adj", Argument(diagnostic, "guide"));
        Assert.AreEqual("x1", Argument(diagnostic, "reference"));
        Assert.Contains("built-in", Argument(diagnostic, "reason"));
    }

    // ------------------------------------------------------------------ limits and values that are not finite

    [TestMethod]
    public void GuideLimit_Exceeded_EvaluatesEveryFormulaToZeroAndReports()
    {
        var limits = new ResourceLimits { MaxGeometryGuides = 2 };

        Result result = RunCustom([Gd("adj", "val 5")], [Gd("a", "val 1"), Gd("b", "val 2")], width: 10, height: 10, limits: limits);

        Assert.IsTrue(result.LimitExceeded);
        Assert.AreEqual(0.0, result["adj"]);
        Assert.AreEqual(0.0, result["a"]);
        Assert.AreEqual(0.0, result["b"]);
        Assert.AreEqual(10.0, result["w"], "The built-ins are still seeded.");
        Diagnostic diagnostic = result.Invalid.Single();
        Assert.AreEqual("MaxGeometryGuides", Argument(diagnostic, "reference"));
        Assert.Contains("3 adjust values and guides", Argument(diagnostic, "reason"));

        Result atLimit = RunCustom([], [Gd("a", "val 1"), Gd("b", "val 2")], limits: limits);
        Assert.IsFalse(atLimit.LimitExceeded);
        Assert.IsEmpty(atLimit.Diagnostics);
    }

    [TestMethod]
    public void NonFiniteValues_FlowIntoLaterGuides()
    {
        // 2^40 squared four times overflows; the infinity and the NaN that follow are kept for the path stage (FR-SHP-139).
        Result result = RunCustom(
            [],
            [
                Gd("a", "*/ 1099511627776 1099511627776 1"), Gd("b", "*/ a a 1"), Gd("c", "*/ b b 1"), Gd("d", "*/ c c 1"),
                Gd("inf", "*/ d d 1"), Gd("nan", "+- inf 0 inf"), Gd("pinned", "pin 0 inf 10"), Gd("finite", "?: nan 1 2"),
            ]);

        Assert.IsEmpty(result.Diagnostics);
        Assert.IsTrue(double.IsPositiveInfinity(result["inf"]), Text(result["inf"]));
        Assert.IsTrue(double.IsNaN(result["nan"]));
        Assert.AreEqual(10.0, result["pinned"]);
        Assert.AreEqual(2.0, result["finite"]);
    }

    // ------------------------------------------------------------------ programs, caching and buffers

    [TestMethod]
    public void PresetPrograms_AreCompiledOnceAndShared()
    {
        Assert.AreSame(GuideProgram.ForPreset(PresetShape.RightArrow), GuideProgram.ForPreset(PresetShape.RightArrow));
        Assert.AreSame(GuideProgram.ForPreset(PresetShape.Rectangle), GuideProgram.ForPreset(PresetShape.Unknown));
        Assert.AreSame(GuideProgram.ForTextWarp(PresetTextWarp.NoShape), GuideProgram.ForTextWarp(PresetTextWarp.Unknown));
        Assert.AreEqual(0, GuideProgram.ForTextWarp(PresetTextWarp.NoShape).FormulaCount);
    }

    [TestMethod]
    public void CustomPrograms_AreCachedPerListAndRecompiledWhenTheListChanges()
    {
        GeometryGuide[] adjust = [Gd("adj", "val 1")];
        var guides = new List<GeometryGuide> { Gd("a", "+- adj 1 0") };

        var first = GuideProgram.ForCustom(adjust, guides);
        Assert.AreSame(first, GuideProgram.ForCustom(adjust, guides));
        Assert.AreSame(first, GuideProgram.ForCustom([adjust[0]], guides), "Another list with the same definitions matches.");

        guides[0] = Gd("a", "+- adj 2 0");
        var changed = GuideProgram.ForCustom(adjust, guides);
        Assert.AreNotSame(first, changed);
        Assert.AreEqual(3.0, Run(changed, 1, 1)["a"]);

        var otherAdjust = GuideProgram.ForCustom([Gd("adj", "val 5")], guides);
        Assert.AreEqual(7.0, Run(otherAdjust, 1, 1)["a"]);
    }

    [TestMethod]
    public void DefaultGuide_IsUnnamedValZero()
    {
        Result result = RunCustom([], [default, Gd("a", "val 3")]);

        Assert.IsEmpty(result.Diagnostics);
        Assert.AreEqual(0.0, result.Formula(0));
        Assert.AreEqual(3.0, result.Formula(1));
    }

    [TestMethod]
    public void GuideValues_DisposeReturnsTheBufferOnce()
    {
        var program = GuideProgram.ForPreset(PresetShape.RoundRectangle);
        GuideValues values = GeometryEvaluator.EvaluateGuides(program, 100, 100, null, default);
        Assert.AreEqual(program.SlotCount, values.Slots.Length);

        values.Dispose();
        values.Dispose();

        bool threw = false;
        try
        {
            _ = values.Slots;
        }
        catch (ObjectDisposedException)
        {
            threw = true;
        }

        Assert.IsTrue(threw);
    }

    [TestMethod]
    public void EvaluateGuides_IntoCallerSlots_RejectsAShortSpan()
    {
        var program = GuideProgram.ForPreset(PresetShape.RoundRectangle);
        double[] slots = new double[program.SlotCount - 1];

        Assert.Throws<ArgumentException>(() => GeometryEvaluator.EvaluateGuides(program, slots, 1, 1, null, default));
        Assert.Throws<ArgumentNullException>(() => GeometryEvaluator.EvaluateGuides(null!, slots, 1, 1, null, default));
    }

    [TestMethod]
    public void EvaluateGuides_OfACachedProgramWithoutDiagnostics_AllocatesNothing()
    {
        var program = GuideProgram.ForPreset(PresetShape.Star24);
        GeometryGuide[] declared = [Gd("adj", "val 30000")];
        for (int i = 0; i < 3; i++)
        {
            using GuideValues warmUp = GeometryEvaluator.EvaluateGuides(program, 914_400, 457_200, declared, default);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            using GuideValues values = GeometryEvaluator.EvaluateGuides(program, 914_400, 457_200, declared, default);
        }

        Assert.AreEqual(0L, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [TestMethod]
    public void GeometryGuide_ValidatesAndComparesByValue()
    {
        Assert.Throws<ArgumentNullException>(() => new GeometryGuide(null!, GuideFormula.Parse("val 1")));
        Assert.Throws<ArgumentNullException>(() => new GeometryGuide("a", null!));
        Assert.AreEqual(Gd("a", "*/ w 1 2"), Gd("a", "*/  w 1   2"));
        Assert.AreEqual(Gd("a", "val 0").GetHashCode(), Gd("a", "val 0").GetHashCode());
        Assert.AreNotEqual(Gd("a", "val 0"), Gd("A", "val 0"));
        Assert.AreEqual(new GeometryGuide(string.Empty, GuideFormula.Parse("val 0")), default);
        (string name, GuideFormula formula) = Gd("x", "val 3");
        Assert.AreEqual("x", name);
        Assert.AreEqual("val 3", formula.ToString());
    }
}
