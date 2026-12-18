using System.Text;

namespace PowerSharp.SchemaGen;

/// <summary>Entry point of <c>PowerSharp.SchemaGen</c>.</summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.Out.NewLine = "\n";
        Console.Error.NewLine = "\n";
        return Cli.Run(args, SchemaSources.Default, Console.Out, Console.Error, Environment.CurrentDirectory);
    }
}
