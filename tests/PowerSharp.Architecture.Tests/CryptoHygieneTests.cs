// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Architecture.Tests.Security;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// The constant-time and zeroization rules of FR-SEC-232 (T32.13.02) over the security sources (the folders <c>Security</c> and <c>Crypto</c> under
/// <c>src/</c>): byte buffers are never compared with <c>SequenceEqual</c>, <c>==</c> or <c>Equals</c>; a buffer that holds a secret, told by its
/// name or by <c>[SensitiveBuffer]</c>, is cleared on every path, that is in a <c>finally</c> block, unless its ownership is handed on.
/// </summary>
/// <remarks>
/// The check reads masked source text, not a syntax tree: it sees declarations of <c>byte[]</c>, <c>char[]</c> and their spans with the type
/// written out. A secret in a <c>var</c> or under an unrelated name is not seen, which is what <c>[SensitiveBuffer]</c> and review are for.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-232")]
public sealed class CryptoHygieneTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    private static readonly Regex s_byteDeclaration = new(
        @"(?<![\w.<])(?:(?:ReadOnly)?Span<(?:byte|char)>\??|(?:byte|char)\[\]\??|ImmutableArray<byte>\??)\s+(?<name>\w+)(?<after>\s*[=;,)])",
        RegexOptions.CultureInvariant,
        s_timeout);

    private static readonly Regex s_secretName = new(
        @"^_?(password(Bytes)?|secret\w*|key|\w*[a-z]Key|iteratedHash|verifierInput|verifierHash|keyValue|derived\w*)$",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        s_timeout);

    private static readonly Regex s_publicName = new(
        @"encrypted|salt|blockKey|public|^keyValue$_never",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase,
        s_timeout);

    private static readonly Regex s_marked = new(
        @"\[SensitiveBuffer\][^;=]*?\s(?<name>\w+)\s*[;=]",
        RegexOptions.CultureInvariant,
        s_timeout);

    private static readonly Regex s_sequence = new(@"\b(SequenceEqual|SequenceCompareTo)\b", RegexOptions.CultureInvariant, s_timeout);

    // Comparisons of public data, each with the reason it is not a secret. An entry that matches nothing fails the test.
    private static readonly (string File, string Text, string Reason)[] s_publicData =
    [
        ("src/PowerSharp.Export.Pdf/Security/PermissionPolicy.cs", "userPart.SequenceEqual(ownerPart)", "two passwords of the caller, not a verifier"),
        ("src/PowerSharp/Security/Signatures/SignatureVerifier.cs", "SubjectName.RawData.AsSpan().SequenceEqual(other.IssuerName.RawData)", "certificate names"),
        ("src/PowerSharp/Security/Signatures/SignatureVerifier.cs", "IssuerName.RawData.AsSpan().SequenceEqual(candidate.SubjectName.RawData)", "certificate names"),
    ];

    private static IEnumerable<(string Path, string Text)> SecuritySources()
    {
        string root = RepositoryReader.Root;
        foreach (string path in SourceScans.EnumerateCSharpFiles(root, "src"))
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.Contains("/Security/", StringComparison.Ordinal) || normalized.Contains("/Crypto/", StringComparison.Ordinal))
            {
                yield return (normalized, File.ReadAllText(System.IO.Path.Combine(root, path)));
            }
        }
    }

    private static int LineOf(string code, int index)
    {
        return code.AsSpan(0, index).Count('\n') + 1;
    }

    private static string LineText(string code, int index)
    {
        int start = code.LastIndexOf('\n', index) + 1;
        int end = code.IndexOf('\n', index);
        return code[start..(end < 0 ? code.Length : end)];
    }

    private static List<string> CheckComparisons(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<string> violations = [];
        foreach (Match match in s_sequence.Matches(code))
        {
            string line = LineText(code, match.Index);
            if (!s_publicData.Any(entry => entry.File == path && line.Contains(entry.Text, StringComparison.Ordinal)))
            {
                violations.Add($"{path}:{LineOf(code, match.Index)}: {match.Value}; compare secrets, hashes and MACs with CryptographicOperations.FixedTimeEquals.");
            }
        }

        List<(int Start, int End, bool IsType)> blocks = Blocks(code);
        foreach (Match declaration in s_byteDeclaration.Matches(code))
        {
            if (declaration.Value.Contains("char", StringComparison.Ordinal))
            {
                continue;
            }

            // The name means this buffer only inside the method that declares it; a field means it in the whole file.
            string name = declaration.Groups["name"].Value;
            (int Start, int End, bool IsType) member = MemberOf(blocks, declaration.Index);
            if (member.End == 0 && declaration.Groups["after"].Value.Trim() is "," or ")")
            {
                // A parameter names the buffer in the body that follows.
                member = blocks.Where(b => !b.IsType && b.Start > declaration.Index).OrderBy(static b => b.Start).FirstOrDefault();
            }
            int from = member.End == 0 ? 0 : code.LastIndexOfAny([';', '{', '}'], member.Start - 1) + 1;
            int to = member.End == 0 ? code.Length : member.End;
            var compare = new Regex(
                @"(?<![\w.])" + name + @"(\.AsSpan\(\))?\s*(==|!=)(?!\s*(null|default)\b)|(==|!=)\s*" + name + @"\b(?!\s*[.\[?(])|(?<![\w.])" + name + @"(\.AsSpan\(\))?\.Equals\(",
                RegexOptions.CultureInvariant,
                s_timeout);
            foreach (Match match in compare.Matches(code[..to], from))
            {
                if (!Regex.IsMatch(LineText(code, match.Index), @"\b(null|default)\s*(==|!=)", RegexOptions.CultureInvariant, s_timeout))
                {
                    violations.Add($"{path}:{LineOf(code, match.Index)}: compares the buffer '{name}' with an operator or Equals.");
                }
            }
        }

        return violations;
    }

    /// <summary>The blocks of braces of masked code: start, end and whether the block is the body of a type.</summary>
    private static List<(int Start, int End, bool IsType)> Blocks(string code)
    {
        List<(int, int, bool)> blocks = [];
        Stack<int> open = new();
        for (int i = 0; i < code.Length; i++)
        {
            if (code[i] == '{')
            {
                open.Push(i);
            }
            else if (code[i] == '}' && open.Count > 0)
            {
                int start = open.Pop();
                int header = start == 0 ? 0 : code.LastIndexOfAny([';', '{', '}'], start - 1) + 1;
                bool isType = Regex.IsMatch(code[header..start], @"\b(class|struct|record|interface|namespace)\b(?!\s*\()", RegexOptions.CultureInvariant, s_timeout);
                blocks.Add((start, i, isType));
            }
        }

        return blocks;
    }

    // The outermost block around a position that is not a type or namespace: the method or accessor; default for a member declaration.
    private static (int Start, int End, bool IsType) MemberOf(List<(int Start, int End, bool IsType)> blocks, int index)
    {
        return blocks.Where(b => !b.IsType && b.Start < index && b.End > index).OrderBy(static b => b.Start).FirstOrDefault();
    }

    private static List<string> CheckClearing(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        List<(int Start, int End, bool IsType)> blocks = Blocks(code);
        List<string> violations = [];
        HashSet<string> marked = [.. s_marked.Matches(code).Select(static m => m.Groups["name"].Value)];
        foreach (string name in marked)
        {
            if (!Clears(code, name))
            {
                violations.Add($"{path}: the [SensitiveBuffer] field '{name}' is never cleared.");
            }
        }

        foreach (Match match in s_byteDeclaration.Matches(code))
        {
            string name = match.Groups["name"].Value;
            string after = match.Groups["after"].Value.Trim();

            // A parameter belongs to the caller.
            if (after is "," or ")" || !s_secretName.IsMatch(name) || s_publicName.IsMatch(name))
            {
                continue;
            }

            // A property that returns a view, or an optional parameter.
            string rest = code[match.Index..Math.Min(code.Length, match.Index + match.Length + 12)];
            if (Regex.IsMatch(rest, @"\s=>|=\s*default\s*[,)]", RegexOptions.CultureInvariant, s_timeout))
            {
                continue;
            }

            (int Start, int End, bool IsType) member = MemberOf(blocks, match.Index);
            if (member.End == 0)
            {
                // A field (or property): the declaring type clears it, normally in Dispose.
                if (!Clears(code, name))
                {
                    violations.Add($"{path}:{LineOf(code, match.Index)}: the field '{name}' holds a secret and is never cleared.");
                }

                continue;
            }

            string initializer = after == "=" ? code[match.Index..code.IndexOf(';', match.Index)] : string.Empty;

            // A reference to a field that the type owns and clears.
            if (Regex.IsMatch(initializer, @"\b(Volatile\.Read|Interlocked\.Exchange)\(\s*ref\s+_|\b(GetStartKey|GetGcmKey)\(", RegexOptions.CultureInvariant, s_timeout))
            {
                continue;
            }

            // A view of another buffer is cleared with that buffer.
            if (after == "=" && !Regex.IsMatch(initializer, @"stackalloc|new (byte|char)\[|=\s*null\s*$|\w\(", RegexOptions.CultureInvariant, s_timeout))
            {
                continue;
            }

            if (Regex.IsMatch(initializer, @"\.(AsSpan|Slice)\(", RegexOptions.CultureInvariant, s_timeout) && !initializer.Contains(".ToArray", StringComparison.Ordinal))
            {
                continue;
            }

            string body = code[member.Start..member.End];
            bool clearedInFinally = blocks.Any(b => b.Start > member.Start && b.End < member.End
                && Regex.IsMatch(code[Math.Max(0, b.Start - 40)..b.Start], @"\bfinally\s*$", RegexOptions.CultureInvariant, s_timeout)
                && Clears(code[b.Start..b.End], name));
            bool handedOn = Regex.IsMatch(
                body,
                @"return\s+" + name + @"\s*;|(?<![\w.])_\w+\s*=\s*" + name + @"\s*;|new\s+\w+\([^;]*?(?<![\w.])" + name + @"\s*[,)]",
                RegexOptions.CultureInvariant,
                s_timeout);
            if (!clearedInFinally && !handedOn)
            {
                violations.Add($"{path}:{LineOf(code, match.Index)}: the buffer '{name}' holds a secret and is not cleared in a finally block.");
            }
        }

        return violations;
    }

    // The buffer itself, or the local that takes it over to clear it (pattern variable or exchange of the field).
    private static bool Clears(string code, string name)
    {
        foreach (Match alias in Regex.Matches(code, @"(?<![\w.])" + name + @"\s+is\s+\{\s*\}\s+(\w+)|(\w+)\s*=\s*Interlocked\.Exchange\(\s*ref\s+" + name + @"\b", RegexOptions.CultureInvariant, s_timeout))
        {
            if (ClearsDirectly(code, alias.Groups[1].Success ? alias.Groups[1].Value : alias.Groups[2].Value))
            {
                return true;
            }
        }

        return ClearsDirectly(code, name);
    }

    private static bool ClearsDirectly(string code, string name)
    {
        return Regex.IsMatch(code, @"\b(ZeroMemory|Clear)\(\s*(MemoryMarshal\.AsBytes\()?\s*" + name + @"\b|(?<![\w.])" + name + @"(\.AsSpan\([^()]*\))?\??\.Clear\(\)", RegexOptions.CultureInvariant, s_timeout);
    }

    private static void AssertNone(IReadOnlyList<string> violations)
    {
        Assert.IsEmpty(violations, Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void SecuritySources_CompareInConstantTimeAndClearSecrets()
    {
        List<string> violations = [];
        List<string> paths = [];
        foreach ((string path, string text) in SecuritySources())
        {
            paths.Add(path);
            violations.AddRange(CheckComparisons(path, text));
            violations.AddRange(CheckClearing(path, text));
        }

        Assert.IsTrue(paths.Contains("src/PowerSharp/Security/Encryption/AgileKeyDerivation.cs"), "The scan no longer sees the key derivation.");
        foreach ((string file, string expected, _) in s_publicData)
        {
            Assert.Contains(expected, File.ReadAllText(System.IO.Path.Combine(RepositoryReader.Root, file)), "A stale public-data entry.");
        }

        AssertNone(violations);
    }

    [TestMethod]
    [DataRow("class C { void M(byte[] mac, byte[] other) { if (mac.AsSpan().SequenceEqual(other)) { } } }")]
    [DataRow("class C { bool M(byte[] mac, byte[] other) { return mac == other; } }")]
    [DataRow("class C { bool M(ReadOnlySpan<byte> mac, ReadOnlySpan<byte> other) { return mac != other; } }")]
    [DataRow("class C { bool M(byte[] mac, object other) { return mac.Equals(other); } }")]
    public void BadComparisons_AreFound(string code)
    {
        Assert.IsNotEmpty(CheckComparisons("p.cs", code));
    }

    [TestMethod]
    [DataRow("class C { void M() { byte[] packageKey = Make(); Use(packageKey); } }")]
    [DataRow("class C { void M() { byte[] key = new byte[32]; Use(key); CryptographicOperations.ZeroMemory(key); } }")]
    [DataRow("class C { void M() { Span<byte> iteratedHash = stackalloc byte[64]; try { Use(iteratedHash); } catch { CryptographicOperations.ZeroMemory(iteratedHash); } } }")]
    [DataRow("class C { private byte[]? _hmacKey; void M() { } }")]
    [DataRow("class C { private byte[]? _packageKey; void M() { if (_packageKey is { } k) { Use(k); } } }")]
    [DataRow("class C { [SensitiveBuffer] private byte[] _state = []; void M() { } }")]
    public void UnclearedSecrets_AreFound(string code)
    {
        Assert.IsNotEmpty(CheckClearing("p.cs", code));
    }

    [TestMethod]
    [DataRow("class C { void M() { byte[] key = Make(); try { Use(key); } finally { CryptographicOperations.ZeroMemory(key); } } }")]
    [DataRow("class C { byte[] M() { byte[] derived = Make(); return derived; } void N(byte[] key) { Use(key); } }")]
    [DataRow("class C { private byte[]? _hmacKey; void Dispose() { CryptographicOperations.ZeroMemory(_hmacKey); } }")]
    [DataRow("class C { void M(byte[] mac) { if (mac == null || mac.Length != 3) { } } }")]
    [DataRow("class C { void M(byte[] mac) { } void N(int mac) { if (mac == 3) { } } }")]
    [DataRow("class C { private byte[]? _packageKey; void Dispose() { if (_packageKey is { } k) { CryptographicOperations.ZeroMemory(k); } } }")]
    [DataRow("class C { void M(byte[] salt) { byte[] saltKey = Make(); byte[] encryptedKey = Make(); } }")]
    public void CompliantCode_Passes(string code)
    {
        AssertNone([.. CheckComparisons("p.cs", code), .. CheckClearing("p.cs", code)]);
    }
}
