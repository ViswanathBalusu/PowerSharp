// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// Names a requirement that a test verifies (FR-TST-012), for example <c>[Requirement("FR-TST-006")]</c>.
/// The attribute can be repeated and sits on a test method or a test class. It is an MSTest
/// <see cref="TestPropertyAttribute"/> named <c>Requirement</c>, so the IDs appear in TRX reports, and the
/// traceability check of <c>powersharp-spec</c> reads it from the source. The constructor rejects text that
/// is not a requirement ID of the form <c>KIND-AREA-NNN</c> (spec README, "Requirement IDs").
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = false)]
public sealed class RequirementAttribute : TestPropertyAttribute
{
    /// <summary>The name of the test property that carries the ID.</summary>
    public const string PropertyName = "Requirement";

    private static readonly string[] s_kinds = ["FR", "NFR", "IR", "SR", "RR", "TR"];

    /// <summary>Initializes the attribute.</summary>
    /// <param name="id">The requirement ID, for example <c>FR-TXT-042</c>.</param>
    /// <exception cref="ArgumentException"><paramref name="id"/> is not a well-formed requirement ID.</exception>
    public RequirementAttribute(string id)
        : base(PropertyName, ValidateId(id))
    {
        Id = id;
    }

    /// <summary>Gets the requirement ID.</summary>
    public string Id { get; }

    /// <summary>Tells whether <paramref name="id"/> has the form <c>KIND-AREA-NNN</c>.</summary>
    /// <param name="id">The text to check.</param>
    /// <returns><see langword="true"/> for IDs such as <c>FR-TXT-042</c> and <c>NFR-TST-001</c>.</returns>
    public static bool IsValidId(string? id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return false;
        }

        string[] parts = id.Split('-');
        if (parts.Length != 3 || Array.IndexOf(s_kinds, parts[0]) < 0)
        {
            return false;
        }

        string area = parts[1];
        string number = parts[2];
        return area.Length is >= 2 and <= 6
            && area.All(static c => c is >= 'A' and <= 'Z')
            && number.Length == 3
            && number.All(static c => c is >= '0' and <= '9');
    }

    private static string ValidateId(string id)
    {
        if (!IsValidId(id))
        {
            throw new ArgumentException(
                $"'{id}' is not a requirement ID; expected KIND-AREA-NNN with KIND one of FR, NFR, IR, SR, RR, TR, for example FR-TXT-042.",
                nameof(id));
        }

        return id;
    }
}
