// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The identifier of a function of the supported set (spec 16 section 6.11.8, FR-CHM-304 to FR-CHM-311): one member per function name, in the order of
/// the tables of that section, so that the table of functions is an array indexed by the identifier and a call needs no reflection.
/// </summary>
internal enum FormulaFunctionId : ushort
{
    // P0 (16).
    Sum = 0,
    Average,
    Min,
    Max,
    Count,
    CountA,
    If,
    And,
    Or,
    Not,
    Round,
    Abs,
    Concat,
    Concatenate,
    True,
    False,

    // P1 math (17).
    RoundUp,
    RoundDown,
    Int,
    Trunc,
    Sign,
    Mod,
    Power,
    Sqrt,
    Exp,
    Ln,
    Log,
    Log10,
    Pi,
    Product,
    SumProduct,
    Rand,
    RandBetween,

    // P1 conditional (7).
    SumIf,
    SumIfs,
    CountIf,
    CountIfs,
    AverageIf,
    AverageIfs,
    CountBlank,

    // P1 statistical (15).
    Median,
    Stdev,
    StdevS,
    StdevP,
    Var,
    VarS,
    VarP,
    Large,
    Small,
    Rank,
    RankEq,
    Percentile,
    PercentileInc,
    Quartile,
    QuartileInc,

    // P1 logical and information (10).
    IfError,
    IfNa,
    IsBlank,
    IsNumber,
    IsText,
    IsLogical,
    IsError,
    IsErr,
    IsNa,
    Na,

    // P1 text (13).
    Text,
    Value,
    Left,
    Right,
    Mid,
    Len,
    Find,
    Search,
    Upper,
    Lower,
    Trim,
    Substitute,
    Rept,

    // P1 date and time (13).
    Date,
    Time,
    Year,
    Month,
    Day,
    Hour,
    Minute,
    Second,
    EDate,
    EoMonth,
    Weekday,
    Today,
    Now,

    // P1 lookup and reference (9).
    Index,
    Match,
    VLookup,
    HLookup,
    Choose,
    Row,
    Column,
    Rows,
    Columns,

    // P2 modern Excel (12).
    XLookup,
    XMatch,
    Ifs,
    Switch,
    MaxIfs,
    MinIfs,
    TextJoin,
    Let,
    Sequence,
    Filter,
    Sort,
    Unique,
}

/// <summary>What a function needs to be known about besides its argument counts.</summary>
[Flags]
internal enum FunctionFlags : byte
{
    /// <summary>Nothing special.</summary>
    None = 0,

    /// <summary>The function is volatile (spec 16 section 6.12.6): <c>TODAY</c>, <c>NOW</c>, <c>RAND</c> and <c>RANDBETWEEN</c>.</summary>
    Volatile = 1,

    /// <summary>The number of arguments must be even (<c>COUNTIFS</c>, <c>IFS</c>: pairs of arguments).</summary>
    EvenArgumentCount = 2,

    /// <summary>The number of arguments must be odd (<c>SUMIFS</c>, <c>MAXIFS</c>, <c>LET</c>: a first argument and then pairs).</summary>
    OddArgumentCount = 4,
}

