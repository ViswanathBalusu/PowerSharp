// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Formats.Odf.Geometry;

/// <summary>What the constants of formulas stand for in one shape.</summary>
/// <param name="ViewBox">The coordinate space; without an extent the unit is 1/100 mm and the space is the shape itself.</param>
/// <param name="Width">The width of the shape.</param>
/// <param name="Height">The height of the shape.</param>
/// <param name="StretchX">The horizontal stretch point, or <see langword="null"/>.</param>
/// <param name="StretchY">The vertical stretch point, or <see langword="null"/>.</param>
/// <param name="HasStroke">Whether the shape has a line.</param>
/// <param name="HasFill">Whether the shape has a fill.</param>
internal sealed record OdfGeometrySpace(OdfViewBox ViewBox, Length Width, Length Height, double? StretchX, double? StretchY, bool HasStroke, bool HasFill)
{
    /// <summary>The EMU in 1/100 mm.</summary>
    internal const int EmuPerLogicalUnit = 360;

    /// <summary>Gets a value indicating whether the coordinates are 1/100 mm in the shape, because the view box has no extent.</summary>
    public bool IsLogical => ViewBox.Width <= 0 || ViewBox.Height <= 0;

    /// <summary>Gets the value of a constant.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The value.</returns>
    public double ValueOf(OdfGeometryConstant constant)
    {
        double logicalWidth = (double)Width.Emu / EmuPerLogicalUnit;
        double logicalHeight = (double)Height.Emu / EmuPerLogicalUnit;
        return constant switch
        {
            OdfGeometryConstant.Pi => Math.PI,
            OdfGeometryConstant.Left => IsLogical ? 0 : ViewBox.X,
            OdfGeometryConstant.Top => IsLogical ? 0 : ViewBox.Y,
            OdfGeometryConstant.Right => IsLogical ? logicalWidth : ViewBox.X + ViewBox.Width,
            OdfGeometryConstant.Bottom => IsLogical ? logicalHeight : ViewBox.Y + ViewBox.Height,
            OdfGeometryConstant.Width => IsLogical ? logicalWidth : ViewBox.Width,
            OdfGeometryConstant.Height => IsLogical ? logicalHeight : ViewBox.Height,
            OdfGeometryConstant.LogWidth => logicalWidth,
            OdfGeometryConstant.LogHeight => logicalHeight,
            OdfGeometryConstant.XStretch => StretchX ?? 0,
            OdfGeometryConstant.YStretch => StretchY ?? 0,
            OdfGeometryConstant.HasStroke => HasStroke ? 1 : 0,
            OdfGeometryConstant.HasFill => HasFill ? 1 : 0,
            _ => 0,
        };
    }

    /// <summary>Tells whether a constant follows the size of the shape, and along which side.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The built-in guide of the side, or <see langword="null"/>.</returns>
    public string? SideOf(OdfGeometryConstant constant)
    {
        return constant switch
        {
            OdfGeometryConstant.LogWidth => "w",
            OdfGeometryConstant.LogHeight => "h",
            OdfGeometryConstant.Width or OdfGeometryConstant.Right when IsLogical => "w",
            OdfGeometryConstant.Height or OdfGeometryConstant.Bottom when IsLogical => "h",
            _ => null,
        };
    }
}

/// <summary>
/// Turns the modifiers and equations of an enhanced geometry into the adjust values and guides of the model (FR-ODP-143, spec 23 section 6.5), one guide for
/// each operator or two that a guide can do at once, and computes their values for the current size.
/// </summary>
/// <remarks>
/// <para>
/// An equation is read when something refers to it, after those it refers to itself; the ones that nothing uses give no guides. A formula that cannot be read, an
/// equation that does not exist and one that refers to itself, directly or not, are 0 (PS2312).
/// </para>
/// <para>
/// The operands of guides are integers and names. A fraction is therefore a guide of its own (<c>*/ n 1 d</c>), and products are collected first, so that
/// <c>$0*sin(?f0*(pi/180))</c> becomes one <c>sin</c> with the angle <c>*/ f0 60000 1</c>.
/// </para>
/// </remarks>
internal sealed class OdfFormulaToGuides
{
    private const double UnitsPerHalfTurn = 10_800_000;

