// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Conformance.Pdf;

namespace PowerSharp.Conformance.Web;

/// <summary>Runs an outside checker of web formats (D-075), which a person or a job installs; nothing here fetches one. A test without its tool is inconclusive.</summary>
internal static class WebTool
{
    private const int TimeoutMilliseconds = 600_000;

    /// <summary>Finds a tool.</summary>
    /// <param name="variable">The environment variable with the path of the command.</param>
    /// <param name="name">The name of the command on <c>PATH</c>.</param>
    /// <returns>The path, or <see langword="null"/>.</returns>
    public static string? Find(string variable, string name)
    {
        return Environment.GetEnvironmentVariable(variable) is { Length: > 0 } named ? named : PdfTool.Find(name);
    }

    /// <summary>Runs a tool.</summary>
    public static (int ExitCode, string Output, string Error) Run(string command, IEnumerable<string> arguments, string? input = null)
    {
        var start = new ProcessStartInfo(command, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8, StandardInputEncoding = new UTF8Encoding(false) };
        using Process process = Process.Start(start)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (input is not null)
        {
            process.StandardInput.Write(input);
        }

        process.StandardInput.Close();
        if (!process.WaitForExit(TimeoutMilliseconds))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail(Path.GetFileName(command) + " did not end in time.");
        }

        process.WaitForExit();
        return (process.ExitCode, output.Result, error.Result);
    }
}

/// <summary>The Nu Html Checker, the validator of the W3C (TR-WEB-003).</summary>
internal static class NuHtmlChecker
{
    public const string Variable = "POWERSHARP_VNU";

    public static string? Command => WebTool.Find(Variable, "vnu");

    /// <summary>Validates the pages of a folder.</summary>
    /// <returns>The errors that it wrote, or an empty text.</returns>
    public static string Check(string command, string folder)
    {
        (int code, string output, string error) = WebTool.Run(command, ["--errors-only", "--skip-non-html", folder]);
        return code == 0 ? string.Empty : output + error;
    }
}

/// <summary>cmark-gfm, the reference implementation of CommonMark with the extensions of GitHub (TR-WEB-008).</summary>
internal static class CmarkGfm
{
    public const string Variable = "POWERSHARP_CMARK";

    public static string? Command => WebTool.Find(Variable, "cmark-gfm");

    /// <summary>Gets the HTML of a Markdown text.</summary>
    public static string Render(string command, string markdown, bool isGitHub)
    {
        string[] arguments = isGitHub ? ["--unsafe", "-e", "table", "-e", "strikethrough", "-e", "autolink", "-e", "tasklist"] : ["--unsafe"];
        (int code, string output, string error) = WebTool.Run(command, arguments, markdown);
        Assert.AreEqual(0, code, error);
        return output;
    }
}
