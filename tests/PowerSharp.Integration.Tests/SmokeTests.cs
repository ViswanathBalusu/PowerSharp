// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Runtime.CompilerServices;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests;

[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("IR-ARC-001")]
[Requirement("FR-TST-010")]
public sealed class SmokeTests
{
    [TestMethod]
    public void Load_PowerSharpAssemblies_AreReachableWithoutGrantingInternalsToThisProject()
    {
        var facade = Assembly.Load("PowerSharp");
        var primitives = Assembly.Load("PowerSharp.Primitives");

        Assert.AreEqual("PowerSharp", facade.GetName().Name);
        Assert.AreEqual("PowerSharp.Primitives", primitives.GetName().Name);
        Assert.IsFalse(HasGrantTo(facade, "PowerSharp.Integration.Tests"), "PowerSharp must not grant InternalsVisibleTo to the integration tests.");
        Assert.IsFalse(HasGrantTo(primitives, "PowerSharp.Integration.Tests"), "PowerSharp.Primitives must not grant InternalsVisibleTo to the integration tests.");
        Assert.IsFalse(facade.GetExportedTypes().Any(static t => t.Name == "AssemblyMarker"), "AssemblyMarker must stay internal.");
    }

    private static bool HasGrantTo(Assembly assembly, string friend)
    {
        return assembly.GetCustomAttributes<InternalsVisibleToAttribute>().Any(a => a.AssemblyName == friend);
    }
}
