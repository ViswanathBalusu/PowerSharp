// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// One output that must not depend on the run: a save, a render or an export of an input. The function is a static method, so that a child process can find it by its type and name.
/// </summary>
public sealed class DeterminismSubject
{
    /// <summary>Initializes a subject.</summary>
    /// <param name="name">The name in failure messages.</param>
    /// <param name="produce">A static method (no lambda, no instance) that gives the output of an input.</param>
    public DeterminismSubject(string name, Func<byte[], byte[]> produce)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(produce);
        if (!produce.Method.IsStatic)
        {
            throw new ArgumentException("The function of the subject '" + name + "' must be a named static method.", nameof(produce));
        }

        Name = name;
        Produce = produce;
    }

    /// <summary>Gets the name.</summary>
    public string Name { get; }

    /// <summary>Gets the function.</summary>
    public Func<byte[], byte[]> Produce { get; }
}

/// <summary>The subjects that the epics register; the nightly determinism job runs them all over the corpus.</summary>
public static class DeterminismSubjects
{
    private static readonly List<DeterminismSubject> s_all = [new("save-pptx", SavePptx)];

    /// <summary>Gets the registered subjects.</summary>
    public static IReadOnlyList<DeterminismSubject> All => s_all;

    /// <summary>Registers a subject of an epic (a render or an export).</summary>
    /// <param name="subject">The subject.</param>
    public static void Register(DeterminismSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        s_all.Add(subject);
    }

