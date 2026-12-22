// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.ComponentModel;

namespace PowerSharp.SmartArt;

/// <summary>What a finding of <see cref="LayoutDefinition.Validate"/> is about (FR-SMA-079).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public enum DefinitionValidationKind
{
    /// <summary>A <c>forEach@ref</c> names no <c>forEach</c>.</summary>
    UnresolvedForEachReference = 0,

    /// <summary>Two layout nodes that can exist together have one name.</summary>
    DuplicateLayoutNodeName = 1,

    /// <summary>The algorithm type is unknown.</summary>
    UnknownAlgorithm = 2,

    /// <summary>A parameter is unknown or belongs to other algorithms.</summary>
    InvalidParameter = 3,

    /// <summary>A constraint or rule names a layout node that does not exist.</summary>
    UnknownConstraintName = 4,
}

/// <summary>One error of a layout definition.</summary>
/// <param name="Kind">The kind of the error.</param>
/// <param name="Path">The element path, such as <c>layoutDef/layoutNode[@name='row']/constrLst/constr[2]</c>.</param>
/// <param name="Message">The description.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record DefinitionValidationFinding(DefinitionValidationKind Kind, string Path, string Message);

/// <summary>The result of <see cref="LayoutDefinition.Validate"/>.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class DefinitionValidationResult
{
    internal DefinitionValidationResult(IEnumerable<DefinitionValidationFinding> findings)
    {
        Findings = DefinitionList.Copy(findings);
    }

    /// <summary>Gets the errors in document order.</summary>
    public IReadOnlyList<DefinitionValidationFinding> Findings { get; }

    /// <summary>Gets a value indicating whether there is no error.</summary>
    public bool IsValid => Findings.Count == 0;
}
