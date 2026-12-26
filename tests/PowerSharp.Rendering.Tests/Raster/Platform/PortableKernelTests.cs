// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Tests.Raster.Reference;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Platform;

/// <summary>The raster kernels run on every processor and give the same bytes on every path (T25.11.02, FR-RAS-351, RR-RAS-012).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-351")]
[Requirement("RR-RAS-012")]
public sealed class PortableKernelTests
{
    private static readonly Dictionary<short, OpCode> s_opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static field => (OpCode)field.GetValue(null)!)
        .ToDictionary(static code => code.Value);

    public static IEnumerable<object[]> Scenes =>
        ConformanceScenes.All
            .Where(static scene => scene.Category is "composite" or "paint" or "effects" || scene.Name.StartsWith("fill-", StringComparison.Ordinal))
            .Where(static scene => scene.PageWidth <= 600 && ConformanceScenes.Load(scene.Name).Assets.Count == 0)
            .Select(static scene => new object[] { scene.Name });

    [TestMethod]
    public void NoRasterCode_UsesIntrinsicsOfOneProcessor()
    {
        Type[] types = [.. typeof(RasterSimd).Assembly.GetTypes().Where(static type => type.Namespace?.StartsWith("PowerSharp.Rendering.Raster", StringComparison.Ordinal) == true)];
        List<string> found = [];
        int calls = 0;
        foreach (Type type in types)
        {
            const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (MethodBase method in type.GetMethods(All).Cast<MethodBase>().Concat(type.GetConstructors(All)))
            {
                foreach (MethodBase called in Calls(method))
                {
                    calls++;
                    string space = called.DeclaringType?.Namespace ?? string.Empty;
                    if (space is "System.Runtime.Intrinsics.X86" or "System.Runtime.Intrinsics.Arm" or "System.Runtime.Intrinsics.Wasm")
                    {
                        found.Add($"{type.Name}.{method.Name} calls {called.DeclaringType!.Name}.{called.Name}");
                    }
                }
            }
        }

        Assert.IsGreaterThan(1000, calls);
        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    [TestMethod]
    [DynamicData(nameof(Scenes))]
    public void ScalarAndVector128_GiveTheSameBytes(string name)
    {
        DisplayList page = ConformanceScenes.Load(name).List;
        int width = (int)MathF.Ceiling(page.PageSize.Width);
        int height = (int)MathF.Ceiling(page.PageSize.Height);

        byte[] scalar = RasterScene.Render(page, width, height, simdWidth: 0, white: true);
        byte[] vector = RasterScene.Render(page, width, height, simdWidth: 128, white: true);

        CollectionAssert.AreEqual(scalar, vector);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(0)]
    [DataRow(128)]
    [DataRow(256)]
    [DataRow(512)]
    public void Describe_NamesTheKernelsAndWhereTheChoiceCameFrom(int? width)
    {
        var simd = RasterSimd.Select(width);

        string expected = (simd.Width == 0 ? "scalar" : FormattableString.Invariant($"vector{simd.Width}")) + (width is null ? " (automatic)" : FormattableString.Invariant($" (forced {width})"));
        Assert.AreEqual(expected, simd.Describe());
    }

    // The methods that the body of a method calls.
    private static IEnumerable<MethodBase> Calls(MethodBase method)
    {
        byte[]? il = method.GetMethodBody()?.GetILAsByteArray();
        if (il is null)
        {
            yield break;
        }

        Type[]? typeArguments = method.DeclaringType is { IsGenericType: true } owner ? owner.GetGenericArguments() : null;
        Type[]? methodArguments = method.IsGenericMethod ? method.GetGenericArguments() : null;
        int at = 0;
        while (at < il.Length)
        {
            short value = il[at++];
            if (value == 0xFE)
            {
                value = unchecked((short)(0xFE00 | il[at++]));
            }

            OpCode code = s_opcodes[value];
            if (code.OperandType == OperandType.InlineMethod)
            {
                yield return method.Module.ResolveMethod(BitConverter.ToInt32(il, at), typeArguments, methodArguments)!;
            }

            at += code.OperandType switch
            {
                OperandType.InlineNone => 0,
                OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                OperandType.InlineVar => 2,
                OperandType.InlineI8 or OperandType.InlineR => 8,
                OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, at)),
                _ => 4,
            };
        }
    }
}
