// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
public sealed class SystemDrawingInPublicApiAnalyzerTests
{
    [TestMethod]
    [DataRow("System.Drawing.Color")]
    [DataRow("System.Drawing.PointF")]
    [DataRow("System.Drawing.Rectangle?")]
    [DataRow("System.Drawing.Size[]")]
    [DataRow("System.Collections.Generic.List<System.Drawing.Color>")]
    [DataRow("System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<System.Drawing.Point>>")]
    [DataRow("(int Id, System.Drawing.Color Color)")]
    public async Task PublicProperty_SystemDrawingType_IsReported(string type)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed class Brush {{ public {type} Value {{ get; }} = default!; }}");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Value");
    }

    [TestMethod]
    public async Task PublicField_SystemDrawingType_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Brush { public System.Drawing.Color Fill; }");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Fill");
    }

    [TestMethod]
    public async Task PublicMethod_SystemDrawingReturnTypeOrParameter_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Brush
            {
                public System.Drawing.Color GetColor() => default;
                public void SetColor(System.Drawing.Color color) { }
                public void SetPoints(string name, params System.Drawing.Point[] points) { }
                public void Clear() { }
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR004", "GetColor", "SetColor", "SetPoints");
    }

    [TestMethod]
    public async Task PublicConstructor_SystemDrawingParameter_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Brush { public Brush(System.Drawing.Color color) { } }");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Brush");
    }

    [TestMethod]
    public async Task PublicEventAndDelegateAndIndexer_SystemDrawingType_AreReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public delegate void Picked(System.Drawing.Color color);
            public sealed class Brush
            {
                public event System.Action<System.Drawing.Color>? Changed;
                public int this[System.Drawing.Point point] => 0;
                public void Raise() => Changed?.Invoke(default);
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Picked", "Changed", "this");
    }

    [TestMethod]
    public async Task PublicInterfaceMember_SystemDrawingType_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public interface IBrush { System.Drawing.Color Fill { get; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Fill");
    }

    [TestMethod]
    public async Task ProtectedMember_InUnsealedClass_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public abstract class Brush { protected System.Drawing.Color Fill { get; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Fill");
    }

    [TestMethod]
    public async Task PublicTypeDerivedFromASystemDrawingType_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Points : System.Collections.Generic.List<System.Drawing.Point> { }");

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Points");
    }

    [TestMethod]
    public async Task NonPublicMembers_WithSystemDrawingTypes_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal sealed class Hidden { public System.Drawing.Color Fill { get; } }
            public sealed class Brush
            {
                private System.Drawing.Color _fill;
                internal System.Drawing.Color Fill => _fill;
                protected System.Drawing.Color Protected => _fill;
                private void Set(System.Drawing.Color color) { _fill = color; }
                public int Use()
                {
                    System.Drawing.Color local = _fill;
                    return local.R;
                }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task SimilarNamesOutsideSystemDrawing_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace PowerSharp.Drawing { public readonly record struct Color(byte R, byte G, byte B); }
            namespace Other.System.Drawing { public readonly record struct Point(int X, int Y); }
            public sealed class Brush
            {
                public PowerSharp.Drawing.Color Fill { get; }
                public Other.System.Drawing.Point Origin { get; }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task OverrideAndInterfaceImplementation_AreNotReportedAgain()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal interface IBrush { System.Drawing.Color Fill { get; } }
            public abstract class Base { public abstract System.Drawing.Color Fill { get; } }
            public sealed class Derived : Base, IBrush { public override System.Drawing.Color Fill => default; }
            public sealed class Other : IBrush { public System.Drawing.Color Fill => default; }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR004", "Fill");
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryAndHelpLink()
    {
        AnalyzerAssert.DescriptorIsComplete(ApiRules.SystemDrawingInPublicApi, "PSR004");
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source)
    {
        return AnalyzerHost.RunAsync<SystemDrawingInPublicApiAnalyzer>(source);
    }
}
