using System.Diagnostics;
using System.Text;

namespace PowerSharp.Flaky;

/// <summary>Entry point of <c>powersharp-flaky</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return FlakyCli.Run(args, Console.Out, Console.Error, RunDotnet);
    }

    /// <summary>Runs <c>dotnet</c> with the given arguments in the current directory; the output goes to this process's output.</summary>
    /// <param name="arguments">The arguments of <c>dotnet</c>.</param>
    /// <returns>The exit code of <c>dotnet</c>.</returns>
    private static int RunDotnet(IReadOnlyList<string> arguments)
    {
        ProcessStartInfo start = new("dotnet") { UseShellExecute = false };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using Process process = Process.Start(start) ?? throw new InvalidOperationException("dotnet could not be started.");
        process.WaitForExit();
        return process.ExitCode;
    }
}
