// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Cli;

/// <summary>The exit codes of the program (spec 34 section 6.10, FR-LOW-142).</summary>
internal static class ExitCodes
{
    /// <summary>All is done, and no finding is at or above the threshold.</summary>
    internal const int Success = 0;

    /// <summary><c>validate</c>, <c>lint</c> or <c>inspect --sarif</c> has findings, the inputs of <c>diff</c> differ, or <c>apply</c> rejected a batch.</summary>
    internal const int Findings = 1;

    /// <summary>The command line is not valid.</summary>
    internal const int Usage = 2;

    /// <summary>An input does not exist, cannot be read or is damaged.</summary>
    internal const int Input = 3;

    /// <summary>A password is needed or wrong.</summary>
    internal const int Password = 4;

    /// <summary>The format or feature is not supported.</summary>
    internal const int Unsupported = 5;

    /// <summary>A limit or the time was exceeded.</summary>
    internal const int Limit = 6;

    /// <summary>An output exists, cannot be written or has a name that cannot be used.</summary>
    internal const int Output = 7;

    /// <summary>The user cancelled.</summary>
    internal const int Cancelled = 130;
}
