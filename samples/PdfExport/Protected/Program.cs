// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A PDF that is encrypted with AES-256: a user password opens it, and readers that follow the permissions allow printing but no copying or changing (IR-PDF-001).
// The permissions are a request to the reader, not a protection; only the password keeps the content secret. The first argument is the file to write.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;

using var presentation = Presentation.Create();
presentation.Properties.Core.Title = "Annual report";
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
_ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Annual report");

// A program gets the passwords from its user or its secret store. This one makes up new ones for each run.
using var userPassword = SecretValue.FromChars(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
using var ownerPassword = SecretValue.FromChars(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));

var options = new PdfExportOptions
{
    Encryption = new PdfEncryptionOptions
    {
        UserPassword = userPassword,
        OwnerPassword = ownerPassword,
        Algorithm = PdfEncryptionAlgorithm.Aes256,
        Permissions = PdfPermissions.Print | PdfPermissions.PrintHighQuality | PdfPermissions.ExtractForAccessibility,
    },
};
using var file = new MemoryStream();
_ = presentation.SaveAsPdf(file, options);
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

string text = Encoding.Latin1.GetString(file.ToArray());
Console.WriteLine($"encrypted {text.Contains("/Encrypt", StringComparison.Ordinal)}, AES-256 {text.Contains("/AESV3", StringComparison.Ordinal)}");
