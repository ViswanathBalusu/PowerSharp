using System.Text;

namespace PowerSharp.Reports;

/// <summary>Entry point of <c>powersharp-reports</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return ReportsCli.Run(args, Console.Out, Console.Error, Console.In);
    }
}
