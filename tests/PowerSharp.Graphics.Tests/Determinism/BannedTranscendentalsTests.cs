// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Runtime.Intrinsics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Determinism;

/// <summary>
/// Guards <c>eng/BannedSymbols.Math.txt</c> (FR-DLS-103, FR-CORE-112, T03.03.09): the file lists every transcendental function of
/// <see cref="Math"/>, <see cref="MathF"/>, the floating-point types, the vector types and <see cref="Complex"/>, every entry
/// resolves to a real member, every library gets the file, and the allowed functions stay allowed. The compiler's RS0030 does
/// the enforcement; these tests keep the list complete when the runtime adds overloads.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-103")]
[Requirement("FR-CORE-112")]
public sealed class BannedTranscendentalsTests
{
    // The functions whose results are not guaranteed to be identical on every platform. Sqrt, Abs, Min, Max, rounding, ILogB and
    // ScaleB are exact (or correctly rounded) and stay allowed.
    private static readonly HashSet<string> s_transcendental =
    [
        "Sin", "Cos", "Tan", "Asin", "Acos", "Atan", "Atan2", "Sinh", "Cosh", "Tanh", "Asinh", "Acosh", "Atanh",
        "Exp", "Exp2", "Exp10", "ExpM1", "Exp2M1", "Exp10M1", "Log", "Log2", "Log10", "LogP1", "Log2P1", "Log10P1",
        "Pow", "Cbrt", "SinCos", "SinPi", "CosPi", "TanPi", "AsinPi", "AcosPi", "AtanPi", "Atan2Pi", "SinCosPi", "Hypot", "RootN",
    ];

    private static readonly Type[] s_coveredTypes =
    [
        typeof(Math), typeof(MathF), typeof(double), typeof(float), typeof(Half),
        typeof(Vector), typeof(Vector2), typeof(Vector3), typeof(Vector4),
        typeof(Vector64), typeof(Vector128), typeof(Vector256), typeof(Vector512),
        typeof(Complex),
    ];

    private static string[] LoadEntries(out string[] lines)
    {
        string path = System.IO.Path.Combine(FindRepositoryRoot(), "eng", "BannedSymbols.Math.txt");
        lines = File.ReadAllLines(path);
        return [.. lines.Select(static line => line.Trim()).Where(static line => line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))];
    }

    private static string FindRepositoryRoot()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(System.IO.Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = System.IO.Path.GetDirectoryName(directory);
        }

        return directory ?? throw new InvalidOperationException("The repository root (PowerSharp.slnx) was not found above " + AppContext.BaseDirectory);
    }

    // The documentation comment ID of a method, as the compiler's ID of the banned-symbols file spells it.
    private static string DocId(MethodInfo method)
    {
        ParameterInfo[] parameters = method.GetParameters();
        string text = "M:" + method.DeclaringType!.FullName + "." + method.Name;
        return parameters.Length == 0 ? text : text + "(" + string.Join(",", parameters.Select(static p => TypeId(p.ParameterType))) + ")";
    }

    private static string TypeId(Type type)
    {
        if (type.IsGenericType)
        {
            string name = type.GetGenericTypeDefinition().FullName!;
            return name[..name.IndexOf('`', StringComparison.Ordinal)] + "{" + string.Join(",", type.GetGenericArguments().Select(TypeId)) + "}";
        }

        return type.FullName!;
    }

    [TestMethod]
    public void EveryTranscendentalFunctionOfTheCoveredTypes_IsListed()
    {
        string[] entries = LoadEntries(out _);
        var ids = new HashSet<string>(entries.Select(static entry => entry[..entry.IndexOf(';', StringComparison.Ordinal)]));
        var missing = new List<string>();
        foreach (Type type in s_coveredTypes)
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                if (s_transcendental.Contains(method.Name) && !ids.Contains(DocId(method)))
                {
                    missing.Add(DocId(method));
                }
            }
        }

        Assert.IsEmpty(missing, "BannedSymbols.txt does not list: " + string.Join(", ", missing));
    }

    [TestMethod]
    public void EveryEntry_HasAReasonAndNamesAMemberOrTypeThatExists()
    {
        string[] entries = LoadEntries(out _);
        var known = new HashSet<string>();
        foreach (Type type in s_coveredTypes.Concat([typeof(Matrix3x2), typeof(Matrix4x4), typeof(Quaternion)]))
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Static))
            {
                known.Add(DocId(method));
            }
        }

        var interfaces = new HashSet<string>
        {
            "T:System.Numerics.ITrigonometricFunctions`1",
            "T:System.Numerics.IHyperbolicFunctions`1",
            "T:System.Numerics.IExponentialFunctions`1",
            "T:System.Numerics.ILogarithmicFunctions`1",
            "T:System.Numerics.IPowerFunctions`1",
            "T:System.Numerics.IRootFunctions`1",
        };

        var problems = new List<string>();
        var seen = new HashSet<string>();
        foreach (string entry in entries)
        {
            int separator = entry.IndexOf(';', StringComparison.Ordinal);
            if (separator < 0 || separator == entry.Length - 1)
            {
                problems.Add("no reason: " + entry);
                continue;
            }

            string id = entry[..separator];
            if (!seen.Add(id))
            {
                problems.Add("listed twice: " + id);
            }

            if (id.StartsWith("T:", StringComparison.Ordinal) ? !interfaces.Contains(id) : !known.Contains(id))
            {
                problems.Add("does not resolve: " + id);
            }
        }

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
    }

    [TestMethod]
    public void TheListedFunctions_NeverIncludeTheAllowedOnes()
    {
        string[] entries = LoadEntries(out _);
        string[] allowed = ["Sqrt", "Abs", "Min", "Max", "Clamp", "Sign", "CopySign", "Floor", "Ceiling", "Round", "Truncate", "IEEERemainder", "FusedMultiplyAdd", "ILogB", "ScaleB", "BitIncrement", "BitDecrement"];
        foreach (string entry in entries)
        {
            string id = entry[..entry.IndexOf(';', StringComparison.Ordinal)];
            foreach (string name in allowed)
            {
                Assert.DoesNotContain("." + name + "(", id, "allowed function listed as banned: " + id);
            }
        }
    }

    [TestMethod]
    public void EveryLibrary_GetsTheBannedSymbolsFile()
    {
        string props = File.ReadAllText(System.IO.Path.Combine(FindRepositoryRoot(), "Directory.Build.props"));
        int start = props.IndexOf("<ItemGroup Condition=\"'$(PowerSharpProjectKind)' == 'library'\">", StringComparison.Ordinal);
        string libraries = props[start..props.IndexOf("</ItemGroup>", start, StringComparison.Ordinal)];
        Assert.Contains("<AdditionalFiles Include=\"$(PowerSharpEngDir)BannedSymbols.Math.txt\"", libraries, "Directory.Build.props must pass the file to the banned-API analyzer");
    }

    [TestMethod]
    public void DeterministicMath_OffersEveryFunctionTheRulePointsTo()
    {
        // The reasons in the file send callers to these functions; they must exist (spec 04 FR-CORE-110).
        Type type = typeof(DeterministicMath);
        foreach (string name in new[] { "Sin", "Cos", "SinCos", "SinCosDegrees", "Tan", "Asin", "Atan", "Atan2", "Exp", "Log", "Log10", "Pow", "Cbrt", "Hypot" })
        {
            Assert.IsNotNull(type.GetMethod(name, BindingFlags.Public | BindingFlags.Static), "DeterministicMath." + name);
        }
    }
}
