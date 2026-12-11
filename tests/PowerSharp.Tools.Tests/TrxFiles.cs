using System.Globalization;
using System.Text;
using System.Xml.Linq;

namespace PowerSharp.Tools.Tests;

/// <summary>One test of a generated TRX file.</summary>
/// <param name="ClassName">Full name of the test class.</param>
/// <param name="Method">Method name.</param>
/// <param name="Outcome">TRX outcome word: Passed, Failed, NotExecuted, Timeout.</param>
/// <param name="Message">Failure message.</param>
/// <param name="DisplayName">Display name when it differs from the method name (data rows).</param>
/// <param name="Seconds">Duration in seconds.</param>
internal sealed record FakeTest(string ClassName, string Method, string Outcome, string? Message = null, string? DisplayName = null, double Seconds = 0.01)
{
    public static FakeTest Pass(string method, string className = "Tests.Sample")
    {
        return new FakeTest(className, method, "Passed");
    }

    public static FakeTest Fail(string method, string message = "boom", string className = "Tests.Sample")
    {
        return new FakeTest(className, method, "Failed", message);
    }
}

/// <summary>Writes TRX files in the shape Microsoft.Testing.Extensions.TrxReport writes them.</summary>
internal static class TrxFiles
{
    private static readonly XNamespace s_ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    /// <summary>Writes <c>&lt;suite&gt;_net10.0_x64.trx</c> into a directory.</summary>
    /// <param name="directory">Target directory; created when missing.</param>
    /// <param name="suite">Suite (assembly) name.</param>
    /// <param name="tests">The tests.</param>
    /// <returns>The path of the file.</returns>
    public static string Write(string directory, string suite, params FakeTest[] tests)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, suite + "_net10.0_x64.trx");
        File.WriteAllText(path, Build(suite, tests).ToString(), new UTF8Encoding(false));
        return path;
    }

    /// <summary>Builds the TRX document.</summary>
    /// <param name="suite">Suite name.</param>
    /// <param name="tests">The tests.</param>
    /// <returns>The document.</returns>
    public static XDocument Build(string suite, IEnumerable<FakeTest> tests)
    {
        XElement results = new(s_ns + "Results");
        XElement definitions = new(s_ns + "TestDefinitions");
        int index = 0;
        foreach (FakeTest test in tests)
        {
            index++;
            string name = test.DisplayName ?? test.Method;
            string id = Guid.ParseExact(index.ToString("D32", CultureInfo.InvariantCulture), "N").ToString();
            XElement result = new(
                s_ns + "UnitTestResult",
                new XAttribute("executionId", id),
                new XAttribute("testId", id),
                new XAttribute("testName", name),
                new XAttribute("duration", TimeSpan.FromSeconds(test.Seconds).ToString("c", CultureInfo.InvariantCulture)),
                new XAttribute("outcome", test.Outcome));
            if (test.Message is not null)
            {
                result.Add(new XElement(s_ns + "Output", new XElement(s_ns + "ErrorInfo", new XElement(s_ns + "Message", test.Message))));
            }

            results.Add(result);
            definitions.Add(new XElement(
                s_ns + "UnitTest",
                new XAttribute("name", name),
                new XAttribute("id", id),
                new XElement(s_ns + "TestMethod", new XAttribute("className", test.ClassName), new XAttribute("name", test.Method))));
        }

        return new XDocument(new XElement(s_ns + "TestRun", new XAttribute("id", suite), results, definitions));
    }
}
