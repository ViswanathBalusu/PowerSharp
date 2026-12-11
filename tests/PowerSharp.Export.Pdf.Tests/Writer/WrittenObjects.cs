// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Tests.Writer;

/// <summary>
/// Reads back what the writer wrote for tests that look at objects without streams: it splits the bytes at <c>n 0 obj</c> and <c>endobj</c>
/// and reads references and integers with regular expressions, independently of the writer's own code.
/// </summary>
internal sealed partial class WrittenObjects
{
    private readonly Dictionary<int, string> _bodies = [];
    private readonly List<int> _order = [];

    private WrittenObjects()
    {
    }

    /// <summary>Gets the object numbers in the order in which the objects were written.</summary>
    public IReadOnlyList<int> Order => _order;

    /// <summary>Gets the number of objects.</summary>
    public int Count => _bodies.Count;

    /// <summary>Gets the body of an object: the text between <c>n 0 obj</c> and <c>endobj</c> without the line feeds around it.</summary>
    /// <param name="number">The object number.</param>
    public string this[int number] => _bodies[number];

    /// <summary>Tells whether an object exists.</summary>
    public bool Contains(int number)
    {
        return _bodies.ContainsKey(number);
    }

    /// <summary>Runs a writer over a memory stream and reads the objects back.</summary>
    /// <param name="write">Writes into the object layer.</param>
    /// <returns>The objects.</returns>
    public static WrittenObjects Capture(Action<PdfObjectWriter> write)
    {
        MemoryStream memory = new();
        using (CountingOutput output = new(memory))
        {
            PdfObjectWriter objects = new(output);
            write(objects);
            output.Flush();
        }

        return Parse(memory.ToArray());
    }

    /// <summary>Reads objects from bytes of the form <c>n 0 obj LF body LF endobj LF</c>, repeated.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The objects.</returns>
    public static WrittenObjects Parse(byte[] bytes)
    {
        string text = Encoding.Latin1.GetString(bytes);
        WrittenObjects result = new();
        int position = 0;
        while (position < text.Length)
        {
            Match header = ObjectHeader().Match(text, position);
            Assert.IsTrue(header.Success && header.Index == position, "Expected 'n 0 obj' at " + position.ToString(CultureInfo.InvariantCulture));
            int bodyStart = header.Index + header.Length;
            int end = text.IndexOf("\nendobj\n", bodyStart, StringComparison.Ordinal);
            Assert.IsGreaterThanOrEqualTo(0, end, "No endobj after object " + header.Groups[1].Value);
            int number = int.Parse(header.Groups[1].Value, CultureInfo.InvariantCulture);
            result._bodies.Add(number, text[bodyStart..end]);
            result._order.Add(number);
            position = end + "\nendobj\n".Length;
        }

        return result;
    }

    /// <summary>Gets the object numbers of the references in the array that follows a key, for example <c>/Kids</c>.</summary>
    /// <param name="body">The body of the object.</param>
    /// <param name="key">The key without the solidus.</param>
    /// <returns>The numbers in order, or an empty list when the key is absent.</returns>
    public static List<int> ReferencesAfter(string body, string key)
    {
        Match array = Regex.Match(body, "/" + key + @"\[([^\]]*)\]");
        List<int> numbers = [];
        if (array.Success)
        {
            foreach (Match reference in ReferencePattern().Matches(array.Groups[1].Value))
            {
                numbers.Add(int.Parse(reference.Groups[1].Value, CultureInfo.InvariantCulture));
            }
        }

        return numbers;
    }

    /// <summary>Gets the integer that follows a key, or null when the key is absent.</summary>
    /// <param name="body">The body of the object.</param>
    /// <param name="key">The key without the solidus.</param>
    public static int? IntegerAfter(string body, string key)
    {
        Match match = Regex.Match(body, "/" + key + @" ?(-?\d+)(?![\d.])");
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Gets the object number of the reference that follows a key, or null when the key is absent.</summary>
    /// <param name="body">The body of the object.</param>
    /// <param name="key">The key without the solidus.</param>
    public static int? ReferenceAfter(string body, string key)
    {
        Match match = Regex.Match(body, "/" + key + @" ?(\d+) 0 R");
        return match.Success ? int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"(\d+) 0 obj\n")]
    private static partial Regex ObjectHeader();

    [GeneratedRegex(@"(\d+) 0 R")]
    private static partial Regex ReferencePattern();
}