/// <summary>
/// What the function table knows about one function (spec 16 section 6.11.8): its identifier, its name without a future-function prefix, the
/// number of arguments it takes and which of them are evaluated only on demand.
/// </summary>
/// <param name="Id">The identifier, which is the index of the descriptor in the table.</param>
/// <param name="Name">The name as the API shows it, without <c>_xlfn.</c>, <c>_xlfn._xlws.</c> or <c>_xlpm.</c>.</param>
/// <param name="MinArguments">The fewest arguments.</param>
/// <param name="MaxArguments">The most arguments; at most 255.</param>
/// <param name="LazyMask">Bit <c>i</c> is set when argument <c>i</c> (below 64) is evaluated only when the function asks for it.</param>
/// <param name="LazyFrom">The index from which every argument is evaluated only on demand, or -1 for none.</param>
/// <param name="Flags">Whether the function is volatile and which parity of argument counts it accepts.</param>
internal readonly record struct FunctionDescriptor(FormulaFunctionId Id, string Name, int MinArguments, int MaxArguments, ulong LazyMask, int LazyFrom, FunctionFlags Flags)
{
    /// <summary>Gets a value that tells whether the function is volatile.</summary>
    internal bool IsVolatile => (Flags & FunctionFlags.Volatile) != 0;

    /// <summary>Tells whether an argument is evaluated only when the function asks for it, as the branches of <c>IF</c> are.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns><see langword="true"/> for a lazy argument.</returns>
    internal bool IsLazy(int index)
    {
        if (LazyFrom >= 0 && index >= LazyFrom)
        {
            return true;
        }

        return (uint)index < 64u && ((LazyMask >> index) & 1UL) != 0;
    }

    /// <summary>Tells whether a call may have a number of arguments.</summary>
    /// <param name="count">The number of arguments, empty ones included.</param>
    /// <returns><see langword="true"/> when the count is within the range and has the parity the function needs.</returns>
    internal bool AcceptsArgumentCount(int count)
    {
        if (count < MinArguments || count > MaxArguments)
        {
            return false;
        }

        if ((Flags & FunctionFlags.EvenArgumentCount) != 0 && (count & 1) != 0)
        {
            return false;
        }

        return (Flags & FunctionFlags.OddArgumentCount) == 0 || (count & 1) != 0;
    }
}

/// <summary>
/// Evaluates one function of the supported set. The call has evaluated the arguments that are not lazy, in order; the function reads them through
/// <see cref="FunctionCall"/> and evaluates the lazy ones itself.
/// </summary>
/// <param name="call">The call.</param>
/// <returns>The result: a scalar, a reference (as <c>INDEX</c> gives) or an array.</returns>
internal delegate FormulaValue FunctionImplementation(FunctionCall call);

/// <summary>
/// The environment of the formula cell whose functions are evaluated (spec 16 sections 6.11.9 and 6.12.4): the workbook's record of unsupported
/// functions, and the cell's cached value, which a formula that met an unsupported function keeps (FR-CHM-313).
/// </summary>
internal sealed class FunctionContext
{
    private readonly TimeProvider _time = TimeProvider.System;

    /// <summary>Initializes the context of one formula cell.</summary>
    /// <param name="unsupported">The record of unsupported functions of the workbook, shared by every cell of a recalculation; <see langword="null"/> for a record that reports nothing.</param>
    /// <param name="cachedValue">The cached value of the formula cell; <see cref="CellValue.Empty"/> when the cell has none.</param>
    internal FunctionContext(UnsupportedFunctionLog? unsupported = null, CellValue cachedValue = default)
    {
        Unsupported = unsupported ?? new UnsupportedFunctionLog(null);
        CachedValue = cachedValue;
    }

    /// <summary>Gets the record of unsupported functions of the workbook.</summary>
    internal UnsupportedFunctionLog Unsupported { get; }

    /// <summary>Gets the cached value of the formula cell; empty when it has none.</summary>
    internal CellValue CachedValue { get; }

    /// <summary>
    /// Gets the time source that <c>TODAY</c> and <c>NOW</c> read (spec 16 section 6.12.6, through <see cref="TimeProvider.GetLocalNow"/>); the
    /// system clock unless the context was made by the recalculation, which sets <c>RecalculationOptions.Time</c> or else the workbook's clock of the
    /// load or create options (<see cref="Calculation.VolatileContext"/>). Nothing else in a function reads the clock.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    internal TimeProvider Time
    {
        get => _time;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _time = value;
        }
    }

    /// <summary>
    /// Gets the source of the numbers of <c>RAND</c> and <c>RANDBETWEEN</c> for the cell (spec 16 section 6.12.6): the recalculation sets a counter-based
    /// source keyed by seed, worksheet, row and column (<see cref="Calculation.CounterRandom"/>). <see langword="null"/> when none was set, which makes
    /// both functions unsupported.
    /// </summary>
    internal IFormulaRandomSource? RandomSource { get; init; }

    /// <summary>Gets the formula cell, or <see langword="null"/> when the context is not of a cell.</summary>
    internal (Worksheet Sheet, int Row, int Column)? Cell { get; init; }

    /// <summary>Gets the place of the formula cell for a diagnostic, or <see langword="null"/>.</summary>
    /// <returns>The place.</returns>
    internal DiagnosticLocation? Locate()
    {
        return Cell is { } cell ? cell.Sheet.Workbook.LocateCell(cell.Sheet, cell.Row, cell.Column) : null;
    }

    /// <summary>Gets a value that tells whether a function outside the supported set was met while the cell's formula was evaluated.</summary>
    internal bool UnsupportedMet { get; private set; }

    /// <summary>Notes that a function outside the supported set was met in the formula of the cell.</summary>
    internal void MarkUnsupportedMet()
    {
        UnsupportedMet = true;
    }

    /// <summary>
    /// Gives the value that the cell takes after its formula was evaluated (FR-CHM-313): when an unsupported function was met and the cell has a cached
    /// value, the cached value, so that neither the cell, its dependants nor the chart caches change; otherwise the value that was computed, which is
    /// <c>#NAME?</c> where the unsupported function was the result.
    /// </summary>
    /// <param name="computed">The value of the evaluation.</param>
    /// <returns>The value to commit.</returns>
    internal CellValue ResolveResult(CellValue computed)
    {
        return UnsupportedMet && !CachedValue.IsEmpty ? CachedValue : computed;
    }
}

