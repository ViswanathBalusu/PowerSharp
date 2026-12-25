// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Conformance.Agent;
using PowerSharp.Conformance.Svg;
using PowerSharp.Conformance.Xps;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// The hashes of all subjects as the lines of the file that <c>tools/determinism/CompareHashes.cs</c> compares: the subject, the input and the SHA-256, between tabs. A package and a PDF file have a second
/// line with the hash of their unpacked content (<see cref="DeflateNeutral"/>), and a package one line for each part, so that the comparison names the first part that differs. The lines of the subject
/// <c>input</c> are of the input itself: when they differ, the systems did not get the same deck, and nothing else says anything.
/// </summary>
internal static class DeterminismHashes
{
    private const string Unpacked = " (unpacked)";

    // Between the subject and the name of a part, as tools/determinism/HashComparison.cs reads it.
    private const string Part = " > ";

    /// <summary>Gets the subjects of every epic, each once.</summary>
    internal static DeterminismSubject[] Subjects =>
    [
        .. DeterminismSubjects.All, .. Pptx.VerbatimAndDeterminismTests.Subjects, ApplyDeterminismTests.Subject, .. XpsDeterminismTests.Subjects, .. SvgDeterminismTests.Subjects,
        .. Pdf.DeterminismTests.Subjects, .. RasterSubjects.All,
    ];

    /// <summary>Gives the lines of an input.</summary>
    internal static List<string> Lines(string input, byte[] data)
    {
        List<string> lines = ["fonts\t" + input + "\t" + DeterminismFonts.Name];
        Add("input", data);
        foreach (DeterminismSubject subject in Subjects)
        {
            Add(subject.Name, subject.Produce([.. data]));
        }

        return lines;

        void Add(string subject, byte[] output)
        {
            lines.Add(Line(subject, output));
            if (DeflateNeutral.Unpack(output) is { } content)
            {
                lines.Add(Line(subject + Unpacked, content));
            }

            if (DeflateNeutral.IsZip(output))
            {
                lines.AddRange(DeflateNeutral.Parts(output).Select(part => Line(subject + Part + part.Name, part.Data)));
            }
        }

        string Line(string subject, byte[] output)
        {
            return subject + "\t" + input + "\t" + Convert.ToHexString(SHA256.HashData(output));
        }
    }

    /// <summary>All subjects as one, so that a child process runs them together.</summary>
    internal static byte[] Produce(byte[] input)
    {
        return Encoding.UTF8.GetBytes(string.Join('\n', Lines(string.Empty, input)));
    }
}
