# Translating a deck

Translate through XLIFF 2.1, so that formatting, links and fields stay where they are.

1. Export the texts. In .NET this is `ExportXliff`:

   ```csharp
   using var texts = File.Create("deck.xlf");
   deck.ExportXliff(texts, new XliffOptions { TargetLanguage = "de-DE", IncludeNotes = true });
   ```

2. Write a `<target>` after each `<source>`. Keep every `<pc>` and `<ph>` element with its `id`; they stand for formatting. Do not translate names of products and people.
3. Import the finished file. Write its whole text in place of `TRANSLATED_FILE`:

```json
{ "ops": [ { "op": "importXliff", "xliff": "TRANSLATED_FILE" } ], "lint": true }
```

4. German and Finnish texts are often a third longer than English ones. Correct what the linter finds, and look at the slides.

For a few words, change the texts directly and say which language they are in. The spelling checker and screen readers need it:

```json
{ "ops": [ { "op": "setText", "target": "slide#1/shape#1", "text": "Plan für den Sommer" }, { "op": "setLanguage", "target": "slide#1", "language": "de-DE" } ] }
```
