// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Diagnostics.Sarif;

namespace PowerSharp.Reporting.Sarif;

/// <summary>
/// The suggested operations of a finding as a SARIF fix (FR-ENH-185). The standard wants a change of a file in every fix; an operation changes the model and not bytes,
/// so the fix has a change of nothing, and the operations are in the property bag as <c>powersharp.operations</c>.
/// </summary>
internal static class SarifFixes
{
    /// <summary>Gives the fixes of a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <param name="registry">The registry that writes the operations, or <see langword="null"/> for that of the library.</param>
    /// <returns>The fix, or <see langword="null"/> when no operation is suggested.</returns>
    internal static List<SarifFix>? Of(Finding finding, OperationRegistry? registry)
    {
        if (finding.SuggestedOps.Count == 0)
        {
            return null;
        }

        var names = new List<string>();
        foreach (DeckOperation operation in finding.SuggestedOps)
        {
            if (!names.Contains(operation.Op))
            {
                names.Add(operation.Op);
            }
        }

        return
        [
            new SarifFix
            {
                Description = new SarifMessage { Text = "Apply " + string.Join(", ", names) + " with PowerSharp; powersharp.operations has the operations." },
                ArtifactChanges =
                [
                    new SarifArtifactChange
                    {
                        ArtifactLocation = new SarifArtifactLocation { Uri = string.Empty, UriBaseId = SarifLocations.BaseId },
                        Replacements = [new SarifReplacement { DeletedRegion = new SarifRegion { ByteOffset = 0, ByteLength = 0 } }],
                    },
                ],
                Properties = new SarifFixProperties { Operations = JsonSerializer.SerializeToElement(finding.SuggestedOps, (registry ?? OperationRegistry.Core).OperationListTypeInfo) },
            },
        ];
    }
}
