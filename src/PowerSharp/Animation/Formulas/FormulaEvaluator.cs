// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Animation.Formulas;

/// <summary>
/// The values that the variables of a formula stand for while it is evaluated (spec 20 section 6.6, FR-ANI-415, FR-ANI-430): the
/// animated value <c>$</c> and the current and declared position and size of the target. Positions and sizes are fractions of the
/// slide width (x and width) and height (y and height). A value that is NaN or infinite is a domain error of the evaluation that reads
/// it (FR-ANI-432).
/// </summary>
public readonly record struct FormulaBindings
{
    /// <summary>Gets the value of <c>$</c>, the current value of the animated attribute or the progress of the animation, as the caller defines it.</summary>
    public double Value { get; init; }

    /// <summary>Gets the value of <c>ppt_x</c>, the current animated horizontal position of the center of the target.</summary>
    public double X { get; init; }

    /// <summary>Gets the value of <c>ppt_y</c>, the current animated vertical position of the center of the target.</summary>
    public double Y { get; init; }

    /// <summary>Gets the value of <c>ppt_w</c>, the current animated width of the target.</summary>
    public double W { get; init; }

    /// <summary>Gets the value of <c>ppt_h</c>, the current animated height of the target.</summary>
    public double H { get; init; }

    /// <summary>Gets the value of <c>#ppt_x</c>, the declared horizontal position of the center of the target.</summary>
    public double DeclaredX { get; init; }

    /// <summary>Gets the value of <c>#ppt_y</c>, the declared vertical position of the center of the target.</summary>
    public double DeclaredY { get; init; }

    /// <summary>Gets the value of <c>#ppt_w</c>, the declared width of the target.</summary>
    public double DeclaredW { get; init; }

    /// <summary>Gets the value of <c>#ppt_h</c>, the declared height of the target.</summary>
    public double DeclaredH { get; init; }
}

/// <summary>
/// A formula compiled for repeated evaluation (spec 20 section 6.6, FR-ANI-431, FR-ANI-432, FR-ANI-433, FR-ANI-421, FR-ANI-801): the
/// syntax tree of an <see cref="AnimationFormula"/> turned into a flat list of stack machine instructions, which
/// <see cref="Evaluate(in FormulaBindings, in SeededRandom, out bool)"/> runs without recursion and without allocating memory on the heap.
/// </summary>
/// <remarks>
/// <para>
/// Compiling fails for a formula that is not <see cref="AnimationFormula.IsSupported"/> (FR-ANI-433; the engine skips the behavior with
/// PS2016) and for one whose tree is taller than <see cref="MaxDepth"/>, 256 (FR-ANI-801). The tree is compiled once, by a walk whose
/// recursion depth is at most that limit, and the stack that an evaluation needs is at most one slot more than the height of the tree,
/// taken from the call stack; <c>max</c> and <c>min</c> with many arguments fold them one by one and so need no more.
/// </para>
/// <para>
/// All arithmetic is IEEE 754 double arithmetic in a fixed order. Trigonometric functions take and give radians, <c>deg</c> and
/// <c>rad</c> convert, and the exponential, logarithm, power and trigonometric functions come from
/// <see cref="DeterministicMath"/> (FR-CORE-110) and the inverse sine and cosine and the hyperbolic functions are built from them with
/// only correctly rounded operations, so that the results are the same bits on every platform and runtime. <c>rand(x)</c> is
/// <c>x</c> times a number in [0, 1) of the <see cref="SeededRandom"/> that the caller passes, indexed by the position of the call in the
/// formula (FR-ANI-431); for a negative <c>x</c> the result is in (<c>x</c>, 0].
/// </para>
/// <para>
/// Results are never NaN or infinite (FR-ANI-432). An operation whose result would be NaN or infinite, which covers division and modulo
/// by zero, the logarithm of a value that is not positive, the square root of a negative number, <c>asin</c> and <c>acos</c> outside
/// [-1, 1], a power of a negative number with a fractional exponent, an overflow, and a variable binding that is not finite, evaluates to
/// 0 instead, and the evaluation reports a domain error. The formula goes on with that 0, so the rest of the formula is still
/// evaluated. A reader that reports the problem as PS2006 does so once per formula: <see cref="TryReportDomainError"/> returns
/// <see langword="true"/> on the first call only. A result of negative zero is returned as positive zero.
/// </para>
/// <para>
/// An evaluator is safe for use from several threads at once; the only state is the flag of <see cref="TryReportDomainError"/>.
/// </para>
/// </remarks>
public sealed class FormulaEvaluator
{
    /// <summary>The largest height of a syntax tree that can be compiled, 256 (FR-ANI-801).</summary>
    public const int MaxDepth = 256;

    private const double DegreesPerRadian = 180.0 / Math.PI;
    private const double RadiansPerDegree = Math.PI / 180.0;

