// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The workbook and formula engine does not know the chart model, so that the workbook view of chapter 31 can use it (T16.03.06, IR-CHM-003): no type of
/// <c>PowerSharp.Spreadsheet</c> names a type of <c>PowerSharp.Charts</c> in a signature, a local or an instruction.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-CHM-003")]
public sealed class SpreadsheetBoundaryTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static code => code.Value);

    [TestMethod]
    public void TheSpreadsheetNamespace_RefersToNoChartType()
    {
        string path = RepositoryReader.ReadCompiledAssemblies().Single(static assembly => assembly.Name == "PowerSharp").Path;
        Type[] types = [.. Assembly.LoadFrom(path).GetTypes().Where(static type => IsIn(type, "PowerSharp.Spreadsheet"))];
        var violations = new SortedSet<string>(StringComparer.Ordinal);

        foreach (Type type in types)
        {
            foreach (Type referenced in References(type))
            {
                if (Parts(referenced).Any(static part => IsIn(part, "PowerSharp.Charts")))
                {
                    _ = violations.Add($"{type.FullName} refers to {referenced}.");
                }
            }
        }

        Assert.IsGreaterThan(100, types.Length, "Too few types were found; the check would pass without checking anything.");
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static bool IsIn(Type type, string name)
    {
        string space = type.Namespace ?? string.Empty;
        return space == name || space.StartsWith(name + ".", StringComparison.Ordinal);
    }

    private static IEnumerable<Type> Parts(Type type)
    {
        if (type.HasElementType)
        {
            return Parts(type.GetElementType()!);
        }

        return type.IsGenericType && !type.IsGenericTypeDefinition ? type.GetGenericArguments().SelectMany(Parts).Append(type.GetGenericTypeDefinition()) : [type];
    }

    private static IEnumerable<Type> References(Type type)
    {
        if (type.BaseType is { } basis)
        {
            yield return basis;
        }

        foreach (Type implemented in type.GetInterfaces())
        {
            yield return implemented;
        }

        foreach (FieldInfo field in type.GetFields(All))
        {
            yield return field.FieldType;
        }

        foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
        {
            foreach (Type referenced in Signature(method))
            {
                yield return referenced;
            }

            if (method.GetMethodBody() is not { } body)
            {
                continue;
            }

            foreach (LocalVariableInfo local in body.LocalVariables)
            {
                yield return local.LocalType;
            }

            foreach (MemberInfo member in Operands(method, body.GetILAsByteArray()!))
            {
                if (member is Type operand)
                {
                    yield return operand;
                    continue;
                }

                if (member.DeclaringType is { } declaring)
                {
                    yield return declaring;
                }

                if (member is FieldInfo field)
                {
                    yield return field.FieldType;
                }
                else if (member is MethodBase called)
                {
                    foreach (Type referenced in Signature(called))
                    {
                        yield return referenced;
                    }
                }
            }
        }
    }

    private static IEnumerable<Type> Signature(MethodBase method)
    {
        IEnumerable<Type> parameters = method.GetParameters().Select(static parameter => parameter.ParameterType);
        return method is MethodInfo info ? parameters.Append(info.ReturnType) : parameters;
    }

    private static IEnumerable<MemberInfo> Operands(MethodBase method, byte[] code)
    {
        Type[]? typeArguments = method.DeclaringType!.IsGenericType ? method.DeclaringType.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        int position = 0;
        while (position < code.Length)
        {
            short value = code[position++];
            if (value == 0xFE)
            {
                value = unchecked((short)(0xFE00 | code[position++]));
            }

            OpCode operation = s_opCodes[value];
            if (operation.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineType or OperandType.InlineTok)
            {
                yield return method.Module.ResolveMember(BitConverter.ToInt32(code, position), typeArguments, methodArguments)!;
            }

            position += operation.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(code, position)),
                _ => 4,
            };
        }
    }
}
