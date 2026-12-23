// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Conformance.Pdf;

/// <summary>
/// Runs veraPDF, the validator of spec 02 section 2.2 that only CI has. <c>POWERSHARP_VERAPDF</c> names its command line program; without it
/// the validation is inconclusive. <c>POWERSHARP_VERAPDF_REPORTS</c> names the directory that keeps the reports of failed files.
/// </summary>
internal static class VeraPdf
{
    public const string CommandVariable = "POWERSHARP_VERAPDF";
    public const string ReportsVariable = "POWERSHARP_VERAPDF_REPORTS";

    public static bool IsAvailable => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(CommandVariable));

    /// <summary>Validates a file.</summary>
    /// <param name="file">The bytes of the PDF file.</param>
    /// <param name="flavour">The veraPDF flavour, for example <c>2b</c> or <c>ua1</c>.</param>
    /// <param name="name">A name for the report.</param>
    /// <returns>The failed rules as "specification clause test", empty when the file conforms.</returns>
    public static IReadOnlyList<string> Validate(byte[] file, string flavour, string name)
    {
        if (!IsAvailable)
        {
            Assert.Inconclusive("Set " + CommandVariable + " to the veraPDF command to validate (the nightly workflow does).");
        }

        DirectoryInfo directory = Directory.CreateTempSubdirectory("verapdf");
        try
        {
            string path = Path.Combine(directory.FullName, "file.pdf");
            File.WriteAllBytes(path, file);
            var start = new ProcessStartInfo(Environment.GetEnvironmentVariable(CommandVariable)!) { RedirectStandardOutput = true };
            foreach (string argument in (string[])["--format", "xml", "--flavour", flavour, path])
            {
                start.ArgumentList.Add(argument);
            }

            using Process process = Process.Start(start)!;
            string report = process.StandardOutput.ReadToEnd();
            process.WaitForExit();
            XElement? validation = XDocument.Parse(report).Descendants("validationReport").SingleOrDefault();
            Assert.IsNotNull(validation, string.Create(CultureInfo.InvariantCulture, $"veraPDF ended with {process.ExitCode} and no validation report."));
            List<string> failed =
            [
                .. validation.Descendants("rule")
                    .Where(static rule => (string?)rule.Attribute("status") == "failed")
                    .Select(static rule => (string?)rule.Attribute("specification") + " " + (string?)rule.Attribute("clause") + " " + (string?)rule.Attribute("testNumber")),
            ];
            if ((string?)validation.Attribute("isCompliant") != "true")
            {
                if (failed.Count == 0)
                {
                    failed.Add("not compliant");
                }

                if (Environment.GetEnvironmentVariable(ReportsVariable) is { Length: > 0 } reports)
                {
                    _ = Directory.CreateDirectory(reports);
                    File.WriteAllText(Path.Combine(reports, string.Concat(name.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')) + "-" + flavour + ".xml"), report);
                }
            }

            return failed;
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
