// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Eng.Sbom;

namespace PowerSharp.Bench.Tests;

[TestClass]
public sealed class ResultWriterTests
{
    private const string SchemaFile = "benchmark-result.schema.json";

    private static IReadOnlyList<string> Validate(string json)
    {
        using var schema = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, SchemaFile)));
        using var instance = JsonDocument.Parse(json);
        Draft7SchemaValidator validator = new();
        validator.Add(SchemaFile, schema.RootElement);
        return validator.Validate(SchemaFile, instance.RootElement);
    }

    [TestMethod]
    public void ToJson_ValidatesAgainstTheSchemaAndRoundTrips()
    {
        BenchmarkRun run = Fake.Run(Fake.Result("load.pptx.S", [1.5, 2.5]));

        string json = ResultWriter.ToJson(run);

        Assert.IsEmpty(Validate(json));
        Assert.AreEqual(json, ResultWriter.ToJson(ResultWriter.FromJson(json)));
    }

    [TestMethod]
    public void Schema_RejectsAMissingField()
    {
        string json = ResultWriter.ToJson(Fake.Run(Fake.Result("a", [1.0]))).Replace("\"medianMs\"", "\"other\"", StringComparison.Ordinal);

        Assert.IsNotEmpty(Validate(json));
        Assert.ThrowsExactly<JsonException>(() => ResultWriter.FromJson(json));
    }

    [TestMethod]
    public void ToMarkdown_HasARowPerBenchmark()
    {
        string text = ResultWriter.ToMarkdown(Fake.Run(Fake.Result("load.pptx.S", [1.5])));

        Assert.Contains("| load.pptx.S | 1.5 |", text);
        Assert.Contains("Machine R2", text);
    }
}