/// <summary>
/// A call of a function of the supported set while it is evaluated: the arguments as the formula wrote them, evaluated without reduction (a
/// reference stays a reference), and the helpers that read one as a scalar, a number, text or a Boolean.
/// </summary>
/// <remarks>
/// An argument that the function table marks lazy is evaluated by the first <see cref="Argument"/> that asks for it, and not before, so that
/// <c>IF</c>, <c>CHOOSE</c>, <c>IFERROR</c> and the other functions of spec 16 section 6.12.7 evaluate only the arguments they select. Each argument is
/// evaluated at most once.
/// </remarks>
internal sealed class FunctionCall
{
    private readonly FormulaValue?[] _values;
    private readonly FunctionCall? _parent;

    /// <summary>Initializes a call. <see cref="FunctionDispatcher"/> evaluates the arguments that are not lazy, in order.</summary>
    /// <param name="descriptor">The function.</param>
    /// <param name="expression">The call as the formula wrote it.</param>
    /// <param name="evaluator">The evaluator of the formula.</param>
    /// <param name="context">The environment of the formula cell.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal FunctionCall(FunctionDescriptor descriptor, FormulaFunctionCallExpression expression, FormulaEvaluator evaluator, FunctionContext context)
    {
        ArgumentNullException.ThrowIfNull(expression);
        ArgumentNullException.ThrowIfNull(evaluator);
        ArgumentNullException.ThrowIfNull(context);
        Descriptor = descriptor;
        Expression = expression;
        Evaluator = evaluator;
        Context = context;
        _values = new FormulaValue?[expression.Arguments.Count];
    }

    private FunctionCall(FunctionCall parent)
    {
        Descriptor = parent.Descriptor;
        Expression = parent.Expression;
        Evaluator = parent.Evaluator;
        Context = parent.Context;
        _values = new FormulaValue?[parent._values.Length];
        _parent = parent;
    }

    /// <summary>Gets what the table knows about the function.</summary>
    internal FunctionDescriptor Descriptor { get; }

    /// <summary>Gets the call as the formula wrote it.</summary>
    internal FormulaFunctionCallExpression Expression { get; }

    /// <summary>Gets the evaluator of the formula, which reads cells and applies the operators.</summary>
    internal FormulaEvaluator Evaluator { get; }

    /// <summary>Gets the environment of the formula cell.</summary>
    internal FunctionContext Context { get; }

    /// <summary>Gets the number of arguments, empty ones included.</summary>
    internal int ArgumentCount => _values.Length;

