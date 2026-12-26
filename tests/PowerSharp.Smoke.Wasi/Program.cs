// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Smoke.Wasi;

/// <summary>Entry point of the WASI smoke host (T02.05.07, FR-PLT-015).</summary>
internal static class Program
{
    /// <summary>Runs the scenario.</summary>
    /// <param name="args">The directory for temporary files. A WASI program sees only the directories that its runtime was told to open, so the caller names one.</param>
    /// <returns>0 when every step passed.</returns>
    private static int Main(string[] args)
    {
        string root = args.Length > 0 ? args[0] : Path.GetTempPath();
        string temporaryDirectory = Path.Combine(root, "powersharp-smoke");
        Directory.CreateDirectory(temporaryDirectory);
        return SmokeScenario.CreateDefault().Run(new ConsoleSmokeHost(temporaryDirectory)) ? 0 : 1;
    }

    private sealed class ConsoleSmokeHost : ISmokeHost
    {
        public ConsoleSmokeHost(string temporaryDirectory)
        {
            TemporaryDirectory = temporaryDirectory;
        }

        public string TemporaryDirectory { get; }

        public void WriteLine(string line)
        {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }

        public Stream OpenAsset(string name)
        {
            Stream? stream = typeof(SmokeScenario).Assembly.GetManifestResourceStream(name);
            return stream ?? throw new FileNotFoundException($"Embedded smoke asset '{name}' does not exist.", name);
        }
    }
}
