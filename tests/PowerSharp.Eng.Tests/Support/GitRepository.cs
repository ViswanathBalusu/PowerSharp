// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Makes a git repository of a fixture folder, because SourceLink reads the commit and the remote from git.</summary>
internal static class GitRepository
{
    private const string RemoteUrl = "https://github.com/example-owner/example-repo.git";

    /// <summary>Creates a git repository with a GitHub remote and one commit; returns the commit hash.</summary>
    public static string Initialize(string root)
    {
        // Packing is the only reason for this repository; its commit is not signed whatever the user's global git configuration says.
        string[] commit = ["-c", "commit.gpgsign=false", "-c", "user.name=fixture", "-c", "user.email=fixture@example.test", "-c", "core.autocrlf=false"];
        _ = Git(root, ["init", "--quiet", "--initial-branch=main"]);
        _ = Git(root, ["remote", "add", "origin", RemoteUrl]);
        _ = Git(root, ["add", "--all"]);
        _ = Git(root, [.. commit, "commit", "--quiet", "--message", "fixture"]);
        return Git(root, ["rev-parse", "HEAD"]).Trim();
    }

    private static string Git(string workingDirectory, string[] arguments)
    {
        ProcessResult result = ProcessRunner.Run("git", arguments, workingDirectory);
        Assert.AreEqual(0, result.ExitCode, "git " + string.Join(' ', arguments) + ": " + result.AllOutput);
        return result.StandardOutput;
    }
}