    // A modifier with a fraction is held in thousandths.
    private const int ModifierScale = 1000;

    private readonly double[] _modifiers;
    private readonly Operand[] _modifierGuides;
    private readonly Dictionary<string, Equation> _equations = new(StringComparer.Ordinal);
    private readonly OdfGeometrySpace _space;
    private readonly DiagnosticsReporter _reporter;
    private readonly OdfLoadReportBuilder? _losses;
    private readonly DiagnosticLocation? _location;
    private readonly List<GeometryGuide> _adjusts = [];
    private readonly List<GeometryGuide> _guides = [];
    private int _names;

    /// <summary>Initializes the conversion.</summary>
    /// <param name="modifiers">The values of <c>draw:modifiers</c>.</param>
    /// <param name="equations">The equations; of two with one name the first counts.</param>
    /// <param name="space">What the constants stand for.</param>
    /// <param name="reporter">Where invalid formulas are reported.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <param name="losses">Where an invalid formula is recorded for the load report, or <see langword="null"/>.</param>
    public OdfFormulaToGuides(
        IReadOnlyList<double> modifiers,
        IReadOnlyList<(string Name, string? Formula)> equations,
        OdfGeometrySpace space,
        DiagnosticsReporter reporter,
        DiagnosticLocation? location,
        OdfLoadReportBuilder? losses = null)
    {
        ArgumentNullException.ThrowIfNull(modifiers);
        ArgumentNullException.ThrowIfNull(equations);
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(reporter);
        _space = space;
        _reporter = reporter;
        _losses = losses;
        _location = location;
        _modifiers = [.. modifiers];
        _modifierGuides = new Operand[_modifiers.Length];
        for (int i = 0; i < _modifiers.Length; i++)
        {
            _modifierGuides[i] = CreateAdjust(i, _modifiers[i]);
        }

        foreach ((string name, string? formula) in equations)
        {
            _ = _equations.TryAdd(name, new Equation(formula));
        }
    }

    /// <summary>Gets the adjust values, one for each modifier.</summary>
    public IReadOnlyList<GeometryGuide> Adjusts => _adjusts;

    /// <summary>Gets the guides made so far.</summary>
    public List<GeometryGuide> Guides => _guides;

    /// <summary>Gets the name of the adjust value of a modifier.</summary>
    /// <param name="index">The index of the modifier.</param>
    /// <returns>The name, or <see langword="null"/> when there is no such modifier.</returns>
    public string? AdjustName(int index)
    {
        return (uint)index < (uint)_adjusts.Count ? _adjusts[index].Name : null;
    }

    /// <summary>Gets the factor between a modifier and its adjust value.</summary>
    /// <param name="index">The index of the modifier.</param>
    /// <returns>1, or 1000 for a modifier with a fraction.</returns>
    public int AdjustScale(int index)
    {
        return (uint)index < (uint)_modifiers.Length && !IsWhole(_modifiers[index]) ? ModifierScale : 1;
    }

    /// <summary>Computes the value of an expression for the current size.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The value; always finite.</returns>
    public double Evaluate(OdfExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ResolveAll(expression);
        return Compute(expression);
    }

    /// <summary>Gives a guide or a number for an expression.</summary>
    /// <param name="expression">The expression.</param>
    /// <returns>The value; a fraction is a guide.</returns>
    public GeometryValue ToValue(OdfExpression expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ResolveAll(expression);
        return ToValue(Emit(expression));
    }

    /// <summary>Adds a guide with a name that nothing else has.</summary>
    /// <param name="op">The operator.</param>
    /// <param name="a">The first operand.</param>
    /// <param name="b">The second operand.</param>
    /// <param name="c">The third operand.</param>
    /// <returns>The reference to the guide.</returns>
    public GeometryValue Add(GuideOperator op, GeometryValue a, GeometryValue? b = null, GeometryValue? c = null)
    {
        string name = "_" + _names.ToString(CultureInfo.InvariantCulture);
        _names++;
        _guides.Add(new GeometryGuide(name, new GuideFormula(op, a, b, c)));
        return GeometryValue.Guide(name);
    }

