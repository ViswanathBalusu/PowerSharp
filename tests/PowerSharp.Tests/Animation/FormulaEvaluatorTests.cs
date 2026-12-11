// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation.Formulas;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="FormulaEvaluator"/>, <see cref="FormulaBindings"/> and <see cref="SeededRandom"/> (T20.07.05, chapter 20 section
/// 6.6, FR-ANI-431, FR-ANI-432, FR-ANI-433, FR-ANI-421, FR-ANI-801).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-431")]
[Requirement("FR-ANI-432")]
[Requirement("FR-ANI-433")]
[Requirement("FR-ANI-421")]
[Requirement("FR-ANI-801")]
public sealed class FormulaEvaluatorTests
{
    private const double Tight = 1e-14;

    private static FormulaEvaluator Compile(string text)
    {
        Assert.IsTrue(FormulaEvaluator.TryCompile(AnimationFormula.Parse(text), out FormulaEvaluator? evaluator), text);
        return evaluator;
    }

    private static double Eval(string text)
    {
        return Compile(text).Evaluate(default, default);
    }

    private static double Eval(string text, FormulaBindings bindings, SeededRandom random = default)
    {
        return Compile(text).Evaluate(in bindings, in random);
    }

    private static bool HasDomainError(string text, FormulaBindings bindings = default)
    {
        Compile(text).Evaluate(in bindings, default, out bool error);
        return error;
    }