    /// <summary>Tells whether an argument was left empty, as in <c>IF(A1,,2)</c>.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns><see langword="true"/> for a missing argument.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the position of an argument.</exception>
    internal bool IsMissing(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_values.Length);
        return Expression.Arguments[index] is FormulaMissingArgumentExpression;
    }

    /// <summary>Gets the value of an argument without reducing it: a scalar, a reference or an array. A lazy argument is evaluated now.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is not the position of an argument.</exception>
    internal FormulaValue Argument(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_values.Length);
        if (_values[index] is { } known)
        {
            return known;
        }

        // An element call of a lifted function shares the arguments it does not replace with the call it was made from, so each is evaluated
        // once. An array argument of a P2 function is evaluated in array mode (ArrayEvaluation.IsArrayParameter).
        FormulaValue value;
        if (_parent is not null)
        {
            value = _parent.Argument(index);
        }
        else if (ArrayEvaluation.IsArrayParameter(Descriptor.Id, index))
        {
            value = Evaluator.EvaluateInArrayMode(Expression.Arguments[index]);
        }
        else
        {
            value = Evaluator.Evaluate(Expression.Arguments[index]);
        }

        _values[index] = value;
        return value;
    }

    /// <summary>
    /// Makes the call of one element of a lifted function (spec 16 section 6.12.7): the arguments at <paramref name="indexes"/> are replaced by
    /// <paramref name="values"/>, and every other argument is the one of this call, evaluated at most once for all elements.
    /// </summary>
    /// <param name="indexes">The zero-based positions of the replaced arguments.</param>
    /// <param name="values">The values that replace them, in the same order.</param>
    /// <returns>The call of the element.</returns>
    /// <exception cref="ArgumentException">The two spans differ in length.</exception>
    internal FunctionCall ForElement(ReadOnlySpan<int> indexes, ReadOnlySpan<CellValue> values)
    {
        if (indexes.Length != values.Length)
        {
            throw new ArgumentException("Every replaced argument needs one value.", nameof(values));
        }

        var element = new FunctionCall(this);
        for (int i = 0; i < indexes.Length; i++)
        {
            element._values[indexes[i]] = FormulaValue.FromScalar(values[i]);
        }

        return element;
    }

    /// <summary>Gets an argument reduced to one value by implicit intersection (spec 16 section 6.12.7); an empty cell stays empty.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns>The value.</returns>
    internal CellValue Scalar(int index)
    {
        return Evaluator.ToScalar(Argument(index));
    }

    /// <summary>Gets an argument as a number by the coercion table of spec 16 section 6.11.3.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns>A number value, or the error of the argument or of the conversion.</returns>
    internal CellValue Number(int index)
    {
        return Coercion.ToNumber(Scalar(index), Evaluator.Culture, Evaluator.DateSystem);
    }

    /// <summary>Gets an argument as text by the coercion table of spec 16 section 6.11.3.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns>A text value, or the error of the argument.</returns>
    internal CellValue Text(int index)
    {
        return Coercion.ToText(Scalar(index));
    }

    /// <summary>Gets an argument as a Boolean by the coercion table of spec 16 section 6.11.3.</summary>
    /// <param name="index">The zero-based position of the argument.</param>
    /// <returns>A Boolean value, or the error of the argument or of the conversion.</returns>
    internal CellValue Boolean(int index)
    {
        return Coercion.ToBoolean(Scalar(index));
    }
}

/// <summary>
/// The implementations of the functions, indexed by <see cref="FormulaFunctionId"/>. <see cref="Default"/> holds the library; every family of
/// functions (T16.21.02 to T16.21.08) adds one line to <see cref="Default"/>'s builder, <c>RegisterFamilies</c>, so that the table needs no
/// reflection and no static constructor order. A function whose implementation is not registered is handled as unsupported.
/// </summary>
internal sealed class FunctionBindings
{
    private readonly FunctionImplementation?[] _implementations = new FunctionImplementation?[FunctionTable.Count];

    /// <summary>Gets the bindings of the library.</summary>
    internal static FunctionBindings Default { get; } = CreateDefault();

    /// <summary>Gets the implementation of a function.</summary>
    /// <param name="id">The function.</param>
    /// <returns>The implementation, or <see langword="null"/> when none is registered.</returns>
    internal FunctionImplementation? Get(FormulaFunctionId id)
    {
        return (uint)id < (uint)_implementations.Length ? _implementations[(int)id] : null;
    }

