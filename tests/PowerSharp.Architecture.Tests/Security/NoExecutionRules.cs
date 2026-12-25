// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// The rules of code that reads documents with macros and objects and must not run anything: it starts no process, uses no network, COM or OLE API, imports no
/// native library, generates or loads no code and opens no file of its own. They are decided on the source with comments and string contents masked.
/// </summary>
internal static class NoExecutionRules
{
    private static readonly (string Name, Regex Pattern)[] s_rules =
    [
        ("process", Pattern(@"\bnew\s+Process\b|\bProcess\s*\.\s*(?:Start|Get\w+|EnterDebugMode)\b|\bProcessStartInfo\b|\bDiagnostics\s*\.\s*Process\b|\bShellExecute\w*\b|\bCreateProcess\w*\b|\bWinExec\b")),
        ("network", Pattern(@"\bSystem\s*\.\s*Net\b|\b(?:Http(?:Client|MessageHandler|ClientHandler|WebRequest|Listener)|SocketsHttpHandler|WebRequest|WebClient|FtpWebRequest|Tcp(?:Client|Listener)|UdpClient|Socket|NetworkStream|ClientWebSocket|Dns)\b|\bXml(?:Url|Secure)Resolver\b")),
        ("com", Pattern(@"\bCom(?:Import|Visible)(?:Attribute)?\b|\bMarshal\s*\.\s*(?:GetActiveObject|BindToMoniker|\w*(?:IUnknown|ComObject|NativeVariant|ComInterface)\w*)|\bGetTypeFrom(?:ProgID|CLSID)\b|\bInteropServices\s*\.\s*Com\w*|\bComWrappers\b|\bCo(?:CreateInstance|Initialize)\w*\b|\bOle(?:Initialize|Create|Load|Run)\w*\b\s*\(")),
        ("native", Pattern(@"\b(?:DllImport|LibraryImport)(?:Attribute)?\b|\bNativeLibrary\b|\bunsafe\b")),
        ("code", Pattern(@"\bAssembly\s*\.\s*(?:UnsafeLoad|Load)\w*\b|\bAssemblyLoadContext\b|\bActivator\s*\.\s*CreateInstance\w*\b|\bReflection\s*\.\s*Emit\b|\bDynamicMethod\b|\b(?:Assembly|Type|Method)Builder\b|\bILGenerator\b|\bdynamic\b|\bCodeAnalysis\s*\.\s*CSharp\b|\bCSharpCompilation\b|\bCodeDomProvider\b|\bExpression\s*\.\s*Lambda\b|\bInvokeMember\b")),
        // Dispose is the method of an object that a property named File gives, not one of the class File.
        ("file", Pattern(@"\b(?:File|Directory|FileInfo|DirectoryInfo)\s*\.\s*(?!Dispose\b)\w+\s*\(|\bnew\s+(?:FileStream|FileInfo|DirectoryInfo)\b")),
    ];

    /// <summary>Checks one source file.</summary>
    /// <param name="path">The path that the messages name.</param>
    /// <param name="text">The source.</param>
    /// <returns>One message for each use: path, line, rule and what was found.</returns>
    internal static IEnumerable<string> Check(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        return s_rules.SelectMany(rule => rule.Pattern.Matches(code).Select(match => $"{path}:{CodeMasker.LineOf(text, match.Index)}: {rule.Name}: '{match.Value.Trim()}'"));
    }

    private static Regex Pattern(string pattern)
    {
        return new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(5));
    }
}
