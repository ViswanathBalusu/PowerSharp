// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Emit;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The workbook and formula engine knows neither the chart model nor the workbook view of chapter 31, so that both can use it (T16.03.06, IR-CHM-003): no type of
/// <c>PowerSharp.Spreadsheet</c> and the namespaces below it names a type of <c>PowerSharp.Charts</c> or <c>PowerSharp.Spreadsheet.Import</c> in a signature, a local or an instruction.
/// The view itself, <c>PowerSharp.Spreadsheet.Import</c> (spec 31 section 3.7), makes tables and charts of workbooks and is no part of the engine.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-CHM-003")]
public sealed class SpreadsheetBoundaryTests
{
    private const string Engine = "PowerSharp.Spreadsheet";
    private const string View = "PowerSharp.Spreadsheet.Import";
    private const string Charts = "PowerSharp.Charts";
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static readonly Dictionary<short, OpCode> s_opCodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static code => code.Value);

    [TestMethod]
    public void TheEngine_RefersToNoChartTypeAndNoTypeOfTheImport()
    {
        Type[] types = [.. LibraryTypes().Where(static type => IsIn(type, Engine) && !IsIn(type, View))];

        SortedSet<string> violations = FindReferences(types, Charts, View);

        Assert.IsGreaterThan(100, types.Length, "Too few types were found; the check would pass without checking anything.");
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [DataRow(typeof(ProbeOfAProperty))]
    [DataRow(typeof(ProbeOfASignature))]
    [DataRow(typeof(ProbeOfALocal))]
    [DataRow(typeof(ProbeOfAnInstruction))]
    [DataRow(typeof(ProbeOfATypeArgument))]
    public void TheCheck_FindsEachKindOfReference(Type probe)
    {
        Assert.IsNotEmpty(FindReferences([probe], "System.Text"));
        Assert.IsEmpty(FindReferences([probe], "System.Tex"));
    }

    // The import does what the engine must not do, so the same check has to find it in the library.
    [TestMethod]
    public void TheCheck_FindsTheChartsAndTheEngineInTheImport()
    {
        Type[] types = [.. LibraryTypes().Where(static type => IsIn(type, View))];

        Assert.IsNotEmpty(FindReferences(types, Charts));
        Assert.IsNotEmpty(FindReferences([.. types.Where(static type => type.Name == "WorkbookImporter")], View));
    }

    private static Type[] LibraryTypes()
    {
        return Assembly.LoadFrom(RepositoryReader.ReadCompiledAssemblies().Single(static assembly => assembly.Name == "PowerSharp").Path).GetTypes();
    }

    private static SortedSet<string> FindReferences(Type[] types, params string[] namespaces)
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (Type type in types)
        {
            foreach (Type referenced in References(type))
            {
                if (Parts(referenced).Any(part => namespaces.Any(name => IsIn(part, name))))
                {
                    _ = found.Add($"{type.FullName} refers to {referenced}.");
                }
            }
        }

        return found;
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

    private sealed class ProbeOfAProperty
    {
        public System.Text.StringBuilder? Text { get; set; }
    }

    private abstract class ProbeOfASignature
    {
        public abstract void Run(System.Text.StringBuilder text);
    }

    private static class ProbeOfALocal
    {
        public static int Run(object value)
        {
            var text = value as System.Text.StringBuilder;
            return text is null ? 0 : text.Length + text.Capacity;
        }
    }

    private static class ProbeOfAnInstruction
    {
        public static int Run()
        {
            return System.Text.Encoding.UTF8.CodePage;
        }
    }

    private abstract class ProbeOfATypeArgument
    {
        public abstract Dictionary<string, List<System.Text.StringBuilder[]>> Run();
    }
}
