// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Commands;

/// <summary>
/// Placeholder for a subcommand that a later task of epic E02 implements. It reserves the command name,
/// prints which task delivers it and exits with <see cref="Command.ExitUsage"/>.
/// </summary>
internal sealed class NotImplementedCommand : Command
{
    private readonly string _name;
    private readonly string _summary;
    private readonly string _taskId;

    public NotImplementedCommand(string name, string summary, string taskId)
    {
        _name = name;
        _summary = summary;
        _taskId = taskId;
    }

    public override string Name => _name;

    public override string Summary => _summary;

    public override int Run(IReadOnlyList<string> args, TextWriter output, TextWriter error)
    {
        error.WriteLine($"powersharp-eng {_name}: not implemented yet ({_taskId})");
        return ExitUsage;
    }
}
