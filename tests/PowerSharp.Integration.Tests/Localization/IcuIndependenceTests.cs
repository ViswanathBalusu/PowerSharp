// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Integration.Tests.Localization;

/// <summary>The entry of the child process of <see cref="IcuIndependenceTests"/>; without a job it does nothing.</summary>
[TestClass]
public sealed class IcuIndependenceChildTests
{
    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void Child_FormatsTheFieldsWithTheGlobalizationModeOfItsProcess()
    {
        if (Environment.GetEnvironmentVariable(IcuIndependenceTests.JobVariable) is { Length: > 0 } job)
        {
            IcuIndependenceTests.RunJob(job);
        }
    }
}

/// <summary>
/// Field formatting does not depend on ICU (T35.14.05, NFR-NFR-235): the cached text of every date and time field format in several
/// languages is the same with invariant globalization and with the culture data of the machine. The mode is fixed at startup, so each
/// mode is a child process of this assembly with its own runtime configuration.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-NFR-235")]
public sealed class IcuIndependenceTests
{
    internal const string JobVariable = "POWERSHARP_ICU_JOB";

    private const string InvariantSwitch = "System.Globalization.Invariant";

    private static readonly DateTimeOffset s_now = new(2026, 3, 4, 17, 5, 9, TimeSpan.Zero);

    private static readonly string[] s_languages = ["en-US", "en-GB", "de-DE", "fr-FR", "tr-TR", "ar-SA", "he-IL", "ja-JP", "zh-CN", "ko-KR", "th-TH", "fa-IR"];

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    public void DateAndTimeFields_AreTheSameWithAndWithoutIcu()
    {
        DirectoryInfo work = Directory.CreateTempSubdirectory("powersharp-icu-");
        try
        {
            string[] without = RunInChild(work.FullName, invariant: true);
            string[] with = RunInChild(work.FullName, invariant: false);

            Assert.AreEqual(s_languages.Length * 13, without.Length);
            CollectionAssert.AreEqual(without, with);

            // 4 March 2026 in the two formats whose en-US text is plain: M/d/yyyy and H:mm.
            CollectionAssert.Contains(without, "en-US|1|3/4/2026");
            CollectionAssert.Contains(without, "en-US|10|17:05");
        }
        finally
        {
            work.Delete(recursive: true);
        }
    }

    /// <summary>Does the job of a child: writes "language|format|cached text" lines to the job file.</summary>
    internal static void RunJob(string jobFile)
    {
        bool invariant = AppContext.TryGetSwitch(InvariantSwitch, out bool value) && value;
        if (!invariant)
        {
            // Without real culture data the run would prove nothing. A current culture with another calendar is the hard case.
            Assert.AreEqual("İ", CultureInfo.GetCultureInfo("tr-TR").TextInfo.ToUpper("i"), "The child has no Turkish casing rules.");
            var thai = CultureInfo.GetCultureInfo("th-TH");
            CultureInfo.DefaultThreadCurrentCulture = thai;
            CultureInfo.CurrentCulture = thai;
        }

        var clock = new TestClock(s_now);
        var lines = new List<string>();
        using var presentation = Presentation.Create(new CreateOptions { TimeProvider = clock });
        Slide slide = presentation.Slides.Count > 0 ? presentation.Slides[0] : presentation.Slides.Add(presentation.Layouts[0]);
        slide.HeaderFooter.SetDateTimeVisible(true);
        foreach (string language in s_languages)
        {
            for (int format = 1; format <= 13; format++)
            {
                slide.HeaderFooter.DateTime = DateTimeItem.Auto(FieldType.DateTimeFormat(format), language);
                string cached = slide.Shapes.Shapes
                    .OfType<PowerSharp.Shapes.AutoShape>()
                    .SelectMany(static shape => shape.TextBody?.Paragraphs ?? (IEnumerable<Paragraph>)[])
                    .SelectMany(static paragraph => paragraph.Items)
                    .OfType<TextField>()
                    .Single(static field => field.Type.Kind == FieldType.DateTime.Kind)
                    .CachedText;
                lines.Add(string.Create(CultureInfo.InvariantCulture, $"{language}|{format}|{cached}"));
            }
        }

        File.WriteAllLines(jobFile, lines);
    }

    // Runs IcuIndependenceChildTests of this assembly with the given globalization mode and returns the lines it wrote.
    private static string[] RunInChild(string work, bool invariant)
    {
        string assembly = typeof(IcuIndependenceTests).Assembly.Location;
        string name = Path.ChangeExtension(assembly, null);
        JsonNode configuration = JsonNode.Parse(File.ReadAllText(name + ".runtimeconfig.json"))!;
        JsonObject options = configuration["runtimeOptions"]!.AsObject();
        options["configProperties"] ??= new JsonObject();
        options["configProperties"]![InvariantSwitch] = invariant;

        string mode = invariant ? "invariant" : "icu";
        string runtimeConfiguration = Path.Combine(work, mode + ".runtimeconfig.json");
        File.WriteAllText(runtimeConfiguration, configuration.ToJsonString());
        string job = Path.Combine(work, mode + ".txt");

        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = work,
        };
        foreach (string argument in new[]
        {
            "exec", "--runtimeconfig", runtimeConfiguration, "--depsfile", name + ".deps.json", assembly,
            "--filter", "FullyQualifiedName~IcuIndependenceChildTests", "--results-directory", Path.Combine(work, mode),
        })
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment[JobVariable] = job;
        using Process child = Process.Start(start)!;
        Task<string> output = child.StandardOutput.ReadToEndAsync();
        Task<string> error = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeSpan.FromMinutes(5)))
        {
            child.Kill(entireProcessTree: true);
            Assert.Fail("The child process of the " + mode + " run did not end.");
        }

        Assert.AreEqual(0, child.ExitCode, output.Result + error.Result);
        return File.ReadAllLines(job);
    }
}
