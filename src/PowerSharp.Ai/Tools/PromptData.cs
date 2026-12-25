// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;
using PowerSharp.AgentInterface.Views;

namespace PowerSharp.Ai;

/// <summary>Puts data into a prompt so that it stays data (spec 38 section 5.4, FR-AIX-014): what comes from a deck, a file, a client or a tool goes to a model only in such a block.</summary>
internal static class PromptData
{
    /// <summary>What a block begins with.</summary>
    internal const string Open = UntrustedText.Open;

    /// <summary>What a block ends with.</summary>
    internal const string Close = UntrustedText.Close;

    /// <summary>Puts JSON into its block. A <c>&lt;</c> can stand only in a string of the JSON, where the escape means the same, so no text in it can end the block.</summary>
    internal static string OfJson(string json)
    {
        return Open + json.Replace("<", "\\u003c", StringComparison.Ordinal) + Close;
    }

    /// <summary>Puts text into its block.</summary>
    internal static string OfText(string text)
    {
        var builder = new StringBuilder();
        UntrustedText.AppendBlock(builder, text);
        return builder.ToString();
    }
}
