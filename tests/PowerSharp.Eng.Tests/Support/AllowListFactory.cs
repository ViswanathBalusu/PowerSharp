// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Eng.Dependencies;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Creates small allow-lists for tests, and loads the real one.</summary>
internal static class AllowListFactory
{
    /// <summary>The real <c>eng/dependency-allowlist.json</c> (decisions are not checked).</summary>
    public static AllowList Real()
    {
        return AllowList.Load(RepoPaths.Combine("eng", "dependency-allowlist.json"));
    }

    /// <summary>
    /// An allow-list of the given entries. <paramref name="entries"/> are <c>(id, scope, allowedIn, license)</c> packages; use
    /// <paramref name="frameworks"/> for shared frameworks and <paramref name="exceptions"/> for ids that get a licenseException.
    /// </summary>
    public static AllowList Create(
        IEnumerable<(string Id, string Scope, string[] AllowedIn, string License)> entries,
        IEnumerable<(string Id, string[] AllowedIn)>? frameworks = null,
        IEnumerable<string>? exceptions = null)
    {
        HashSet<string> withException = new(exceptions ?? [], StringComparer.OrdinalIgnoreCase);
        JsonArray list = [];
        foreach ((string id, string scope, string[] allowedIn, string license) in entries)
        {
            list.Add(Entry(id, "package", scope, allowedIn, license, withException.Contains(id)));
        }

        foreach ((string id, string[] allowedIn) in frameworks ?? [])
        {
            list.Add(Entry(id, "framework", "runtime", allowedIn, "MIT", false));
        }

        JsonObject root = new() { ["version"] = 1, ["entries"] = list };
        return AllowList.Parse(root.ToJsonString(), "fixture-allowlist.json");
    }

    private static JsonObject Entry(string id, string kind, string scope, string[] allowedIn, string license, bool withException)
    {
        JsonObject entry = new()
        {
            ["id"] = id,
            ["kind"] = kind,
            ["scope"] = scope,
            ["allowedIn"] = new JsonArray([.. allowedIn.Select(static name => (JsonNode?)JsonValue.Create(name))]),
            ["license"] = license,
            ["approval"] = "02-platform-build-packaging.md#21-runtime-shipped-dependencies",
        };
        if (withException)
        {
            entry["licenseException"] = new JsonObject { ["reviewer"] = "fixture-reviewer", ["date"] = "2026-12-11", ["reason"] = "fixture" };
        }

        return entry;
    }
}
