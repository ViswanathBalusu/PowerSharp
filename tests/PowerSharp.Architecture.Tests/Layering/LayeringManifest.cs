// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Architecture.Tests.Layering;

/// <summary>A layer of eng/layering.json. The rank is <see langword="null"/> for the layers <c>build</c> and <c>meta</c>.</summary>
internal sealed record LayerDefinition(string Name, int? Rank);

/// <summary>An assembly of eng/layering.json with the references spec 01 section 3 allows.</summary>
internal sealed record AssemblyDefinition(
    string Name,
    string Layer,
    string Kind,
    string Path,
    IReadOnlyList<string> References,
    IReadOnlyList<string> FrameworkReferences);

/// <summary>A closure rule of eng/layering.json: no assembly in <see cref="From"/> may reach one in <see cref="To"/>.</summary>
internal sealed record ForbiddenRule(
    string Name,
    IReadOnlyList<string> From,
    IReadOnlyList<string> To,
    string Reason,
    IReadOnlyList<string> Requirements);

/// <summary>The layering rules of spec 01 section 3 in the form of eng/layering.json.</summary>
internal sealed class LayeringManifest
{
    /// <summary>The layer that holds the Roslyn components.</summary>
    public const string BuildLayer = "build";

    /// <summary>The layer of the meta-package.</summary>
    public const string MetaLayer = "meta";

    private LayeringManifest(
        IReadOnlyDictionary<string, LayerDefinition> layers,
        IReadOnlyDictionary<string, AssemblyDefinition> assemblies,
        IReadOnlyList<ForbiddenRule> forbidden)
    {
        Layers = layers;
        Assemblies = assemblies;
        Forbidden = forbidden;
    }

    /// <summary>The layers by name.</summary>
    public IReadOnlyDictionary<string, LayerDefinition> Layers { get; }

    /// <summary>The assemblies by name, in name order.</summary>
    public IReadOnlyDictionary<string, AssemblyDefinition> Assemblies { get; }

    /// <summary>The closure rules.</summary>
    public IReadOnlyList<ForbiddenRule> Forbidden { get; }

    /// <summary>Parses the text of a layering manifest.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The manifest.</returns>
    /// <exception cref="InvalidDataException">A required member is missing.</exception>
    public static LayeringManifest Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        JsonElement root = document.RootElement;

        SortedDictionary<string, LayerDefinition> layers = new(StringComparer.Ordinal);
        foreach (JsonProperty layer in Member(root, "layers", "the manifest").EnumerateObject())
        {
            JsonElement rank = Member(layer.Value, "rank", "layer " + layer.Name);
            layers.Add(layer.Name, new LayerDefinition(layer.Name, rank.ValueKind == JsonValueKind.Null ? null : rank.GetInt32()));
        }

        SortedDictionary<string, AssemblyDefinition> assemblies = new(StringComparer.Ordinal);
        foreach (JsonProperty assembly in Member(root, "assemblies", "the manifest").EnumerateObject())
        {
            string where = "assembly " + assembly.Name;
            JsonElement value = assembly.Value;
            assemblies.Add(
                assembly.Name,
                new AssemblyDefinition(
                    assembly.Name,
                    Text(value, "layer", where),
                    Text(value, "kind", where),
                    Text(value, "path", where),
                    Strings(value, "references", where),
                    Strings(value, "frameworkReferences", where)));
        }

        List<ForbiddenRule> forbidden = [];
        if (root.TryGetProperty("forbidden", out JsonElement rules))
        {
            foreach (JsonElement rule in rules.EnumerateArray())
            {
                string name = Text(rule, "rule", "a forbidden entry");
                string where = "forbidden rule " + name;
                forbidden.Add(new ForbiddenRule(
                    name,
                    Strings(rule, "from", where),
                    Strings(rule, "to", where),
                    Text(rule, "reason", where),
                    rule.TryGetProperty("requirements", out _) ? Strings(rule, "requirements", where) : []));
            }
        }

        return new LayeringManifest(layers, assemblies, forbidden);
    }

    /// <summary>The name of the layer of an assembly, or <see langword="null"/> for an unknown assembly.</summary>
    /// <param name="assembly">The assembly name.</param>
    /// <returns>The layer name.</returns>
    public string? LayerOf(string assembly)
    {
        return Assemblies.TryGetValue(assembly, out AssemblyDefinition? definition) ? definition.Layer : null;
    }

    /// <summary>The rank of the layer of an assembly, or <see langword="null"/> for build, meta and unknown assemblies.</summary>
    /// <param name="assembly">The assembly name.</param>
    /// <returns>The rank.</returns>
    public int? RankOf(string assembly)
    {
        string? layer = LayerOf(assembly);
        return layer is not null && Layers.TryGetValue(layer, out LayerDefinition? definition) ? definition.Rank : null;
    }

    private static JsonElement Member(JsonElement element, string name, string where)
    {
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value))
        {
            return value;
        }

        throw new InvalidDataException($"eng/layering.json: member '{name}' is missing in {where}.");
    }

    private static string Text(JsonElement element, string name, string where)
    {
        return Member(element, name, where).GetString() ?? throw new InvalidDataException($"eng/layering.json: member '{name}' of {where} is null.");
    }

    private static List<string> Strings(JsonElement element, string name, string where)
    {
        List<string> values = [];
        foreach (JsonElement item in Member(element, name, where).EnumerateArray())
        {
            values.Add(item.GetString() ?? throw new InvalidDataException($"eng/layering.json: member '{name}' of {where} holds a null."));
        }

        return values;
    }
}
