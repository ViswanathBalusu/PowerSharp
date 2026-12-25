// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PowerSharp.Conformance.Pdf;

/// <summary>Runs qpdf, an independent reader of PDF files, where it is on <c>PATH</c>; the test legs of CI install it.</summary>
internal static class Qpdf
{
    public static bool IsAvailable => PdfTool.Find("qpdf") is not null;

    /// <summary>Runs <c>qpdf --check</c>, which reads the structure, every object and every stream.</summary>
    /// <param name="file">The bytes of the PDF file.</param>
    /// <returns><see langword="null"/> when qpdf found nothing wrong, else what it wrote.</returns>
    public static string? Check(byte[] file)
    {
        (int exitCode, string text) = PdfTool.Run("qpdf", ["--check"], file);
        return exitCode == 0 ? null : text;
    }
}

/// <summary>Runs a command-line reader of PDF files that is on <c>PATH</c>. A test without its tool is inconclusive.</summary>
internal static class PdfTool
{
    private const int TimeoutMilliseconds = 120_000;

    /// <summary>Runs a tool over a file.</summary>
    /// <param name="name">The name of the command.</param>
    /// <param name="arguments">The arguments before the path of the file.</param>
    /// <param name="file">The bytes of the file, or <see langword="null"/> when the tool reads none.</param>
    /// <returns>The exit code and everything that the tool wrote.</returns>
    public static (int ExitCode, string Text) Run(string name, string[] arguments, byte[]? file)
    {
        if (Find(name) is not { } command)
        {
            Assert.Inconclusive(name + " is not installed.");
            return default;
        }

        DirectoryInfo directory = Directory.CreateTempSubdirectory("pdftool");
        try
        {
            var start = new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
            if (file is not null)
            {
                string path = Path.Combine(directory.FullName, "file.pdf");
                File.WriteAllBytes(path, file);
                start.ArgumentList.Add(path);
            }

            using var process = new Process { StartInfo = start };
            _ = process.Start();
            Task<string> output = process.StandardOutput.ReadToEndAsync();
            Task<string> error = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeoutMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                Assert.Fail(name + " did not end in time.");
            }

            process.WaitForExit();
            return (process.ExitCode, output.Result + error.Result);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Finds a tool.</summary>
    /// <param name="name">The name of the command.</param>
    /// <returns>Its path, or <see langword="null"/>.</returns>
    public static string? Find(string name)
    {
        string file = OperatingSystem.IsWindows() ? name + ".exe" : name;
        return (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(directory => Path.Combine(directory.Trim(), file))
            .FirstOrDefault(File.Exists);
    }
}
