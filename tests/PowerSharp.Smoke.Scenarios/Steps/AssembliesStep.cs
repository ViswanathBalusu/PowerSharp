// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>
/// M0 step <c>assemblies</c>: every library assembly is part of the application (FR-PLT-060). The step loads each assembly by name, which
/// succeeds in a NativeAOT image only for assemblies that the host rooted (TrimmerRootAssembly in PowerSharp.Aot.Smoke). It does not
/// touch the internal <c>AssemblyMarker</c> types: reflection over them is not trim safe (IL2026) and a public marker or
/// InternalsVisibleTo would break T01.01.01 and FR-TST-010.
/// A host without the ASP.NET Core shared framework (the browser-wasm host, T02.05.06, which compiles these sources itself) defines
/// POWERSHARP_SMOKE_NO_ASPNETCORE and leaves out the three assemblies that need it (FR-PLT-006: PowerSharp.Mcp,
/// PowerSharp.Agents.AgUi, PowerSharp.Agents.A2A).
/// </summary>
internal static class AssembliesStep
{
    internal static readonly string[] LibraryAssemblies =
    [
        "PowerSharp.Primitives",
        "PowerSharp.Graphics",
        "PowerSharp.Packaging",
        "PowerSharp.Text",
        "PowerSharp.Imaging",
        "PowerSharp",
        "PowerSharp.Rendering",
        "PowerSharp.Rendering.Native",
        "PowerSharp.Export.Pdf",
        "PowerSharp.Export.Xps",
        "PowerSharp.Export.Svg",
        "PowerSharp.Export.Web",
        "PowerSharp.Import.Pdf",
        "PowerSharp.Import.Html",
        "PowerSharp.Import.Markdown",
        "PowerSharp.Provenance",
        "PowerSharp.Ai",
        "PowerSharp.Ai.Tokenizers",
        "PowerSharp.Conversion",
        "PowerSharp.Agents",
#if !POWERSHARP_SMOKE_NO_ASPNETCORE
        "PowerSharp.Mcp",
        "PowerSharp.Agents.AgUi",
        "PowerSharp.Agents.A2A",
#endif
    ];

    internal static SmokeStep Create()
    {
        return new SmokeStep("assemblies", Run);
    }

    private static void Run(ISmokeHost host)
    {
        foreach (string name in LibraryAssemblies)
        {
            var assembly = Assembly.Load(new AssemblyName(name));
            SmokeFailureException.ThrowUnless(string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal), $"Loaded assembly for {name} is named {assembly.GetName().Name}.");
        }
    }
}
