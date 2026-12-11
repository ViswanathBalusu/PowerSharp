// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.SourcePolicy;

/// <summary>Thrown when <c>eng/source-policy.json</c> is missing, unreadable or invalid.</summary>
internal sealed class SourcePolicyException : Exception
{
    public SourcePolicyException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// The settings of the source-policy check, read from <c>eng/source-policy.json</c> (FR-PLT-013, T02.01.07).
/// File paths in the policy are relative to the repository root and use <c>/</c>.
/// </summary>
internal sealed class SourcePolicySettings
{
    /// <summary>The path of the policy file relative to the repository root.</summary>
    public const string DefaultRelativePath = "eng/source-policy.json";

    private readonly HashSet<string> _osBranchAllowedFiles;

    public SourcePolicySettings(string rootDirectory, IEnumerable<string> osBranchAllowedFiles)
    {
        RootDirectory = Path.GetFullPath(rootDirectory);
        _osBranchAllowedFiles = new HashSet<string>(osBranchAllowedFiles, StringComparer.Ordinal);
    }

    /// <summary>The repository root; paths of findings are reported relative to it.</summary>
    public string RootDirectory { get; }

    /// <summary>The files that may use <c>OperatingSystem.Is*</c> and the other OS-branch APIs.</summary>
    public IReadOnlyCollection<string> OsBranchAllowedFiles => _osBranchAllowedFiles;

    /// <summary>Reads the policy file. The repository root is the parent of the folder that holds the file.</summary>
    public static SourcePolicySettings Load(string policyFile, string? rootDirectory = null)
    {
        string fullPath = Path.GetFullPath(policyFile);
        if (!File.Exists(fullPath))
        {
            throw new SourcePolicyException($"source policy file not found: {policyFile}");
        }

        string root = rootDirectory ?? Path.GetDirectoryName(Path.GetDirectoryName(fullPath)) ?? Path.GetPathRoot(fullPath)!;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(fullPath), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            JsonElement top = document.RootElement;
            if (top.ValueKind != JsonValueKind.Object)
            {
                throw new SourcePolicyException($"{policyFile}: the top-level value must be an object");
            }

            if (!top.TryGetProperty("version", out JsonElement version) || version.ValueKind != JsonValueKind.Number || version.GetInt32() != 1)
            {
                throw new SourcePolicyException($"{policyFile}: \"version\" must be 1");
            }

            List<string> allowed = [];
            if (top.TryGetProperty("osBranchAllowedFiles", out JsonElement files))
            {
                if (files.ValueKind != JsonValueKind.Array)
                {
                    throw new SourcePolicyException($"{policyFile}: \"osBranchAllowedFiles\" must be an array");
                }

                foreach (JsonElement entry in files.EnumerateArray())
                {
                    if (!entry.TryGetProperty("path", out JsonElement pathElement) || pathElement.ValueKind != JsonValueKind.String)
                    {
                        throw new SourcePolicyException($"{policyFile}: every \"osBranchAllowedFiles\" entry needs a string \"path\"");
                    }

                    string path = pathElement.GetString()!;
                    if (path.Length == 0 || path.Contains('\\') || path.StartsWith('/') || path.Contains("..", StringComparison.Ordinal))
                    {
                        throw new SourcePolicyException($"{policyFile}: path '{path}' must be relative to the repository root and use '/'");
                    }

                    allowed.Add(path);
                }
            }

            return new SourcePolicySettings(root, allowed);
        }
        catch (JsonException exception)
        {
            throw new SourcePolicyException($"{policyFile}: {exception.Message}");
        }
    }

    /// <summary>Looks for <c>eng/source-policy.json</c> in <paramref name="startDirectory"/> and its parents.</summary>
    public static string? FindPolicyFile(string startDirectory)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(startDirectory));
        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "eng", "source-policy.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>The path of <paramref name="fullPath"/> relative to the root with <c>/</c> separators, or the full path with <c>/</c> when it lies outside the root.</summary>
    public string ToRelativePath(string fullPath)
    {
        string relative = Path.GetRelativePath(RootDirectory, fullPath);
        if (relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative))
        {
            relative = fullPath;
        }

        return relative.Replace('\\', '/');
    }

    /// <summary>True when the file (a root-relative path with <c>/</c>) may branch on the operating system.</summary>
    public bool IsOsBranchAllowed(string relativePath)
    {
        return _osBranchAllowedFiles.Contains(relativePath);
    }
}
