// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Color.Functions;

/// <summary>
/// A PostScript calculator function, type 4 (ISO 32000-2 section 7.10.5, spec 31 FR-IMP-148). The program is compiled to an array of instructions in which
/// <c>if</c> and <c>ifelse</c> are forward jumps, so an evaluation always ends.
/// </summary>
/// <remarks>
/// A stack of more than <see cref="StackCapacity"/> values, too few or wrong operands, an undefined result and more than
/// <see cref="PdfImportLimits.MaxType4Operations"/> operations make the function return the minimum of its range; the first time is reported (PS3104).
/// </remarks>
internal sealed class PostScriptCalculator : PdfFunction
{
    /// <summary>The size of the operand stack (annex C).</summary>
    public const int StackCapacity = 100;

    private const int MaxBlockNesting = 64;

    private static readonly Dictionary<string, Operation> s_operations = new(StringComparer.Ordinal)
    {
        ["abs"] = Operation.Abs,
        ["add"] = Operation.Add,
        ["and"] = Operation.And,
        ["atan"] = Operation.Atan,
        ["bitshift"] = Operation.BitShift,
        ["ceiling"] = Operation.Ceiling,
        ["copy"] = Operation.Copy,
        ["cos"] = Operation.Cos,
        ["cvi"] = Operation.ToInteger,
        ["cvr"] = Operation.ToReal,
        ["div"] = Operation.Div,
        ["dup"] = Operation.Dup,
        ["eq"] = Operation.Eq,
        ["exch"] = Operation.Exch,
        ["exp"] = Operation.Exp,
        ["false"] = Operation.False,
        ["floor"] = Operation.Floor,
        ["ge"] = Operation.Ge,
        ["gt"] = Operation.Gt,
        ["idiv"] = Operation.IntegerDiv,
        ["index"] = Operation.Index,
        ["le"] = Operation.Le,
        ["ln"] = Operation.Ln,
        ["log"] = Operation.Log,
        ["lt"] = Operation.Lt,
        ["mod"] = Operation.Mod,
        ["mul"] = Operation.Mul,
        ["ne"] = Operation.Ne,
        ["neg"] = Operation.Neg,
        ["not"] = Operation.Not,
        ["or"] = Operation.Or,
        ["pop"] = Operation.Pop,
        ["roll"] = Operation.Roll,
        ["round"] = Operation.Round,
        ["sin"] = Operation.Sin,
        ["sqrt"] = Operation.Sqrt,
        ["sub"] = Operation.Sub,
        ["true"] = Operation.True,
        ["truncate"] = Operation.Truncate,
        ["xor"] = Operation.Xor,
    };

    private readonly Instruction[] _program;
    private readonly LimitGuard _guard;
    private readonly long _budget;
    private bool _reported;

    private PostScriptCalculator(double[] domain, double[] range, Instruction[] program, LimitGuard guard, long budget)
        : base(domain, range, range.Length / 2)
    {
        _program = program;
        _guard = guard;
        _budget = budget;
    }

    private enum Operation : byte
    {
        Number,
        JumpIfFalse,
        Jump,
        Abs,
        Add,
        And,
        Atan,
        BitShift,
        Ceiling,
        Copy,
        Cos,
        ToInteger,
        ToReal,
        Div,
        Dup,
        Eq,
        Exch,
        Exp,
        False,
        Floor,
        Ge,
        Gt,
        IntegerDiv,
        Index,
        Le,
        Ln,
        Log,
        Lt,
        Mod,
        Mul,
        Ne,
        Neg,
        Not,
        Or,
        Pop,
        Roll,
        Round,
        Sin,
        Sqrt,
        Sub,
        True,
        Truncate,
        Xor,
    }

    private enum ValueType : byte
    {
        Integer,
        Real,
        Boolean,
    }

    /// <summary>Gets the names of the operators that take part in expressions; <c>if</c> and <c>ifelse</c> come in addition.</summary>
    public static IReadOnlyCollection<string> OperatorNames => s_operations.Keys;

