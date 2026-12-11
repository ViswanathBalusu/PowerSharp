// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// The compiled form of the adjust values and guides of one geometry definition (spec 09 section 6.4, steps 1 to 3): every name
/// resolved to a slot once, so that an evaluation is a loop over operators and slot indexes with no name lookup.
/// </summary>
/// <remarks>
/// <para>
/// <b>Slots.</b> An evaluation fills one <see cref="double"/> per slot: slots 0 to <see cref="BuiltInGuides.Count"/> - 1 hold the
/// built-in guides (spec 09 section 6.6), then come the adjust values in <c>avLst</c> order (<see cref="AdjustSlot(int)"/>), then the
/// guides in <c>gdLst</c> order (<see cref="GuideSlot(int)"/>). Formula <c>i</c> (adjust values first, then guides) writes slot
/// <c>BuiltInGuides.Count + i</c>.
/// </para>
/// <para>
/// <b>Scope.</b> A formula of an adjust value sees the built-in guides only (as tools/GeometryGen compiles the presets, and as
/// spec 09 SR-SHP-051 requires of the declared values of <c>a:prstGeom</c>). A formula of a guide sees the built-ins, the adjust
/// values and the guides before it (FR-SHP-118); a definition whose name repeats a built-in or an earlier name shadows it for the
/// formulas after it (FR-SHP-121). Paths, handles, connection sites and the text rectangle see the final scope:
/// <see cref="TryGetSlot(ReadOnlySpan{char}, out int)"/>.
/// </para>
/// <para>
/// <b>Invalid formulas.</b> A formula of custom geometry that refers to itself, to a later definition (a forward reference, which is
/// also how a cycle shows in definition order), to a name that is not defined, or (for an adjust value) to anything but a built-in
/// guide is compiled as invalid: it evaluates to 0, the rest of the geometry stays usable, and every evaluation reports it as
/// <c>PS0907</c> (FR-SHP-120, <see cref="Issues"/>). The preset tables are checked when they are generated (FR-SHP-082), so
/// their programs have no issues.
/// </para>
/// <para>
/// <b>Caching.</b> Compiling is linear in the number of formulas (FR-SHP-308). The programs of the preset shapes and text warps are
/// compiled on first use and kept for the life of the process; the program of custom geometry is kept with its list of guides
/// (<see cref="ForCustom"/>). A program is immutable and safe to share between threads (NFR-SHP-008).
/// </para>
/// </remarks>
internal sealed class GuideProgram
{
    /// <summary>The operator byte of a formula that evaluates to 0 because it is invalid.</summary>
    internal const byte InvalidOperator = byte.MaxValue;

    private const int OperandsPerFormula = 3;

    private static readonly GuideProgram?[] s_presets = new GuideProgram?[PresetShapeTokens.Count];
    private static readonly GuideProgram?[] s_warps = new GuideProgram?[PresetTextWarpTokens.Count];
    private static readonly ConditionalWeakTable<IReadOnlyList<GeometryGuide>, GuideProgram> s_custom = new();

    private readonly string[] _names;
    private readonly byte[] _operators;
    private readonly GuideOperand[] _operands;
    private readonly GuideIssue[] _issues;
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _scope;

    // The definitions a custom program was compiled from, to tell whether a cached program still matches its list; null for tables.
    private readonly GeometryGuide[]? _source;

    private GuideProgram(
        int adjustCount,
        string[] names,
        byte[] operators,
        GuideOperand[] operands,
        GuideIssue[] issues,
        Dictionary<string, int> scope,
        GeometryGuide[]? source,
        int bodyOffset)
    {
        AdjustCount = adjustCount;
        _names = names;
        _operators = operators;
        _operands = operands;
        _issues = issues;
        _scope = scope.GetAlternateLookup<ReadOnlySpan<char>>();
        _source = source;
        BodyOffset = bodyOffset;
    }

    /// <summary>Gets the number of adjust values.</summary>
    internal int AdjustCount { get; }

    /// <summary>Gets the number of guides.</summary>
    internal int GuideCount => _names.Length - AdjustCount;