    // Equations may refer to each other in any order and in long chains, so they are visited with a stack of their own.
    private void ResolveAll(OdfExpression expression)
    {
        var names = new List<string>();
        expression.CollectEquations(names);
        var stack = new Stack<(string Name, Equation Equation, bool Finished)>();
        for (int i = names.Count - 1; i >= 0; i--)
        {
            Push(stack, names[i]);
        }

        while (stack.TryPop(out (string Name, Equation Equation, bool Finished) next))
        {
            Equation equation = next.Equation;
            if (next.Finished)
            {
                equation.Value = Compute(equation.Expression!);
                int count = _guides.Count;
                equation.Guide = Emit(equation.Expression!);
                Rename(next.Name, count, equation);
                equation.State = EquationState.Done;
                continue;
            }

            if (equation.State != EquationState.New)
            {
                continue;
            }

            if (!OdfFormulaParser.TryParse(equation.Formula, out OdfExpression? parsed))
            {
                equation.State = EquationState.Done;
                ReportInvalid();
                continue;
            }

            equation.Expression = parsed;
            equation.State = EquationState.Active;
            stack.Push((next.Name, equation, true));
            names.Clear();
            parsed.CollectEquations(names);
            for (int i = names.Count - 1; i >= 0; i--)
            {
                Push(stack, names[i]);
            }
        }
    }

    private void Push(Stack<(string Name, Equation Equation, bool Finished)> stack, string name)
    {
        if (!_equations.TryGetValue(name, out Equation? equation))
        {
            // Known from now on, so that it is reported once.
            equation = new Equation(null) { State = EquationState.Done };
            _equations.Add(name, equation);
            ReportInvalid();
        }
        else if (equation.State == EquationState.Active)
        {
            // The equation waits for this one: it counts as 0 here.
            ReportInvalid();
        }
        else if (equation.State == EquationState.New)
        {
            stack.Push((name, equation, false));
        }
    }

    private void ReportInvalid()
    {
        if (_losses is not null)
        {
            _losses.Report(DiagnosticDescriptors.InvalidEnhancedGeometryFormula, _location, deduplicationKey: "odf.geometry.formula");
            return;
        }

        _reporter.Report(DiagnosticDescriptors.InvalidEnhancedGeometryFormula, _location, deduplicationKey: "odf.geometry.formula");
    }

    // The last guide of an equation gets its name, so that the geometry can be read next to the file.
    private void Rename(string name, int count, Equation equation)
    {
        if (_guides.Count == count || equation.Guide.Guide is not { } reference || _guides[^1].Name != reference)
        {
            return;
        }

        string guide = name[0] == '_' || name.StartsWith("adj", StringComparison.Ordinal) || BuiltInGuides.TryFind(name, out _) ? "__" + name : name;
        _guides[^1] = new GeometryGuide(guide, _guides[^1].Formula);
        equation.Guide = new Operand(equation.Guide.Number, guide);
    }

    private double Compute(OdfExpression expression)
    {
        return expression.Evaluate(ModifierValue, EquationValue, _space.ValueOf);
    }

    private double ModifierValue(int index)
    {
        return (uint)index < (uint)_modifiers.Length ? _modifiers[index] : 0;
    }

    private double EquationValue(string name)
    {
        return _equations.TryGetValue(name, out Equation? equation) && equation.State == EquationState.Done ? equation.Value : 0;
    }

