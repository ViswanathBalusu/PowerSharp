// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace PowerSharp.Fuzz;

/// <summary>
/// How a stack trace is reduced to a <see cref="StackSignature"/>. The defaults are the choices of spec 36 section 6.7: frames are
/// normalized to method names within PowerSharp assemblies; the number of frames is this tool's own choice (spec 36 is silent on it).
/// </summary>
public sealed class StackSignatureOptions
{
    private readonly int _maxFrames = 5;
    private readonly int _fallbackFrames = 3;

    /// <summary>Gets the options of the repository: top five PowerSharp frames, the fuzz harness itself left out.</summary>
    public static StackSignatureOptions Default { get; } = new();

    /// <summary>
    /// Gets the number of innermost frames that make up the signature. Frames further out depend on how the parser was reached,
    /// not on where it failed, so they would split one defect into several findings.
    /// </summary>
    public int MaxFrames
    {
        get => _maxFrames;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxFrames = value;
        }
    }

    /// <summary>Gets the number of innermost frames used when no frame matches <see cref="IncludePrefixes"/>, for example a failure inside the base class library.</summary>
    public int FallbackFrames
    {
        get => _fallbackFrames;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _fallbackFrames = value;
        }
    }

    /// <summary>Gets the namespace prefixes of the normalized frames that count (spec 36 section 6.7: frames within PowerSharp assemblies).</summary>
    public IReadOnlyList<string> IncludePrefixes { get; init; } = ["PowerSharp."];

    /// <summary>
    /// Gets the namespace prefixes of normalized frames that never count. The harness and its targets sit between the engine and the
    /// library, so their frames are the same for every finding of a target and say nothing about the defect.
    /// </summary>
    public IReadOnlyList<string> ExcludePrefixes { get; init; } = ["PowerSharp.Fuzz."];
}

/// <summary>
/// The identity of a finding for de-duplication (FR-TST-214, spec 36 section 6.7): the kind of failure, the exception type and the
/// innermost PowerSharp frames, reduced to names that do not change between builds or runs.
/// </summary>
/// <remarks>
/// <para>
/// Normalization: only the method name of each frame is kept (no file, no line number, no parameters); generic arity and generic
/// arguments of types and methods are removed; the state machines of async methods and iterators and the closure classes of lambdas
/// and local functions are folded into the method that the source declares (<c>Ns.Type+&lt;RunAsync&gt;d__3.MoveNext</c> becomes
/// <c>Ns.Type.RunAsync</c>, a lambda in <c>Parse</c> becomes <c>Parse</c>, a local function <c>Local</c> in <c>Parse</c> becomes
/// <c>Parse.Local</c>); nested types are written with dots; frames that follow each other with the same name are collapsed
/// (a lambda and its enclosing method, direct recursion). Messages are never part of the signature, because they carry values.
/// </para>
/// <para>
/// The text form (<see cref="Text"/>) is the content of <c>stack.txt</c> of SR-TST-006; <see cref="Hash"/> names the finding folder.
/// </para>
/// </remarks>
public sealed class StackSignature : IEquatable<StackSignature>
{
    /// <summary>The number of lowercase hexadecimal characters of <see cref="Hash"/>: 64 bits of SHA-256.</summary>
    public const int HashLength = 16;

    private const string KindPrefix = "kind: ";
    private const string ExceptionPrefix = "exception: ";
    private const string FramePrefix = "at ";
    private const string NoException = "-";