    /// <summary>Compiles a program.</summary>
    /// <param name="program">The text of the stream.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="range">The range.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <returns>The function, or <see langword="null"/> when the program is not one.</returns>
    public static PostScriptCalculator? Compile(ReadOnlySpan<byte> program, double[] domain, double[] range, LimitGuard guard, PdfImportLimits limits)
    {
        ArgumentNullException.ThrowIfNull(range);
        ArgumentNullException.ThrowIfNull(guard);
        ArgumentNullException.ThrowIfNull(limits);
        var lexer = new PdfLexer(program);
        List<Instruction> instructions = [];
        return lexer.Next().Kind == PdfTokenKind.BraceOpen && TryCompileBlock(ref lexer, instructions, guard, 0)
            ? new PostScriptCalculator(domain, range, [.. instructions], guard, limits.MaxType4Operations)
            : null;
    }

    /// <inheritdoc />
    protected override bool TryCompute(ReadOnlySpan<double> inputs, Span<double> outputs)
    {
        var stack = new OperandStack(stackalloc Value[StackCapacity]);
        foreach (double input in inputs)
        {
            _ = stack.TryPush(new Value(input, ValueType.Real));
        }

        if (!Run(ref stack) || stack.Count < outputs.Length)
        {
            return Fail();
        }

        for (int i = outputs.Length - 1; i >= 0; i--)
        {
            if (!stack.TryPopNumber(out Value value))
            {
                return Fail();
            }

            outputs[i] = value.Number;
        }

        return true;
    }

    // Reads up to the closing brace. A block in the program is compiled apart, because its jump is in front of it and needs its length.
    private static bool TryCompileBlock(ref PdfLexer lexer, List<Instruction> instructions, LimitGuard guard, int depth)
    {
        List<Instruction>? first = null;
        List<Instruction>? second = null;
        while (true)
        {
            guard.Tick();
            PdfToken token = lexer.Next();
            if (token.Kind == PdfTokenKind.Keyword && first is not null)
            {
                ReadOnlySpan<byte> word = lexer.GetContent(token);
                if (second is null && word.SequenceEqual("if"u8))
                {
                    instructions.Add(new Instruction(Operation.JumpIfFalse, first.Count, false));
                    instructions.AddRange(first);
                }
                else if (second is not null && word.SequenceEqual("ifelse"u8))
                {
                    instructions.Add(new Instruction(Operation.JumpIfFalse, first.Count + 1, false));
                    instructions.AddRange(first);
                    instructions.Add(new Instruction(Operation.Jump, second.Count, false));
                    instructions.AddRange(second);
                }
                else
                {
                    return false;
                }

                first = null;
                second = null;
                continue;
            }

            switch (token.Kind)
            {
                case PdfTokenKind.BraceOpen when second is null && depth < MaxBlockNesting:
                    List<Instruction> block = [];
                    if (!TryCompileBlock(ref lexer, block, guard, depth + 1))
                    {
                        return false;
                    }

                    second = first is null ? null : block;
                    first ??= block;
                    break;

                case PdfTokenKind.BraceClose:
                    return first is null;

                case PdfTokenKind.Integer when first is null:
                    bool isInteger = token.IntegerValue is >= int.MinValue and <= int.MaxValue;
                    instructions.Add(new Instruction(Operation.Number, token.IntegerValue, isInteger));
                    break;

                case PdfTokenKind.Real when first is null:
                    instructions.Add(new Instruction(Operation.Number, token.RealValue, false));
                    break;

                case PdfTokenKind.Keyword when s_operations.TryGetValue(System.Text.Encoding.Latin1.GetString(lexer.GetContent(token)), out Operation operation):
                    instructions.Add(new Instruction(operation, 0, false));
                    break;

                default:
                    return false;
            }
        }
    }

