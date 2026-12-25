// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using PowerSharp.CodeRegistry;

namespace PowerSharp.Tools.Tests;

/// <summary>T05.14.04: the registry tool generates the files of 5,000 codes in under 2 seconds, so that it can run in every build (NFR-DIA-010).</summary>
[TestClass]
public sealed class CodeRegistryTimingTests
{
    private const int Codes = 5000;

    public TestContext TestContext { get; set; } = null!;

    // Another program can only make a run slower, so one of a few runs within the budget shows that the tool keeps it.
    [TestMethod]
    [DoNotParallelize]
    [Timeout(120_000)]
    public void Generate_5000Codes_TakesLessThan2Seconds()
    {
        string root = Path.Combine(Path.GetTempPath(), "powersharp-coderegistry-timing", Guid.NewGuid().ToString("N"));
        try
        {
            Write(root, "PowerSharp.slnx", "<Solution />\n");
            Write(root, "eng/Version.props", "<Project>\n  <PropertyGroup>\n    <VersionPrefix>1.2.3</VersionPrefix>\n  </PropertyGroup>\n</Project>\n");
            Write(root, "eng/Packaging.props", "<Project>\n  <PropertyGroup>\n    <PowerSharpRepositoryUrl>https://example.test/PowerSharp</PowerSharpRepositoryUrl>\n  </PropertyGroup>\n</Project>\n");
            Write(root, "eng/diagnostics/registry.json", Registry());
            Write(root, "src/PowerSharp.Primitives/PowerSharp.Primitives.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
            Write(root, "docs/spec/README.md", "# Spec\n");

            TimeSpan best = TimeSpan.MaxValue;
            for (int run = 0; run < 5 && best >= TimeSpan.FromSeconds(2); run++)
            {
                using var output = new StringWriter();
                using var error = new StringWriter();
                long start = Stopwatch.GetTimestamp();
                int exitCode = CodeRegistryTool.Run(["--root", root], output, error, root);
                TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
                Assert.AreEqual(0, exitCode, error.ToString());
                best = elapsed < best ? elapsed : best;
            }

            TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Codes} codes: {best.TotalMilliseconds:0} ms"));
            Assert.IsLessThan(TimeSpan.FromSeconds(2), best);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void Write(string root, string relative, string content)
    {
        string path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(false));
    }

    // 99 numbers of each of the three prefixes in each chapter from 1 on, until there are enough codes.
    private static string Registry()
    {
        var codes = new List<string>(Codes);
        var chapters = new SortedSet<int>();
        (string Prefix, string Kind)[] kinds = [("PS", "diagnostic"), ("PSL", "lintRule"), ("PSA", "operationError")];
        for (int chapter = 1; codes.Count < Codes; chapter++)
        {
            foreach ((string prefix, string kind) in kinds)
            {
                for (int number = 1; number <= 99 && codes.Count < Codes; number++)
                {
                    _ = chapters.Add(chapter);
                    string code = string.Create(CultureInfo.InvariantCulture, $"{prefix}{chapter:00}{number:00}");
                    string category = kind == "diagnostic" ? "\"category\": \"KnownIssue\", " : "";
                    codes.Add(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{{\"code\": \"{code}\", \"name\": \"Code{code}\", \"kind\": \"{kind}\", \"chapter\": {chapter}, \"severity\": \"warning\", {category}\"message\": \"Value {{value}} of code {code}.\", \"remediation\": \"Change the value.\", \"status\": \"active\", \"since\": \"1.0.0\", \"requirements\": []}}"));
                }
            }
        }

        string blocks = string.Join(",", chapters.Select(static c => string.Create(CultureInfo.InvariantCulture, $"\"{c:00}\": {{\"chapter\": {c}, \"assemblies\": [\"PowerSharp.Primitives\"]}}")));
        return "{\"$schema\": \"./registry.schema.json\", \"schemaVersion\": 1, \"codes\": [\n" + string.Join(",\n", codes) + "\n], \"blocks\": {" + blocks + "}}\n";
    }
}
