// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Agent.TestKit;

/// <summary>
/// The two results that <see cref="OperationTestKit.DryRunEqualsRealRun(Func{Presentation}, DeckOperation[])"/> compared, for expectations
/// beyond equality, for example that the real run reported the refs the test expects.
/// </summary>
public sealed class DryRunReport
{
    internal DryRunReport(ApplyResult dryRun, ApplyResult realRun)
    {
        DryRun = dryRun;
        RealRun = realRun;
    }

    /// <summary>Gets the result of the dry run.</summary>
    public ApplyResult DryRun { get; }

    /// <summary>Gets the result of the real run.</summary>
    public ApplyResult RealRun { get; }
}
