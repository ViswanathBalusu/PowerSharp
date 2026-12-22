// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Conformance.RoundTrip;

/// <summary>
/// The load and save functions that a round trip tests (T36.03.04). The harness knows nothing of the library: a format epic registers its format with
/// <see cref="RoundTripSubject.Create{T}"/>, and the tests of the harness register functions that do nothing or that do damage.
/// </summary>
public interface IRoundTripSubject
{
    /// <summary>Gets the format it loads and saves, as <c>CorpusFile.Format</c> writes it, for example <c>pptx</c>. Corpus files of another format are skipped.</summary>
    string Format { get; }

    /// <summary>Loads a document.</summary>
    /// <param name="input">The file, at its start; it can be read and sought and not written.</param>
    /// <returns>The document. The harness disposes it when it is disposable.</returns>
    object Load(Stream input);

    /// <summary>Saves a document in the format it was loaded from, without an edit.</summary>
    /// <param name="document">What <see cref="Load"/> returned.</param>
    /// <param name="output">Where the file goes.</param>
    void Save(object document, Stream output);
}

/// <summary>Makes an <see cref="IRoundTripSubject"/> of two functions.</summary>
public static class RoundTripSubject
{
    /// <summary>Makes a subject.</summary>
    /// <typeparam name="T">The type of the document.</typeparam>
    /// <param name="format">The format, for example <c>pptx</c>.</param>
    /// <param name="load">Loads a document.</param>
    /// <param name="save">Saves a document.</param>
    /// <returns>The subject.</returns>
    public static IRoundTripSubject Create<T>(string format, Func<Stream, T> load, Action<T, Stream> save)
        where T : class
    {
        ArgumentException.ThrowIfNullOrEmpty(format);
        ArgumentNullException.ThrowIfNull(load);
        ArgumentNullException.ThrowIfNull(save);
        return new FunctionSubject<T>(format, load, save);
    }

    private sealed class FunctionSubject<T>(string format, Func<Stream, T> load, Action<T, Stream> save) : IRoundTripSubject
        where T : class
    {
        public string Format => format;

        public object Load(Stream input)
        {
            return load(input);
        }

        public void Save(object document, Stream output)
        {
            save((T)document, output);
        }
    }
}
