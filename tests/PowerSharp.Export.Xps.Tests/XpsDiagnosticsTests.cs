// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using PowerSharp.Export.Xps.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>The codes of XPS export against the table of spec 28 section 8 (T28.02.04).</summary>
[TestClass]
public sealed class XpsDiagnosticsTests
{
    [TestMethod]
    public void Registry_HasEveryCodeOfTheSpecWithItsSeverity()
    {
        string spec = Path.Combine(Corpus.Default.RepositoryRoot, "docs", "spec", "28-xps-export.md");
        var rows = File.ReadLines(spec)
            .Where(line => line.StartsWith("| PS28", StringComparison.Ordinal))
            .Select(line => line.Split('|'))
            .ToDictionary(cells => cells[1].Trim(), cells => cells[2].Trim(), StringComparer.Ordinal);

        var registered = typeof(XpsExport).Assembly
            .GetType("PowerSharp.Export.Xps.Diagnostics.DiagnosticDescriptors")!
            .GetProperties(BindingFlags.Public | BindingFlags.Static)
            .Select(property => (DiagnosticDescriptor)property.GetValue(null)!)
            .ToDictionary(d => d.Code.ToString(), d => d.DefaultSeverity.ToString(), StringComparer.Ordinal);

        Assert.IsTrue(rows.Count >= 10, "The table of spec 28 section 8 was not found.");
        foreach ((string code, string severity) in rows)
        {
            Assert.AreEqual(severity, registered[code], ignoreCase: true, code);
        }

        for (int number = 2801; number <= 2811; number++)
        {
            Assert.IsTrue(registered.ContainsKey(FormattableString.Invariant($"PS{number}")));
        }
    }
}
