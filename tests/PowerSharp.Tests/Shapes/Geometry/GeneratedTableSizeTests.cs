// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes.Geometry;

/// <summary>
/// The generated preset and text-warp tables add at most 160 KB to the <c>PowerSharp</c> assembly (NFR-SHP-005, T09.24.02). The size is read from the
/// built assembly: for the generated types, the IL of their members, the static data that the IL takes the address of, the string literals that it loads
/// and the names of the enum members.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-SHP-005")]
public sealed class GeneratedTableSizeTests
{
    private const int Budget = 160 * 1024;

    private const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> s_opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static code => code.Value);

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void GeneratedTables_StayWithinTheBudget()
    {
        Type[] types = [typeof(PresetShapeTokens), typeof(PresetShapeTable), typeof(PresetGeometryBuiltIns), typeof(PresetTextWarpTokens), typeof(PresetTextWarpTable)];
        var data = new Dictionary<FieldInfo, int>();
        var strings = new HashSet<string>(StringComparer.Ordinal);
        int code = 0;
        foreach (Type type in types)
        {
            foreach (MethodBase method in type.GetMethods(Declared).Cast<MethodBase>().Concat(type.GetConstructors(Declared)))
            {
                code += Read(method, data, strings);
            }
        }

        int names = new[] { typeof(PresetShape), typeof(PresetTextWarp) }.Sum(static type => Enum.GetNames(type).Sum(static name => name.Length + 1 + sizeof(int)));
        int total = code + data.Values.Sum() + strings.Sum(static text => (2 * text.Length) + 1) + names;
        TestContext.WriteLine(FormattableString.Invariant($"{total} bytes: IL {code}, static data {data.Values.Sum()}, strings {strings.Count}, enum names {names}"));

        // The tables themselves are static data; a change of the generator that moved them elsewhere would make this test measure nothing.
        Assert.IsGreaterThan(10 * 1024, data.Values.Sum());
        Assert.IsLessThanOrEqualTo(Budget, total);
    }

    private static int Read(MethodBase method, Dictionary<FieldInfo, int> data, HashSet<string> strings)
    {
        byte[] il = method.GetMethodBody()?.GetILAsByteArray() ?? [];
        for (int i = 0; i < il.Length;)
        {
            short value = il[i++];
            if (value == 0xFE)
            {
                value = unchecked((short)(0xFE00 | il[i++]));
            }

            OpCode opcode = s_opcodes[value];
            int size = opcode.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, i)),
                _ => 4,
            };
            if (opcode.OperandType == OperandType.InlineString)
            {
                _ = strings.Add(method.Module.ResolveString(BitConverter.ToInt32(il, i)));
            }
            else if (opcode.OperandType is OperandType.InlineField or OperandType.InlineTok
                && method.Module.ResolveMember(BitConverter.ToInt32(il, i)) is FieldInfo field
                && (field.Attributes & FieldAttributes.HasFieldRVA) != 0)
            {
                data[field] = field.FieldType.StructLayoutAttribute is { Size: > 0 } layout ? layout.Size : System.Runtime.InteropServices.Marshal.SizeOf(field.FieldType);
            }

            i += size;
        }

        return il.Length;
    }
}
