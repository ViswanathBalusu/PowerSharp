// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.SourcePolicy;

/// <summary>One violation of the source policy.</summary>
internal sealed class SourceFinding
{
    public SourceFinding(string path, int line, string message)
    {
        Path = path;
        Line = line;
        Message = message;
    }

    public string Path { get; }

    public int Line { get; }

    public string Message { get; }

    public override string ToString()
    {
        return $"{Path}:{Line}: {Message}";
    }
}

/// <summary>The outcome of checking a set of files.</summary>
internal sealed class SourcePolicyReport
{
    public SourcePolicyReport(int filesChecked, IReadOnlyList<SourceFinding> findings)
    {
        FilesChecked = filesChecked;
        Findings = findings;
    }

    public int FilesChecked { get; }

    public IReadOnlyList<SourceFinding> Findings { get; }
}

/// <summary>
/// Checks C# sources against the repository source policy (T02.01.07):
/// every <c>unsafe</c> block or member is immediately preceded by a <c>// SAFETY:</c> comment (FR-PLT-027), and
/// <c>OperatingSystem.Is*</c>, <c>RuntimeInformation.IsOSPlatform</c> and <c>RuntimeInformation.OSDescription</c>
/// are used only in the files listed in <c>eng/source-policy.json</c> (FR-PLT-013). Comments and the contents
/// of string and character literals never count.
/// </summary>
internal sealed class SourcePolicyChecker
{
    /// <summary>Message of an <c>unsafe</c> block or member without a preceding <c>// SAFETY:</c> comment.</summary>
    public const string UnsafeMessage = "unsafe block without // SAFETY: comment";

    /// <summary>Message of an OS-branch API used outside the allowed files.</summary>
    public const string OsBranchMessage = "OS branch outside allowed files";

    private const string SafetyPrefix = "SAFETY:";

    // Modifiers that can stand between a preceding comment and the unsafe keyword of a member declaration.
    private static readonly HashSet<string> s_modifiers = new(StringComparer.Ordinal)
    {
        "public", "private", "protected", "internal", "file", "static", "sealed", "abstract", "virtual",
        "override", "new", "readonly", "partial", "extern", "async", "ref", "required", "volatile", "const",
        "unsafe", "fixed",
    };

