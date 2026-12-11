// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>
/// TR-AIS-001: no test calls a live model. The checks find the ways in which a test project could: a package reference to the SDK of a
/// model service (in the project file, in the central package versions, or anywhere in the resolved graph of the lock file), a type that
/// implements <c>IChatClient</c> or <c>IEmbeddingGenerator</c> on top of <c>HttpClient</c> or a socket (in source and in compiled assemblies), and a reference to
/// the SDK's assembly. Every method is a pure function of a path and a text (or <see cref="MetadataFacts"/>) and returns one message per violation.
/// </summary>
internal static partial class LiveModelScans
{
    /// <summary>
    /// Package IDs that are clients of model services, compared case-insensitively as prefixes. A test project may not reference
    /// them, directly or transitively. The generic abstractions (<c>Microsoft.Extensions.AI.Abstractions</c>, <c>Microsoft.Extensions.AI</c>,
    /// <c>Microsoft.Extensions.AI.Evaluation*</c>) are not on the list: they contain no network client.
    /// </summary>
    private static readonly string[] s_bannedPackagePrefixes =
    [
        "OpenAI",
        "Azure.AI.OpenAI",
        "Azure.AI.Inference",
        "Azure.AI.Projects",
        "Azure.AI.Agents",
        "Azure.AI.Foundry",
        "Anthropic",
        "Microsoft.Extensions.AI.OpenAI",
        "Microsoft.Extensions.AI.AzureAIInference",
        "Microsoft.Extensions.AI.Ollama",
        "Microsoft.Extensions.AI.Anthropic",
        "Microsoft.Agents.AI.OpenAI",
        "Microsoft.SemanticKernel.Connectors",
        "Ollama",
        "Mistral",
        "Cohere",
        "Groq",
        "Betalgo",
        "LangChain",
        "Google.GenerativeAI",
        "Google.Cloud.AIPlatform",
        "Mscc.GenerativeAI",
        "GeminiDotnet",
        "AWSSDK.BedrockRuntime",
        "Amazon.Bedrock",
    ];

    private static readonly string[] s_chatClientTypes =
    [
        "Microsoft.Extensions.AI.IChatClient",
        "Microsoft.Extensions.AI.DelegatingChatClient",
        "Microsoft.Extensions.AI.IEmbeddingGenerator`2",
        "Microsoft.Extensions.AI.DelegatingEmbeddingGenerator`2",
    ];

    private static readonly string[] s_networkTypePrefixes =
    [
        "System.Net.Http.HttpClient",
        "System.Net.Http.HttpMessageHandler",
        "System.Net.Http.HttpMessageInvoker",
        "System.Net.Http.SocketsHttpHandler",
        "System.Net.Http.DelegatingHandler",
        "System.Net.WebSockets.",
        "System.Net.Sockets.",
        "System.Net.WebClient",
        "System.Net.WebRequest",
        "System.Net.HttpWebRequest",
    ];

