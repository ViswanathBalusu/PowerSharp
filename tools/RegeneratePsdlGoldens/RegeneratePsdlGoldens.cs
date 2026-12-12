#!/usr/bin/env dotnet
// RegeneratePsdlGoldens: writes the golden PSDL files of the conformance scenes (T03.10.05, spec 03 TR-DLS-001, TR-DLS-006).
//
//   dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs -- [--check] [--root <dir>]
//
// For every scene of tests/scenes/scenes.json the tool loads the scene, encodes its display list with PsdlWriter.Write(list, output)
// (the default options: image handle i is image i, glyph-run info included, the minor version of the lowest feature the list uses) and
// writes the bytes to tests/fixtures/psdl/<scene name>.psdl. This is the only way to rewrite a golden file: the tests compare the
// encoder output with the committed files and fail on any difference, they never rewrite anything (TR-DLS-006). The same files are
// read by the decoder tests of the native core (E26, TR-DLS-001); see tests/fixtures/psdl/README.md.
//
// A scene that the encoder cannot write (PsdlWriter throws NotSupportedException) gets no golden file; the tool says so. Since minor
// version 1 of the format (sweep gradients and composite operators) every conformance scene is encodable.
// A *.psdl file of the folder that no encodable scene owns is deleted (or reported by --check).
//
// Options:
//   --check        write and delete nothing; exit 1 when a committed file differs from a regeneration, is missing or is stale
//   --root <dir>   repository root (default: the nearest ancestor of the current directory that holds PowerSharp.slnx)
//
// Exit codes: 0 success (or --check and nothing differs), 1 --check found a difference, 2 usage or input error.
// The tool reads local files only and never uses the network. A regeneration from the same scenes is byte-identical.
//
// File-based apps publish with NativeAOT by default, which would restore the ILCompiler packages. This repository
// allows no packages beyond the .NET shared framework for tools (spec 02 section 2), so it is off.
#:property PublishAot=false
#:property InvariantGlobalization=true
#:project ../../src/PowerSharp.Graphics/PowerSharp.Graphics.csproj
#:project ../../tests/PowerSharp.Graphics.Testing/PowerSharp.Graphics.Testing.csproj
using System.Buffers;
using System.Globalization;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Binary;
using PowerSharp.Graphics.Testing;

return GoldenTool.Run(args, Console.Out, Console.Error);

/// <summary>Command line of the tool.</summary>
internal static class GoldenTool
{
    private const string SolutionFile = "PowerSharp.slnx";
    private const string Extension = ".psdl";

    public static int Run(string[] args, TextWriter output, TextWriter error)
    {
        bool check = false;
        string? root = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--check":
                    check = true;
                    break;
                case "--root" when i + 1 < args.Length:
                    root = args[++i];
                    break;
                case "-h" or "--help" or "help":
                    output.WriteLine("usage: dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs -- [--check] [--root <dir>]");
                    return 0;
                default:
                    error.WriteLine(string.Create(CultureInfo.InvariantCulture, $"RegeneratePsdlGoldens: unknown or incomplete argument '{args[i]}'. Use --help."));
                    return 2;
            }
        }

        try
        {
            root = root is null ? FindRoot() : Path.GetFullPath(root);
            return Execute(root, check, output);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            error.WriteLine("RegeneratePsdlGoldens: " + ex.Message);
            return 2;
        }
    }

    private static int Execute(string root, bool check, TextWriter output)
    {
        string sceneDirectory = Path.Combine(root, "tests", "scenes");
        string goldenDirectory = Path.Combine(root, "tests", "fixtures", "psdl");
        if (!check)
        {
            _ = Directory.CreateDirectory(goldenDirectory);
        }

        var owned = new HashSet<string>(StringComparer.Ordinal);
        int written = 0;
        int unchanged = 0;
        int skipped = 0;
        int differing = 0;
        foreach (ConformanceSceneInfo info in ConformanceScenes.ReadManifest(sceneDirectory))
        {
            DisplayList list = ConformanceScenes.Load(sceneDirectory, info.Name).List;
            byte[] bytes;
            try
            {
                var buffer = new ArrayBufferWriter<byte>();
                PsdlWriter.Write(list, buffer);
                bytes = buffer.WrittenSpan.ToArray();
            }
            catch (NotSupportedException ex)
            {
                skipped++;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"skipped    {info.Name}: not encodable yet ({Reason(ex.Message)})"));
                continue;
            }

            string fileName = info.Name + Extension;
            _ = owned.Add(fileName);
            string path = Path.Combine(goldenDirectory, fileName);
            if (File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
            {
                unchanged++;
                continue;
            }

            if (check)
            {
                differing++;
                output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"differs    {fileName}: {(File.Exists(path) ? "the committed file is not what the encoder writes" : "the file is missing")}"));
                continue;
            }

            File.WriteAllBytes(path, bytes);
            written++;
            output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"written    {fileName} ({bytes.Length} bytes)"));
        }

        int stale = 0;
        if (Directory.Exists(goldenDirectory))
        {
            foreach (string file in Directory.EnumerateFiles(goldenDirectory, "*" + Extension, SearchOption.TopDirectoryOnly).OrderBy(static f => f, StringComparer.Ordinal))
            {
                string name = Path.GetFileName(file);
                if (owned.Contains(name))
                {
                    continue;
                }

                stale++;
                if (check)
                {
                    differing++;
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"stale      {name}: no encodable scene owns it"));
                }
                else
                {
                    File.Delete(file);
                    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"deleted    {name}: no encodable scene owns it"));
                }
            }
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"golden files: {written} written, {unchanged} unchanged, {skipped} scenes not encodable yet, {stale} stale, {differing} differing."));
        if (check && differing != 0)
        {
            output.WriteLine("Run: dotnet run tools/RegeneratePsdlGoldens/RegeneratePsdlGoldens.cs, review the byte changes and commit the files with the encoder change.");
            return 1;
        }

        return 0;
    }

    private static string Reason(string message)
    {
        int end = message.IndexOf(" (", StringComparison.Ordinal);
        return end < 0 ? message.TrimEnd('.') : message[..end];
    }

    private static string FindRoot()
    {
        string? directory = Directory.GetCurrentDirectory();
        while (directory is not null && !File.Exists(Path.Combine(directory, SolutionFile)))
        {
            directory = Path.GetDirectoryName(directory);
        }

        return directory ?? throw new DirectoryNotFoundException($"The repository root ({SolutionFile}) was not found above the current directory; pass --root.");
    }
}