    // The tree is compiled with a walk that is at most MaxDepth deep; the stack of an evaluation holds at most one operand per level.
    private readonly Instruction[] _code;
    private readonly double[] _constants;
    private readonly int _stackSize;
    private int _domainErrorReported;

    private FormulaEvaluator(AnimationFormula formula, Instruction[] code, double[] constants, int stackSize, int randomCount)
    {
        Formula = formula;
        _code = code;
        _constants = constants;
        _stackSize = stackSize;
        RandomCallCount = randomCount;
    }

    private enum Op : byte
    {
        Constant,
        Load,
        Negate,
        Add,
        Subtract,
        Multiply,
        Divide,
        Modulo,
        Power,
        Abs,
        Acos,
        Asin,
        Atan,
        Ceil,
        Cos,
        Cosh,
        Deg,
        Exp,
        Floor,
        Ln,
        Max,
        Min,
        Rad,
        Rand,
        Sin,
        Sinh,
        Sqrt,
        Tan,
        Tanh,
    }

    /// <summary>Gets the formula that was compiled.</summary>
    public AnimationFormula Formula { get; }

    /// <summary>Gets the number of calls of <c>rand</c> in the formula; they use the indices 0 up to this number minus one of the random source, in the order in which they are evaluated.</summary>
    public int RandomCallCount { get; }

    /// <summary>Gets a value indicating whether <see cref="TryReportDomainError"/> has returned <see langword="true"/> once.</summary>
    public bool HasReportedDomainError => Volatile.Read(ref _domainErrorReported) != 0;

    /// <summary>Compiles a formula.</summary>
    /// <param name="formula">The formula.</param>
    /// <param name="evaluator">The compiled formula, or <see langword="null"/> when the method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the formula is supported (<see cref="AnimationFormula.IsSupported"/>) and its tree is at most
    /// <see cref="MaxDepth"/> high.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    public static bool TryCompile(AnimationFormula formula, [NotNullWhen(true)] out FormulaEvaluator? evaluator)
    {
        ArgumentNullException.ThrowIfNull(formula);
        evaluator = null;
        if (!formula.IsSupported || formula.Root.Height > MaxDepth)
        {
            return false;
        }

        var compiler = new Compiler();
        compiler.Emit(formula.Root);
        evaluator = new FormulaEvaluator(formula, [.. compiler.Code], [.. compiler.Constants], Math.Max(1, compiler.MaxStack), compiler.RandomCount);
        return true;
    }

    /// <summary>Evaluates the formula.</summary>
    /// <param name="bindings">The values of the variables.</param>
    /// <param name="random">The random source for <c>rand</c>; the same source gives the same result.</param>
    /// <returns>The value, which is finite.</returns>
    public double Evaluate(in FormulaBindings bindings, in SeededRandom random)
    {
        return Evaluate(in bindings, in random, out _);
    }

    /// <summary>Evaluates the formula and says whether an operation had a domain error.</summary>
    /// <param name="bindings">The values of the variables.</param>
    /// <param name="random">The random source for <c>rand</c>; the same source gives the same result.</param>
    /// <param name="domainError"><see langword="true"/> when an operation evaluated to 0 because its result was not a finite number (FR-ANI-432).</param>
    /// <returns>The value, which is finite.</returns>
    public double Evaluate(in FormulaBindings bindings, in SeededRandom random, out bool domainError)
    {
        Span<double> stack = stackalloc double[_stackSize];
        int top = 0;
        bool error = false;
        Instruction[] code = _code;
        for (int i = 0; i < code.Length; i++)
        {
            Instruction instruction = code[i];
            switch (instruction.Op)
            {
                case Op.Constant:
                    stack[top++] = _constants[instruction.Operand];
                    break;
                case Op.Load:
                    stack[top++] = Finite(Load(in bindings, instruction.Operand), ref error);
                    break;
                case Op.Negate:
                    stack[top - 1] = -stack[top - 1];
                    break;
                case Op.Add:
                    top--;
                    stack[top - 1] = Finite(stack[top - 1] + stack[top], ref error);
                    break;
                case Op.Subtract:
                    top--;
                    stack[top - 1] = Finite(stack[top - 1] - stack[top], ref error);
                    break;
                case Op.Multiply:
                    top--;
                    stack[top - 1] = Finite(stack[top - 1] * stack[top], ref error);
                    break;
                case Op.Divide:
                    top--;
                    stack[top - 1] = Finite(stack[top - 1] / stack[top], ref error);
                    break;
                case Op.Modulo:
                    top--;
                    stack[top - 1] = Finite(stack[top - 1] % stack[top], ref error);
                    break;
                case Op.Power:
                    top--;
                    stack[top - 1] = Finite(DeterministicMath.Pow(stack[top - 1], stack[top]), ref error);
                    break;
                case Op.Max:
                    top--;
                    stack[top - 1] = Math.Max(stack[top - 1], stack[top]);
                    break;
                case Op.Min:
                    top--;
                    stack[top - 1] = Math.Min(stack[top - 1], stack[top]);
                    break;
                case Op.Rand:
                    stack[top - 1] = Finite(stack[top - 1] * random.DoubleAt((ulong)instruction.Operand), ref error);
                    break;
                default:
                    stack[top - 1] = Finite(Apply(instruction.Op, stack[top - 1]), ref error);
                    break;
            }
        }

        domainError = error;

        // Adding zero turns a negative zero into a positive one, which every consumer formats and compares the same way.
        return stack[0] + 0.0;
    }

