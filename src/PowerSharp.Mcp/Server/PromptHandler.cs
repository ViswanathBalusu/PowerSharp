// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Mcp.Prompts;

namespace PowerSharp.Mcp.Server;

/// <summary><c>prompts/list</c> and <c>prompts/get</c> (FR-AIS-090).</summary>
internal static class PromptHandler
{
    /// <summary>The longest argument, in characters.</summary>
    internal const int MaxArgumentLength = 100_000;

    internal static McpPage<McpPrompt> List(string? cursor)
    {
        return CacheMetadata.Page(Catalog.Prompts, cursor, CacheMetadata.Shared);
    }

    /// <summary>Writes the text of a prompt.</summary>
    /// <exception cref="McpFailureException">There is no such prompt, or its arguments are wrong.</exception>
    internal static string Get(string name, IReadOnlyDictionary<string, string> arguments)
    {
        McpPrompt prompt = Catalog.Prompts.FirstOrDefault(item => item.Name == name) ?? throw ErrorMapping.UnknownPrompt(name);
        foreach ((string key, string value) in arguments)
        {
            if (!prompt.Arguments.Any(item => item.Name == key))
            {
                throw Wrong("The prompt " + name + " has no argument " + ErrorMapping.Shown(key) + ".");
            }

            if (value.Length > MaxArgumentLength)
            {
                throw Wrong("The argument " + key + " is too long.");
            }
        }

        foreach (McpPromptArgument argument in prompt.Arguments)
        {
            if (argument.IsRequired && string.IsNullOrWhiteSpace(arguments.GetValueOrDefault(argument.Name)))
            {
                throw Wrong("The prompt " + name + " needs the argument " + argument.Name + ".");
            }
        }

        return PromptTexts.Write(name, arguments);
    }

    private static McpFailureException Wrong(string message)
    {
        return new McpFailureException(McpFailureKind.InvalidParameters, message);
    }
}
