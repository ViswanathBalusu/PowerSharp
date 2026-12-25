// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A deck is saved with a password, so that its content is encrypted, and opened again.

using System.Security.Cryptography;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;

// A program gets the password from its user or its secret store. This one makes up a new one for each run.
using var password = SecretValue.FromChars(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

using var file = new MemoryStream();
using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Confidential");
    presentation.Security.SetPassword(password);
    presentation.Save(file, DocumentFormat.Pptx);
}

file.Position = 0;
PresentationInfo info = Presentation.Inspect(file);
Console.WriteLine($"encrypted {info.IsEncrypted}");

file.Position = 0;
try
{
    using var refused = Presentation.Load(file);
    Console.WriteLine("opened without the password");
}
catch (PowerSharpException exception)
{
    Console.WriteLine($"without the password: {exception.Code}");
}

file.Position = 0;
using var opened = Presentation.Load(file, new LoadOptions { Password = password });
Console.WriteLine($"with the password: slides {opened.Slides.Count}, {opened.Security.Encryption?.Cipher} {opened.Security.Encryption?.KeyBits}");
