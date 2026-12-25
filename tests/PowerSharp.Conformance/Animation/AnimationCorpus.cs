// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.Animation;

/// <summary>One file of <c>corpus/animation/manifest.json</c>.</summary>
/// <param name="Id">The ID in the manifests of the corpus.</param>
/// <param name="Sha256">The hash of the file.</param>
/// <param name="Script">The script that made it in PowerPoint.</param>
/// <param name="Features">What it exercises, sorted.</param>
internal sealed record AnimationDeck(string Id, string Sha256, string Script, string[] Features)
{
    /// <summary>Reads the file; the test is inconclusive without it.</summary>
    public byte[] ReadAllBytes()
    {
        CorpusFile? file = Corpus.Default.Files.FirstOrDefault(file => file.Id == Id);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive(Id + (file is null ? " is not in the corpus yet." : " is not in the cache; run: " + Corpus.FetchCommand));
        }

        return file.ReadAllBytes();
    }
}

/// <summary>The animation corpus (TR-ANI-001) and what is in its files, read from their markup without the library.</summary>
internal static class AnimationCorpus
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";

    public static string ManifestPath => Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "animation", "manifest.json");

    /// <summary>Gets the files that the manifest lists.</summary>
    public static IReadOnlyList<AnimationDeck> Decks()
    {
        using JsonDocument document = Read();
        return
        [
            .. document.RootElement.GetProperty("files").EnumerateArray().Select(static file => new AnimationDeck(
                file.GetProperty("id").GetString()!,
                file.GetProperty("sha256").GetString()!,
                file.GetProperty("script").GetString()!,
                [.. file.GetProperty("features").EnumerateArray().Select(static feature => feature.GetString()!)])),
        ];
    }

    public static JsonDocument Read()
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath));
    }

    /// <summary>Lists what the pages of a package exercise, sorted.</summary>
    public static string[] Scan(byte[] package)
    {
        var features = new SortedSet<string>(StringComparer.Ordinal);
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slide", StringComparison.Ordinal) && entry.FullName.EndsWith(".xml", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            XElement page = XDocument.Load(stream).Root!;

            // The first transition is that of the first choice; the ones after it are for older programs.
            if (page.Descendants(s_p + "transition").FirstOrDefault() is { } transition)
            {
                features.UnionWith(ScanTransition(transition));
            }

            if (page.Descendants(s_p + "timing").FirstOrDefault() is { } timing)
            {
                features.UnionWith(ScanTiming(timing));
            }
        }

        return [.. features];
    }

    private static IEnumerable<string> ScanTransition(XElement transition)
    {
        foreach (XElement child in transition.Elements())
        {
            if (child.Name == s_p + "sndAc")
            {
                yield return "transition-sound:" + child.Elements().First().Name.LocalName;
            }
            else if (child.Name.LocalName != "extLst")
            {
                yield return "transition:" + child.Name.LocalName + string.Concat(child.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).OrderBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal).Select(static attribute => " " + attribute.Name.LocalName + "=" + attribute.Value));
            }
        }

        if (transition.Attribute("advTm") is not null)
        {
            yield return "transition-advance:time";
        }

        if ((string?)transition.Attribute("advClick") == "0")
        {
            yield return "transition-advance:no-click";
        }
    }

    private static IEnumerable<string> ScanTiming(XElement timing)
    {
        foreach (XElement element in timing.Descendants())
        {
            switch (element.Name.LocalName)
            {
                case "cTn":
                    foreach (string feature in ScanNode(element))
                    {
                        yield return feature;
                    }

                    break;
                case "cond" when (string?)element.Attribute("evt") == "onMediaBookmark" || element.Descendants().Any(static target => target.Name.LocalName == "bmkTgt"):
                    yield return "trigger:bookmark";
                    break;
                case "iterate":
                    yield return "iterate:" + ((string?)element.Attribute("type") ?? "el") + (IsTrue(element.Attribute("backwards")) ? " backwards" : string.Empty);
                    break;
                case "bldP":
                    yield return "build-text:" + ((string?)element.Attribute("build") ?? "whole") + (element.Attribute("bldLvl") is { } level ? " level=" + level.Value : string.Empty) + (IsTrue(element.Attribute("rev")) ? " reversed" : string.Empty);
                    break;
                case "bldOleChart":
                    yield return "build-ole-chart:" + ((string?)element.Attribute("bld") ?? "allAtOnce");
                    break;
                case "bldDgm":
                    yield return "build-diagram:" + ((string?)element.Attribute("bld") ?? "whole");
                    break;
                case "bldAsOne":
                    yield return "build-graphic:as-one";
                    break;
                case "bldChart" when element.Name.Namespace == s_a:
                    yield return "build-chart:" + ((string?)element.Attribute("bld") ?? "allAtOnce");
                    break;
                case "bldDgm" or "bldSub":
                    break;
                case "audio" or "video":
                    yield return element.Descendants(s_p + "sndTgt").Any() ? "sound:effect" : "media:" + element.Name.LocalName;
                    break;
                case "cmd":
                    yield return "command:" + (string?)element.Attribute("type") + " " + ((string?)element.Attribute("cmd"))!.Split('(')[0];
                    break;
                default:
                    break;
            }
        }
    }

    private static IEnumerable<string> ScanNode(XElement node)
    {
        if (node.Attribute("presetID") is { } preset)
        {
            yield return string.Create(CultureInfo.InvariantCulture, $"preset:{(string?)node.Attribute("presetClass")} {preset.Value}/{(string?)node.Attribute("presetSubtype") ?? "0"}");
        }

        if ((string?)node.Attribute("nodeType") == "interactiveSeq")
        {
            yield return "trigger:shape";
        }
        else if ((string?)node.Attribute("nodeType") is "clickEffect" or "withEffect" or "afterEffect")
        {
            yield return "trigger:" + node.Attribute("nodeType")!.Value;
        }

        foreach (string name in new[] { "accel", "decel", "autoRev", "repeatCount", "repeatDur", "spd" })
        {
            if (node.Attribute(name) is not null)
            {
                yield return "timing:" + name;
            }
        }

        if ((string?)node.Attribute("fill") == "remove" && node.Attribute("presetID") is not null)
        {
            yield return "timing:rewind";
        }

        // What happens after the effect is a color or a set in the list of its sub-nodes.
        foreach (XElement after in node.Elements(s_p + "subTnLst").Elements())
        {
            if (after.Name.LocalName is "animClr" or "set")
            {
                yield return "after:" + (after.Name.LocalName == "animClr" ? "dim" : "hide");
            }
        }
    }

    private static bool IsTrue(XAttribute? attribute)
    {
        return attribute?.Value is "1" or "true";
    }
}
