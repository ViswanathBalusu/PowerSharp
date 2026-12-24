// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.IO.Compression;
using System.Security;
using System.Xml.Linq;

namespace PowerSharp.Eng.Packaging;

/// <summary>A .NET tool package of a pack output folder.</summary>
internal sealed record ToolPackage(string Id, string Version, string Command);

/// <summary>Runs a program and returns its exit code; its output goes to the writers.</summary>
internal delegate int ProcessExecutor(string program, IReadOnlyList<string> arguments, TextWriter output, TextWriter error);

/// <summary>Installs every .NET tool package of a folder from that folder alone and runs its <c>--version</c> (T02.06.07).</summary>
internal static class ToolInstallCheck
{
    public static IReadOnlyList<ToolPackage> Find(string folder)
    {
        List<ToolPackage> tools = [];
        foreach (string path in Directory.EnumerateFiles(folder, "*.nupkg").Order(StringComparer.Ordinal))
        {
            using ZipArchive package = ZipFile.OpenRead(path);
            ZipArchiveEntry? settings = package.Entries.FirstOrDefault(entry =>
                entry.FullName.StartsWith("tools/", StringComparison.Ordinal) && entry.Name == "DotnetToolSettings.xml");
            if (settings is null)
            {
                continue;
            }

            XElement nuspec = Load(package.Entries.First(entry => !entry.FullName.Contains('/', StringComparison.Ordinal) && entry.FullName.EndsWith(".nuspec", StringComparison.Ordinal)));
            XElement metadata = nuspec.Elements().First(element => element.Name.LocalName == "metadata");
            string Value(string name)
            {
                return metadata.Elements().First(element => element.Name.LocalName == name).Value;
            }

            string command = Load(settings).Descendants("Command").First().Attribute("Name")!.Value;
            tools.Add(new ToolPackage(Value("id"), Value("version"), command));
        }

        return tools;
    }

    /// <summary>The number of tools that did not install or did not answer <c>--version</c> with exit code 0.</summary>
    public static int Check(string folder, IReadOnlyList<ToolPackage> tools, ProcessExecutor execute, TextWriter output, TextWriter error)
    {
        DirectoryInfo work = Directory.CreateTempSubdirectory("powersharp-tools");
        int failures = 0;
        try
        {
            // Only the folder is a source, so a package of the same name on a feed cannot stand in for the one just packed.
            string config = Path.Combine(work.FullName, "nuget.config");
            File.WriteAllText(config, "<configuration><packageSources><clear /><add key=\"packed\" value=\""
                + SecurityElement.Escape(Path.GetFullPath(folder)) + "\" /></packageSources></configuration>");
            foreach (ToolPackage tool in tools)
            {
                string home = Path.Combine(work.FullName, tool.Id);
                string command = Path.Combine(home, tool.Command + (OperatingSystem.IsWindows() ? ".exe" : string.Empty));
                bool ok = execute("dotnet", ["tool", "install", tool.Id, "--version", tool.Version, "--tool-path", home, "--configfile", config], output, error) == 0
                    && execute(command, ["--version"], output, error) == 0;
                output.WriteLine($"{(ok ? "ok" : "FAILED")} {tool.Id} {tool.Version} ({tool.Command} --version)");
                failures += ok ? 0 : 1;
            }
        }
        finally
        {
            work.Delete(recursive: true);
        }

        return failures;
    }

    public static int Execute(string program, IReadOnlyList<string> arguments, TextWriter output, TextWriter error)
    {
        ProcessStartInfo start = new(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };

        // The package folder keeps a copy of an installed version, so the check uses a folder of its own.
        start.Environment["NUGET_PACKAGES"] = Path.Combine(Path.GetTempPath(), "powersharp-tool-packages-" + Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
        using Process process = Process.Start(start)!;
        Task<string> errors = process.StandardError.ReadToEndAsync();
        output.Write(process.StandardOutput.ReadToEnd());
        process.WaitForExit();
        error.Write(errors.Result);
        return process.ExitCode;
    }

    private static XElement Load(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        return XElement.Load(stream);
    }
}
