// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>PS1001 to PS1011 are registered with their severities and remediation text (T10.21.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-301")]
public sealed class FormattingDiagnosticsTests
{
    // Spec 10 section 8, in the order of the codes PS1001 to PS1011.
    private static readonly string[] s_severities =
        ["warning", "warning", "warning", "info", "info", "warning", "warning", "warning", "info", "info", "warning"];

    [TestMethod]
    public void EveryCodeOfTheChapter_HasItsSeverityAndRemediationText()
    {
        using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Root(), "eng", "diagnostics", "registry.json")));
        var codes = registry.RootElement.EnumerateObject()
            .Where(static property => property.Value.ValueKind == JsonValueKind.Array)
            .SelectMany(static property => property.Value.EnumerateArray())
            .Where(static entry => entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("code", out _))
            .ToDictionary(static entry => entry.GetProperty("code").GetString()!, StringComparer.Ordinal);

        for (int i = 0; i < s_severities.Length; i++)
        {
            string code = "PS" + (1001 + i).ToString(CultureInfo.InvariantCulture);
            JsonElement entry = codes[code];
            Assert.AreEqual(s_severities[i], entry.GetProperty("severity").GetString(), code);
            Assert.AreEqual("active", entry.GetProperty("status").GetString(), code);
            Assert.IsGreaterThanOrEqualTo(40, entry.GetProperty("remediation").GetString()!.Trim().Length, code);
        }
    }

    [TestMethod]
    public void TheGeneratedDescriptors_CarryTheSameSeverities()
    {
        DiagnosticDescriptor[] descriptors =
        [
            DiagnosticDescriptors.GradientWithNoStops,
            DiagnosticDescriptors.UnknownPresetToken,
            DiagnosticDescriptors.ValueOutOfRangeClamped,
            DiagnosticDescriptors.LinkedImageNotResolved,
            DiagnosticDescriptors.ImageEffectCombinationApproximatedOrSkipped,
        ];

        CollectionAssert.AreEqual(
            new[] { DiagnosticSeverity.Warning, DiagnosticSeverity.Warning, DiagnosticSeverity.Warning, DiagnosticSeverity.Warning, DiagnosticSeverity.Warning },
            descriptors.Select(static descriptor => descriptor.DefaultSeverity).ToArray());
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "PowerSharp.slnx")))
        {
            folder = folder.Parent;
        }

        return folder!.FullName;
    }
}