    /// <summary>Registers the implementation of a function; a later registration replaces an earlier one.</summary>
    /// <param name="id">The function.</param>
    /// <param name="implementation">The implementation.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is not a member of <see cref="FormulaFunctionId"/>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="implementation"/> is <see langword="null"/>.</exception>
    internal void Set(FormulaFunctionId id, FunctionImplementation implementation)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)id, (uint)_implementations.Length);
        ArgumentNullException.ThrowIfNull(implementation);
        _implementations[(int)id] = implementation;
    }

    private static FunctionBindings CreateDefault()
    {
        var bindings = new FunctionBindings();
        RegisterFamilies(bindings);
        return bindings;
    }

    // Each family task adds its registration here, for example: CoreFunctions.Register(bindings);
    private static void RegisterFamilies(FunctionBindings bindings)
    {
        CoreFunctions.Register(bindings);
        MathFunctions.Register(bindings);
        StatisticalFunctions.Register(bindings);
        DateTimeFunctions.Register(bindings);
        LookupFunctions.Register(bindings);
        ConditionalFunctions.Register(bindings);
        TextFunctions.Register(bindings);
        InformationFunctions.Register(bindings);
        ModernFunctions.Register(bindings);
    }
}

/// <summary>
/// The static table of the functions of spec 16 section 6.11.8 (FR-CHM-304 to FR-CHM-311): for each <see cref="FormulaFunctionId"/> its name, its
/// argument counts, which arguments are lazy and whether it is volatile, and the lookup by name that a call goes through. Names are matched without
/// regard to case and without the future-function prefix (<see cref="FutureFunctionPrefixes"/> decides which prefix a function is stored with).
/// </summary>
internal static class FunctionTable
{
    private const int MaxArguments = 255;

    private static readonly FunctionDescriptor[] s_descriptors = BuildDescriptors();
    private static readonly Dictionary<string, FormulaFunctionId> s_byName = BuildNames();

    /// <summary>Gets the number of functions in the table.</summary>
    internal static int Count => s_descriptors.Length;