    private Operand CreateAdjust(int index, double value)
    {
        string name = "adj" + (index + 1).ToString(CultureInfo.InvariantCulture);
        bool whole = IsWhole(value);
        double held = Math.Clamp(Math.Round(whole ? value : value * ModifierScale, MidpointRounding.AwayFromZero), -GeometryValue.MaxLiteralMagnitude, GeometryValue.MaxLiteralMagnitude);
        _adjusts.Add(new GeometryGuide(name, new GuideFormula(GuideOperator.Value, GeometryValue.Of((long)held))));
        return whole
            ? new Operand(value, name)
            : new Operand(value, Add(GuideOperator.MultiplyDivide, GeometryValue.Guide(name), GeometryValue.Of(1), GeometryValue.Of(ModifierScale)).GuideName);
    }

    private static bool IsWhole(double value)
    {
        return Math.Abs(value) <= GeometryValue.MaxLiteralMagnitude && value == Math.Round(value);
    }

    private Operand Emit(OdfExpression expression)
    {
        switch (expression.Kind)
        {
            case OdfExpressionKind.Number:
                return new Operand(expression.Number, null);
            case OdfExpressionKind.Modifier:
                return (uint)expression.Index < (uint)_modifierGuides.Length ? _modifierGuides[expression.Index] : default;
            case OdfExpressionKind.Equation:
                return _equations.TryGetValue(expression.Name!, out Equation? equation) && equation.State == EquationState.Done ? equation.Guide : default;
            case OdfExpressionKind.Constant:
                double value = _space.ValueOf(expression.Constant);
                return _space.SideOf(expression.Constant) is { } side
                    ? new Operand(value, Add(GuideOperator.MultiplyDivide, GeometryValue.Guide(side), GeometryValue.Of(1), GeometryValue.Of(OdfGeometrySpace.EmuPerLogicalUnit)).GuideName)
                    : new Operand(value, null);
            case OdfExpressionKind.Add or OdfExpressionKind.Subtract:
                return EmitSum(expression);
            case OdfExpressionKind.Multiply or OdfExpressionKind.Divide or OdfExpressionKind.Negate or OdfExpressionKind.Atan or OdfExpressionKind.Atan2
                or OdfExpressionKind.Sin or OdfExpressionKind.Cos or OdfExpressionKind.Tan:
                var product = new Product();
                Collect(expression, false, product);
                return EmitProduct(product);
            default:
                Operand a = Emit(expression.A!);
                Operand b = expression.B is null ? default : Emit(expression.B);
                Operand c = expression.C is null ? default : Emit(expression.C);
                if (a.Guide is null && b.Guide is null && c.Guide is null)
                {
                    return new Operand(OdfExpression.Compute(expression.Kind, a.Number, b.Number, c.Number), null);
                }

                (GuideOperator op, int count) = expression.Kind switch
                {
                    OdfExpressionKind.Abs => (GuideOperator.Absolute, 1),
                    OdfExpressionKind.Sqrt => (GuideOperator.SquareRoot, 1),
                    OdfExpressionKind.Min => (GuideOperator.Minimum, 2),
                    OdfExpressionKind.Max => (GuideOperator.Maximum, 2),
                    _ => (GuideOperator.IfElse, 3),
                };
                GeometryValue first = ToValue(a);
                GeometryValue? second = count > 1 ? ToValue(b) : null;
                GeometryValue? third = count > 2 ? ToValue(c) : null;
                return Reference(Add(op, first, second, third));
        }
    }

    // A sum of any length: the numbers are added now, the rest pairwise as x + y - z.
    private Operand EmitSum(OdfExpression expression)
    {
        double number = 0;
        var plus = new List<GeometryValue>();
        var minus = new List<GeometryValue>();
        CollectSum(expression, false, plus, minus, ref number);
        if (plus.Count == 0 && minus.Count == 0)
        {
            return new Operand(double.IsFinite(number) ? number : 0, null);
        }

        if (number != 0)
        {
            (number > 0 ? plus : minus).Insert(number > 0 ? 0 : minus.Count, ToValue(new Operand(Math.Abs(number), null)));
        }

        GeometryValue sum = plus.Count > 0 ? plus[0] : GeometryValue.Of(0);
        int nextPlus = 1;
        int nextMinus = 0;
        while (nextPlus < plus.Count || nextMinus < minus.Count)
        {
            sum = Add(
                GuideOperator.AddSubtract,
                sum,
                nextPlus < plus.Count ? plus[nextPlus] : GeometryValue.Of(0),
                nextMinus < minus.Count ? minus[nextMinus] : GeometryValue.Of(0));
            nextPlus++;
            nextMinus++;
        }

        return Reference(sum);
    }