    /// <summary>Gets the number of formulas: adjust values and guides.</summary>
    internal int FormulaCount => _names.Length;

    /// <summary>Gets the number of slots an evaluation fills: the built-ins and one per formula.</summary>
    internal int SlotCount => BuiltInGuides.Count + _names.Length;

    /// <summary>
    /// Gets, for a program compiled from a preset table, the offset in the compiled definition where the handles start (the
    /// format of tools/GeometryGen <c>DefinitionCodec</c>); -1 for custom geometry.
    /// </summary>
    internal int BodyOffset { get; }

    /// <summary>Gets the invalid references found when the program was compiled, in formula order; empty for the preset tables.</summary>
    internal ReadOnlySpan<GuideIssue> Issues => _issues;

    /// <summary>Gets the slot of an adjust value.</summary>
    /// <param name="index">The position of the adjust value in <c>avLst</c>.</param>
    /// <returns>The slot.</returns>
    internal static int AdjustSlot(int index)
    {
        return BuiltInGuides.Count + index;
    }

    /// <summary>Gets the slot of a guide.</summary>
    /// <param name="index">The position of the guide in <c>gdLst</c>.</param>
    /// <returns>The slot.</returns>
    internal int GuideSlot(int index)
    {
        return BuiltInGuides.Count + AdjustCount + index;
    }

    /// <summary>Gets the name of a formula.</summary>
    /// <param name="formula">The formula: adjust values from 0, then guides.</param>
    /// <returns>The name.</returns>
    internal string GetName(int formula)
    {
        return _names[formula];
    }

    /// <summary>
    /// Finds the slot a name refers to in the final scope: the last definition of that name, else the built-in guide. Paths,
    /// handles, connection sites and the text rectangle resolve their names here (FR-SHP-119). Allocates nothing.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="slot">The slot, or -1.</param>
    /// <returns><see langword="true"/> when the name is defined or built in.</returns>
    internal bool TryGetSlot(ReadOnlySpan<char> name, out int slot)
    {
        if (_scope.TryGetValue(name, out slot))
        {
            return true;
        }

        slot = -1;
        return false;
    }

    /// <summary>Gets the program of a preset shape; <see cref="PresetShape.Unknown"/> evaluates as <c>rect</c> (FR-SHP-087).</summary>
    /// <param name="preset">The preset shape.</param>
    /// <returns>The program, compiled on first use and shared.</returns>
    internal static GuideProgram ForPreset(PresetShape preset)
    {
        int index = (uint)preset < PresetShapeTokens.Count ? (int)preset : (int)PresetShape.Rectangle;
        GuideProgram? program = Volatile.Read(ref s_presets[index]);
        if (program is null)
        {
            program = FromTable(PresetShapeTable.GetDefinition((PresetShape)index), warp: false);
            program = Interlocked.CompareExchange(ref s_presets[index], program, null) ?? program;
        }

        return program;
    }

    /// <summary>Gets the program of a preset text warp; <see cref="PresetTextWarp.Unknown"/> evaluates as <c>textNoShape</c> (FR-SHP-153).</summary>
    /// <param name="warp">The preset text warp.</param>
    /// <returns>The program, compiled on first use and shared.</returns>
    internal static GuideProgram ForTextWarp(PresetTextWarp warp)
    {
        int index = (uint)warp < PresetTextWarpTokens.Count ? (int)warp : (int)PresetTextWarp.NoShape;
        GuideProgram? program = Volatile.Read(ref s_warps[index]);
        if (program is null)
        {
            program = FromTable(PresetTextWarpTable.GetDefinition((PresetTextWarp)index), warp: true);
            program = Interlocked.CompareExchange(ref s_warps[index], program, null) ?? program;
        }

        return program;
    }

