// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using PowerSharp.Smoke.Scenarios;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.Aot.Smoke;

/// <summary>
/// The VBA step of the NativeAOT smoke app (T33.10.06, NFR-VBA-005): a project is made, saved in a PPTM, loaded, edited, saved, loaded again and scanned, and it is
/// gone after a save as PPTX.
/// </summary>
internal static class VbaSmoke
{
    public static bool Run(ISmokeHost host)
    {
        long start = Stopwatch.GetTimestamp();
        try
        {
            RoundTrip();
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE vba-project PASS {Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE vba-project FAIL " + exception);
            return false;
        }
    }

    private static void RoundTrip()
    {
        byte[] first;
        using (var presentation = Presentation.Create())
        {
            VbaProject project = presentation.EnsureVbaProject();
            project.Modules.AddStandardModule("Module1").SourceCode += "Sub Auto_Open()\r\n    Shell \"notes.txt\"\r\nEnd Sub\r\n";
            first = Save(presentation, DocumentFormat.Pptm);
        }

        byte[] second;
        using (var presentation = Presentation.Load(first))
        {
            VbaProject project = Project(presentation);
            Require(project.Modules.Find("Module1")?.SourceCode.Contains("Auto_Open", StringComparison.Ordinal) == true, "The module lost its source.");
            project.Modules.AddClassModule("Customer").SourceCode += "Public Name As String\r\n";
            _ = project.References.AddRegistered("stdole", "*\\G{00020430-0000-0000-C000-000000000046}#2.0#0#C:\\Windows\\system32\\stdole2.tlb#OLE Automation");
            second = Save(presentation, DocumentFormat.Pptm);
        }

        using var edited = Presentation.Load(second);
        VbaProject read = Project(edited);
        Require(read.Modules.Find("Customer") is VbaClassModule && read.Modules.Find("Module1") is VbaStandardModule, "The edited project lost a module.");
        Require(read.References.Count == 1, "The edited project lost its reference.");
        var report = MacroRiskReport.Analyze(read);
        Require(report.Summary.AutoExecWithCapability && report.ToJson().Contains("Auto_Open", StringComparison.Ordinal), "The risk report misses the macro that starts a program.");

        using var clean = Presentation.Load(Save(edited, DocumentFormat.Pptx));
        Require(clean.VbaProject is null, "A PPTX kept the macros.");
    }

    private static VbaProject Project(Presentation presentation)
    {
        return presentation.VbaProject ?? throw new InvalidOperationException("The presentation has no VBA project.");
    }

    private static byte[] Save(Presentation presentation, DocumentFormat format)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format);
        return output.ToArray();
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
