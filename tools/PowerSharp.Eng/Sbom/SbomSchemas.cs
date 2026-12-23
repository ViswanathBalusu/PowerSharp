// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Sbom;

/// <summary>The SBOM schemas of <c>eng/schemas/sbom/</c>, embedded into the assembly (see <c>eng/schemas/README.md</c>).</summary>
internal static class SbomSchemas
{
    public const string Spdx22 = "spdx-2.2.schema.json";

    public const string CycloneDx16 = "bom-1.6.schema.json";

    private static readonly string[] s_files = [Spdx22, CycloneDx16, "spdx.schema.json", "jsf-0.82.schema.json"];

    /// <summary>Validates <paramref name="instance"/> against the named schema; one message per violation.</summary>
    public static IReadOnlyList<string> Validate(string schema, JsonElement instance)
    {
        Draft7SchemaValidator validator = new();
        foreach (string file in s_files)
        {
            using Stream stream = typeof(SbomSchemas).Assembly.GetManifestResourceStream("sbom/" + file)
                ?? throw new InvalidOperationException($"the embedded schema {file} is missing");
            using var document = JsonDocument.Parse(stream);
            validator.Add(file, document.RootElement.Clone());
        }

        return validator.Validate(schema, instance);
    }
}