    // The reference generator of the published algorithm: a running state and the finalizer.
    private static ulong SplitMix64(ref ulong state)
    {
        state += 0x9E3779B97F4A7C15UL;
        ulong z = state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    // ---- Values ----

    [TestMethod]
    public void Arithmetic_FollowsPrecedenceAndAssociativity()
    {
        Assert.AreEqual(7.0, Eval("1+2*3"));
        Assert.AreEqual(9.0, Eval("(1+2)*3"));
        Assert.AreEqual(512.0, Eval("2^3^2"));
        Assert.AreEqual(4.0, Eval("-2^2"));
        Assert.AreEqual(2.5, Eval("10/4"));
        Assert.AreEqual(5.0, Eval("10-3-2"));
        Assert.AreEqual(1.0, Eval("7%3"));
        Assert.AreEqual(-1.0, Eval("-7%3"));
        Assert.AreEqual(0.5, Eval("5.5%1"));
        Assert.AreEqual(3.0, Eval("+3"));
        Assert.AreEqual(-3.0, Eval("-3"));
        Assert.AreEqual(1500.0, Eval("1.5e3"));
        Assert.AreEqual(0.5, Eval(".5"));
    }

    [TestMethod]
    public void Constants_ArePiAndE()
    {
        Assert.AreEqual(Math.PI, Eval("pi"));
        Assert.AreEqual(Math.E, Eval("e"));
        Assert.AreEqual(2 * Math.PI, Eval("2*pi"));
    }

    [TestMethod]
    public void Variables_ReadTheBindings()
    {
        var bindings = new FormulaBindings
        {
            Value = 0.5,
            X = 0.1,
            Y = 0.2,
            W = 0.3,
            H = 0.4,
            DeclaredX = 0.6,
            DeclaredY = 0.7,
            DeclaredW = 0.8,
            DeclaredH = 0.9,
        };

        Assert.AreEqual(0.5, Eval("$", bindings));
        Assert.AreEqual(0.1, Eval("ppt_x", bindings));
        Assert.AreEqual(0.2, Eval("ppt_y", bindings));
        Assert.AreEqual(0.3, Eval("ppt_w", bindings));
        Assert.AreEqual(0.4, Eval("ppt_h", bindings));
        Assert.AreEqual(0.6, Eval("#ppt_x", bindings));
        Assert.AreEqual(0.7, Eval("#ppt_y", bindings));
        Assert.AreEqual(0.8, Eval("#ppt_w", bindings));
        Assert.AreEqual(0.9, Eval("#ppt_h", bindings));
        Assert.AreEqual(0.6 + (0.5 * 0.25), Eval("#ppt_x+0.25*$", bindings), Tight);
    }

    [TestMethod]
    public void Trigonometry_UsesRadians()
    {
        Assert.AreEqual(1.0, Eval("sin(pi/2)"), Tight);
        Assert.AreEqual(0.0, Eval("sin(0)"));
        Assert.AreEqual(1.0, Eval("cos(0)"));
        Assert.AreEqual(-1.0, Eval("cos(pi)"), Tight);
        Assert.AreEqual(1.0, Eval("tan(pi/4)"), Tight);
        Assert.AreEqual(Math.PI / 4, Eval("atan(1)"), Tight);
        Assert.AreEqual(Math.PI / 2, Eval("asin(1)"), Tight);
        Assert.AreEqual(Math.PI / 6, Eval("asin(0.5)"), Tight);
        Assert.AreEqual(0.0, Eval("acos(1)"), Tight);
        Assert.AreEqual(Math.PI, Eval("acos(-1)"), Tight);
        Assert.AreEqual(Math.PI / 3, Eval("acos(0.5)"), Tight);
        Assert.AreEqual(180.0, Eval("deg(pi)"), 1e-12);
        Assert.AreEqual(Math.PI, Eval("rad(180)"), Tight);
        Assert.AreEqual(Math.Sin(1.0), Eval("sin(1)"), Tight);
        Assert.AreEqual(Math.Sin(1.0), Eval("sin(rad(deg(1)))"), 1e-13);
        Assert.AreEqual(DeterministicMath.Sin(1.0), Eval("sin(1)"), "sin is the deterministic one");
    }

    [TestMethod]
    public void HyperbolicFunctions_MatchTheirDefinitionsAcrossTheRange()
    {
        foreach (double x in new[] { -30.0, -5.0, -1.0, -0.5, -0.1, -0.05, -1e-5, 0.0, 1e-9, 0.05, 0.1, 0.3, 1.0, 2.5, 10.0, 25.0 })
        {
            var bindings = new FormulaBindings { Value = x };

            AssertRelative(Math.Sinh(x), Eval("sinh($)", bindings), 1e-14, "sinh " + x.ToString(CultureInfo.InvariantCulture));
            AssertRelative(Math.Cosh(x), Eval("cosh($)", bindings), 1e-14, "cosh " + x.ToString(CultureInfo.InvariantCulture));
            AssertRelative(Math.Tanh(x), Eval("tanh($)", bindings), 1e-14, "tanh " + x.ToString(CultureInfo.InvariantCulture));
        }

        Assert.AreEqual(1.0, Eval("tanh(100)"));
        Assert.AreEqual(-1.0, Eval("tanh(-100)"));
        Assert.IsFalse(HasDomainError("tanh(1000)"));
    }

    private static void AssertRelative(double expected, double actual, double tolerance, string message)
    {
        double scale = Math.Max(Math.Abs(expected), 1e-300);
        Assert.IsLessThanOrEqualTo(tolerance, Math.Abs(expected - actual) / scale, message + ": " + expected.ToString("R", CultureInfo.InvariantCulture) + " vs " + actual.ToString("R", CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void ExponentialRoundingAndExtremes_GiveTheirValues()
    {
        Assert.AreEqual(Math.E, Eval("exp(1)"), Tight);
        Assert.AreEqual(1.0, Eval("exp(0)"));
        Assert.AreEqual(1.0, Eval("ln(e)"), Tight);
        Assert.AreEqual(0.0, Eval("ln(1)"));
        Assert.AreEqual(3.0, Eval("sqrt(9)"));
        Assert.AreEqual(2.5, Eval("abs(-2.5)"));
        Assert.AreEqual(2.0, Eval("floor(2.7)"));
        Assert.AreEqual(-3.0, Eval("floor(-2.7)"));
        Assert.AreEqual(3.0, Eval("ceil(2.1)"));
        Assert.AreEqual(-2.0, Eval("ceil(-2.1)"));
        Assert.AreEqual(8.0, Eval("2^3"));
        Assert.AreEqual(0.25, Eval("2^-2"), "a sign after the power");
    }

    [TestMethod]
    public void MaxAndMin_TakeAnyNumberOfArguments()
    {
        Assert.AreEqual(5.0, Eval("max(5)"));
        Assert.AreEqual(5.0, Eval("max(1,5,3)"));
        Assert.AreEqual(1.0, Eval("min(4,2,1,9)"));
        Assert.AreEqual(-3.0, Eval("min(-3,0)"));
        Assert.AreEqual(1.0, Eval("max(0,min(1,5))"));
        Assert.AreEqual(0.0, Eval("max(0,min(1,-5))"));

        // A thousand arguments need no deeper stack than two.
        var text = new StringBuilder("max(0");
        for (int i = 1; i < 1000; i++)
        {
            text.Append(',').Append(i.ToString(CultureInfo.InvariantCulture));
        }

        text.Append(')');
        Assert.AreEqual(999.0, Eval(text.ToString()));
    }

    [TestMethod]
    public void RealFormulas_GiveTheExpectedMotion()
    {
        var half = new FormulaBindings { Value = 0.5, DeclaredX = 0.3, DeclaredY = 0.4 };
        Assert.AreEqual(0.3 + (Math.Cos(2 * Math.PI * 0.5) * 0.25), Eval("#ppt_x+(cos(2*pi*$)*0.25)", half), 1e-14);
        Assert.AreEqual(0.4 - (Math.Sin(3.14159 * 0.5) * 0.15), Eval("#ppt_y-sin(3.14159*$)*0.15", half), 1e-14);
        Assert.AreEqual(0.5, Eval("max(0,min(1,$*2-0.5))", half), 1e-15);
        Assert.AreEqual(0.0, Eval("$%0.25", half), 1e-15);
    }

    // ---- Results are finite, domain errors are 0 (FR-ANI-432) ----

    [TestMethod]
    [DataRow("1/0")]
    [DataRow("0/0")]
    [DataRow("-1/0")]
    [DataRow("1%0")]
    [DataRow("ln(0)")]
    [DataRow("ln(-1)")]
    [DataRow("sqrt(-1)")]
    [DataRow("asin(2)")]
    [DataRow("asin(-1.0001)")]
    [DataRow("acos(2)")]
    [DataRow("acos(-1.5)")]
    [DataRow("(-8)^0.5")]
    [DataRow("0^-1")]
    [DataRow("10^1000")]
    [DataRow("exp(1000)")]
    [DataRow("cosh(1000)")]
    [DataRow("sinh(1000)")]
    [DataRow("sinh(-1000)")]
    [DataRow("1e308*10")]
    [DataRow("1e308+1e308")]
    [DataRow("deg(1e308)")]
    [DataRow("rand(1e308*10)")]
    public void DomainError_EvaluatesToZeroAndIsReported(string text)
    {
        FormulaEvaluator evaluator = Compile(text);

        double value = evaluator.Evaluate(default, default, out bool error);

        Assert.IsTrue(error, text);
        Assert.AreEqual(0.0, value, text);
        Assert.IsFalse(double.IsNegative(value), text);
    }

    [TestMethod]
    public void DomainError_ContinuesWithZeroForTheRestOfTheFormula()
    {
        FormulaEvaluator evaluator = Compile("5+1/0");
        Assert.AreEqual(5.0, evaluator.Evaluate(default, default, out bool error));
        Assert.IsTrue(error);

        Assert.AreEqual(3.0, Eval("max(ln(0),3)"));
        Assert.AreEqual(2.0, Eval("exp(ln(0))+1"), "ln(0) is 0, and exp(0) is 1");
        Assert.IsFalse(HasDomainError("1/3"));
        Assert.IsFalse(HasDomainError("ln(1)+sqrt(0)+asin(1)+acos(-1)"));
    }

    [TestMethod]
    public void BindingThatIsNotFinite_IsADomainErrorOfTheEvaluation()
    {
        foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            var bindings = new FormulaBindings { Value = bad, X = 1.0 };

            double value = Compile("$+ppt_x").Evaluate(in bindings, default, out bool error);

            Assert.IsTrue(error);
            Assert.AreEqual(1.0, value, "the binding reads as 0");
            Assert.IsFalse(HasDomainError("ppt_x", bindings), "a variable that is not read is not checked");
        }
    }

    [TestMethod]
    public void Results_AreNeverNotANumberOrInfinite_ForAnyBindingOrFormula()
    {
        string[] formulas =
        [
            "$/ppt_x", "$%ppt_y", "$^ppt_w", "ln($)", "sqrt($)", "asin($)", "acos($)", "exp($*1000)", "tan($)", "tan(pi/2)", "sinh($*100)",
            "cosh($*100)", "tanh($*100)", "($-ppt_x)/($-ppt_x)", "rand($)", "max($,ppt_x)/min($,ppt_x)", "deg($)*rad($)", "$^$", "ppt_x^ppt_y^ppt_w",
            "1/($*0)", "floor($)/ceil($)", "abs($)^1e10",
        ];
        double[] values = [0.0, -0.0, 1.0, -1.0, 0.5, 2.0, -2.0, 1e-300, 1e300, -1e300, double.MaxValue, double.Epsilon, Math.PI, 709.0, 710.0, double.NaN, double.PositiveInfinity];
        foreach (string text in formulas)
        {
            FormulaEvaluator evaluator = Compile(text);
            foreach (double a in values)
            {
                foreach (double b in values)
                {
                    var bindings = new FormulaBindings { Value = a, X = b, Y = a, W = b };

                    double value = evaluator.Evaluate(in bindings, SeededRandom.FromIds(1, 2, 3));

                    Assert.IsTrue(double.IsFinite(value), text + " with " + a.ToString("R", CultureInfo.InvariantCulture) + " and " + b.ToString("R", CultureInfo.InvariantCulture));
                }
            }
        }
    }

    [TestMethod]
    public void NegativeZero_IsReturnedAsPositiveZero()
    {
        Assert.IsFalse(double.IsNegative(Eval("-0")));
        Assert.IsFalse(double.IsNegative(Eval("-0*1")));
        Assert.IsFalse(double.IsNegative(Eval("0*-5")));
        Assert.IsFalse(double.IsNegative(Eval("ceil(-0.5)")));
    }

    [TestMethod]
    public void DomainErrorReport_IsGrantedOncePerEvaluator_AlsoAcrossThreads()
    {
        FormulaEvaluator evaluator = Compile("1/0");
        Assert.IsFalse(evaluator.HasReportedDomainError);

        Assert.IsTrue(evaluator.TryReportDomainError());
        Assert.IsTrue(evaluator.HasReportedDomainError);
        Assert.IsFalse(evaluator.TryReportDomainError());
        Assert.IsFalse(evaluator.TryReportDomainError());

        FormulaEvaluator other = Compile("1/0");
        Assert.IsFalse(other.HasReportedDomainError, "the flag belongs to the evaluator");

        int granted = 0;
        Parallel.For(0, 64, _ =>
        {
            if (other.TryReportDomainError())
            {
                Interlocked.Increment(ref granted);
            }
        });
        Assert.AreEqual(1, granted);
    }

    [TestMethod]
    public void Evaluate_DoesNotSetTheReportFlag()
    {
        FormulaEvaluator evaluator = Compile("1/0");

        evaluator.Evaluate(default, default, out bool error);

        Assert.IsTrue(error);
        Assert.IsFalse(evaluator.HasReportedDomainError);
    }

    // ---- Unsupported formulas and the depth limit (FR-ANI-433, FR-ANI-801) ----

    [TestMethod]
    [DataRow("foo($)")]
    [DataRow("$+bar")]
    [DataRow("#pi")]
    [DataRow("PPT_X")]
    [DataRow("Sin($)")]
    [DataRow("#ppt_c")]
    public void UnsupportedFormula_DoesNotCompile(string text)
    {
        var formula = AnimationFormula.Parse(text);

        Assert.IsFalse(formula.IsSupported, text);
        Assert.IsFalse(FormulaEvaluator.TryCompile(formula, out FormulaEvaluator? evaluator), text);
        Assert.IsNull(evaluator);
    }

    [TestMethod]
    public void TryCompile_NullFormula_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => FormulaEvaluator.TryCompile(null!, out _));
    }

    private static string Nested(int levels)
    {
        var text = new StringBuilder();
        for (int i = 0; i < levels; i++)
        {
            text.Append("-(");
        }

        text.Append('$');
        text.Append(')', levels);
        return text.ToString();
    }

    [TestMethod]
    public void DepthLimit_IsTheHeightOfTheTree()
    {
        Assert.AreEqual(256, FormulaEvaluator.MaxDepth);

        // A variable has height 1 and every sign one more.
        Assert.IsTrue(AnimationFormula.TryParse(Nested(255), 4096, 1000, out AnimationFormula? atLimit, out _));
        Assert.IsTrue(FormulaEvaluator.TryCompile(atLimit, out FormulaEvaluator? compiled));
        Assert.AreEqual(-1.0, compiled.Evaluate(new FormulaBindings { Value = 1.0 }, default), "255 signs negate an odd number of times");

        Assert.IsTrue(AnimationFormula.TryParse(Nested(256), 4096, 1000, out AnimationFormula? tooDeep, out _));
        Assert.IsTrue(tooDeep.IsSupported);
        Assert.IsFalse(FormulaEvaluator.TryCompile(tooDeep, out FormulaEvaluator? rejected));
        Assert.IsNull(rejected);
    }

    [TestMethod]
    public void DefaultParse_NeverProducesATreeThatTheEvaluatorRejects()
    {
        // The parser's own limit is 256, the evaluator's too.
        Assert.IsTrue(AnimationFormula.TryParse(Nested(200), out AnimationFormula? formula));
        Assert.IsTrue(FormulaEvaluator.TryCompile(formula, out FormulaEvaluator? evaluator));
        Assert.AreEqual(1.0, evaluator.Evaluate(new FormulaBindings { Value = 1.0 }, default), "200 signs negate an even number of times");
    }

    [TestMethod]
    public void DeepRightLeaningFormulas_NeedOnlyTheStackOfTheirHeight()
    {
        var text = new StringBuilder();
        for (int i = 0; i < 80; i++)
        {
            text.Append("1+(");
        }

        text.Append('1');
        text.Append(')', 80);

        Assert.AreEqual(81.0, Eval(text.ToString()));
        Assert.AreEqual(1.0, Eval(string.Join('^', Enumerable.Repeat("1", 200))));
    }

    // ---- No allocation after compilation (FR-ANI-801) ----

    [TestMethod]
    public void Evaluate_DoesNotAllocate()
    {
        FormulaEvaluator evaluator = Compile("#ppt_x+(cos(2*pi*$)*0.25)+max(1,2,3)*rand(2)-abs(sin($))^2+ln(1+$)+sinh($)+tanh($)");
        var bindings = new FormulaBindings { Value = 0.3, DeclaredX = 0.1 };
        var random = SeededRandom.FromIds(7, 8, 9);
        double sum = 0.0;
        for (int i = 0; i < 100; i++)
        {
            sum += evaluator.Evaluate(in bindings, in random);
        }

        // One round may be charged for something the runtime does by itself (tiered compilation); an allocation of the evaluator would be in every round.
        long fewest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10_000; i++)
            {
                sum += evaluator.Evaluate(in bindings, in random, out _);
            }

            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0L, fewest);
        Assert.IsTrue(double.IsFinite(sum));
    }

    [TestMethod]
    public void Evaluate_IsSameFromSeveralThreads()
    {
        FormulaEvaluator evaluator = Compile("sin($*3)+rand(5)+ppt_x");
        var bindings = new FormulaBindings { Value = 0.37, X = 0.2 };
        var random = new SeededRandom(99);
        double expected = evaluator.Evaluate(in bindings, in random);
        int different = 0;

        Parallel.For(0, 200, _ =>
        {
            if (evaluator.Evaluate(in bindings, in random) != expected)
            {
                Interlocked.Increment(ref different);
            }
        });

        Assert.AreEqual(0, different);
    }

    // ---- The seeded random source (FR-ANI-421, FR-ANI-431) ----

    [TestMethod]
    public void SeededRandom_MatchesThePublishedSplitMix64Vector()
    {
        var random = new SeededRandom(0);

        Assert.AreEqual(0xE220A8397B1DCDAFUL, random.UInt64At(0));
        Assert.AreEqual(0x6E789E6AA1B965F4UL, random.UInt64At(1));
        Assert.AreEqual(0x06C45D188009454FUL, random.UInt64At(2));
    }

    [TestMethod]
    public void SeededRandom_MatchesTheSequentialReferenceForAnySeed()
    {
        foreach (ulong seed in new[] { 0UL, 1UL, 42UL, 0x123456789ABCDEF0UL, ulong.MaxValue })
        {
            var random = new SeededRandom(seed);
            ulong state = seed;
            for (ulong i = 0; i < 1000; i++)
            {
                Assert.AreEqual(SplitMix64(ref state), random.UInt64At(i), "seed " + seed.ToString(CultureInfo.InvariantCulture) + " index " + i.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    public void SeededRandom_DoubleAt_IsInZeroToOneAndSpreadEvenly()
    {
        var random = new SeededRandom(2024);
        double sum = 0.0;
        int[] buckets = new int[10];
        for (ulong i = 0; i < 20_000; i++)
        {
            double value = random.DoubleAt(i);

            Assert.IsGreaterThanOrEqualTo(0.0, value);
            Assert.IsLessThan(1.0, value);
            sum += value;
            buckets[(int)(value * 10)]++;
        }

        Assert.AreEqual(0.5, sum / 20_000, 0.01);
        foreach (int count in buckets)
        {
            Assert.IsInRange(1700, 2300, count);
        }
    }

    [TestMethod]
    public void SeededRandom_FromIds_IsPureAndSeparatesItsInputs()
    {
        Assert.AreEqual(SeededRandom.FromIds(256, 5, 0), SeededRandom.FromIds(256, 5, 0));
        Assert.AreNotEqual(SeededRandom.FromIds(256, 5, 0), SeededRandom.FromIds(257, 5, 0));
        Assert.AreNotEqual(SeededRandom.FromIds(256, 5, 0), SeededRandom.FromIds(256, 6, 0));
        Assert.AreNotEqual(SeededRandom.FromIds(256, 5, 0), SeededRandom.FromIds(256, 5, 1));
        Assert.AreNotEqual(SeededRandom.FromIds(1, 2, 3), SeededRandom.FromIds(3, 2, 1), "the order matters");
        Assert.AreNotEqual(SeededRandom.FromIds(256, 5, 0), SeededRandom.FromIds(256, 5, -1));

        var seeds = new HashSet<ulong>();
        for (uint slide = 256; slide < 266; slide++)
        {
            for (uint node = 1; node < 21; node++)
            {
                for (int iteration = 0; iteration < 10; iteration++)
                {
                    seeds.Add(SeededRandom.FromIds(slide, node, iteration).Seed);
                }
            }
        }

        Assert.HasCount(2000, seeds);
    }

    [TestMethod]
    public void SeededRandom_FromIds_HasAFixedValueOnEveryPlatform()
    {
        // The finalizer folded over the three numbers; pinned so that a change of the derivation is a visible decision.
        ulong state = Mix(0x9E3779B97F4A7C15UL ^ 256UL);
        state = Mix(state ^ 5UL);
        state = Mix(state ^ 3UL);

        Assert.AreEqual(state, SeededRandom.FromIds(256, 5, 3).Seed);

        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    [TestMethod]
    public void Rand_IsInTheRangeAndDeterministic()
    {
        FormulaEvaluator evaluator = Compile("rand(10)");
        var random = SeededRandom.FromIds(256, 3, 0);

        double first = evaluator.Evaluate(default, in random);

        Assert.IsGreaterThanOrEqualTo(0.0, first);
        Assert.IsLessThan(10.0, first);
        Assert.AreEqual(first, random.DoubleAt(0) * 10.0, "rand(x) is x times the number at index 0");
        for (int i = 0; i < 100; i++)
        {
            Assert.AreEqual(first, evaluator.Evaluate(default, in random), "repeated evaluation gives the same value");
        }

        Assert.AreEqual(first, Compile("rand(10)").Evaluate(default, in random), "another evaluator of the same text gives the same value");
    }

    [TestMethod]
    public void Rand_DiffersBetweenSeedsAndBetweenCallsOfOneFormula()
    {
        FormulaEvaluator evaluator = Compile("rand(1)");
        var values = new HashSet<double>();
        for (uint node = 1; node <= 50; node++)
        {
            values.Add(evaluator.Evaluate(default, SeededRandom.FromIds(256, node, 0)));
        }

        Assert.IsGreaterThan(45, values.Count, "different time nodes get different numbers");

        FormulaEvaluator twice = Compile("rand(1)-rand(1)");
        Assert.AreEqual(2, twice.RandomCallCount);
        Assert.AreNotEqual(0.0, twice.Evaluate(default, SeededRandom.FromIds(256, 3, 0)));
        var random = SeededRandom.FromIds(256, 3, 0);
        Assert.AreEqual(random.DoubleAt(0) - random.DoubleAt(1), twice.Evaluate(default, in random), 1e-15, "calls are numbered in evaluation order");
        Assert.AreEqual(0, Compile("$+1").RandomCallCount);
    }

    [TestMethod]
    public void Rand_ScalesWithItsArgumentAndHandlesZeroAndNegative()
    {
        var random = SeededRandom.FromIds(300, 4, 2);
        double u = random.DoubleAt(0);

        Assert.AreEqual(0.0, Eval("rand(0)", default, random));
        Assert.AreEqual(u * 7.5, Eval("rand(7.5)", default, random));
        Assert.AreEqual(u * -7.5, Eval("rand(-7.5)", default, random), "a negative argument gives a value in (x, 0]");
        Assert.AreEqual(u * 6.0, Eval("rand(2*3)", default, random));
        Assert.AreEqual(u * 0.5, Eval("rand($)", new FormulaBindings { Value = 0.5 }, random));
        Assert.AreEqual(Math.Floor(u * 10.0), Eval("floor(rand(10))", default, random));
    }

    [TestMethod]
    public void Rand_NeverReachesItsArgument()
    {
        FormulaEvaluator evaluator = Compile("rand($)");
        foreach (double x in new[] { 1.0, 3.0, 0.1, 1e10, 1e-10, 123456.789 })
        {
            var bindings = new FormulaBindings { Value = x };
            for (uint node = 1; node < 400; node++)
            {
                Assert.IsLessThan(x, evaluator.Evaluate(in bindings, SeededRandom.FromIds(256, node, 0)));
            }
        }
    }

    // ---- Culture ----

    // The tests run in invariant globalization mode, where named cultures do not exist: this culture has a comma as the decimal separator.
    private static CultureInfo CommaCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberDecimalSeparator = ",";
        culture.NumberFormat.NumberGroupSeparator = ".";
        return culture;
    }

    [TestMethod]
    public void Evaluation_IsIndependentOfTheCulture()
    {
        CultureInfo saved = CultureInfo.CurrentCulture;
        try
        {
            double expected = Eval("1.5*2+0.25");
            CultureInfo.CurrentCulture = CommaCulture();

            Assert.AreEqual(3.25, expected);
            Assert.AreEqual(expected, Eval("1.5*2+0.25"));
        }
        finally
        {
            CultureInfo.CurrentCulture = saved;
        }
    }

    [TestMethod]
    public void Compile_KeepsTheFormula()
    {
        var formula = AnimationFormula.Parse("  $ * 2 ");
        Assert.IsTrue(FormulaEvaluator.TryCompile(formula, out FormulaEvaluator? evaluator));

        Assert.AreSame(formula, evaluator.Formula);
        Assert.AreEqual(1.0, evaluator.Evaluate(new FormulaBindings { Value = 0.5 }, default));
    }
}
