// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using PowerSharp.Testing;

namespace PowerSharp.Analyzers.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-003")]
public sealed class AsyncWithoutCancellationTokenAnalyzerTests
{
    private const string Usings = "using System.Threading;\nusing System.Threading.Tasks;\n";

    [TestMethod]
    public async Task PublicAsyncMethod_WithoutToken_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public sealed class Deck { public async Task SaveAsync() { await Task.Yield(); } }");

        AnalyzerAssert.Reports(diagnostics, "PSR005", "SaveAsync");
    }

    [TestMethod]
    public async Task PublicAsyncMethods_OfAllAwaitableShapes_AreReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Deck
            {
                public async Task<int> CountAsync(string name) { await Task.Yield(); return name.Length; }
                public async ValueTask ValueAsync() { await Task.Yield(); }
                public async ValueTask<int> ValueCountAsync() { await Task.Yield(); return 0; }
                public static async void FireAndForget() { await Task.Yield(); }
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR005", "CountAsync", "ValueAsync", "ValueCountAsync", "FireAndForget");
    }

    [TestMethod]
    public async Task PublicMethod_ReturningATaskWithoutAsyncKeyword_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Deck
            {
                public Task LoadAsync(System.IO.Stream stream) => Task.CompletedTask;
                public Task<int> ReadAsync() => Task.FromResult(0);
                public ValueTask<int> ReadValueAsync() => default;
            }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR005", "LoadAsync", "ReadAsync", "ReadValueAsync");
    }

    [TestMethod]
    public async Task InterfaceMethod_WithoutToken_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public interface IExporter { Task ExportAsync(System.IO.Stream stream); }");

        AnalyzerAssert.Reports(diagnostics, "PSR005", "ExportAsync");
    }

    [TestMethod]
    public async Task ProtectedAsyncMethod_InUnsealedClass_IsReported()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("public abstract class Step { protected abstract Task RunAsync(); }");

        AnalyzerAssert.Reports(diagnostics, "PSR005", "RunAsync");
    }

    [TestMethod]
    public async Task PublicAsyncMethod_WithToken_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Deck
            {
                public async Task SaveAsync(CancellationToken cancellationToken = default) { await Task.Yield(); }
                public async Task<int> CountAsync(string name, CancellationToken cancellationToken) { await Task.Yield(); return name.Length; }
                public ValueTask<int> ReadAsync(System.IO.Stream stream, int count, CancellationToken cancellationToken = default) => default;
                public Task<int> TokenFirstAsync(CancellationToken cancellationToken, string name) => Task.FromResult(name.Length);
            }
            public interface IExporter { Task ExportAsync(System.IO.Stream stream, CancellationToken cancellationToken = default); }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task MethodsThatAreNotAsync_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Deck
            {
                public void Save() { }
                public int Count() => 0;
                public string Name() => "";
                public System.Collections.Generic.List<Task> Tasks() => new();
                public Deck(int size) { }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task NonPublicMethods_AreAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal sealed class Hidden { public async Task SaveAsync() { await Task.Yield(); } }
            public sealed class Deck
            {
                internal async Task InternalAsync() { await Task.Yield(); }
                private async Task PrivateAsync() { await Task.Yield(); }
                protected Task ProtectedAsync() => Task.CompletedTask;
                public void Run(CancellationToken cancellationToken) { _ = PrivateAsync(); }
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public async Task OverrideAndInterfaceImplementation_AreNotReportedAgain()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            internal interface IStep { Task RunAsync(); }
            public abstract class Base { public abstract Task RunAsync(); }
            public sealed class Derived : Base { public override Task RunAsync() => Task.CompletedTask; }
            public sealed class Other : IStep { public Task RunAsync() => Task.CompletedTask; }
            public sealed class Explicit : IStep { Task IStep.RunAsync() => Task.CompletedTask; }
            """);

        AnalyzerAssert.Reports(diagnostics, "PSR005", "RunAsync");
    }

    [TestMethod]
    public async Task DisposeAsync_OfIAsyncDisposable_IsAccepted()
    {
        ImmutableArray<Diagnostic> diagnostics = await RunAsync("""
            public sealed class Session : System.IAsyncDisposable
            {
                public ValueTask DisposeAsync() => default;
            }
            public sealed class Standalone
            {
                public ValueTask DisposeAsync() => default;
            }
            """);

        AnalyzerAssert.NoDiagnostics(diagnostics);
    }

    [TestMethod]
    public void Descriptor_HasIdSeverityCategoryAndHelpLink()
    {
        AnalyzerAssert.DescriptorIsComplete(ApiRules.AsyncWithoutCancellationToken, "PSR005");
    }

    private static Task<ImmutableArray<Diagnostic>> RunAsync(string source)
    {
        return AnalyzerHost.RunAsync<AsyncWithoutCancellationTokenAnalyzer>(Usings + source);
    }
}
