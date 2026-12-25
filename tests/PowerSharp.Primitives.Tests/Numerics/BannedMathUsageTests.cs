// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests.Numerics;

/// <summary>
/// No method of <c>PowerSharp.Primitives</c> calls a transcendental function of <see cref="Math"/>, <see cref="MathF"/>, <see cref="double"/> or <see cref="float"/>
/// (T04.11.03, FR-CORE-112): their last bit depends on the platform. The compiled assembly is scanned, so that a call that a suppressed analyzer let through is found too.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CORE-112")]
public sealed class BannedMathUsageTests
{
    private static readonly HashSet<string> s_types = new(StringComparer.Ordinal) { "Math", "MathF", "Double", "Single", "Half", "ITrigonometricFunctions`1", "IExponentialFunctions`1", "ILogarithmicFunctions`1", "IPowerFunctions`1", "IRootFunctions`1", "IHyperbolicFunctions`1" };

    private static readonly HashSet<string> s_functions = new(StringComparer.Ordinal)
    {
        "Sin", "Cos", "Tan", "SinCos", "SinPi", "CosPi", "TanPi", "SinCosPi", "Asin", "Acos", "Atan", "Atan2", "AsinPi", "AcosPi", "AtanPi", "Atan2Pi", "Sinh", "Cosh", "Tanh", "Asinh", "Acosh", "Atanh",
        "Exp", "ExpM1", "Exp2", "Exp2M1", "Exp10", "Exp10M1", "Log", "LogP1", "Log2", "Log2P1", "Log10", "Log10P1", "Pow", "Cbrt", "Hypot", "RootN",
    };

    [TestMethod]
    public void Primitives_CallsNoTranscendentalFunctionOfTheRuntime()
    {
        string[] calls = [.. FindCalls(typeof(Length).Assembly)];

        Assert.IsEmpty(calls, string.Join(Environment.NewLine, calls));
    }

    // The scan of an assembly that does call them, so that an empty result above means something.
    [TestMethod]
    public void Scan_FindsTheCallsOfThisAssembly()
    {
        _ = Call(0.5);

        string[] calls = [.. FindCalls(typeof(BannedMathUsageTests).Assembly).Where(static call => call.Contains(nameof(BannedMathUsageTests) + "." + nameof(Call), StringComparison.Ordinal))];

        string[] expected = ["Math.Sin", "Math.Atan2", "MathF.Exp", "Double.Pow"];
        CollectionAssert.AreEquivalent(expected, calls.Select(static call => call[(call.IndexOf(" calls ", StringComparison.Ordinal) + 7)..]).ToArray());
    }

    private static double Call(double x)
    {
        return Math.Sin(x) + Math.Atan2(x, Math.Sqrt(x)) + MathF.Exp((float)x) + double.Pow(x, x);
    }

    private static IEnumerable<string> FindCalls(Assembly assembly)
    {
        using var file = new PEReader(File.OpenRead(assembly.Location));
        MetadataReader metadata = file.GetMetadataReader();
        Dictionary<int, string> banned = [];
        foreach (MemberReferenceHandle handle in metadata.MemberReferences)
        {
            MemberReference member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind == HandleKind.TypeReference
                && metadata.GetTypeReference((TypeReferenceHandle)member.Parent) is var type
                && metadata.GetString(type.Namespace) is "System" or "System.Numerics"
                && s_types.Contains(metadata.GetString(type.Name))
                && s_functions.Contains(metadata.GetString(member.Name)))
            {
                banned.Add(MetadataTokens.GetToken(handle), metadata.GetString(type.Name) + "." + metadata.GetString(member.Name));
            }
        }

        foreach (MethodDefinitionHandle handle in metadata.MethodDefinitions)
        {
            MethodDefinition method = metadata.GetMethodDefinition(handle);
            if (method.RelativeVirtualAddress == 0)
            {
                continue;
            }

            foreach (int token in CalledTokens(file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!))
            {
                if (banned.TryGetValue(token, out string? function))
                {
                    TypeDefinition type = metadata.GetTypeDefinition(method.GetDeclaringType());
                    yield return $"{metadata.GetString(type.Namespace)}.{metadata.GetString(type.Name)}.{metadata.GetString(method.Name)} calls {function}";
                }
            }
        }
    }

    // A token of a member reference has the table 0x0A in its top byte and follows call (28), callvirt (6F) or ldftn (FE 06). Every offset is looked at, without decoding the
    // instructions before it: that can only find a call too many, never miss one.
    private static IEnumerable<int> CalledTokens(byte[] code)
    {
        for (int i = 0; i + 4 < code.Length; i++)
        {
            if ((code[i] is 0x28 or 0x6F || (code[i] == 0x06 && i > 0 && code[i - 1] == 0xFE)) && code[i + 4] == 0x0A)
            {
                yield return BitConverter.ToInt32(code, i + 1);
            }
        }
    }
}
