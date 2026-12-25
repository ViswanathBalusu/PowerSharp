// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Makes a report from a template and JSON data. With an argument, the report is written to that file.

using PowerSharp.Samples.TemplateBinding;

byte[] template = ReportTemplate.Create();
Console.WriteLine("Needs: " + string.Join(", ", Report.RequiredNames(template)));

(byte[] file, string[] texts, _) = Report.Make(template, ReportTemplate.Data);
foreach (string text in texts)
{
    Console.WriteLine(text);
}

foreach (string error in Report.Check(template, """{ "title": "Without the rest" }"""))
{
    Console.WriteLine(error);
}

if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file);
}