    private static readonly HashSet<string> s_skippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules", ".git", ".vs",
    };

    private readonly SourcePolicySettings _policy;

    public SourcePolicyChecker(SourcePolicySettings policy)
    {
        _policy = policy;
    }

    /// <summary>Checks every <c>.cs</c> file below the given files and directories (bin, obj and similar folders are skipped).</summary>
    public SourcePolicyReport CheckPaths(IEnumerable<string> paths)
    {
        List<string> files = [];
        foreach (string path in paths)
        {
            string fullPath = Path.GetFullPath(path);
            if (File.Exists(fullPath))
            {
                files.Add(fullPath);
            }
            else if (Directory.Exists(fullPath))
            {
                CollectSourceFiles(fullPath, files);
            }
        }

        files.Sort(StringComparer.Ordinal);

        List<SourceFinding> findings = [];
        int checkedFiles = 0;
        string? previous = null;
        foreach (string file in files)
        {
            if (string.Equals(file, previous, StringComparison.Ordinal))
            {
                continue;
            }

            previous = file;
            checkedFiles++;
            findings.AddRange(CheckText(_policy.ToRelativePath(file), File.ReadAllText(file)));
        }

        return new SourcePolicyReport(checkedFiles, findings);
    }

    /// <summary>Checks one source text. <paramref name="relativePath"/> is the root-relative path used for messages and for the allowed-file list.</summary>
    public IReadOnlyList<SourceFinding> CheckText(string relativePath, string text)
    {
        LexedSource source = CSharpLexer.Lex(text);
        List<SourceFinding> findings = [];
        CheckUnsafe(relativePath, source, findings);
        if (!_policy.IsOsBranchAllowed(relativePath))
        {
            CheckOsBranches(relativePath, source, findings);
        }

        findings.Sort(static (left, right) => left.Line.CompareTo(right.Line));
        return findings;
    }

    private static void CollectSourceFiles(string directory, List<string> files)
    {
        foreach (string file in Directory.EnumerateFiles(directory, "*.cs"))
        {
            files.Add(file);
        }

        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            if (!s_skippedDirectories.Contains(Path.GetFileName(child)))
            {
                CollectSourceFiles(child, files);
            }
        }
    }

    private static void CheckUnsafe(string path, LexedSource source, List<SourceFinding> findings)
    {
        IReadOnlyList<Token> tokens = source.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            if (!tokens[i].Is("unsafe"))
            {
                continue;
            }

            // The comment may precede the modifiers or the attribute lists of the declaration.
            int start = i;
            while (start > 0 && tokens[start - 1].Kind == TokenKind.Identifier && s_modifiers.Contains(tokens[start - 1].Text))
            {
                start--;
            }

            List<int> candidateLines = [tokens[start].Line];
            while (start > 0 && tokens[start - 1].Is("]"))
            {
                int open = FindMatchingOpenBracket(tokens, start - 1);
                if (open < 0)
                {
                    break;
                }

                start = open;
                candidateLines.Add(tokens[start].Line);
            }

            bool documented = false;
            foreach (int line in candidateLines)
            {
                if (HasSafetyCommentBefore(source, line))
                {
                    documented = true;
                    break;
                }
            }

            if (!documented)
            {
                findings.Add(new SourceFinding(path, tokens[i].Line, UnsafeMessage));
            }
        }
    }

    private static int FindMatchingOpenBracket(IReadOnlyList<Token> tokens, int closeIndex)
    {
        int depth = 0;
        for (int i = closeIndex; i >= 0; i--)
        {
            if (tokens[i].Is("]"))
            {
                depth++;
            }
            else if (tokens[i].Is("["))
            {
                depth--;
                if (depth == 0)
                {
                    return i;
                }
            }
        }

        return -1;
    }

    /// <summary>True when the lines directly above <paramref name="line"/> are a block of <c>//</c> comment lines of which one starts with <c>SAFETY:</c>.</summary>
    private static bool HasSafetyCommentBefore(LexedSource source, int line)
    {
        for (int current = line - 1; current >= 1; current--)
        {
            if (source.CodeLines.Contains(current) || !source.LineComments.TryGetValue(current, out string? comment))
            {
                return false;
            }

            if (comment.TrimStart().StartsWith(SafetyPrefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static void CheckOsBranches(string path, LexedSource source, List<SourceFinding> findings)
    {
        IReadOnlyList<Token> tokens = source.Tokens;
        for (int i = 0; i < tokens.Count; i++)
        {
            Token token = tokens[i];
            if (token.Kind != TokenKind.Identifier)
            {
                continue;
            }

            bool isOperatingSystem = token.Is("OperatingSystem");
            bool isRuntimeInformation = token.Is("RuntimeInformation");
            if (!isOperatingSystem && !isRuntimeInformation)
            {
                continue;
            }

            bool member = i + 2 < tokens.Count && tokens[i + 1].Is(".") && tokens[i + 2].Kind == TokenKind.Identifier;
            bool flagged = false;
            if (member && isOperatingSystem)
            {
                flagged = tokens[i + 2].Text.StartsWith("Is", StringComparison.Ordinal);
            }
            else if (member)
            {
                flagged = tokens[i + 2].Is("IsOSPlatform") || tokens[i + 2].Is("OSDescription");
            }
            else if (i + 1 < tokens.Count && tokens[i + 1].Is(";"))
            {
                flagged = IsUsingStaticDirective(tokens, i);
            }

            if (flagged)
            {
                findings.Add(new SourceFinding(path, token.Line, OsBranchMessage));
            }
        }
    }

    /// <summary>True for <c>using static System.OperatingSystem;</c>, which makes the unqualified <c>IsWindows()</c> possible.</summary>
    private static bool IsUsingStaticDirective(IReadOnlyList<Token> tokens, int typeIndex)
    {
        int i = typeIndex;
        while (i > 0 && !tokens[i - 1].Is(";") && !tokens[i - 1].Is("{") && !tokens[i - 1].Is("}"))
        {
            i--;
        }

        return i + 1 < tokens.Count && tokens[i].Is("using") && tokens[i + 1].Is("static");
    }
}