    /// <summary>
    /// Says whether the caller should report PS2006 for a domain error of this formula now (FR-ANI-432): <see langword="true"/> for the first
    /// call on this evaluator and <see langword="false"/> for every later call, from any thread.
    /// </summary>
    /// <returns><see langword="true"/> exactly once.</returns>
    public bool TryReportDomainError()
    {
        return Interlocked.CompareExchange(ref _domainErrorReported, 1, 0) == 0;
    }

    private static double Finite(double value, ref bool error)
    {
        if (double.IsFinite(value))
        {
            return value;
        }

        error = true;
        return 0.0;
    }

    private static double Load(in FormulaBindings bindings, int variable)
    {
        return variable switch
        {
            0 => bindings.Value,
            1 => bindings.X,
            2 => bindings.Y,
            3 => bindings.W,
            4 => bindings.H,
            5 => bindings.DeclaredX,
            6 => bindings.DeclaredY,
            7 => bindings.DeclaredW,
            _ => bindings.DeclaredH,
        };
    }

    // The functions of one argument. The argument is finite; a result that is not finite is a domain error of the caller.
    private static double Apply(Op op, double x)
    {
        switch (op)
        {
            case Op.Abs:
                return Math.Abs(x);
            case Op.Acos:
                return Math.Abs(x) > 1.0 ? double.NaN : DeterministicMath.Atan2(Math.Sqrt((1.0 - x) * (1.0 + x)), x);
            case Op.Asin:
                return Math.Abs(x) > 1.0 ? double.NaN : DeterministicMath.Atan2(x, Math.Sqrt((1.0 - x) * (1.0 + x)));
            case Op.Atan:
                return DeterministicMath.Atan(x);
            case Op.Ceil:
                return Math.Ceiling(x);
            case Op.Cos:
                return DeterministicMath.Cos(x);
            case Op.Cosh:
                return Cosh(x);
            case Op.Deg:
                return x * DegreesPerRadian;
            case Op.Exp:
                return DeterministicMath.Exp(x);
            case Op.Floor:
                return Math.Floor(x);
            case Op.Ln:
                return DeterministicMath.Log(x);
            case Op.Rad:
                return x * RadiansPerDegree;
            case Op.Sin:
                return DeterministicMath.Sin(x);
            case Op.Sinh:
                return Sinh(x);
            case Op.Sqrt:
                return Math.Sqrt(x);
            case Op.Tan:
                return DeterministicMath.Tan(x);
            case Op.Tanh:
                return Tanh(x);
            default:
                throw new InvalidOperationException("Not a function of one argument: " + op.ToString());
        }
    }

    private static double Cosh(double x)
    {
        double e = DeterministicMath.Exp(Math.Abs(x));
        return (e + (1.0 / e)) * 0.5;
    }

    private static double Sinh(double x)
    {
        double a = Math.Abs(x);
        double result;
        if (a < 0.1)
        {
            // The difference of two exponentials loses the leading digits for a small argument; the series does not.
            double z = x * x;
            double series = 1.0 / 362880.0;
            series = (series * z) + (1.0 / 5040.0);
            series = (series * z) + (1.0 / 120.0);
            series = (series * z) + (1.0 / 6.0);
            series = (series * z) + 1.0;
            result = x * series;
        }
        else
        {
            double e = DeterministicMath.Exp(a);
            result = (e - (1.0 / e)) * 0.5;
            if (x < 0.0)
            {
                result = -result;
            }
        }

        return result;
    }

    private static double Tanh(double x)
    {
        double a = Math.Abs(x);
        if (a > 20.0)
        {
            // The difference from 1 is below 2^-57, so the result is 1 in double precision; this also avoids the overflow of the exponential.
            return x < 0.0 ? -1.0 : 1.0;
        }

        return Sinh(x) / Cosh(x);
    }

    private readonly record struct Instruction(Op Op, int Operand);

    // Turns the tree into postfix instructions, one level of recursion per level of the tree (the height is checked first).
    private sealed class Compiler
    {
        private int _depth;

