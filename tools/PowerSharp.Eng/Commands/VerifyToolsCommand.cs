// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Packaging;

namespace PowerSharp.Eng.Commands;

/// <summary><c>powersharp-eng verify-tools &lt;folder&gt;</c>: installs every packed .NET tool and runs its <c>--version</c> (T02.06.07).</summary>
internal sealed class VerifyToolsCommand : Command
{
    private readonly ProcessExecutor _execute;

    public VerifyToolsCommand(ProcessExecutor? execute = null)
    {
        _execute = execute ?? ToolInstallCheck.Execute;
    }

    public override string Name => "verify-tools";

    public override string Summary => "install the packed .NET tools and run their --version";

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        if (args.Count != 1 || !Directory.Exists(args[0]))
        {
            error.WriteLine("usage: powersharp-eng verify-tools <package folder>");
            return ExitUsage;
        }

        IReadOnlyList<ToolPackage> tools = ToolInstallCheck.Find(args[0]);
        if (tools.Count == 0)
        {
            error.WriteLine("powersharp-eng verify-tools: no tool package found; checking nothing proves nothing");
            return ExitUsage;
        }

        return ToolInstallCheck.Check(args[0], tools, _execute, output, error) == 0 ? ExitOk : ExitFindings;
    }
}