    private StackSignature(FindingKind kind, string? exceptionType, IReadOnlyList<string> frames)
    {
        Kind = kind;
        ExceptionType = exceptionType;
        Frames = frames;

        StringBuilder text = new();
        text.Append(KindPrefix).Append(kind.ToString()).Append('\n');
        text.Append(ExceptionPrefix).Append(exceptionType ?? NoException).Append('\n');
        foreach (string frame in frames)
        {
            text.Append(FramePrefix).Append(frame).Append('\n');
        }

        Text = text.ToString();
        Hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Text)))[..HashLength];
    }

    /// <summary>Gets the kind of failure.</summary>
    public FindingKind Kind { get; }

    /// <summary>Gets the normalized full name of the exception type, or <see langword="null"/> when the failure is not an exception (a hang, a crash, a difference between runs).</summary>
    public string? ExceptionType { get; }

    /// <summary>Gets the normalized frames, innermost first, as <c>Namespace.Type.Method</c>.</summary>
    public IReadOnlyList<string> Frames { get; }

    /// <summary>Gets the canonical text, the content of <c>stack.txt</c>: the kind, the exception type and one <c>at</c> line per frame, with <c>\n</c> line ends.</summary>
    public string Text { get; }

    /// <summary>Gets the first <see cref="HashLength"/> lowercase hexadecimal characters of the SHA-256 of <see cref="Text"/>; the name of the finding folder.</summary>
    public string Hash { get; }

    /// <summary>
    /// Builds the signature of an exception from the frames of its stack trace. A <see cref="TargetInvocationException"/> and an
    /// <see cref="AggregateException"/> with one inner exception stand for that inner exception.
    /// </summary>
    /// <param name="kind">The kind of failure.</param>
    /// <param name="exception">The exception.</param>
    /// <param name="options">The reduction rules, or <see langword="null"/> for <see cref="StackSignatureOptions.Default"/>.</param>
    /// <returns>The signature.</returns>
    public static StackSignature Create(FindingKind kind, Exception exception, StackSignatureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        Exception root = Unwrap(exception);
        return Build(kind, NormalizeTypeName(root.GetType().FullName ?? root.GetType().Name), FramesOf(root), options);
    }

    /// <summary>
    /// Builds a signature from the text of a stack trace in the invariant English format of <see cref="Exception.StackTrace"/>
    /// (<c>   at Ns.Type.Method(Int32 x) in File.cs:line 12</c>), for failures that were seen from outside the process: a crash, a
    /// hang that the watchdog sampled. Lines that are not frames are ignored.
    /// </summary>
    /// <param name="kind">The kind of failure.</param>
    /// <param name="exceptionType">The full name of the exception type, or <see langword="null"/> when there is none.</param>
    /// <param name="stackTrace">The stack trace text, or <see langword="null"/> when none was captured.</param>
    /// <param name="options">The reduction rules, or <see langword="null"/> for <see cref="StackSignatureOptions.Default"/>.</param>
    /// <returns>The signature.</returns>
    public static StackSignature FromStackTraceText(FindingKind kind, string? exceptionType, string? stackTrace, StackSignatureOptions? options = null)
    {
        List<(string Type, string Method)> methods = [];
        if (stackTrace is not null)
        {
            foreach (string line in stackTrace.Split('\n'))
            {
                if (TryParseFrameLine(line, out string type, out string method))
                {
                    methods.Add((type, method));
                }
            }
        }

        return Build(kind, exceptionType is null ? null : NormalizeTypeName(exceptionType), methods, options);
    }

    /// <summary>Reads the text form back (the content of <c>stack.txt</c>).</summary>
    /// <param name="text">The text written by <see cref="Text"/>.</param>
    /// <returns>The signature; its <see cref="Text"/> and <see cref="Hash"/> equal those of the signature that was written.</returns>
    /// <exception cref="FormatException">The text is not in the format of <see cref="Text"/>.</exception>
    public static StackSignature Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string[] lines = text.Split('\n');
        if (lines.Length < 3
            || !lines[0].StartsWith(KindPrefix, StringComparison.Ordinal)
            || !Enum.TryParse(lines[0][KindPrefix.Length..], ignoreCase: false, out FindingKind kind)
            || !Enum.IsDefined(kind)
            || !lines[1].StartsWith(ExceptionPrefix, StringComparison.Ordinal))
        {
            throw new FormatException("A stack signature starts with the lines 'kind: <kind>' and 'exception: <type or ->'.");
        }

        string exception = lines[1][ExceptionPrefix.Length..];
        List<string> frames = [];
        for (int i = 2; i < lines.Length; i++)
        {
            if (lines[i].Length == 0 && i == lines.Length - 1)
            {
                break;
            }

            if (!lines[i].StartsWith(FramePrefix, StringComparison.Ordinal) || lines[i].Length == FramePrefix.Length)
            {
                throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"Line {i + 1} of a stack signature must be 'at <frame>'."));
            }

            frames.Add(lines[i][FramePrefix.Length..]);
        }

        StackSignature signature = new(kind, exception == NoException ? null : exception, frames);
        if (!string.Equals(signature.Text, text, StringComparison.Ordinal))
        {
            throw new FormatException("The text is not the canonical form of a stack signature (line ends must be '\\n' and the final line must end with one).");
        }

        return signature;
    }

    /// <inheritdoc />
    public bool Equals(StackSignature? other)
    {
        return other is not null && string.Equals(Text, other.Text, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return Equals(obj as StackSignature);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return string.GetHashCode(Text, StringComparison.Ordinal);
    }

    /// <summary>Returns <see cref="Text"/>.</summary>
    /// <returns>The canonical text.</returns>
    public override string ToString()
    {
        return Text;
    }

    /// <summary>The exception that stands for <paramref name="exception"/>: the inner exception of a reflection or task wrapper.</summary>
    internal static Exception Unwrap(Exception exception)
    {
        Exception current = exception;
        while (true)
        {
            if (current is TargetInvocationException { InnerException: { } inner })
            {
                current = inner;
            }
            else if (current is AggregateException { InnerExceptions.Count: 1 } aggregate)
            {
                current = aggregate.InnerExceptions[0];
            }
            else
            {
                return current;
            }
        }
    }

    /// <summary>Removes generic arity and arguments from a type name and writes nested types with dots (<c>Ns.Outer`1+Inner</c> becomes <c>Ns.Outer.Inner</c>).</summary>
    internal static string NormalizeTypeName(string typeName)
    {
        return RemoveGenericNoise(typeName).Replace('+', '.');
    }

    /// <summary>
    /// Normalizes one frame to <c>Namespace.Type.Method</c> (see the remarks of <see cref="StackSignature"/>).
    /// </summary>
    /// <param name="typeName">The declaring type as <see cref="Type.FullName"/> writes it (nested types joined by <c>+</c>).</param>
    /// <param name="methodName">The method name as the metadata has it, including compiler-generated names such as <c>&lt;Parse&gt;b__3_0</c>.</param>
    /// <returns>The normalized name, or <see langword="null"/> when nothing of the type remains.</returns>
    internal static string? NormalizeFrame(string typeName, string methodName)
    {
        List<string> kept = [];
        string? implied = null;
        foreach (string segment in RemoveGenericNoise(typeName).Split('+'))
        {
            if (segment.StartsWith("<>", StringComparison.Ordinal))
            {
                // Closure classes, call-site caches and anonymous types carry no source name.
                continue;
            }

            if (segment.StartsWith('<'))
            {
                // The state machine of an async method or iterator: its source method is the member.
                implied = CleanMember(segment);
                continue;
            }

            if (segment.Length > 0)
            {
                kept.Add(segment);
            }
        }

        if (kept.Count == 0)
        {
            return null;
        }

        string member = implied ?? CleanMember(RemoveGenericNoise(methodName));
        return string.Concat(string.Join('.', kept), ".", member);
    }

    /// <summary>The name that the source gave a compiler-generated member: <c>&lt;Parse&gt;b__3_0</c> is <c>Parse</c>, <c>&lt;Parse&gt;g__Local|3_0</c> is <c>Parse.Local</c>.</summary>
    private static string CleanMember(string name)
    {
        if (name.Length == 0 || name[0] != '<')
        {
            return name;
        }

        int depth = 0;
        for (int i = 0; i < name.Length; i++)
        {
            if (name[i] == '<')
            {
                depth++;
            }
            else if (name[i] == '>' && --depth == 0)
            {
                string inner = CleanMember(name[1..i]);
                string rest = name[(i + 1)..];
                if (rest.StartsWith("g__", StringComparison.Ordinal))
                {
                    int bar = rest.IndexOf('|', StringComparison.Ordinal);
                    string local = bar < 0 ? rest[3..] : rest[3..bar];
                    return local.Length == 0 ? inner : string.Concat(inner, ".", local);
                }

                return inner;
            }
        }

        return name;
    }

    /// <summary>Removes bracketed generic arguments (<c>[[System.Int32, ...]]</c>, <c>[T]</c>) and arity markers (<c>`1</c>).</summary>
    private static string RemoveGenericNoise(string name)
    {
        if (name.AsSpan().IndexOfAny('[', '`') < 0)
        {
            return name;
        }

        StringBuilder result = new(name.Length);
        int depth = 0;
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '[')
            {
                depth++;
            }
            else if (c == ']')
            {
                if (depth > 0)
                {
                    depth--;
                }
            }
            else if (depth == 0)
            {
                if (c == '`')
                {
                    while (i + 1 < name.Length && char.IsAsciiDigit(name[i + 1]))
                    {
                        i++;
                    }
                }
                else
                {
                    result.Append(c);
                }
            }
        }

        return result.ToString();
    }

    private static IEnumerable<(string Type, string Method)> FramesOf(Exception exception)
    {
        StackTrace trace = new(exception, fNeedFileInfo: false);
        foreach (StackFrame frame in trace.GetFrames())
        {
            MethodBase? method = frame.GetMethod();
            if (method?.DeclaringType is { } type)
            {
                yield return (type.FullName ?? type.Name, method.Name);
            }
        }
    }

    /// <summary>Reads one line of the text of a stack trace; false when it is not a frame.</summary>
    private static bool TryParseFrameLine(string line, out string typeName, out string methodName)
    {
        typeName = string.Empty;
        methodName = string.Empty;

        string text = line.Trim();
        if (!text.StartsWith("at ", StringComparison.Ordinal))
        {
            return false;
        }

        text = text[3..];
        if (text.StartsWith("async ", StringComparison.Ordinal))
        {
            text = text[6..];
        }

        // The name ends at the first '(' outside brackets: the parameters, file and line follow.
        int depth = 0;
        int paren = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '[')
            {
                depth++;
            }
            else if (text[i] == ']')
            {
                depth--;
            }
            else if (text[i] == '(' && depth == 0)
            {
                paren = i;
                break;
            }
        }

        if (paren <= 0)
        {
            return false;
        }

        string name = RemoveGenericNoise(text[..paren]).Trim();
        int dot = name.LastIndexOf('.');
        if (dot > 0 && name[dot - 1] == '.')
        {
            // A constructor: Ns.Type..ctor and Ns.Type..cctor.
            dot--;
        }

        if (dot <= 0 || dot == name.Length - 1)
        {
            return false;
        }

        typeName = name[..dot];
        methodName = name[(dot + 1)..];
        return true;
    }

    private static StackSignature Build(FindingKind kind, string? exceptionType, IEnumerable<(string Type, string Method)> methods, StackSignatureOptions? options)
    {
        StackSignatureOptions rules = options ?? StackSignatureOptions.Default;

        List<string> all = [];
        foreach ((string type, string method) in methods)
        {
            string? name = NormalizeFrame(type, method);
            if (name is not null && !HasPrefix(name, rules.ExcludePrefixes))
            {
                all.Add(name);
            }
        }

        List<string> chosen = [.. all.Where(name => HasPrefix(name, rules.IncludePrefixes))];
        int limit = rules.MaxFrames;
        if (chosen.Count == 0)
        {
            chosen = all;
            limit = rules.FallbackFrames;
        }

        List<string> frames = [];
        foreach (string name in chosen)
        {
            if (frames.Count > 0 && string.Equals(frames[^1], name, StringComparison.Ordinal))
            {
                continue;
            }

            frames.Add(name);
            if (frames.Count == limit)
            {
                break;
            }
        }

        return new StackSignature(kind, exceptionType, frames);
    }

    private static bool HasPrefix(string name, IReadOnlyList<string> prefixes)
    {
        foreach (string prefix in prefixes)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