    /// <summary>
    /// Gets the program of custom geometry (<c>a:custGeom</c>), compiled once and kept with the list of guides for as long as the
    /// list lives. A kept program is used only while both lists still hold the definitions it was compiled from.
    /// </summary>
    /// <param name="adjustValues">The adjust values (<c>avLst</c>), in order.</param>
    /// <param name="guides">The guides (<c>gdLst</c>), in order.</param>
    /// <returns>The program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustValues"/> or <paramref name="guides"/> is <see langword="null"/>.</exception>
    internal static GuideProgram ForCustom(IReadOnlyList<GeometryGuide> adjustValues, IReadOnlyList<GeometryGuide> guides)
    {
        ArgumentNullException.ThrowIfNull(adjustValues);
        ArgumentNullException.ThrowIfNull(guides);
        if (s_custom.TryGetValue(guides, out GuideProgram? cached) && cached.IsCompiledFrom(adjustValues, guides))
        {
            return cached;
        }

        GuideProgram program = Compile(adjustValues, guides);
        s_custom.AddOrUpdate(guides, program);
        return program;
    }

    /// <summary>Compiles the adjust values and guides of custom geometry without caching (see <see cref="ForCustom"/>).</summary>
    /// <param name="adjustValues">The adjust values (<c>avLst</c>), in order.</param>
    /// <param name="guides">The guides (<c>gdLst</c>), in order.</param>
    /// <returns>The program, with an issue per invalid reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="adjustValues"/> or <paramref name="guides"/> is <see langword="null"/>.</exception>
    internal static GuideProgram Compile(IReadOnlyList<GeometryGuide> adjustValues, IReadOnlyList<GeometryGuide> guides)
    {
        ArgumentNullException.ThrowIfNull(adjustValues);
        ArgumentNullException.ThrowIfNull(guides);

        int adjustCount = adjustValues.Count;
        int count = adjustCount + guides.Count;
        var source = new GeometryGuide[count];
        string[] names = new string[count];
        byte[] operators = new byte[count];
        var operands = new GuideOperand[count * OperandsPerFormula];

        // The first definition of each name tells a reference to the formula itself from one to a later formula.
        var firstDefinition = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            source[i] = i < adjustCount ? adjustValues[i] : guides[i - adjustCount];
            names[i] = source[i].Name;
            firstDefinition.TryAdd(names[i], i);
        }

        Dictionary<string, int> scope = CreateBuiltInScope(count);
        List<GuideIssue>? issues = null;
        for (int i = 0; i < count; i++)
        {
            GuideFormula formula = source[i].Formula;
            bool isAdjust = i < adjustCount;
            bool valid = true;
            int operandCount = GuideFormula.OperandCountOf(formula.Operator);
            for (int k = 0; k < operandCount; k++)
            {
                GeometryValue value = k switch
                {
                    0 => formula.A,
                    1 => formula.B.GetValueOrDefault(),
                    _ => formula.C.GetValueOrDefault(),
                };

                if (value.GuideName is not string name)
                {
                    operands[(i * OperandsPerFormula) + k] = GuideOperand.Of(value.Literal);
                    continue;
                }

                bool found = isAdjust ? BuiltInGuides.TryFind(name, out int slot) : scope.TryGetValue(name, out slot);
                if (found)
                {
                    operands[(i * OperandsPerFormula) + k] = GuideOperand.At(slot);
                    continue;
                }

                GuideIssueKind kind = !firstDefinition.TryGetValue(name, out int defined) ? GuideIssueKind.UnknownGuide
                    : defined == i ? GuideIssueKind.SelfReference
                    : defined > i ? GuideIssueKind.ForwardReference
                    : GuideIssueKind.NotBuiltIn;
                (issues ??= []).Add(new GuideIssue(i, kind, name));
                valid = false;
            }

            operators[i] = valid ? (byte)formula.Operator : InvalidOperator;
            scope[names[i]] = BuiltInGuides.Count + i;
        }

