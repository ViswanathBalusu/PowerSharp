// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
public sealed class NonSealedPublicClassAnalyzerTests
{
    private const string Preamble = AnalyzerHost.ModelHierarchyDeclaration + "\n";

    [TestMethod]
    public async Task PublicClass_NotSealed_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public class Shape { }");

        AnalyzerAssert.Reports(diagnostics, "PSR001", "Shape");
    }

    [TestMethod]
    public async Task PublicAbstractClass_WithoutOptIn_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public abstract class Shape { }");

        AnalyzerAssert.Reports(diagnostics, "PSR001", "Shape");
    }

    [TestMethod]
    public async Task PublicRecordClass_NotSealed_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public record Options(int Dpi);");

        AnalyzerAssert.Reports(diagnostics, "PSR001", "Options");
    }

    [TestMethod]
    public async Task NestedPublicClass_InPublicClass_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Outer { public class Inner { } }");

        AnalyzerAssert.Reports(diagnostics, "PSR001", "Inner");
    }

    [TestMethod]
    public async Task ProtectedNestedClass_InUnsealedPublicClass_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            [PowerSharp.ModelHierarchy]
            public abstract class Outer { protected class Inner { } }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR001", "Inner");
    }

    [TestMethod]
    public async Task DerivedClassOfAHierarchy_WithoutItsOwnOptIn_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            [PowerSharp.ModelHierarchy]
            public abstract class Shape { }
            public class AutoShape : Shape { }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR001", "AutoShape");
    }

    [TestMethod]
    public async Task SealedClass_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Shape { }");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task SealedRecord_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed record Options(int Dpi);");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task ClassWithModelHierarchyOptIn_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            [PowerSharp.ModelHierarchy]
            public abstract class Shape { }
            [PowerSharp.ModelHierarchy]
            public class PictureFrame : Shape { }
            public sealed class AutoShape : Shape { }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task StaticClass_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public static class Helpers { }");

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task NonPublicClasses_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal class Hidden { }
            public sealed class Outer
            {
                private class Private { }
                internal class Internal { }
                protected internal class Protected { }
            }
            internal class Wrapper { public class InsideInternal { } }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task ExceptionAndAttributeClasses_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public class PowerSharpException : System.Exception { }
            public class DerivedException : PowerSharpException { }
            public class MarkerAttribute : System.Attribute { }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task StructsRecordStructsInterfacesEnumsAndDelegates_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public readonly record struct Ratio(double Value);
            public struct Point { }
            public interface IThing { }
            public enum Kind { A }
            public delegate void Handler();
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryAndHelpLink()
    {
        AnalyzerAssert.DescriptorIsComplete(ApiRules.NonSealedPublicClass, "PSR001");
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source)
    {
        return AnalyzerHost.RunAsync<NonSealedPublicClassAnalyzer>(Preamble + source);
    }
}