    private bool Fail()
    {
        if (!_reported)
        {
            _reported = true;
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return false;
    }

    private bool Run(ref OperandStack stack)
    {
        long left = _budget;
        for (int i = 0; i < _program.Length; i++)
        {
            if (--left < 0)
            {
                return false;
            }

            Instruction instruction = _program[i];
            bool done;
            switch (instruction.Operation)
            {
                case Operation.Number:
                    done = stack.TryPush(new Value(instruction.Number, instruction.IsInteger ? ValueType.Integer : ValueType.Real));
                    break;

                case Operation.Jump:
                    i += (int)instruction.Number;
                    done = true;
                    break;

                case Operation.JumpIfFalse:
                    done = stack.TryPop(out Value condition) && condition.Type == ValueType.Boolean;
                    i += condition.Number == 0 ? (int)instruction.Number : 0;
                    break;

                case Operation.True or Operation.False:
                    done = stack.TryPush(Value.Of(instruction.Operation == Operation.True));
                    break;

                case Operation.Copy or Operation.Dup or Operation.Exch or Operation.Index or Operation.Pop or Operation.Roll:
                    done = Move(ref stack, instruction.Operation, ref left);
                    break;

                case Operation.Abs or Operation.Ceiling or Operation.Cos or Operation.ToInteger or Operation.ToReal or Operation.Floor or Operation.Ln or Operation.Log
                    or Operation.Neg or Operation.Not or Operation.Round or Operation.Sin or Operation.Sqrt or Operation.Truncate:
                    done = stack.TryPop(out Value operand) && TryUnary(instruction.Operation, operand, out Value single) && stack.TryPush(single);
                    break;

                default:
                    done = stack.TryPop(out Value right) && stack.TryPop(out Value before) && TryBinary(instruction.Operation, before, right, out Value result)
                        && stack.TryPush(result);
                    break;
            }

            if (!done)
            {
                return false;
            }
        }

        return true;
    }

    private static bool Move(ref OperandStack stack, Operation operation, ref long left)
    {
        switch (operation)
        {
            case Operation.Pop:
                return stack.TryPop(out _);

            case Operation.Dup:
                return stack.TryCopy(1);

            case Operation.Exch:
                return stack.TryRoll(2, 1);

            case Operation.Copy:
                bool copied = stack.TryPopInteger(out int count) && stack.TryCopy(count);
                left -= copied ? count : 0;
                return copied;

            case Operation.Index:
                return stack.TryPopInteger(out int index) && stack.TryIndex(index);

            default:
                bool rolled = stack.TryPopInteger(out int distance) && stack.TryPopInteger(out int size) && stack.TryRoll(size, distance);
                left -= StackCapacity;
                return rolled;
        }
    }

    private static bool TryUnary(Operation operation, Value operand, out Value result)
    {
        result = default;
        if (operation == Operation.Not)
        {
            result = operand.Type == ValueType.Boolean ? Value.Of(operand.Number == 0) : new Value(~(int)operand.Number, ValueType.Integer);
            return operand.Type != ValueType.Real;
        }

        if (operand.Type == ValueType.Boolean)
        {
            return false;
        }

        double number = operand.Number;
        switch (operation)
        {
            case Operation.Abs:
                return Value.TryMake(Math.Abs(number), operand.Type, out result);

            case Operation.Neg:
                return Value.TryMake(-number, operand.Type, out result);

            case Operation.Ceiling:
                return Value.TryMake(Math.Ceiling(number), operand.Type, out result);

            case Operation.Floor:
                return Value.TryMake(Math.Floor(number), operand.Type, out result);

            case Operation.Round:
                return Value.TryMake(Math.Floor(number + 0.5), operand.Type, out result);

            case Operation.Truncate:
                return Value.TryMake(Math.Truncate(number), operand.Type, out result);

            case Operation.ToInteger:
                result = new Value(Math.Truncate(number), ValueType.Integer);
                return result.Number is >= int.MinValue and <= int.MaxValue;

            case Operation.ToReal:
                return Value.TryMake(number, ValueType.Real, out result);

            case Operation.Sin:
                return Value.TryMake(DeterministicMath.SinCosDegrees(number).Sin, ValueType.Real, out result);

            case Operation.Cos:
                return Value.TryMake(DeterministicMath.SinCosDegrees(number).Cos, ValueType.Real, out result);

            case Operation.Sqrt:
                return Value.TryMake(Math.Sqrt(number), ValueType.Real, out result);

            case Operation.Ln:
                return Value.TryMake(DeterministicMath.Log(number), ValueType.Real, out result);

            default:
                return Value.TryMake(DeterministicMath.Log10(number), ValueType.Real, out result);
        }
    }

    private static bool TryBinary(Operation operation, Value left, Value right, out Value result)
    {
        result = default;
        bool integers = left.Type == ValueType.Integer && right.Type == ValueType.Integer;
        bool booleans = left.Type == ValueType.Boolean && right.Type == ValueType.Boolean;
        switch (operation)
        {
            case Operation.Eq or Operation.Ne:
                bool comparable = (left.Type == ValueType.Boolean) == (right.Type == ValueType.Boolean);
                result = Value.Of((comparable && left.Number == right.Number) == (operation == Operation.Eq));
                return true;

            case Operation.And or Operation.Or or Operation.Xor:
                int first = (int)left.Number;
                int second = (int)right.Number;
                int combined = operation == Operation.And ? first & second : operation == Operation.Or ? first | second : first ^ second;
                result = new Value(combined, booleans ? ValueType.Boolean : ValueType.Integer);
                return integers || booleans;

            case Operation.BitShift:
                result = new Value(Shift((int)left.Number, (int)right.Number), ValueType.Integer);
                return integers;

            case Operation.IntegerDiv:
                return integers && right.Number != 0 && Value.TryMake(Math.Truncate(left.Number / right.Number), ValueType.Integer, out result);

            case Operation.Mod:
                return integers && right.Number != 0 && Value.TryMake(left.Number % right.Number, ValueType.Integer, out result);

            default:
                break;
        }

        if (left.Type == ValueType.Boolean || right.Type == ValueType.Boolean)
        {
            return false;
        }

        ValueType type = integers ? ValueType.Integer : ValueType.Real;
        switch (operation)
        {
            case Operation.Ge or Operation.Gt or Operation.Le or Operation.Lt:
                result = Value.Of(operation switch
                {
                    Operation.Ge => left.Number >= right.Number,
                    Operation.Gt => left.Number > right.Number,
                    Operation.Le => left.Number <= right.Number,
                    _ => left.Number < right.Number,
                });
                return true;

            case Operation.Add:
                return Value.TryMake(left.Number + right.Number, type, out result);

            case Operation.Sub:
                return Value.TryMake(left.Number - right.Number, type, out result);

            case Operation.Mul:
                return Value.TryMake(left.Number * right.Number, type, out result);

            case Operation.Div:
                return Value.TryMake(left.Number / right.Number, ValueType.Real, out result);

            case Operation.Exp:
                return Value.TryMake(DeterministicMath.Pow(left.Number, right.Number), ValueType.Real, out result);

            default:
                // atan: degrees from 0 up to 360, undefined for 0 0.
                double angle = DeterministicMath.Atan2(left.Number, right.Number) * 180 / Math.PI;
                return (left.Number != 0 || right.Number != 0) && Value.TryMake(angle < 0 ? angle + 360 : angle, ValueType.Real, out result);
        }
    }

    private static int Shift(int value, int distance)
    {
        return distance is <= -32 or >= 32 ? 0 : distance >= 0 ? value << distance : (int)((uint)value >> -distance);
    }

    private readonly record struct Instruction(Operation Operation, double Number, bool IsInteger);

    private readonly record struct Value(double Number, ValueType Type)
    {
        public static Value Of(bool value)
        {
            return new Value(value ? 1 : 0, ValueType.Boolean);
        }

        // An integer that is too large becomes a real number; a result that is not a number is an error.
        public static bool TryMake(double number, ValueType type, out Value value)
        {
            value = new Value(number + 0.0, type == ValueType.Integer && number is >= int.MinValue and <= int.MaxValue ? ValueType.Integer : ValueType.Real);
            return double.IsFinite(number);
        }
    }

    private ref struct OperandStack(Span<Value> values)
    {
        private readonly Span<Value> _values = values;

        public int Count { get; private set; }

        public bool TryPush(Value value)
        {
            if (Count == _values.Length)
            {
                return false;
            }

            _values[Count++] = value;
            return true;
        }

        public bool TryPop(out Value value)
        {
            if (Count == 0)
            {
                value = default;
                return false;
            }

            value = _values[--Count];
            return true;
        }

        public bool TryPopNumber(out Value value)
        {
            return TryPop(out value) && value.Type != ValueType.Boolean;
        }

        public bool TryPopInteger(out int value)
        {
            bool popped = TryPop(out Value operand) && operand.Type == ValueType.Integer;
            value = popped ? (int)operand.Number : 0;
            return popped;
        }

        public bool TryCopy(int count)
        {
            if (count < 0 || count > Count || Count + count > _values.Length)
            {
                return false;
            }

            _values.Slice(Count - count, count).CopyTo(_values[Count..]);
            Count += count;
            return true;
        }

        public bool TryIndex(int index)
        {
            return index >= 0 && index < Count && TryPush(_values[Count - 1 - index]);
        }

        public readonly bool TryRoll(int size, int distance)
        {
            if (size < 0 || size > Count)
            {
                return false;
            }

            if (size > 1)
            {
                // Toward the top of the stack: three reversals.
                int shift = ((distance % size) + size) % size;
                Span<Value> part = _values.Slice(Count - size, size);
                part.Reverse();
                part[..shift].Reverse();
                part[shift..].Reverse();
            }

            return true;
        }
    }
}
