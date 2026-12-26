// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The handler of the serverless sample turns a mounted presentation into a PDF and tells its exit code (T40.33.02).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-ENH-321")]
public sealed class ServerlessSampleTests
{
    [TestMethod]
    public void Handler_ConvertsAMountedPresentation()
    {
        using var folder = new TestTempDirectory();
        string input = Path.Combine(folder.Path, "deck.pptx");
        string output = Path.Combine(folder.Path, "deck.pdf");
        using (var presentation = Presentation.Create())
        {
            _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            presentation.Save(input);
        }

        Assert.AreEqual(0, Run(input, output));
        Assert.AreEqual("%PDF-", Encoding.Latin1.GetString(File.ReadAllBytes(output), 0, 5));
    }

    [TestMethod]
    public void Handler_LeavesNoFileForAnInputThatIsNoPresentation()
    {
        using var folder = new TestTempDirectory();
        string input = Path.Combine(folder.Path, "deck.pptx");
        string output = Path.Combine(folder.Path, "deck.pdf");
        File.WriteAllText(input, "not a presentation");

        Assert.AreEqual(1, Run(input, output));
        Assert.IsFalse(File.Exists(output));
    }

    [TestMethod]
    public void Handler_RefusesWrongArguments()
    {
        Assert.AreEqual(2, Run("a.pptx", "a.pdf", "more"));
    }

    private static int Run(params string[] arguments)
    {
        MethodInfo entry = Assembly.Load("PowerSharp.Samples.Serverless").EntryPoint!;
        return (int)entry.Invoke(null, [arguments])!;
    }
}