        internal List<Instruction> Code { get; } = [];

        internal List<double> Constants { get; } = [];

        internal int MaxStack { get; private set; }

        internal int RandomCount { get; private set; }

        internal void Emit(FormulaNode node)
        {
            switch (node)
            {
                case FormulaNumberNode number:
                    Push(Op.Constant, AddConstant(number.Value));
                    break;
                case FormulaVariableNode variable:
                    EmitVariable(variable);
                    break;
                case FormulaUnaryNode unary:
                    Emit(unary.Operand);
                    if (unary.Operator == FormulaUnaryOperator.Negate)
                    {
                        Code.Add(new Instruction(Op.Negate, 0));
                    }

                    break;
                case FormulaBinaryNode binary:
                    Emit(binary.Left);
                    Emit(binary.Right);
                    Code.Add(new Instruction(OperatorOf(binary.Operator), 0));
                    _depth--;
                    break;
                case FormulaCallNode call:
                    EmitCall(call);
                    break;
                default:
                    throw new InvalidOperationException("Unknown formula node " + node.GetType().Name + ".");
            }
        }

        private static Op OperatorOf(FormulaBinaryOperator op)
        {
            return op switch
            {
                FormulaBinaryOperator.Add => Op.Add,
                FormulaBinaryOperator.Subtract => Op.Subtract,
                FormulaBinaryOperator.Multiply => Op.Multiply,
                FormulaBinaryOperator.Divide => Op.Divide,
                FormulaBinaryOperator.Modulo => Op.Modulo,
                _ => Op.Power,
            };
        }

        private static Op FunctionOp(FormulaFunction function)
        {
            return function switch
            {
                FormulaFunction.Abs => Op.Abs,
                FormulaFunction.Acos => Op.Acos,
                FormulaFunction.Asin => Op.Asin,
                FormulaFunction.Atan => Op.Atan,
                FormulaFunction.Ceil => Op.Ceil,
                FormulaFunction.Cos => Op.Cos,
                FormulaFunction.Cosh => Op.Cosh,
                FormulaFunction.Deg => Op.Deg,
                FormulaFunction.Exp => Op.Exp,
                FormulaFunction.Floor => Op.Floor,
                FormulaFunction.Ln => Op.Ln,
                FormulaFunction.Max => Op.Max,
                FormulaFunction.Min => Op.Min,
                FormulaFunction.Rad => Op.Rad,
                FormulaFunction.Rand => Op.Rand,
                FormulaFunction.Sin => Op.Sin,
                FormulaFunction.Sinh => Op.Sinh,
                FormulaFunction.Sqrt => Op.Sqrt,
                FormulaFunction.Tan => Op.Tan,
                FormulaFunction.Tanh => Op.Tanh,
                _ => throw new InvalidOperationException("An unknown function cannot be compiled."),
            };
        }

        private void EmitVariable(FormulaVariableNode variable)
        {
            switch (variable.Kind)
            {
                case FormulaVariableKind.Pi:
                    Push(Op.Constant, AddConstant(Math.PI));
                    break;
                case FormulaVariableKind.E:
                    Push(Op.Constant, AddConstant(Math.E));
                    break;
                case FormulaVariableKind.Value:
                    Push(Op.Load, 0);
                    break;
                default:
                    int offset = variable.Kind switch
                    {
                        FormulaVariableKind.PptX => 1,
                        FormulaVariableKind.PptY => 2,
                        FormulaVariableKind.PptW => 3,
                        FormulaVariableKind.PptH => 4,
                        _ => throw new InvalidOperationException("An unknown variable cannot be compiled."),
                    };
                    Push(Op.Load, variable.IsDeclared ? offset + 4 : offset);
                    break;
            }
        }

        private void EmitCall(FormulaCallNode call)
        {
            Op op = FunctionOp(call.Function);
            Emit(call.Arguments[0]);
            if (call.Function is FormulaFunction.Max or FormulaFunction.Min)
            {
                // max(a, b, c) is max(max(a, b), c): one operand is on the stack besides the running result.
                for (int i = 1; i < call.Arguments.Count; i++)
                {
                    Emit(call.Arguments[i]);
                    Code.Add(new Instruction(op, 0));
                    _depth--;
                }

                return;
            }

            if (call.Function == FormulaFunction.Rand)
            {
                Code.Add(new Instruction(Op.Rand, RandomCount));
                RandomCount++;
                return;
            }

            Code.Add(new Instruction(op, 0));
        }

        private void Push(Op op, int operand)
        {
            Code.Add(new Instruction(op, operand));
            _depth++;
            if (_depth > MaxStack)
            {
                MaxStack = _depth;
            }
        }

        private int AddConstant(double value)
        {
            Constants.Add(value);
            return Constants.Count - 1;
        }
    }
}
