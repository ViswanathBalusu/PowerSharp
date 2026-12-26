// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Smoke.Scenarios;
using PowerSharp.Smoke.Scenarios.Steps;

namespace PowerSharp.Aot.Smoke;

/// <summary>Entry point of the NativeAOT smoke app.</summary>
internal static class Program
{
    private static int Main()
    {
        string temporaryDirectory = Path.Combine(Path.GetTempPath(), "powersharp-smoke-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            ConsoleSmokeHost host = new(temporaryDirectory);
            bool passed = SmokeScenario.CreateDefault().Run(host) && SecuritySmoke.Run(host) && TextScenario.Run(host) && XpsSmoke.Run(host) && ImagingSmoke.Run(host) && SvgSmoke.Run(host)
                && WebSmoke.Run(host) && ChartDataSmoke.Run(host) && ChartSmoke.Run(host) && SmartArtSmoke.Run(host) && AnimationSmoke.Run(host)
                && new SmokeScenario(AiToolSteps.CreateAll()).Run(host) && McpSmoke.Run(host) && OdpSmoke.Run(host) && PdfSmoke.Run(host) && VbaSmoke.Run(host) && ImportSmoke.Run(host) && PptSmoke.Run(host);
            return passed ? 0 : 1;
        }
        finally
        {
            try
            {
                Directory.Delete(temporaryDirectory, recursive: true);
            }
            catch (IOException)
            {
                // A leftover temporary directory must not change the result of the run.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }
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
