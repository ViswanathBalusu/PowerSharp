// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace PowerSharp.Conformance.Charts.Data;

/// <summary>The observations of <c>corpus/charts/refresh</c>: the cells of small workbooks and the caches that Office wrote for them.</summary>
internal static class RefreshManifest
{
    public static readonly string[] SeriesDimensions = ["name", "categories", "values", "x", "y"];

    public static JsonElement Root { get; } = JsonElement.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "refresh-manifest.json")));

    public static IEnumerable<string> Names => Root.GetProperty("fixtures").EnumerateArray().Select(static fixture => fixture.GetProperty("name").GetString()!);

    public static JsonElement Fixture(string name)
    {
        return Root.GetProperty("fixtures").EnumerateArray().Single(fixture => fixture.GetProperty("name").GetString() == name);
    }
}
