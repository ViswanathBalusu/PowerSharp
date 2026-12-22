// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// The core operation modules and <c>Presentation.Apply</c> (T38.16.01, FR-AIX-030, FR-AIX-130): the one list of modules builds
/// <see cref="OperationRegistry.Core"/>, every operation type of the core assembly is in a module, and <c>Apply</c> runs the engine over
/// that registry with the caller's options.
/// </summary>
/// <remarks>
/// The core list is empty until the operation tasks of the areas add their modules, so the tests state what must hold for any content of
/// the list and use fake modules and a fake operation type of this assembly where a concrete operation is needed. The reflection in
/// <see cref="FindOperationsInNoModule"/> is allowed here because this is a test; library code registers modules explicitly (NFR-AIX-003).
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-030")]
[Requirement("FR-AIX-130")]
public sealed class CoreOperationModulesTests
{
    // ------------------------------------------------------------------ the list and the core registry

    [TestMethod]
    public void Core_IsBuiltFromTheOneList()
    {
        IOperationModule[] listed = CoreOperationModules.All;

        OperationRegistry core = OperationRegistry.Core;

        CollectionAssert.AreEqual(listed, core.Modules.ToArray());
        Assert.AreEqual(listed.Sum(static module => module.Operations.Count), core.Count);
        Assert.AreSame(core, OperationRegistry.Core);
        foreach (IOperationModule module in listed)
        {
            foreach (OperationDescriptor descriptor in module.Operations)
            {
                Assert.IsTrue(core.TryGetDescriptor(descriptor.Name, out OperationDescriptor? found));
                Assert.AreSame(descriptor, found);
            }
        }
    }

    [TestMethod]
    public void CoreModules_HaveDistinctNamesAndNoNullEntries()
    {
        // The registry build proves it too, but the message here names the module list as the place to fix.
        string[] names = [.. CoreOperationModules.All.Select(static module => module.Name)];

        Assert.IsFalse(CoreOperationModules.All.Any(static module => module is null));
        Assert.AreEqual(names.Length, names.Distinct(StringComparer.Ordinal).Count(), "Two core modules have the same name: " + string.Join(", ", names));
    }

    [TestMethod]
    public void AddCore_AddsTheCoreModulesBeforeTheHostsOwn()
    {
        var own = new CoreTestOperationModule("Host");

        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(own).Build();

        IOperationModule[] expected = [.. CoreOperationModules.All, own];
        CollectionAssert.AreEqual(expected, registry.Modules.ToArray());
        Assert.AreEqual(OperationRegistry.Core.Count + 1, registry.Count);
        Assert.IsTrue(registry.TryGetDescriptor(CoreFakeOperation.OperationName, out _));
        foreach (OperationDescriptor descriptor in OperationRegistry.Core.Operations)
        {
            Assert.IsTrue(registry.TryGetDescriptor(descriptor.Name, out _), descriptor.Name);
        }
    }

    [TestMethod]
    public void Build_WithoutCore_StillNeedsAnOperation()
    {
        // The core may be empty, but a registry that a host assembles from nothing is a defect of the host.
        InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new OperationRegistryBuilder().Build());