    /// <summary>Gets whether a package ID is the client of a model service.</summary>
    /// <param name="packageId">The package ID.</param>
    /// <returns><see langword="true"/> when a test project must not reference it.</returns>
    public static bool IsLiveModelPackage(string packageId)
    {
        return s_bannedPackagePrefixes.Any(prefix => packageId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Checks the package references of a project file (<c>PackageReference</c> and <c>PackageVersion</c> items).</summary>
    /// <param name="path">The path shown in messages.</param>
    /// <param name="xml">The project or props file text.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckProjectFile(string path, string xml)
    {
        var document = XDocument.Parse(xml);
        return
        [
            .. document.Descendants()
                .Where(static element => element.Name.LocalName is "PackageReference" or "PackageVersion" or "GlobalPackageReference")
                .Select(static element => (string?)element.Attribute("Include") ?? (string?)element.Attribute("Update") ?? string.Empty)
                .Where(IsLiveModelPackage)
                .Select(package => $"{path} references the package {package}, a client of a model service. Tests use the ScriptedChatClient and ScriptedEmbeddingGenerator of PowerSharp.Ai.TestKit and recorded responses; no test may call a live model (TR-AIS-001)."),
        ];
    }

    /// <summary>Checks the resolved dependency graph of a <c>packages.lock.json</c>, which includes transitive packages.</summary>
    /// <param name="path">The path shown in messages.</param>
    /// <param name="json">The lock file text.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckLockFile(string path, string json)
    {
        using var document = JsonDocument.Parse(json);
        List<string> violations = [];
        if (document.RootElement.TryGetProperty("dependencies", out JsonElement frameworks))
        {
            foreach (JsonProperty framework in frameworks.EnumerateObject())
            {
                foreach (JsonProperty package in framework.Value.EnumerateObject().Where(static package => IsLiveModelPackage(package.Name)))
                {
                    violations.Add($"{path} resolves the package {package.Name} for {framework.Name}, a client of a model service (possibly through another package). No test may call a live model (TR-AIS-001).");
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// Checks the text of a C# file: a type that implements or derives from a chat client or embedding generator type must not be written over
    /// <c>HttpClient</c>, a message handler or a socket. The check is per file, because a client that talks to the network has to name one of those types.
    /// </summary>
    /// <param name="path">The path shown in messages.</param>
    /// <param name="text">The file text.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckSource(string path, string text)
    {
        string code = CodeMasker.Mask(text);
        Match[] clients = [.. ChatClientDeclaration().Matches(code).Cast<Match>()];
        if (clients.Length == 0)
        {
            return [];
        }

        Match? network = NetworkUse().Match(code);
        if (!network.Success)
        {
            return [];
        }

        return
        [
            .. clients.Select(client => $"{path}:{CodeMasker.LineOf(text, client.Index)}: {client.Groups["name"].Value} implements a chat client or embedding generator in a file that uses {network.Value.Trim()}, so it can call a live model (TR-AIS-001). Replay recorded responses with the ScriptedChatClient instead."),
        ];
    }

    /// <summary>
    /// Checks a compiled assembly: it must not reference the assembly of a model service SDK, and when it defines a chat client or embedding
    /// generator type it must not refer to <c>HttpClient</c>, a message handler or a socket type.
    /// </summary>
    /// <param name="facts">The assembly.</param>
    /// <returns>The violations.</returns>
    public static IReadOnlyList<string> CheckAssembly(MetadataFacts facts)
    {
        List<string> violations = [];
        foreach (string reference in facts.AssemblyReferences.Where(IsLiveModelPackage))
        {
            violations.Add($"{facts.AssemblyName} references the assembly {reference}, the client of a model service (TR-AIS-001).");
        }

        string[] clients = [.. facts.DefinedTypes.Where(static type => type.BaseTypes.Any(static baseType => s_chatClientTypes.Contains(baseType, StringComparer.Ordinal))).Select(static type => type.FullName)];
        if (clients.Length > 0)
        {
            string[] network = [.. facts.TypeReferences.Select(static type => type.FullName).Where(static name => s_networkTypePrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            if (network.Length > 0)
            {
                violations.Add($"{facts.AssemblyName} defines the chat client or embedding generator type(s) [{string.Join(", ", clients)}] and refers to the network type(s) [{string.Join(", ", network)}], so a client may call a live model (TR-AIS-001).");
            }
        }

        return violations;
    }

    [GeneratedRegex(@"\b(?:class|struct|record)\s+(?<name>\w+)\s*(?:<[^>{]*>)?\s*(?:\([^)]*\)\s*)?:\s*[^{;=]*\b(?:IChatClient|DelegatingChatClient|IEmbeddingGenerator|DelegatingEmbeddingGenerator)\b", RegexOptions.CultureInvariant)]
    private static partial Regex ChatClientDeclaration();

    [GeneratedRegex(@"\b(?:HttpClient|HttpMessageHandler|HttpMessageInvoker|HttpClientHandler|SocketsHttpHandler|DelegatingHandler|ClientWebSocket|WebSocket|TcpClient|Socket|WebClient|HttpWebRequest)\b|System\.Net\.Http", RegexOptions.CultureInvariant)]
    private static partial Regex NetworkUse();
}
