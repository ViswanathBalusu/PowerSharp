// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing.Suites;

namespace PowerSharp.Testing.Conformance;

/// <summary>The schema gate of writer tests (FR-TST-194).</summary>
/// <example>
/// <code>
/// using MemoryStream output = new();
/// presentation.Save(output, DocumentFormat.Pptx);
/// SchemaAssert.Valid(output);
/// </code>
/// </example>
public static class SchemaAssert
{
    private const int ShownFindings = 20;

    /// <summary>
    /// Fails the test when a part of the package is not valid against the schemas of its conformance class. The test is inconclusive when the schemas are not in the
    /// cache, so call this after the other assertions of a test.
    /// </summary>
    /// <param name="package">The package, a seekable stream; it stays open.</param>
    /// <param name="sets">The schemas; <see langword="null"/> for those of the standards cache.</param>
    /// <param name="message">What was written, for the message.</param>
    public static void Valid(Stream package, SchemaSets? sets = null, string? message = null)
    {
        SchemaValidationResult result = new SchemaValidator(sets ?? RequireSchemas()).Validate(package);
        if (!result.IsValid)
        {
            string more = result.Findings.Count > ShownFindings ? $"\n... and {result.Findings.Count - ShownFindings} more" : string.Empty;
            Assert.Fail($"{(message is null ? string.Empty : message + ": ")}{result.Findings.Count} schema errors ({result.Conformance}):\n{string.Join("\n", result.Findings.Take(ShownFindings))}{more}");
        }
    }

    /// <summary>Fails the test when a part of the package is not valid; see <see cref="Valid(Stream, SchemaSets?, string?)"/>.</summary>
    /// <param name="package">The bytes of the package.</param>
    /// <param name="sets">The schemas; <see langword="null"/> for those of the standards cache.</param>
    /// <param name="message">What was written, for the message.</param>
    public static void Valid(byte[] package, SchemaSets? sets = null, string? message = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        using MemoryStream stream = new(package, writable: false);
        Valid(stream, sets, message);
    }

    /// <summary>Gets the schemas of the standards cache; the test is inconclusive when they are not there.</summary>
    /// <returns>The schemas.</returns>
    public static SchemaSets RequireSchemas()
    {
        try
        {
            return SchemaSets.Default;
        }
        catch (SuiteNotCachedException exception)
        {
            Assert.Inconclusive(exception.Message);
            throw;
        }
    }
}
