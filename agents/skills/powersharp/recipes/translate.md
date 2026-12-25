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

For a language that is written from right to left, mirror the slides after the import. Places, text directions, tables and chart axes change sides; logos and pictures are not flipped. Name what must stay as it is in `keepUnmirrored`:

```json
{ "ops": [ { "op": "mirrorForRtl", "targetLanguage": "ar" } ], "lint": true }
```

To see before the translation whether longer texts fit, open a copy of the deck and use `pseudoLocalize` on it. The operation replaces the texts with ones that can still be read and are 40 percent longer:

```json
{ "ops": [ { "op": "pseudoLocalize", "asNewDeck": false } ], "lint": true }
```

For a few words, change the texts directly and say which language they are in. The spelling checker and screen readers need it:

```json
{ "ops": [ { "op": "setText", "target": "slide#1/shape#1", "text": "Plan für den Sommer" }, { "op": "setLanguage", "target": "slide#1", "language": "de-DE" } ] }
```
