// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;

namespace PowerSharp.Conformance.Determinism;

/// <summary>
/// What a child run of <see cref="DeterminismHarness"/> changes about its environment (T36.16.02; FR-TST-281): culture, time zone, current
/// directory, thread-pool minimums and the degree of parallelism. Options and the time provider stay fixed. The changes are made in the child
/// only, so the variation costs no run of its own.
/// </summary>
/// <param name="Culture">The culture of the child's threads.</param>
/// <param name="TimeZone">The IANA id of the local time zone.</param>
/// <param name="Folder">The folder, below the work folder, that is the current directory of the child.</param>
/// <param name="MinThreads">The minimum worker and completion threads of the thread pool.</param>
/// <param name="MaxDegreeOfParallelism">What the subjects pass as <c>MaxDegreeOfParallelism</c>.</param>
public sealed record EnvironmentVariation(string Culture, string TimeZone, string Folder, int MinThreads, int MaxDegreeOfParallelism)
{
    private static int s_parallelism = 1;

    /// <summary>
    /// Gets the instruction sets that the runtime of the child does not use, as assignments of its configuration without the prefix <c>DOTNET_</c>, separated by semicolons
    /// (<c>EnableAVX2=0</c>), or an empty string. The runtime reads them at its start, so the parent sets them; a child cannot apply them to itself.
    /// </summary>
    public string InstructionSets { get; init; } = string.Empty;

    /// <summary>Gets the variation of the harness: Turkish casing, a zone with a 45-minute offset, another directory and more threads.</summary>
    public static EnvironmentVariation Altered { get; } = new("tr-TR", "Pacific/Chatham", "varied directory", Environment.ProcessorCount + 7, 4);

    /// <summary>
    /// Gets the settings of <see cref="InstructionSets"/> that change what the code of this processor uses: on x64 no vectors at all, those of 128 bits, those of 256 bits
    /// without and with AVX2; on Arm64 no vectors at all, and none of the extensions of the base set. The names are those of the runtime (<c>clrconfignames.h</c>); one that a
    /// runtime does not know has no effect, so both names of the AVX-512 switch are there. <c>DeterminismVariationTests</c> checks that a setting took effect.
    /// </summary>
    public static IReadOnlyList<string> InstructionSetSettings { get; } = RuntimeInformation.ProcessArchitecture == Architecture.Arm64
        ? ["EnableHWIntrinsic=0", "EnableArm64Aes=0;EnableArm64Atomics=0;EnableArm64Crc32=0;EnableArm64Dczva=0;EnableArm64Dp=0;EnableArm64Rdm=0;EnableArm64Rcpc=0;EnableArm64Sha1=0;EnableArm64Sha256=0;EnableArm64Sve=0"]
        : ["EnableHWIntrinsic=0", "EnableAVX=0", "EnableAVX2=0", "EnableAVX512=0;EnableAVX512F=0"];

    /// <summary>Gets the degree of parallelism of this process: 1, or that of the variation in a child that applied one.</summary>
    public static int CurrentMaxDegreeOfParallelism => s_parallelism;

    /// <inheritdoc/>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Culture}, {TimeZone}, directory '{Folder}', {MinThreads} threads, parallelism {MaxDegreeOfParallelism}{(InstructionSets.Length > 0 ? ", " + InstructionSets : string.Empty)}");
    }

    internal string Serialize()
    {
        return string.Join('|', Culture, TimeZone, Folder, MinThreads.ToString(CultureInfo.InvariantCulture), MaxDegreeOfParallelism.ToString(CultureInfo.InvariantCulture), InstructionSets);
    }

    internal static EnvironmentVariation Parse(string text)
    {
        string[] fields = text.Split('|');
        return new EnvironmentVariation(fields[0], fields[1], fields[2], int.Parse(fields[3], CultureInfo.InvariantCulture), int.Parse(fields[4], CultureInfo.InvariantCulture)) { InstructionSets = fields[5] };
    }

    /// <summary>Adds the variables of the variation to the environment of a child process that is about to start.</summary>
    internal void AddTo(IDictionary<string, string?> environment)
    {
        environment["TZ"] = TimeZone;
        foreach (string setting in InstructionSets.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] assignment = setting.Split('=');
            environment["DOTNET_" + assignment[0]] = assignment[1];
        }
    }

    /// <summary>
    /// Applies the variation to this process; the test platform sets its own current directory, so it is set here. On Unix the parent sets <c>TZ</c>. On Windows
    /// .NET ignores <c>TZ</c> and changing the zone of the machine is not the harness's to do, so the cached local zone of
    /// <see cref="TimeZoneInfo"/> is replaced; the self-test fails when a runtime no longer has that field.
    /// </summary>
    internal void Apply(string workFolder)
    {
        var culture = CultureInfo.GetCultureInfo(Culture);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        Environment.CurrentDirectory = Directory.CreateDirectory(Path.Combine(workFolder, Folder)).FullName;
        _ = ThreadPool.SetMinThreads(MinThreads, MinThreads);
        s_parallelism = MaxDegreeOfParallelism;
        if (OperatingSystem.IsWindows())
        {
            SetLocalZone(TimeZoneInfo.FindSystemTimeZoneById(TimeZone));
        }
    }

    private static void SetLocalZone(TimeZoneInfo zone)
    {
        _ = TimeZoneInfo.Local;
        object cache = typeof(TimeZoneInfo).GetField("s_cachedData", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null)
            ?? throw new InvalidOperationException("TimeZoneInfo has no s_cachedData field; the Windows time zone variation needs another way.");
        FieldInfo local = cache.GetType().GetField("_localTimeZone", BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException("TimeZoneInfo's cache has no _localTimeZone field; the Windows time zone variation needs another way.");
        local.SetValue(cache, zone);
    }
}
