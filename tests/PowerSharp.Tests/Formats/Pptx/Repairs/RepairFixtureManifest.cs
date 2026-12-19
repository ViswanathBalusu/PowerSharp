// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace PowerSharp.Tests.Formats.Pptx.Repairs;

/// <summary>
/// Writes <c>corpus/fixtures/repairs/manifest.json</c> (T21.11.04) from <see cref="RepairFixtureCatalog"/> and the bytes of the fixtures: the rows of the repair catalog with the
/// fixtures that cover them, what is not exercised and why, the provenance and the license of the fixtures, and for each fixture its size, SHA-256 and expected outcome. The text is
/// the same on every platform: two-space indentation, LF line ends, one final line break.
/// </summary>
internal static class RepairFixtureManifest
{
    /// <summary>The largest size of one fixture file, in bytes.</summary>
    public const int MaxFixtureBytes = 24 * 1024;

    /// <summary>The largest size of all fixture files together, in bytes.</summary>
    public const int MaxTotalBytes = 640 * 1024;

    /// <summary>The name of the manifest file.</summary>
    public const string FileName = "manifest.json";

    /// <summary>Gets the SHA-256 of bytes as 64 lower-case hexadecimal digits.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The digest.</returns>
    public static string Sha256(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    /// <summary>Builds the text of the manifest for the fixtures and their bytes.</summary>
    /// <param name="packages">The bytes of each fixture, by fixture identifier.</param>
    /// <returns>The manifest text.</returns>
    public static string Create(IReadOnlyDictionary<string, byte[]> packages)
    {
        using var stream = new MemoryStream();
        var options = new JsonWriterOptions { Indented = true, NewLine = "\n", Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        using (var writer = new Utf8JsonWriter(stream, options))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schema", 1);
            writer.WriteString("kind", "pptx-repair-fixtures");
            writer.WriteString(
                "description",
                "The manifest of the repair fixtures: one damaged PPTX package per row of the repair catalog of spec 21 section 6.10, and one per kind of damage where a row names several (T21.11.04, FR-PPTX-241, TR-PPTX-010). "
                + "Each package is the hand-written deck of RepairDeck (two masters, four layouts, two slides with notes, comments and tags, the notes and handout masters and the settings "
                + "parts) with one damage written into it. The packages are not committed (FR-TST-040, as for corpus/damaged and corpus/bombs): RepairFixturePackages builds them in memory and the tests check their size and SHA-256 against this manifest. expected.repair is the load report under RepairPolicy.Repair, in the order the repairs first occur; expected.strict is what "
                + "RepairPolicy.Strict does: 'fails' with the code of the CorruptDocumentException, or 'completes' with the same repairs. The tests drive each package through the real stages "
                + "of the reader in the documented order (spec 21 section 3.2, open question 36), because the whole-package loader does not exist yet; 'notExercised' lists what they do not "
                + "exercise and why.");
            writer.WriteString("generator", "tests/PowerSharp.Tests/Formats/Pptx/Repairs/RepairFixtureCatalog.cs");
            writer.WriteString(
                "regenerate",
                "Set POWERSHARP_REGENERATE_REPAIR_FIXTURES=1 and run the tests of RepairFixtureSuiteTests in tests/PowerSharp.Tests: they rewrite this manifest from the generated packages, and then check it. The packages are the output of the generator; the same bytes come out on every run.");
            writer.WriteString("spec", "docs/spec/21-pptx-io.md section 6.10 (FR-PPTX-240, FR-PPTX-241, TR-PPTX-010)");

            writer.WriteStartObject("provenance");
            writer.WriteString("source", "team");
            writer.WriteString("license", "MIT");
            writer.WriteString("attribution", "none");
            writer.WriteStartObject("producer");
            writer.WriteString("application", "PowerSharp repair fixture catalog");
            writer.WriteString("version", "1");
            writer.WriteString("build", "n/a");
            writer.WriteEndObject();
            writer.WriteString(
                "origin",
                "Generated from literals by team-authored test code with the independent OPC builder of tests/PowerSharp.TestUtilities; no file of any other source is read or copied (clean room, "
                + "ADR-0006). The files are the same on every run.");
            writer.WriteString("privacy", "The files hold no text beyond the literals of the generator: no names, addresses or other personal data (FR-TST-073).");
            writer.WriteBoolean("redistributable", true);
            writer.WriteEndObject();

            writer.WriteStartObject("limits");
            writer.WriteNumber("maxFixtureBytes", MaxFixtureBytes);
            writer.WriteNumber("maxTotalBytes", MaxTotalBytes);
            writer.WriteEndObject();

            writer.WriteStartArray("rows");
            foreach (CatalogRow row in RepairFixtureCatalog.Rows)
            {
                writer.WriteStartObject();
                writer.WriteString("code", row.Code);
                writer.WriteString("trigger", row.Trigger);
                writer.WriteBoolean("strictFails", row.StrictFails);
                writer.WriteStartArray("fixtures");
                foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures.Where(f => f.Code == row.Code))
                {
                    writer.WriteStringValue(fixture.Id);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteStartArray("notExercised");
            foreach (NotExercised item in RepairFixtureCatalog.NotExercisedItems)
            {
                writer.WriteStartObject();
                writer.WriteString("scope", item.Scope);
                writer.WriteString("reason", item.Reason);
                writer.WriteString("tracked", item.Tracked);
                WriteStrings(writer, "rows", item.Rows);
                WriteStrings(writer, "withoutFixture", item.WithoutFixture);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();

            writer.WriteStartArray("fixtures");
            foreach (RepairFixture fixture in RepairFixtureCatalog.Fixtures)
            {
                byte[] bytes = packages[fixture.Id];
                writer.WriteStartObject();
                writer.WriteString("id", fixture.Id);
                writer.WriteString("file", fixture.File);
                writer.WriteString("code", fixture.Code);
                writer.WriteString("variant", fixture.Variant);
                writer.WriteString("description", fixture.Description);
                writer.WriteString("format", "pptx");
                writer.WriteNumber("size", bytes.Length);
                writer.WriteString("sha256", Sha256(bytes));
                writer.WriteString("source", "team");
                writer.WriteString("license", "MIT");
                writer.WriteString("attribution", "none");
                writer.WriteString("requestedFormat", "Pptx");
                writer.WriteStartObject("expected");
                WriteOutcome(writer, "repair", fixture.RepairFailure, fixture.Repairs);
                WriteOutcome(writer, "strict", fixture.StrictFailure, fixture.StrictFailure is null ? fixture.Repairs : []);
                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }

    private static void WriteStrings(Utf8JsonWriter writer, string name, string[] values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }

    private static void WriteOutcome(Utf8JsonWriter writer, string name, string? failure, ExpectedRepair[] repairs)
    {
        writer.WriteStartObject(name);
        writer.WriteString("outcome", failure is null ? "completes" : "fails");
        if (failure is not null)
        {
            writer.WriteString("code", failure);
        }
        else
        {
            writer.WriteStartArray("repairs");
            foreach (ExpectedRepair repair in repairs)
            {
                writer.WriteStartObject();
                writer.WriteString("code", repair.Code);
                writer.WriteString("part", repair.Part);
                writer.WriteNumber("occurrences", repair.Occurrences);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }
}
