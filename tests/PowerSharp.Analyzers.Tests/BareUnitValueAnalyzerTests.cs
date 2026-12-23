// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
[Requirement("IR-CORE-002")]
public sealed class BareUnitValueAnalyzerTests
{
    private const string Units = """
        public readonly record struct Length(double Points);
        public readonly record struct Angle(double Degrees);

        """;

    [TestMethod]
    [DataRow("Width")]
    [DataRow("Height")]
    [DataRow("Left")]
    [DataRow("Top")]
    [DataRow("Right")]
    [DataRow("Bottom")]
    [DataRow("Radius")]
    [DataRow("LineSpacing")]
    [DataRow("ImageWidth")]
    [DataRow("MarginLeft")]
    [DataRow("Widths")]
    public async Task Property_FloatOrDoubleNamedLikeALength_IsReported(string name)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed class Box {{ public double {name} {{ get; set; }} }}");

        AnalyzerAssert.Reports(diagnostics, "PSR003", name);
        StringAssert.Contains(diagnostics[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), "'Length'", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("Angle")]
    [DataRow("Rotation")]
    [DataRow("StartAngle")]
    public async Task Property_FloatOrDoubleNamedLikeAnAngle_IsReportedWithAngleAsTheUnit(string name)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed class Box {{ public float {name} {{ get; set; }} }}");

        AnalyzerAssert.Reports(diagnostics, "PSR003", name);
        StringAssert.Contains(diagnostics[0].GetMessage(System.Globalization.CultureInfo.InvariantCulture), "'Angle'", StringComparison.Ordinal);
    }

    [TestMethod]
    public async Task Property_NullableDouble_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Box { public double? Width { get; set; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Width");
    }

    [TestMethod]
    public async Task Field_FloatNamedLikeALength_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Box { public float Left; public static readonly double Top = 0; }");

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Left", "Top");
    }

    [TestMethod]
    public async Task MethodParameters_FloatOrDoubleNamedLikeAUnit_AreReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Box
            {
                public Box(double width) { }
                public void Resize(double width, float heightInPoints, int rows, double opacity) { }
                public void Rotate(double angle) { }
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR003", "width", "width", "heightInPoints", "angle");
    }

    [TestMethod]
    public async Task MethodReturnValue_FloatOrDoubleNamedLikeAUnit_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Box { public double GetWidth() => 0; public float MeasureAngle() => 0; public double Area() => 0; }");

        AnalyzerAssert.Reports(diagnostics, "PSR003", "GetWidth", "MeasureAngle");
    }

    [TestMethod]
    public async Task DelegateParameter_FloatNamedLikeALength_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public delegate void Resized(float width);");

        Assert.AreEqual(1, diagnostics.Length, string.Join(Environment.NewLine, diagnostics));
        Assert.AreEqual("PSR003", diagnostics[0].Id);
    }

    [TestMethod]
    public async Task RecordPrimaryConstructor_FloatNamedLikeALength_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed record Frame(double Width, int Count);");

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Width");
    }

    [TestMethod]
    public async Task ProtectedMember_InUnsealedClass_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public abstract class Box { protected double Width { get; set; } }");

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Width");
    }

    [TestMethod]
    public async Task Members_WithUnitTypes_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Box
            {
                public Length Width { get; set; }
                public Length? Height { get; set; }
                public Angle Rotation { get; set; }
                public void Resize(Length width, Length height) { }
                public Length GetWidth() => default;
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    [DataRow("double", "WidthRatio")]
    [DataRow("double", "ScaleWidth")]
    [DataRow("double", "HeightPercent")]
    [DataRow("float", "AngleFactor")]
    [DataRow("double", "AspectRatio")]
    [DataRow("double", "Opacity")]
    [DataRow("double", "Brightness")]
    [DataRow("double", "Leftover")]
    [DataRow("double", "Weight")]
    [DataRow("double", "Value")]
    [DataRow("double", "X")]
    [DataRow("int", "Width")]
    [DataRow("long", "Height")]
    [DataRow("decimal", "Left")]
    [DataRow("string", "Width")]
    public async Task Property_DimensionlessOrNotFloatingPoint_IsAccepted(string type, string name)
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync($"public sealed class Box {{ public {type} {name} {{ get; set; }} }}");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task NonPublicMembers_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal sealed class Hidden { public double Width { get; set; } public void Resize(double width) { } }
            public sealed class Box
            {
                private double Width { get; set; }
                internal double Height { get; set; }
                private float _left;
                protected double Top { get; set; }
                internal void Resize(double width) { }
                private double GetWidth() => 0;
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task OverrideAndInterfaceImplementation_AreNotReportedAgain()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal interface IBox { double Width { get; } void Resize(double width); }
            public abstract class Base { public abstract double Width { get; } public abstract void Resize(double width); }
            public sealed class Derived : Base, IBox
            {
                public override double Width => 0;
                public override void Resize(double width) { }
            }
            public sealed class Other : IBox
            {
                public double Width => 0;
                public void Resize(double width) { }
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Width", "width");
    }

    [TestMethod]
    public async Task PageSpaceGeometryTypesOfPrimitives_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace PowerSharp.Primitives.Geometry
            {
                public readonly record struct SizeF(float Width, float Height);
                public readonly record struct RectangleF(float X, float Y, float Width, float Height)
                {
                    public float Left => X;
                    public RectangleF Inflate(float left, float top) => this;
                }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task SameNamedTypesElsewhere_AreNotExempt()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            namespace PowerSharp.Shapes
            {
                public readonly record struct SizeF(float Width, float Height);
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR003", "Width", "Height");
    }

    [TestMethod]
    public void UnitOfName_SplitsPascalCaseAndCamelCase()
    {
        Assert.AreEqual("Length", BareUnitValueAnalyzer.UnitOfName("width"));
        Assert.AreEqual("Length", BareUnitValueAnalyzer.UnitOfName("TextBoxWidth"));
        Assert.AreEqual("Length", BareUnitValueAnalyzer.UnitOfName("_left"));
        Assert.AreEqual("Angle", BareUnitValueAnalyzer.UnitOfName("RotationAngle"));
        Assert.AreEqual("Angle", BareUnitValueAnalyzer.UnitOfName("HeightAngle"));
        Assert.IsNull(BareUnitValueAnalyzer.UnitOfName("Widthless"));
        Assert.IsNull(BareUnitValueAnalyzer.UnitOfName("LeftRatio"));
        Assert.IsNull(BareUnitValueAnalyzer.UnitOfName(string.Empty));
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryAndHelpLink()
    {
        AnalyzerAssert.DescriptorIsComplete(ApiRules.BareUnitValue, "PSR003");
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source)
    {
        return AnalyzerHost.RunAsync<BareUnitValueAnalyzer>(Units + source);
    }
}
