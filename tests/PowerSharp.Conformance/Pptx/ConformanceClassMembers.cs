// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Nodes;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.Conformance.Pptx;

/// <summary>What the view of a deck says about the conformance class of its file, which differs between two forms of one deck although their content is the same.</summary>
internal static class ConformanceClassMembers
{
    /// <summary>
    /// Checks that a view at Full names the class of the file, and takes out the class and the size of the package, which counts the namespace names. Everything else of <c>format</c> and
    /// <c>package</c> stays, so that a comparison finds a difference in it.
    /// </summary>
    /// <param name="view">The view of a deck.</param>
    /// <param name="conformance">The class of the file.</param>
    /// <param name="deck">The name of the deck, for the message.</param>
    internal static void CheckAndRemove(JsonObject view, OoxmlConformance conformance, string deck)
    {
        string name = conformance == OoxmlConformance.Strict ? "strict" : "transitional";
        JsonObject node = view["deck"]!.AsObject();
        JsonObject package = node["package"]!.AsObject();
        Assert.AreEqual(name, (string?)package["conformance"], deck);
        Assert.IsGreaterThan(0L, (long)package["uncompressedBytes"]!, deck);
        _ = package.Remove("conformance");
        _ = package.Remove("uncompressedBytes");

        // The short form is there only when it says more than the usual, and the usual class is not in it.
        JsonObject? format = node["format"]?.AsObject();
        Assert.AreEqual(conformance == OoxmlConformance.Strict ? name : null, (string?)format?["conformance"], deck);
        if (format?.Remove("conformance") == true && format is { Count: 1 } && format.ContainsKey("sourceFormat"))
        {
            _ = node.Remove("format");
        }
    }
}
