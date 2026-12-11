// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Architecture.Tests.Compliance;

/// <summary>
/// Tells whether a folder is a git checkout whose <c>HEAD</c> names a commit, which is what the SourceLink of the .NET SDK needs to put the source
/// revision into <c>InformationalVersion</c> (T37.02.01). It reads the <c>.git</c> folder or file directly, like SourceLink does, and runs no
/// process: a checkout without commits (a fresh <c>git init</c>) and a source archive have no revision to expect.
/// </summary>
internal static partial class GitCheckout
{
    [GeneratedRegex("^[0-9a-f]{40}([0-9a-f]{24})?$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CommitIdPattern();

    /// <summary>Gets whether the folder is a git checkout whose HEAD resolves to a commit.</summary>
    /// <param name="root">The root folder of the checkout, the one that holds <c>.git</c>.</param>
    /// <returns><see langword="true"/> when a build of the folder can know its source revision.</returns>
    public static bool HasCommit(string root)
    {
        string? gitDirectory = FindGitDirectory(root);
        if (gitDirectory is null)
        {
            return false;
        }

        string headFile = Path.Combine(gitDirectory, "HEAD");
        if (!File.Exists(headFile))
        {
            return false;
        }

        string head = File.ReadAllText(headFile).Trim();
        if (!head.StartsWith("ref:", StringComparison.Ordinal))
        {
            return CommitIdPattern().IsMatch(head);
        }

        string reference = head["ref:".Length..].Trim();
        string commonDirectory = CommonDirectory(gitDirectory);
        foreach (string directory in new[] { gitDirectory, commonDirectory }.Distinct(StringComparer.Ordinal))
        {
            string referenceFile = Path.Combine(directory, reference);
            if (File.Exists(referenceFile) && CommitIdPattern().IsMatch(File.ReadAllText(referenceFile).Trim()))
            {
                return true;
            }
        }

        string packed = Path.Combine(commonDirectory, "packed-refs");
        return File.Exists(packed) && File.ReadLines(packed).Any(line => line.EndsWith(" " + reference, StringComparison.Ordinal) && CommitIdPattern().IsMatch(line[..line.IndexOf(' ', StringComparison.Ordinal)]));
    }

    private static string? FindGitDirectory(string root)
    {
        string git = Path.Combine(root, ".git");
        if (Directory.Exists(git))
        {
            return git;
        }

        if (!File.Exists(git))
        {
            return null;
        }

        // A worktree or submodule: the file holds "gitdir: <path>".
        string text = File.ReadAllText(git).Trim();
        if (!text.StartsWith("gitdir:", StringComparison.Ordinal))
        {
            return null;
        }

        string target = text["gitdir:".Length..].Trim();
        string resolved = Path.GetFullPath(target, root);
        return Directory.Exists(resolved) ? resolved : null;
    }

    private static string CommonDirectory(string gitDirectory)
    {
        string commonFile = Path.Combine(gitDirectory, "commondir");
        return File.Exists(commonFile) ? Path.GetFullPath(File.ReadAllText(commonFile).Trim(), gitDirectory) : gitDirectory;
    }
}
