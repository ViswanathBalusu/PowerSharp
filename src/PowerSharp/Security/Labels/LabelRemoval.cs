// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Security;

/// <summary>How <see cref="SensitivityLabelCollection.Remove"/> takes a label away (FR-SEC-184).</summary>
public enum LabelRemoval
{
    /// <summary>
    /// The label stays in the collection with <see cref="SensitivityLabel.Removed"/> set, which keeps the audit trail that Office expects.
    /// This is the default.
    /// </summary>
    MarkRemoved,

    /// <summary>The label is deleted from the collection and leaves no trace.</summary>
    Delete,
}