        StringAssert.Contains(exception.Message, "No module contributes an operation");
    }

    [TestMethod]
    public void AddCore_WhateverTheListHolds_BuildsARegistry()
    {
        // An empty core list is valid (the first area task has not registered its module); otherwise the registry has its operations.
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Build();

        Assert.AreEqual(OperationRegistry.Core.Count, registry.Count);
        Assert.IsNotNull(registry.OperationTypeInfo);
        Assert.IsNotNull(registry.OperationListTypeInfo);
    }

    [TestMethod]
    public void UnknownOperation_WithNoRegisteredName_SaysSoInsteadOfListingNothing()
    {
        var error = new UnknownOperationError("setText", []);

        Assert.AreEqual("The operation 'setText' is unknown. No operation is registered.", error.Message);
        Assert.AreEqual(0, error.Expected.Count);
        Assert.AreEqual("PSA3807", error.Code);
    }

    [TestMethod]
    public void UnknownOperation_OfTheCoreRegistry_IsPSA3807()
    {
        UnknownOperationError error = OperationRegistry.Core.GetUnknownOperationError("noSuchOperationAnywhere");

        Assert.AreEqual("PSA3807", error.Code);
        Assert.AreEqual(Math.Min(3, OperationRegistry.Core.Count), error.Expected.Count);
        StringAssert.StartsWith(error.Message, "The operation 'noSuchOperationAnywhere' is unknown.");
    }

    // ------------------------------------------------------------------ operations in no module

    [TestMethod]
    public void EveryOperationTypeOfTheCoreAssembly_IsInACoreModule()
    {
        // The operations of the deck builder are internal and in a registry of their own.
        Type[] missing = FindOperationsInNoModule(typeof(DeckOperation).Assembly, [.. CoreOperationModules.All, new BuilderOperationModule()]);

        Assert.AreEqual(
            0,
            missing.Length,
            "These DeckOperation types are in no module of CoreOperationModules.All: " + string.Join(", ", missing.Select(static type => type.FullName))
                + ". Add the module that registers them to the list (src/PowerSharp/Agent/Operations/CoreOperationModules.cs).");
    }

    [TestMethod]
    public void FindOperationsInNoModule_SeesAnOperationThatNoModuleRegisters()
    {
        // Proves that the check above fails: the test assembly has an operation type and a module that registers it, and a second type that no
        // module registers. Abstract types and types of other assemblies are not operations to register.
        Assembly assembly = typeof(CoreOperationModulesTests).Assembly;
        Type[] withoutModule = FindOperationsInNoModule(assembly, [new CoreTestOperationModule("Host")]);
        Type[] withModule = FindOperationsInNoModule(assembly, [new CoreTestOperationModule("Host"), new CoreTestOperationModule("Other", NoModuleOperationDescriptor.Create())]);

        CollectionAssert.Contains(withoutModule, typeof(NoModuleOperation));
        CollectionAssert.DoesNotContain(withoutModule, typeof(CoreAbstractOperation));
        CollectionAssert.DoesNotContain(withModule, typeof(NoModuleOperation));
        CollectionAssert.DoesNotContain(withModule, typeof(CoreFakeOperation));
    }

    // ------------------------------------------------------------------ Presentation.Apply

    [TestMethod]
    public void Apply_EmptyBatch_IsAppliedAndLeavesTheVersion()
    {
        using Presentation presentation = NewPresentation();
        long before = presentation.Version;

        ApplyResult result = presentation.Apply([]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.IsFalse(result.IsDryRun);
        Assert.AreEqual(before, result.VersionBefore);
        Assert.AreEqual(before, result.VersionAfter);
        Assert.AreEqual(0, result.Operations.Count);
        Assert.AreEqual(0, result.Errors.Count);
    }

    [TestMethod]
    public void Apply_PassesTheOptionsToTheEngine()
    {
        using Presentation presentation = NewPresentation();
        long version = presentation.Version;

        ApplyResult dry = presentation.Apply([], new ApplyOptions(DryRun: true));
        ApplyResult stale = presentation.Apply([], new ApplyOptions(IfMatchVersion: version + 100));
        ApplyResult current = presentation.Apply([], new ApplyOptions(IfMatchVersion: version));

        Assert.IsTrue(dry.IsDryRun);
        Assert.AreEqual(ApplyStatus.Applied, dry.Status);
        Assert.AreEqual(ApplyStatus.Rejected, stale.Status);
        Assert.AreEqual("PSA3801", stale.Errors[0].Code);
        Assert.AreEqual("/ifMatchVersion", stale.Errors[0].JsonPointer);
        Assert.AreEqual(ApplyStatus.Applied, current.Status);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Apply_GivesTheResultOfAnEngineOverTheCoreRegistry()
    {
        using Presentation presentation = NewPresentation();
        var engine = new OperationEngine(OperationRegistry.Core);
        var options = new ApplyOptions(Atomic: false, DryRun: true);

        ApplyResult viaExtension = presentation.Apply([], options);
        ApplyResult viaEngine = engine.Apply(presentation, [], options);

        Assert.AreEqual(viaEngine.Status, viaExtension.Status);
        Assert.AreEqual(viaEngine.VersionBefore, viaExtension.VersionBefore);
        Assert.AreEqual(viaEngine.VersionAfter, viaExtension.VersionAfter);
        Assert.AreEqual(viaEngine.IsDryRun, viaExtension.IsDryRun);
    }

    [TestMethod]
    public void ApplyJson_UnknownOperationOfTheCoreEngine_IsRejectedWithPSA3807()
    {
        using Presentation presentation = NewPresentation();
        var engine = new OperationEngine(OperationRegistry.Core);

        ApplyResult result = engine.ApplyJson(presentation, "{ \"ops\": [ { \"op\": \"noSuchOperationAnywhere\" } ] }");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual("PSA3807", result.Errors[0].Code);
        Assert.AreEqual("/ops/0/op", result.Errors[0].JsonPointer);
    }

    [TestMethod]
    public void Apply_ChecksItsArguments()
    {
        using Presentation presentation = NewPresentation();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PresentationOperations.Apply(null!, []));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => presentation.Apply(null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Apply([null!]));
    }

    [TestMethod]
    public void Apply_AnOperationOfNoCoreModule_IsAnArgumentException()
    {
        using Presentation presentation = NewPresentation();

        ArgumentException exception = Assert.Throws<ArgumentException>(() => presentation.Apply([new CoreFakeOperation()]));

        StringAssert.Contains(exception.Message, "('" + CoreFakeOperation.OperationName + "') is not registered");
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>Returns the concrete <see cref="DeckOperation"/> types of an assembly that no module of the list registers, in ordinal order of their names.</summary>
    private static Type[] FindOperationsInNoModule(Assembly assembly, IEnumerable<IOperationModule> modules)
    {
        HashSet<Type> registered = [.. modules.SelectMany(static module => module.Operations).Select(static descriptor => descriptor.OperationType)];
        return
        [
            .. assembly
                .GetTypes()
                .Where(static type => type is { IsAbstract: false, IsClass: true } && typeof(DeckOperation).IsAssignableFrom(type))
                .Where(type => !registered.Contains(type))
                .OrderBy(static type => type.FullName, StringComparer.Ordinal),
        ];
    }
}

/// <summary>An operation that a test module registers.</summary>
internal sealed record CoreFakeOperation() : DeckOperation(OperationName)
{
    /// <summary>The operation name.</summary>
    internal const string OperationName = "coreModuleFake";
}

/// <summary>An operation that no module registers: the case the architecture check must report.</summary>
internal sealed record NoModuleOperation() : DeckOperation("coreModuleUnregistered");

/// <summary>An abstract operation type, which is never registered.</summary>
internal abstract record CoreAbstractOperation() : DeckOperation("coreModuleAbstract");

/// <summary>A module of the test assembly with the given descriptors, or with <see cref="CoreFakeOperation"/> when it has none.</summary>
internal sealed class CoreTestOperationModule : IOperationModule
{
    public CoreTestOperationModule(string name, params OperationDescriptor[] operations)
    {
        Name = name;
        Operations = operations.Length > 0 ? operations : [CoreCoreFakeOperationDescriptor.Create()];
    }

    public string Name { get; }

    public IReadOnlyList<OperationDescriptor> Operations { get; }
}

internal static class CoreCoreFakeOperationDescriptor
{
    internal static OperationDescriptor Create()
    {
        return new OperationDescriptor<CoreFakeOperation>(
            CoreFakeOperation.OperationName,
            "Test",
            OperationFlags.None,
            CoreModuleTestJsonContext.Default.CoreFakeOperation,
            LetterModule.Schema,
            static (_, _) => { },
            static (_, _) => { });
    }
}

internal static class NoModuleOperationDescriptor
{
    internal static OperationDescriptor Create()
    {
        return new OperationDescriptor<NoModuleOperation>(
            "coreModuleUnregistered",
            "Test",
            OperationFlags.None,
            CoreModuleTestJsonContext.Default.NoModuleOperation,
            LetterModule.Schema,
            static (_, _) => { },
            static (_, _) => { });
    }
}

[System.Text.Json.Serialization.JsonSourceGenerationOptions(PropertyNamingPolicy = System.Text.Json.Serialization.JsonKnownNamingPolicy.CamelCase)]
[System.Text.Json.Serialization.JsonSerializable(typeof(CoreFakeOperation))]
[System.Text.Json.Serialization.JsonSerializable(typeof(NoModuleOperation))]
internal sealed partial class CoreModuleTestJsonContext : System.Text.Json.Serialization.JsonSerializerContext;