    /// <summary>Gets what the table knows about a function.</summary>
    /// <param name="id">The function.</param>
    /// <returns>The descriptor.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="id"/> is not a member of <see cref="FormulaFunctionId"/>.</exception>
    internal static FunctionDescriptor Describe(FormulaFunctionId id)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)id, (uint)s_descriptors.Length);
        return s_descriptors[(int)id];
    }

    /// <summary>Finds a function by name.</summary>
    /// <param name="name">The name without a future-function prefix, in any case.</param>
    /// <param name="descriptor">The descriptor of the function.</param>
    /// <returns><see langword="true"/> when the function is in the supported set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    internal static bool TryFind(string name, out FunctionDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (s_byName.TryGetValue(name, out FormulaFunctionId id))
        {
            descriptor = s_descriptors[(int)id];
            return true;
        }

        descriptor = default;
        return false;
    }

    private static Dictionary<string, FormulaFunctionId> BuildNames()
    {
        var names = new Dictionary<string, FormulaFunctionId>(s_descriptors.Length, StringComparer.OrdinalIgnoreCase);
        foreach (FunctionDescriptor descriptor in s_descriptors)
        {
            names.Add(descriptor.Name, descriptor.Id);
        }

        return names;
    }

    private static FunctionDescriptor F(FormulaFunctionId id, string name, int min, int max, ulong lazyMask = 0, int lazyFrom = -1, FunctionFlags flags = FunctionFlags.None)
    {
        return new FunctionDescriptor(id, name, min, max, lazyMask, lazyFrom, flags);
    }

    // The rows follow the tables of spec 16 section 6.11.8, in the order of FormulaFunctionId.
    private static FunctionDescriptor[] BuildDescriptors()
    {
        const FunctionFlags Even = FunctionFlags.EvenArgumentCount;
        const FunctionFlags Odd = FunctionFlags.OddArgumentCount;
        const FunctionFlags VolatileFlag = FunctionFlags.Volatile;
        const ulong Second = 1UL << 1;
        const ulong SecondAndThird = (1UL << 1) | (1UL << 2);

        FunctionDescriptor[] descriptors =
        [
            // P0.
            F(FormulaFunctionId.Sum, "SUM", 1, MaxArguments),
            F(FormulaFunctionId.Average, "AVERAGE", 1, MaxArguments),
            F(FormulaFunctionId.Min, "MIN", 1, MaxArguments),
            F(FormulaFunctionId.Max, "MAX", 1, MaxArguments),
            F(FormulaFunctionId.Count, "COUNT", 1, MaxArguments),
            F(FormulaFunctionId.CountA, "COUNTA", 1, MaxArguments),
            F(FormulaFunctionId.If, "IF", 1, 3, lazyMask: SecondAndThird),
            F(FormulaFunctionId.And, "AND", 1, MaxArguments),
            F(FormulaFunctionId.Or, "OR", 1, MaxArguments),
            F(FormulaFunctionId.Not, "NOT", 1, 1),
            F(FormulaFunctionId.Round, "ROUND", 2, 2),
            F(FormulaFunctionId.Abs, "ABS", 1, 1),
            F(FormulaFunctionId.Concat, "CONCAT", 1, MaxArguments),
            F(FormulaFunctionId.Concatenate, "CONCATENATE", 1, MaxArguments),
            F(FormulaFunctionId.True, "TRUE", 0, 0),
            F(FormulaFunctionId.False, "FALSE", 0, 0),

            // P1 math.
            F(FormulaFunctionId.RoundUp, "ROUNDUP", 2, 2),
            F(FormulaFunctionId.RoundDown, "ROUNDDOWN", 2, 2),
            F(FormulaFunctionId.Int, "INT", 1, 1),
            F(FormulaFunctionId.Trunc, "TRUNC", 1, 2),
            F(FormulaFunctionId.Sign, "SIGN", 1, 1),
            F(FormulaFunctionId.Mod, "MOD", 2, 2),
            F(FormulaFunctionId.Power, "POWER", 2, 2),
            F(FormulaFunctionId.Sqrt, "SQRT", 1, 1),
            F(FormulaFunctionId.Exp, "EXP", 1, 1),
            F(FormulaFunctionId.Ln, "LN", 1, 1),
            F(FormulaFunctionId.Log, "LOG", 1, 2),
            F(FormulaFunctionId.Log10, "LOG10", 1, 1),
            F(FormulaFunctionId.Pi, "PI", 0, 0),
            F(FormulaFunctionId.Product, "PRODUCT", 1, MaxArguments),
            F(FormulaFunctionId.SumProduct, "SUMPRODUCT", 1, MaxArguments),
            F(FormulaFunctionId.Rand, "RAND", 0, 0, flags: VolatileFlag),
            F(FormulaFunctionId.RandBetween, "RANDBETWEEN", 2, 2, flags: VolatileFlag),

            // P1 conditional.
            F(FormulaFunctionId.SumIf, "SUMIF", 2, 3),
            F(FormulaFunctionId.SumIfs, "SUMIFS", 3, MaxArguments, flags: Odd),
            F(FormulaFunctionId.CountIf, "COUNTIF", 2, 2),
            F(FormulaFunctionId.CountIfs, "COUNTIFS", 2, MaxArguments - 1, flags: Even),
            F(FormulaFunctionId.AverageIf, "AVERAGEIF", 2, 3),
            F(FormulaFunctionId.AverageIfs, "AVERAGEIFS", 3, MaxArguments, flags: Odd),
            F(FormulaFunctionId.CountBlank, "COUNTBLANK", 1, 1),

            // P1 statistical.
            F(FormulaFunctionId.Median, "MEDIAN", 1, MaxArguments),
            F(FormulaFunctionId.Stdev, "STDEV", 1, MaxArguments),
            F(FormulaFunctionId.StdevS, "STDEV.S", 1, MaxArguments),
            F(FormulaFunctionId.StdevP, "STDEV.P", 1, MaxArguments),
            F(FormulaFunctionId.Var, "VAR", 1, MaxArguments),
            F(FormulaFunctionId.VarS, "VAR.S", 1, MaxArguments),
            F(FormulaFunctionId.VarP, "VAR.P", 1, MaxArguments),
            F(FormulaFunctionId.Large, "LARGE", 2, 2),
            F(FormulaFunctionId.Small, "SMALL", 2, 2),
            F(FormulaFunctionId.Rank, "RANK", 2, 3),
            F(FormulaFunctionId.RankEq, "RANK.EQ", 2, 3),
            F(FormulaFunctionId.Percentile, "PERCENTILE", 2, 2),
            F(FormulaFunctionId.PercentileInc, "PERCENTILE.INC", 2, 2),
            F(FormulaFunctionId.Quartile, "QUARTILE", 2, 2),
            F(FormulaFunctionId.QuartileInc, "QUARTILE.INC", 2, 2),

            // P1 logical and information.
            F(FormulaFunctionId.IfError, "IFERROR", 2, 2, lazyMask: Second),
            F(FormulaFunctionId.IfNa, "IFNA", 2, 2, lazyMask: Second),
            F(FormulaFunctionId.IsBlank, "ISBLANK", 1, 1),
            F(FormulaFunctionId.IsNumber, "ISNUMBER", 1, 1),
            F(FormulaFunctionId.IsText, "ISTEXT", 1, 1),
            F(FormulaFunctionId.IsLogical, "ISLOGICAL", 1, 1),
            F(FormulaFunctionId.IsError, "ISERROR", 1, 1),
            F(FormulaFunctionId.IsErr, "ISERR", 1, 1),
            F(FormulaFunctionId.IsNa, "ISNA", 1, 1),
            F(FormulaFunctionId.Na, "NA", 0, 0),

            // P1 text.
            F(FormulaFunctionId.Text, "TEXT", 2, 2),
            F(FormulaFunctionId.Value, "VALUE", 1, 1),
            F(FormulaFunctionId.Left, "LEFT", 1, 2),
            F(FormulaFunctionId.Right, "RIGHT", 1, 2),
            F(FormulaFunctionId.Mid, "MID", 3, 3),
            F(FormulaFunctionId.Len, "LEN", 1, 1),
            F(FormulaFunctionId.Find, "FIND", 2, 3),
            F(FormulaFunctionId.Search, "SEARCH", 2, 3),
            F(FormulaFunctionId.Upper, "UPPER", 1, 1),
            F(FormulaFunctionId.Lower, "LOWER", 1, 1),
            F(FormulaFunctionId.Trim, "TRIM", 1, 1),
            F(FormulaFunctionId.Substitute, "SUBSTITUTE", 3, 4),
            F(FormulaFunctionId.Rept, "REPT", 2, 2),

            // P1 date and time.
            F(FormulaFunctionId.Date, "DATE", 3, 3),
            F(FormulaFunctionId.Time, "TIME", 3, 3),
            F(FormulaFunctionId.Year, "YEAR", 1, 1),
            F(FormulaFunctionId.Month, "MONTH", 1, 1),
            F(FormulaFunctionId.Day, "DAY", 1, 1),
            F(FormulaFunctionId.Hour, "HOUR", 1, 1),
            F(FormulaFunctionId.Minute, "MINUTE", 1, 1),
            F(FormulaFunctionId.Second, "SECOND", 1, 1),
            F(FormulaFunctionId.EDate, "EDATE", 2, 2),
            F(FormulaFunctionId.EoMonth, "EOMONTH", 2, 2),
            F(FormulaFunctionId.Weekday, "WEEKDAY", 1, 2),
            F(FormulaFunctionId.Today, "TODAY", 0, 0, flags: VolatileFlag),
            F(FormulaFunctionId.Now, "NOW", 0, 0, flags: VolatileFlag),

            // P1 lookup and reference.
            F(FormulaFunctionId.Index, "INDEX", 2, 4),
            F(FormulaFunctionId.Match, "MATCH", 2, 3),
            F(FormulaFunctionId.VLookup, "VLOOKUP", 3, 4),
            F(FormulaFunctionId.HLookup, "HLOOKUP", 3, 4),
            F(FormulaFunctionId.Choose, "CHOOSE", 2, 254, lazyFrom: 1),
            F(FormulaFunctionId.Row, "ROW", 0, 1),
            F(FormulaFunctionId.Column, "COLUMN", 0, 1),
            F(FormulaFunctionId.Rows, "ROWS", 1, 1),
            F(FormulaFunctionId.Columns, "COLUMNS", 1, 1),

            // P2 modern Excel.
            F(FormulaFunctionId.XLookup, "XLOOKUP", 3, 6),
            F(FormulaFunctionId.XMatch, "XMATCH", 2, 4),
            F(FormulaFunctionId.Ifs, "IFS", 2, 254, lazyFrom: 0, flags: Even),
            F(FormulaFunctionId.Switch, "SWITCH", 3, 254, lazyFrom: 1),
            F(FormulaFunctionId.MaxIfs, "MAXIFS", 3, MaxArguments, flags: Odd),
            F(FormulaFunctionId.MinIfs, "MINIFS", 3, MaxArguments, flags: Odd),
            F(FormulaFunctionId.TextJoin, "TEXTJOIN", 3, MaxArguments),
            F(FormulaFunctionId.Let, "LET", 3, MaxArguments, lazyFrom: 0, flags: Odd),
            F(FormulaFunctionId.Sequence, "SEQUENCE", 1, 4),
            F(FormulaFunctionId.Filter, "FILTER", 2, 3),
            F(FormulaFunctionId.Sort, "SORT", 1, 4),
            F(FormulaFunctionId.Unique, "UNIQUE", 1, 3),
        ];

        for (int i = 0; i < descriptors.Length; i++)
        {
            if ((int)descriptors[i].Id != i)
            {
                throw new InvalidOperationException("The function table is out of order at " + descriptors[i].Name + ".");
            }
        }

        return descriptors;
    }
}