        return new GuideProgram(adjustCount, names, operators, operands, issues is null ? [] : [.. issues], scope, source, bodyOffset: -1);
    }

    /// <summary>Computes the value of one formula from the slots before it; an invalid formula is 0.</summary>
    /// <param name="formula">The formula: adjust values from 0, then guides.</param>
    /// <param name="slots">The slots, filled up to the slot of the formula.</param>
    /// <returns>The value.</returns>
    internal double Execute(int formula, ReadOnlySpan<double> slots)
    {
        byte op = _operators[formula];
        if (op == InvalidOperator)
        {
            return 0.0;
        }

        ReadOnlySpan<GuideOperand> operands = _operands.AsSpan(formula * OperandsPerFormula, OperandsPerFormula);
        return FormulaOperators.Evaluate((GuideOperator)op, Read(operands[0], slots), Read(operands[1], slots), Read(operands[2], slots));
    }

    /// <summary>Gets the operator of a formula, or <see langword="null"/> when the formula was compiled as invalid.</summary>
    /// <param name="formula">The formula: adjust values from 0, then guides.</param>
    /// <returns>The operator, or <see langword="null"/>.</returns>
    internal GuideOperator? GetOperator(int formula)
    {
        byte op = _operators[formula];
        return op == InvalidOperator ? null : (GuideOperator)op;
    }

    /// <summary>Gets the three operands of a formula; those the operator does not take are the literal 0.</summary>
    /// <param name="formula">The formula: adjust values from 0, then guides.</param>
    /// <returns>The operands.</returns>
    internal ReadOnlySpan<GuideOperand> GetOperands(int formula)
    {
        return _operands.AsSpan(formula * OperandsPerFormula, OperandsPerFormula);
    }

    /// <summary>Tells whether the formula of an adjust value or guide was compiled as invalid.</summary>
    /// <param name="formula">The formula: adjust values from 0, then guides.</param>
    /// <returns><see langword="true"/> when the formula evaluates to 0 because of an invalid reference.</returns>
    internal bool IsInvalid(int formula)
    {
        return _operators[formula] == InvalidOperator;
    }

    private static double Read(GuideOperand operand, ReadOnlySpan<double> slots)
    {
        return operand.Slot < 0 ? operand.Literal : slots[operand.Slot];
    }

    private static Dictionary<string, int> CreateBuiltInScope(int formulas)
    {
        var scope = new Dictionary<string, int>(BuiltInGuides.Count + formulas, StringComparer.Ordinal);
        for (int slot = 0; slot < BuiltInGuides.Count; slot++)
        {
            scope.Add(BuiltInGuides.GetName(slot), slot);
        }

        return scope;
    }

    // Reads the adjust values and guides of a compiled definition (tools/GeometryGen DefinitionCodec, format version 1): per section
    // a count, then per formula its pool name, operator byte and operands. The tables are generated and tested, so a malformed
    // definition is a build defect.
    private static GuideProgram FromTable(ReadOnlySpan<byte> definition, bool warp)
    {
        var reader = new TableReader(definition);
        var names = new List<string>();
        var operators = new List<byte>();
        var operands = new List<GuideOperand>();
        int adjustCount = 0;
        for (int section = 0; section < 2; section++)
        {
            int count = definition.IsEmpty ? 0 : reader.ReadCount();
            if (section == 0)
            {
                adjustCount = count;
            }

            for (int i = 0; i < count; i++)
            {
                int nameIndex = reader.ReadCount();
                names.Add(Encoding.ASCII.GetString(warp ? PresetTextWarpTable.GetNameUtf8(nameIndex) : PresetShapeTable.GetNameUtf8(nameIndex)));
                int op = reader.ReadByte();
                if (op > (int)GuideOperator.Value)
                {
                    throw new InvalidOperationException("A compiled geometry definition has an operator out of range.");
                }

                operators.Add((byte)op);
                int operandCount = GuideFormula.OperandCountOf((GuideOperator)op);
                for (int k = 0; k < OperandsPerFormula; k++)
                {
                    operands.Add(k < operandCount ? reader.ReadOperand(adjustCount) : GuideOperand.Of(0));
                }
            }
        }

        Dictionary<string, int> scope = CreateBuiltInScope(names.Count);
        for (int i = 0; i < names.Count; i++)
        {
            scope[names[i]] = BuiltInGuides.Count + i;
        }

        return new GuideProgram(adjustCount, [.. names], [.. operators], [.. operands], [], scope, source: null, bodyOffset: reader.Position);
    }

    private bool IsCompiledFrom(IReadOnlyList<GeometryGuide> adjustValues, IReadOnlyList<GeometryGuide> guides)
    {
        GeometryGuide[]? source = _source;
        if (source is null || adjustValues.Count != AdjustCount || source.Length != AdjustCount + guides.Count)
        {
            return false;
        }

        for (int i = 0; i < source.Length; i++)
        {
            GeometryGuide current = i < AdjustCount ? adjustValues[i] : guides[i - AdjustCount];
            if (!ReferenceEquals(current.Name, source[i].Name) || !ReferenceEquals(current.Formula, source[i].Formula))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the unsigned LEB128 numbers and operands of a compiled definition (also the handles, sites and paths: <see cref="GeometryBody"/>).</summary>
    internal ref struct TableReader
    {
        private readonly ReadOnlySpan<byte> _data;

        public TableReader(ReadOnlySpan<byte> data, int position = 0)
        {
            _data = data;
            Position = position;
        }

        public readonly bool AtEnd => Position == _data.Length;

        public int Position { get; private set; }

        public int ReadByte()
        {
            if (Position >= _data.Length)
            {
                throw new InvalidOperationException("A compiled geometry definition ends early.");
            }

            return _data[Position++];
        }

        public ulong ReadNumber()
        {
            ulong value = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                int b = ReadByte();
                value |= (ulong)(b & 0x7F) << shift;
                if (b < 0x80)
                {
                    return value;
                }
            }

            throw new InvalidOperationException("A compiled geometry definition has a number that is too long.");
        }

        public int ReadCount()
        {
            ulong value = ReadNumber();
            return value <= int.MaxValue ? (int)value : throw new InvalidOperationException("A compiled geometry definition has a count out of range.");
        }

        // An operand is payload << 2 | kind: 0 a zigzag literal, 1 a built-in, 2 an adjust value, 3 a guide (by position).
        public GuideOperand ReadOperand(int adjustCount)
        {
            ulong value = ReadNumber();
            ulong payload = value >> 2;
            return (value & 3) switch
            {
                0 => GuideOperand.Of((long)(payload >> 1) ^ -(long)(payload & 1)),
                1 => GuideOperand.At((int)payload),
                2 => GuideOperand.At(BuiltInGuides.Count + (int)payload),
                _ => GuideOperand.At(BuiltInGuides.Count + adjustCount + (int)payload),
            };
        }
    }
}