    private void CollectSum(OdfExpression expression, bool negative, List<GeometryValue> plus, List<GeometryValue> minus, ref double number)
    {
        if (expression.Kind is OdfExpressionKind.Add or OdfExpressionKind.Subtract)
        {
            CollectSum(expression.A!, negative, plus, minus, ref number);
            CollectSum(expression.B!, negative ^ (expression.Kind == OdfExpressionKind.Subtract), plus, minus, ref number);
            return;
        }

        Operand term = Emit(expression);
        if (term.Guide is null)
        {
            number += negative ? -term.Number : term.Number;
        }
        else
        {
            (negative ? minus : plus).Add(GeometryValue.Guide(term.Guide));
        }
    }

    private void Collect(OdfExpression expression, bool inverse, Product product)
    {
        switch (expression.Kind)
        {
            case OdfExpressionKind.Multiply or OdfExpressionKind.Divide:
                Collect(expression.A!, inverse, product);
                Collect(expression.B!, inverse ^ (expression.Kind == OdfExpressionKind.Divide), product);
                return;
            case OdfExpressionKind.Negate:
                product.Factor = -product.Factor;
                Collect(expression.A!, inverse, product);
                return;
            case OdfExpressionKind.Constant when expression.Constant == OdfGeometryConstant.Pi:
                product.PiPower += inverse ? -1 : 1;
                return;
            case OdfExpressionKind.Atan or OdfExpressionKind.Atan2:
                Operand y = Emit(expression.A!);
                Operand x = expression.B is null ? new Operand(1, null) : Emit(expression.B);
                if (x.Guide is null && y.Guide is null)
                {
                    product.Multiply(DeterministicMath.Atan2(y.Number, x.Number), inverse);
                    return;
                }

                // The guide counts in 60,000ths of a degree, the formula in radians.
                product.Add(Add(GuideOperator.ArcTan2, ToValue(x), ToValue(y)), inverse);
                product.Multiply(1 / UnitsPerHalfTurn, inverse);
                product.PiPower += inverse ? -1 : 1;
                return;
            case OdfExpressionKind.Sin or OdfExpressionKind.Cos or OdfExpressionKind.Tan:
                var angle = new Product();
                Collect(expression.A!, false, angle);
                angle.Factor *= UnitsPerHalfTurn;
                angle.PiPower--;
                Operand units = EmitProduct(angle);
                if (units.Guide is null)
                {
                    product.Multiply(OdfExpression.Compute(expression.Kind, units.Number / UnitsPerHalfTurn * Math.PI, 0, 0), inverse);
                    return;
                }

                GuideOperator op = expression.Kind switch
                {
                    OdfExpressionKind.Sin => GuideOperator.Sine,
                    OdfExpressionKind.Cos => GuideOperator.Cosine,
                    _ => GuideOperator.Tangent,
                };
                if (inverse)
                {
                    product.Add(Add(op, GeometryValue.Of(1), GeometryValue.Guide(units.Guide)), true);
                }
                else
                {
                    product.Turns.Add((op, GeometryValue.Guide(units.Guide)));
                }

                return;
            default:
                Operand factor = Emit(expression);
                if (factor.Guide is null)
                {
                    product.Multiply(factor.Number, inverse);
                }
                else
                {
                    product.Add(GeometryValue.Guide(factor.Guide), inverse);
                }

                return;
        }
    }

