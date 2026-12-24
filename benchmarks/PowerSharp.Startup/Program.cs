// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp;

// Each scenario does its work, prints the marker line of ColdRunner.Marker and ends. "empty" is the cost of the process alone.
switch (args)
{
    case ["empty"]:
        break;
    case ["create"]:
        using (var presentation = Presentation.Create())
        using (var target = new MemoryStream())
        {
            presentation.Save(target, DocumentFormat.Pptx);
        }

        break;
    case ["load", var path]:
        using (var presentation = Presentation.Load(File.ReadAllBytes(path)))
        {
            _ = presentation.Slides.Count;
        }

        break;
    default:
        Console.Error.WriteLine("usage: PowerSharp.Startup empty | create | load <deck>");
        return 2;
}

Console.WriteLine("POWERSHARP-MARK " + args[0]);
return 0;