    /// <summary>Loads a PPTX and saves it.</summary>
    public static byte[] SavePptx(byte[] input)
    {
        using var presentation = Presentation.Load(new MemoryStream(input, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}

/// <summary>
/// The determinism runner (T36.16.01; FR-TST-280, FR-TST-282): a subject produces its output twice in this process and once in a child process, and the outputs are compared byte by
/// byte. The child is this assembly, run with a filter that selects <c>DeterminismChildTests</c>, which finds the job in <see cref="JobVariable"/>.
/// </summary>
public static class DeterminismHarness
{
    /// <summary>The environment variable that names the job file of a child process.</summary>
    public const string JobVariable = "POWERSHARP_DETERMINISM_JOB";

    private static readonly TimeSpan s_childTimeout = TimeSpan.FromMinutes(10);

    /// <summary>Runs a subject over inputs.</summary>
    /// <param name="subject">The subject.</param>
    /// <param name="inputs">The inputs with the names of the failure messages.</param>
    /// <returns><see langword="null"/> when every output is the same three times, otherwise the first difference.</returns>
    public static string? Run(DeterminismSubject subject, IReadOnlyList<(string Name, byte[] Data)> inputs)
    {
        ArgumentNullException.ThrowIfNull(subject);
        ArgumentNullException.ThrowIfNull(inputs);
        var first = new List<byte[]>(inputs.Count);
        foreach ((string name, byte[] data) in inputs)
        {
            byte[] one = subject.Produce([.. data]);
            byte[] two = subject.Produce([.. data]);
            if (Describe(one, two) is { } difference)
            {
                return Failure(subject, name, "the second run in the same process", difference);
            }

            first.Add(one);
        }

        List<byte[]> child = RunInChild(subject, inputs);
        for (int i = 0; i < inputs.Count; i++)
        {
            if (Describe(first[i], child[i]) is { } difference)
            {
                return Failure(subject, inputs[i].Name, "the run in a child process", difference);
            }
        }

        return null;
    }

    /// <summary>
    /// Describes the first difference of two outputs: the byte offset and, for packages (ZIP), the first differing part with the offset in it.
    /// </summary>
    /// <returns><see langword="null"/> when they are the same.</returns>
    public static string? Describe(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        if (expected.SequenceEqual(actual))
        {
            return null;
        }

        string message = "differs from the first run at byte " + Offset(expected, actual) + " (lengths " + expected.Length + " and " + actual.Length + ")";
        return IsZip(expected) && IsZip(actual) ? message + "; " + DescribeParts(expected.ToArray(), actual.ToArray()) : message;
    }

    /// <summary>Does the job of a child process: finds the function of the job, and writes its output of each input.</summary>
    internal static void RunJob(string jobFile)
    {
        string[] job = File.ReadAllLines(jobFile);
        Type type = Assembly.LoadFrom(job[0]).GetType(job[1], throwOnError: true)!;
        MethodInfo method = type.GetMethod(job[2], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, [typeof(byte[])])
            ?? throw new InvalidOperationException("No static method " + job[2] + "(byte[]) in " + job[1] + ".");
        Func<byte[], byte[]> produce = method.CreateDelegate<Func<byte[], byte[]>>();
        for (int i = 4; i < job.Length; i++)
        {
            File.WriteAllBytes(Path.Combine(job[3], (i - 4) + ".out"), produce(File.ReadAllBytes(job[i])));
        }
    }

    private static List<byte[]> RunInChild(DeterminismSubject subject, IReadOnlyList<(string Name, byte[] Data)> inputs)
    {
        DirectoryInfo work = Directory.CreateTempSubdirectory("powersharp-determinism-");
        try
        {
            MethodInfo method = subject.Produce.Method;
            List<string> job = [method.DeclaringType!.Assembly.Location, method.DeclaringType.FullName!, method.Name, work.FullName];
            for (int i = 0; i < inputs.Count; i++)
            {
                string input = Path.Combine(work.FullName, i + ".in");
                File.WriteAllBytes(input, inputs[i].Data);
                job.Add(input);
            }

            string jobFile = Path.Combine(work.FullName, "job.txt");
            File.WriteAllLines(jobFile, job);

            string directory = Path.GetDirectoryName(typeof(DeterminismHarness).Assembly.Location)!;
            var start = new ProcessStartInfo(Path.Combine(directory, "PowerSharp.Conformance" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty)))
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = work.FullName,
            };
            foreach (string argument in new[] { "--filter", "FullyQualifiedName~DeterminismChildTests", "--results-directory", Path.Combine(work.FullName, "results") })
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment[JobVariable] = jobFile;
            using Process child = Process.Start(start)!;
            Task<string> output = child.StandardOutput.ReadToEndAsync();
            Task<string> error = child.StandardError.ReadToEndAsync();
            if (!child.WaitForExit(s_childTimeout))
            {
                child.Kill(entireProcessTree: true);
                throw new TimeoutException("The child process of " + subject.Name + " did not end within " + s_childTimeout + ".");
            }

            if (child.ExitCode != 0)
            {
                throw new InvalidOperationException("The child process of " + subject.Name + " failed with " + child.ExitCode + ":\n" + output.Result + error.Result);
            }

            return [.. Enumerable.Range(0, inputs.Count).Select(i => File.ReadAllBytes(Path.Combine(work.FullName, i + ".out")))];
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    private static string Failure(DeterminismSubject subject, string input, string run, string difference)
    {
        return "Subject '" + subject.Name + "', input '" + input + "': the output of " + run + " " + difference + ".";
    }

    private static int Offset(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual)
    {
        return expected.CommonPrefixLength(actual);
    }

    private static bool IsZip(ReadOnlySpan<byte> data)
    {
        return data.Length >= 4 && BinaryPrimitives.ReadUInt32LittleEndian(data) == 0x04034B50;
    }

    private static string DescribeParts(byte[] expected, byte[] actual)
    {
        List<(string Name, byte[] Data)> one = Parts(expected);
        List<(string Name, byte[] Data)> two = Parts(actual);
        for (int i = 0; i < Math.Min(one.Count, two.Count); i++)
        {
            if (one[i].Name != two[i].Name)
            {
                return "first differing part: entry " + i + " is '" + one[i].Name + "' and then '" + two[i].Name + "'";
            }

            if (!one[i].Data.AsSpan().SequenceEqual(two[i].Data))
            {
                int offset = Offset(one[i].Data, two[i].Data);
                return "first differing part '" + one[i].Name + "' at byte " + offset + ": '" + Excerpt(one[i].Data, offset) + "' and '" + Excerpt(two[i].Data, offset) + "'";
            }
        }

        return one.Count != two.Count ? "the packages hold " + one.Count + " and " + two.Count + " parts" : "the parts are the same, the ZIP records differ";
    }

    private static string Excerpt(byte[] data, int offset)
    {
        int from = Math.Max(0, offset - 20);
        return Encoding.UTF8.GetString(data, from, Math.Min(60, data.Length - from));
    }

    private static List<(string Name, byte[] Data)> Parts(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        var parts = new List<(string, byte[])>(zip.Entries.Count);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            parts.Add((entry.FullName, copy.ToArray()));
        }

        return parts;
    }
}
