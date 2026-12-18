using System.Text;

namespace PowerSharp.OutOfScope;

/// <summary>Entry point of <c>powersharp-out-of-scope</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return Cli.Run(args, Console.Out, Console.Error, Environment.CurrentDirectory);
    }
}
