// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Adds a macro to a deck, saves it as PPTM, reads it again, prints the risk report and saves a copy without macros (TR-VBA-009). Nothing runs the macro.

using System;
using System.Globalization;
using System.IO;
using PowerSharp;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

using var saved = new MemoryStream();
using (var presentation = Presentation.Create())
{
    VbaProject project = presentation.EnsureVbaProject();
    VbaStandardModule module = project.Modules.AddStandardModule("Exports");
    module.SourceCode += "Public Sub WriteTitles()\r\n    Open \"titles.txt\" For Output As #1\r\n    Print #1, ActivePresentation.Name\r\n    Close #1\r\nEnd Sub\r\n";
    presentation.Save(saved, DocumentFormat.Pptm);
}

saved.Position = 0;
using var loaded = Presentation.Load(saved);
VbaProject read = loaded.VbaProject ?? throw new InvalidOperationException("The deck has no macros.");
foreach (VbaMacro macro in MacroEnumerator.Enumerate(read))
{
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"macro {macro.ModuleName}.{macro.Name}, line {macro.Line}"));
}

var report = MacroRiskReport.Analyze(read);
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{report.Summary.FindingCount} finding(s) in {report.ModulesScanned} module(s), highest severity: {report.Summary.HighestSeverity}"));
foreach (MacroFinding finding in report.Findings)
{
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{finding.RuleId} {finding.Category} {finding.ModuleName}:{finding.Line} {finding.MatchedText}"));
}

// A format without macros drops the project and reports it (PS3306).
using var clean = new MemoryStream();
loaded.Save(clean, DocumentFormat.Pptx);
clean.Position = 0;
using var copy = Presentation.Load(clean);
Console.WriteLine("macros in the PPTX copy: " + (copy.VbaProject is null ? "none" : "still there"));
