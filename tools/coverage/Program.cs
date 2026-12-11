using System.Text;

namespace PowerSharp.Coverage;

/// <summary>Entry point of <c>powersharp-coverage</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return CoverageCli.Run(args, Console.Out, Console.Error, Directory.GetCurrentDirectory());
    }
}