    private Operand EmitProduct(Product product)
    {
        double factor = product.Factor * DeterministicMath.Pow(Math.PI, product.PiPower);
        if (factor == 0 || !double.IsFinite(factor))
        {
            return default;
        }

        if (product.Numerators.Count == 0 && product.Denominators.Count == 0 && product.Turns.Count == 0)
        {
            return new Operand(factor, null);
        }

        (long numerator, long denominator) = ToFraction(factor);
        List<GeometryValue> above = product.Numerators;
        List<GeometryValue> below = product.Denominators;
        if (numerator != 1 || above.Count == 0)
        {
            above.Add(GeometryValue.Of(numerator));
        }

        if (denominator != 1)
        {
            below.Add(GeometryValue.Of(denominator));
        }

        GeometryValue result = above[0];
        for (int i = 0; i + 1 < above.Count || i < below.Count; i++)
        {
            result = Add(
                GuideOperator.MultiplyDivide,
                result,
                i + 1 < above.Count ? above[i + 1] : GeometryValue.Of(1),
                i < below.Count ? below[i] : GeometryValue.Of(1));
        }

        foreach ((GuideOperator op, GeometryValue angle) in product.Turns)
        {
            result = Add(op, result, angle);
        }

        return Reference(result);
    }

    private GeometryValue ToValue(Operand operand)
    {
        if (operand.Guide is { } guide)
        {
            return GeometryValue.Guide(guide);
        }

        (long numerator, long denominator) = ToFraction(operand.Number);
        return denominator == 1
            ? GeometryValue.Of(numerator)
            : Add(GuideOperator.MultiplyDivide, GeometryValue.Of(numerator), GeometryValue.Of(1), GeometryValue.Of(denominator));
    }

    private static Operand Reference(GeometryValue value)
    {
        return new Operand(value.Literal, value.GuideName);
    }

    /// <summary>Writes a number as a fraction of two literals: exactly where it is one of small numbers, else to at least twelve digits.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The fraction; a number that no literal can hold is cut to the largest one.</returns>
    internal static (long Numerator, long Denominator) ToFraction(double value)
    {
        const double Largest = GeometryValue.MaxLiteralMagnitude;
        const double Precision = 1e-14;
        const int MaxDivisor = 1000;
        double size = Math.Abs(value);
        if (!(size > 0))
        {
            return (0, 1);
        }

        if (size >= Largest)
        {
            return (value > 0 ? GeometryValue.MaxLiteralMagnitude : -GeometryValue.MaxLiteralMagnitude, 1);
        }

        if (size < 1)
        {
            if (size <= 1 / Largest)
            {
                return (0, 1);
            }

            (long below, long above) = ToFraction(1 / size);
            return (value > 0 ? above : -above, below);
        }

        for (int divisor = 1; divisor <= MaxDivisor && size * divisor <= Largest; divisor++)
        {
            double scaled = size * divisor;
            double whole = Math.Round(scaled);
            if (Math.Abs(scaled - whole) <= whole * Precision)
            {
                return ((long)(value > 0 ? whole : -whole), divisor);
            }
        }

        long power = 1;
        while (size * power * 10 <= Largest)
        {
            power *= 10;
        }

        return ((long)Math.Round(value * power), power);
    }

    private enum EquationState : byte
    {
        New,
        Active,
        Done,
    }

    /// <summary>A number, or the name of a guide.</summary>
    private readonly record struct Operand(double Number, string? Guide);

    private sealed class Equation(string? formula)
    {
        public string? Formula { get; } = formula;

        public OdfExpression? Expression { get; set; }

        public EquationState State { get; set; }

        public double Value { get; set; }

        public Operand Guide { get; set; }
    }

    // Factor * pi^PiPower * numerators / denominators * the functions of angles.
    private sealed class Product
    {
        public double Factor { get; set; } = 1;

        public int PiPower { get; set; }

        public List<GeometryValue> Numerators { get; } = [];

        public List<GeometryValue> Denominators { get; } = [];

        public List<(GuideOperator Operator, GeometryValue Angle)> Turns { get; } = [];

        public void Add(GeometryValue value, bool inverse)
        {
            (inverse ? Denominators : Numerators).Add(value);
        }

        // A division by zero gives 0, as it does in the model.
        public void Multiply(double value, bool inverse)
        {
            Factor = !inverse ? Factor * value : value == 0 ? 0 : Factor / value;
        }
    }
}