/// <summary>What is wrong with a reference in a formula of custom geometry (reported as <c>PS0907</c>).</summary>
internal enum GuideIssueKind
{
    /// <summary>The name is neither built in nor defined anywhere in the geometry.</summary>
    UnknownGuide,

    /// <summary>The formula refers to its own guide, which no earlier definition of the name precedes.</summary>
    SelfReference,

    /// <summary>The formula refers to a guide defined after it (in definition order a cycle always has one).</summary>
    ForwardReference,

    /// <summary>The formula of an adjust value refers to something other than a built-in guide.</summary>
    NotBuiltIn,
}

/// <summary>An invalid reference in a formula: the formula (adjust values from 0, then guides), what is wrong and the name referred to.</summary>
/// <param name="Formula">The formula: adjust values from 0, then guides.</param>
/// <param name="Kind">What is wrong.</param>
/// <param name="Reference">The name the formula refers to.</param>
internal readonly record struct GuideIssue(int Formula, GuideIssueKind Kind, string Reference);

/// <summary>An operand of a compiled formula: a slot, or a literal when <see cref="Slot"/> is negative.</summary>
/// <param name="Slot">The slot, or -1 for a literal.</param>
/// <param name="Literal">The literal; 0 when the operand is a slot.</param>
internal readonly record struct GuideOperand(int Slot, double Literal)
{
    /// <summary>Creates a literal operand.</summary>
    internal static GuideOperand Of(long literal)
    {
        return new GuideOperand(-1, literal);
    }

    /// <summary>Creates an operand that reads a slot.</summary>
    internal static GuideOperand At(int slot)
    {
        return new GuideOperand(slot, 0.0);
    }
}
