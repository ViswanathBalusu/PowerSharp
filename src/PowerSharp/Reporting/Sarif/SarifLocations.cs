// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Diagnostics.Sarif;
using PowerSharp.Formats.Pptx;

namespace PowerSharp.Reporting.Sarif;

/// <summary>The places of a finding: its refs as logical locations and its parts as physical ones, below the base <c>DECK</c> (FR-ENH-184).</summary>
internal sealed class SarifLocations(Presentation? presentation)
{
    /// <summary>The name of the base that stands for the presentation file.</summary>
    internal const string BaseId = "DECK";

    /// <summary>Describes the base. Part names are relative to the file as if it were a folder, so its address ends with a slash.</summary>
    /// <param name="sourcePath">The path of the file, or <see langword="null"/>.</param>
    /// <returns>The entry of <c>originalUriBaseIds</c>.</returns>
    internal static SarifArtifactLocation BaseOf(string? sourcePath)
    {
        if (string.IsNullOrEmpty(sourcePath))
        {
            return new SarifArtifactLocation { Description = new SarifMessage { Text = "The presentation that was checked." } };
        }

        string path = sourcePath.Replace('\\', '/');
        bool isDrive = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '/';
        if (isDrive || path.StartsWith('/'))
        {
            string prefix = isDrive ? "file:///" : path.StartsWith("//", StringComparison.Ordinal) ? "file:" : "file://";
            return new SarifArtifactLocation { Uri = prefix + DiagnosticSarifMapper.EscapeUri(path, allowQuestionMark: false).TrimEnd('/') + "/" };
        }

        return new SarifArtifactLocation { Description = new SarifMessage { Text = "The presentation " + path[(path.LastIndexOf('/') + 1)..] + "." } };
    }

    /// <summary>Gives the measured values under their names; numbers stay numbers.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The property bag, or <see langword="null"/> when nothing was measured.</returns>
    internal static SarifResultProperties? MeasuredOf(Finding finding)
    {
        if (finding.Properties.Count == 0)
        {
            return null;
        }

        var measured = new Dictionary<string, JsonElement>(finding.Properties.Count, StringComparer.Ordinal);
        foreach (LintValue value in finding.Properties)
        {
            JsonValue node = value.Number is { } number ? JsonValue.Create(number) : JsonValue.Create(value.ToString());
            measured.Add(value.Name, JsonElement.Parse(node.ToJsonString()));
        }

        return new SarifResultProperties { Measured = measured };
    }

    /// <summary>Gives the locations of a finding: one for each ref, with the part when there is one, then one for each further part.</summary>
    /// <param name="finding">The finding.</param>
    /// <returns>The locations, or <see langword="null"/> when the finding names no place.</returns>
    internal List<SarifLocation>? Of(Finding finding)
    {
        // Which of several parts belongs to which ref is not known, so they stand apart.
        string? shared = finding.PartNames.Count == 1 ? finding.PartNames[0] : null;
        var locations = new List<SarifLocation>();
        foreach (ElementRef reference in finding.Refs)
        {
            string? part = shared ?? (finding.PartNames.Count == 0 ? PartOf(reference) : null);
            locations.Add(new SarifLocation
            {
                PhysicalLocation = part is null ? null : Physical(part),
                LogicalLocations = [new SarifLogicalLocation { FullyQualifiedName = reference.ToString(), Kind = KindOf(reference) }],
            });
        }

        if (finding.Refs.Count == 0 || shared is null)
        {
            locations.AddRange(finding.PartNames.Select(static name => new SarifLocation { PhysicalLocation = Physical(name) }));
        }

        return locations.Count == 0 ? null : locations;
    }

    /// <summary>Names the kind of element that a ref leads to.</summary>
    /// <param name="reference">The ref.</param>
    /// <returns>The kind.</returns>
    internal static string KindOf(ElementRef reference)
    {
        for (int i = reference.Steps.Count - 1; i >= 0; i--)
        {
            switch (reference.Steps[i].Kind)
            {
                case RefStepKind.Text or RefStepKind.Paragraph or RefStepKind.Run or RefStepKind.Math:
                    return "text";
                case RefStepKind.Cell:
                    return "cell";
                case >= RefStepKind.Chart and <= RefStepKind.Sheet:
                    return "chart";
                case RefStepKind.Comment:
                    return "comment";
                case RefStepKind.Shape or RefStepKind.Node or RefStepKind.Control or RefStepKind.ZoomItem:
                    return "shape";
                default:
                    break;
            }
        }

        return JsonNamingPolicy.CamelCase.ConvertName(reference.Scope.Kind.ToString());
    }

    private static SarifPhysicalLocation Physical(string partName)
    {
        // Without the first slash, since a reference that starts with one would leave the base.
        return new SarifPhysicalLocation { ArtifactLocation = new SarifArtifactLocation { Uri = DiagnosticSarifMapper.EscapeUri(partName.TrimStart('/'), allowQuestionMark: false), UriBaseId = BaseId } };
    }

    private string? PartOf(ElementRef reference)
    {
        return presentation?.SourcePackage is { } source
            && reference.Scope.Kind is RefScopeKind.Slide or RefScopeKind.Layout or RefScopeKind.Master
            && new ElementRef(reference.Scope).Resolve(presentation).Node is SlideBase page
            && source.Pages.TryGetValue(page, out SourcePage? read)
                ? read.Part.Name.Value
                : null;
    }
}
