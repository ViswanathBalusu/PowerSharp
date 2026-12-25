// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Vba;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Vba;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;
using PowerSharp.Vba.Risk;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Tests.Vba;

/// <summary>
/// Replays the regression seeds of the VBA fuzzers (T33.10.05, FR-VBA-184, TR-VBA-007): each seed goes to the reader of its target, which reads it or refuses it through
/// the error model; no other exception may escape.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-VBA-184")]
[Requirement("TR-VBA-007")]
public sealed class FuzzRegressionTests
{
    private static readonly string[] s_targets = ["vba-compression", "vba-dir", "vba-project", "vba-project-text", "vba-signature", "vba-source"];

    private static string SeedRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "fuzz", "Vba", "seeds");
        }
    }

    [TestMethod]
    public void EveryTargetHasSeeds()
    {
        CollectionAssert.AreEquivalent(s_targets, Directory.GetDirectories(SeedRoot).Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void EverySeed_IsReadOrRefusedThroughTheErrorModel()
    {
        int replayed = 0;
        foreach (string target in s_targets)
        {
            foreach (string file in Directory.GetFiles(Path.Combine(SeedRoot, target), "*.bin").Order(StringComparer.Ordinal))
            {
                try
                {
                    Replay(target, File.ReadAllBytes(file));
                }
                catch (PowerSharpException)
                {
                }

                replayed++;
            }
        }

        Assert.IsGreaterThanOrEqualTo(s_targets.Length, replayed);
    }

    private static void Replay(string target, byte[] input)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        switch (target)
        {
            case "vba-compression":
                using (var file = CompoundFile.Create())
                {
                    CfbStreamEntry stream = file.Root.AddStream("Module1");
                    stream.SetContent(VbaFuzzInputs.Container(input));
                    ModuleReader.ReadSourceBytes(stream, 0, scope, "VBA/Module1")?.Dispose();
                }

                break;
            case "vba-dir":
                using (var dir = new DirStreamReader(VbaFuzzInputs.DirRecords(input), scope))
                {
                    _ = dir.ReadProjectInformation();
                    _ = ReferenceReader.Read(dir);
                    _ = ModuleReader.ReadRecords(dir, scope);
                }

                break;
            case "vba-project-text" when input is [0xFF, ..]:
                _ = ProjectWmReader.Parse(input.AsSpan(1), Encoding.Latin1);
                break;
            case "vba-project-text":
                ProjectStreamReader.Parse(input, Encoding.Latin1).ApplyTo(new VbaProject());
                break;
            case "vba-signature" when input is [0xFF, ..]:
                _ = VbaSignatureBlob.ReadDigest(input.AsMemory()[1..]);
                break;
            case "vba-signature":
                _ = VbaSignatureBlob.Read(input);
                break;
            case "vba-project":
                VbaProject project = VbaProjectLoader.FromBinary(input, VbaReadOptions.Default, scope);
                _ = MacroScanner.Scan(project);
                try
                {
                    _ = project.ToBinary(scope);
                }
                catch (InvalidOperationException)
                {
                    // An entry of a damaged file has a name that a compound file cannot hold (FR-PKG-364).
                }

                break;
            case "vba-source":
                var source = new VbaProject();
                source.Modules.AddStandardModule("Module1").SourceCode = Encoding.UTF8.GetString(input);
                _ = MacroEnumerator.Enumerate(source);
                _ = MacroScanner.Scan(source);
                break;
            default:
                Assert.Fail("The test does not know the target " + target + ".");
                break;
        }
    }
}
