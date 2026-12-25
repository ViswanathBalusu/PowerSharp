// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.Metrics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace PowerSharp.Integration.Tests.Telemetry;

/// <summary>
/// T35.16.06, NFR-NFR-271: docs/telemetry/catalog.md lists every instrument that the libraries register at runtime, with its
/// kind and unit, and every span, event and attribute name of their source.
/// </summary>
[TestClass]
public sealed partial class TelemetryCatalogTests
{
    [GeneratedRegex(@"""(?<name>(powersharp|gen_ai|error|exception)\.[a-z0-9_.]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();

    [GeneratedRegex(@"^\| `(?<name>[a-z0-9_.]+)` \| (?<kind>counter|histogram) \| `(?<unit>[^`]+)` \|", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex MetricRowPattern();

    [GeneratedRegex(@"`(?<name>[^`]+)`", RegexOptions.CultureInvariant)]
    private static partial Regex QuotedPattern();

    // Names of the source that are no telemetry: protocol and file format names that share the prefix.
    private static readonly string[] s_telemetryMarkers = ["ActivitySource", "PowerSharpTelemetry", "ActivityEvent", "DiagnosticsTelemetry"];

    [TestMethod]
    public void Catalog_ListsExactlyTheInstrumentsOfTheLibraries_WithKindAndUnit()
    {
        SortedSet<string> registered = new(StringComparer.Ordinal);
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, listening) =>
            {
                // Tests of this assembly register instruments of their own, named powersharp.test.*, on the shared meter.
                if (instrument.Meter.Name == "PowerSharp" && !instrument.Name.StartsWith("powersharp.test.", StringComparison.Ordinal))
                {
                    string kind = instrument.GetType().Name.StartsWith("Counter", StringComparison.Ordinal) ? "counter"
                        : instrument.GetType().Name.StartsWith("Histogram", StringComparison.Ordinal) ? "histogram" : instrument.GetType().Name;
                    lock (registered)
                    {
                        _ = registered.Add($"{instrument.Name} {kind} {instrument.Unit}");
                    }
                }
            },
        };
        listener.Start();
        RegisterEveryInstrument();

        string[] listed = [.. MetricRowPattern().Matches(Catalog())
            .Select(static row => $"{row.Groups["name"].Value} {row.Groups["kind"].Value} {row.Groups["unit"].Value}")
            .Order(StringComparer.Ordinal)];

        lock (registered)
        {
            Assert.AreSequenceEqual([.. registered], listed, "registered: " + string.Join("; ", registered));
        }
    }

    [TestMethod]
    public void Catalog_ListsEveryNameOfTheTelemetrySources()
    {
        HashSet<string> listed = [.. QuotedPattern().Matches(Catalog()).Select(static match => match.Groups["name"].Value)];
        List<string> missing = [];
        int names = 0;
        foreach (string file in Directory.EnumerateFiles(Path.Combine(Root(), "src"), "*.cs", SearchOption.AllDirectories))
        {
            string text = File.ReadAllText(file);
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                || !s_telemetryMarkers.Any(marker => text.Contains(marker, StringComparison.Ordinal)))
            {
                continue;
            }

            foreach (Match match in NamePattern().Matches(text))
            {
                string name = match.Groups["name"].Value;
                names++;

                // "powersharp.ai." is completed with the feature.
                if (!name.EndsWith('.') && !listed.Contains(name))
                {
                    missing.Add(name + " (" + Path.GetFileName(file) + ")");
                }
            }
        }

        Assert.IsGreaterThan(50, names, "the scan finds the names of the sources");
        Assert.AreEqual(string.Empty, string.Join(", ", missing.Distinct().Order(StringComparer.Ordinal)));
    }

    // Runs the static initializers of every type of the libraries that holds an instrument.
    private static void RegisterEveryInstrument()
    {
        foreach (string file in Directory.EnumerateFiles(AppContext.BaseDirectory, "PowerSharp*.dll"))
        {
            var assembly = Assembly.Load(AssemblyName.GetAssemblyName(file));
            foreach (Type type in assembly.GetTypes())
            {
                bool holds = type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Any(static field => typeof(Instrument).IsAssignableFrom(field.FieldType));
                if (holds && !type.ContainsGenericParameters)
                {
                    RuntimeHelpers.RunClassConstructor(type.TypeHandle);
                }
            }
        }
    }

    private static string Catalog()
    {
        return File.ReadAllText(Path.Combine(Root(), "docs", "telemetry", "catalog.md")).ReplaceLineEndings("\n");
    }

    private static string Root([CallerFilePath] string here = "")
    {
        foreach (string start in (string[])[Path.GetDirectoryName(here)!, AppContext.BaseDirectory])
        {
            for (string? folder = start; folder is not null; folder = Path.GetDirectoryName(folder))
            {
                if (File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
                {
                    return folder;
                }
            }
        }

        throw new InvalidOperationException("PowerSharp.slnx was not found.");
    }
}
