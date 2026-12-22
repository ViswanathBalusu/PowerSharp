// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Exporters get their pages from the scene and do not build or lay out anything themselves (T24.20.04, FR-SCN-493): the export assemblies refer to
/// no type of the text layout, and of the internal types of PowerSharp.Rendering only to the page source and the link areas of a page.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-493")]
public sealed class ScenePathTests
{
    private const string Rendering = "PowerSharp.Rendering";

    // The page source, and the link areas of a page, which the exporters turn into annotations and anchors.
    private static readonly HashSet<string> s_allowed = new(StringComparer.Ordinal)
    {
        "PowerSharp.Rendering.Scene.ExportPageSource",
        "PowerSharp.Rendering.Scene.SceneLinkArea",
        "PowerSharp.Rendering.Scene.LinkAction",
        "PowerSharp.Rendering.Scene.LinkMapping",
        "PowerSharp.Rendering.Scene.LinkTargetMapper",
        "PowerSharp.Rendering.Scene.SceneLinkTarget",
        "PowerSharp.Rendering.Scene.EmailLinkTarget",
        "PowerSharp.Rendering.Scene.NamedLinkTarget",
        "PowerSharp.Rendering.Scene.PageLinkTarget",
        "PowerSharp.Rendering.Scene.UriLinkTarget",
    };

    [TestMethod]
    public void Exporters_ReferToNoLayoutAndNoSceneEmitter()
    {
        IReadOnlyList<CompiledAssembly> assemblies = RepositoryReader.ReadCompiledAssemblies();
        HashSet<string> published = ReadPublicTypes(assemblies.Single(static assembly => assembly.Name == Rendering).Path);
        CompiledAssembly[] exporters = [.. assemblies.Where(static assembly => assembly.Name.StartsWith("PowerSharp.Export.", StringComparison.Ordinal))];
        List<string> violations = [];

        foreach (CompiledAssembly exporter in exporters)
        {
            foreach (TypeReferenceFact type in MetadataFacts.ReadFile(exporter.Path).TypeReferences)
            {
                if (type.FullName.StartsWith("PowerSharp.Text.Layout.", StringComparison.Ordinal)
                    || (type.Assembly == Rendering && !published.Contains(type.FullName) && !s_allowed.Contains(type.FullName)))
                {
                    violations.Add($"{exporter.Name} refers to {type.FullName}. Get pages from ExportPageSource instead.");
                }
            }
        }

        Assert.IsGreaterThan(2, exporters.Length, "Too few export assemblies were found; the check would pass without checking anything.");
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    private static HashSet<string> ReadPublicTypes(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using var image = new PEReader(stream);
        MetadataReader reader = image.GetMetadataReader();
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            if (PublicName(reader, handle) is { } name)
            {
                _ = names.Add(name);
            }
        }

        return names;
    }

    // Null when the type or a type around it is not public.
    private static string? PublicName(MetadataReader reader, TypeDefinitionHandle handle)
    {
        TypeDefinition type = reader.GetTypeDefinition(handle);
        string name = reader.GetString(type.Name);
        return (type.Attributes & TypeAttributes.VisibilityMask) switch
        {
            TypeAttributes.Public => reader.GetString(type.Namespace) + "." + name,
            TypeAttributes.NestedPublic => PublicName(reader, type.GetDeclaringType()) is { } outer ? outer + "+" + name : null,
            _ => null,
        };
    }
}