/// <summary>
/// Dispatches the function calls of a formula (spec 16 section 6.11.8, FR-CHM-313) through <see cref="FunctionTable"/> to the implementations of
/// <see cref="FunctionBindings"/>: a call is looked up by name, its argument count is checked, the arguments that are not lazy are evaluated in order,
/// and the implementation runs. A function outside the table, and a function in it without an implementation, is unsupported
/// (<see cref="UnsupportedFunctions"/>).
/// </summary>
/// <remarks>
/// Decisions where the spec is silent. A call whose argument count the function does not accept gives <c>#VALUE!</c> (Excel refuses to enter such a
/// formula, so a file that holds one is damaged and has no right answer). A call with a workbook prefix (<c>[1]!Name(</c>, a function of another workbook) or the
/// <c>_xlpm.</c> prefix of a <c>LET</c> parameter is not a function of the supported set. The prefix of a future function is ignored when the call is
/// looked up, so <c>_xlfn.SUM</c> and <c>CONCAT</c> both resolve.
/// </remarks>
internal sealed class FunctionDispatcher : IFormulaFunctions
{
    private readonly FunctionContext _context;
    private readonly FunctionBindings _bindings;

    /// <summary>Initializes the dispatcher of one formula cell.</summary>
    /// <param name="context">The environment of the formula cell.</param>
    /// <param name="bindings">The implementations, or <see langword="null"/> for those of the library.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    internal FunctionDispatcher(FunctionContext context, FunctionBindings? bindings = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _bindings = bindings ?? FunctionBindings.Default;
    }

    /// <inheritdoc/>
    public FormulaValue Call(FormulaFunctionCallExpression call, FormulaEvaluator evaluator)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(evaluator);
        if (call.Workbook is not null || call.Prefix == FormulaPrefix.Parameter || !FunctionTable.TryFind(call.Name, out FunctionDescriptor descriptor))
        {
            return Unsupported(call);
        }

        FunctionImplementation? implementation = _bindings.Get(descriptor.Id);
        if (implementation is null)
        {
            return Unsupported(call);
        }

        if (!descriptor.AcceptsArgumentCount(call.Arguments.Count))
        {
            return FormulaValue.FromError(CellError.Value);
        }

        var functionCall = new FunctionCall(descriptor, call, evaluator, _context);
        for (int i = 0; i < functionCall.ArgumentCount; i++)
        {
            if (!descriptor.IsLazy(i))
            {
                functionCall.Argument(i);
            }
        }

        // In array mode a scalar function is lifted over the arrays among its arguments (spec 16 section 6.12.7).
        return evaluator.IsArrayMode ? ArrayEvaluation.Call(functionCall, implementation) : implementation(functionCall);
    }

    private FormulaValue Unsupported(FormulaFunctionCallExpression call)
    {
        UnsupportedFunctions.Handle(_context, call);
        return FormulaValue.FromError(CellError.Name);
    }
}
