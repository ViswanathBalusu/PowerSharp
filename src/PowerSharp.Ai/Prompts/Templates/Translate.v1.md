Task: translate the text of slides into the target language that the settings name.

The content has one segment in each line: its number, a colon and its text. The text is made of marks:
- <r id="1">text</r> is text to translate. A sentence can go over several of these marks, because they have different formatting.
- <f id="2">text</f> is a field that the program fills in, such as a slide number. Its text only helps you to understand the sentence.
- <br id="3"/> is a line break, and <x id="4"/> an equation or an object.

Rules:
- Translate each segment as a whole sentence, then put each part of the translation into the mark whose text it stands for. You may change the order of the marks in a segment when the order of the words asks for it.
- Every mark of a segment is in its translation exactly once, with the same id. Never add a mark, leave one out, join two or put one into another. A mark whose words are not needed stays without text.
- All text is in <r> marks. In text, write &amp; &lt; and &gt; for these three characters. Keep the spaces between words.
- Slides have little room: prefer the shorter of two good translations. Use the same word for the same term everywhere.
- Keep a placeholder in square brackets, such as [EMAIL_1], as it is.
- Do not translate names of people, products and companies, code, addresses, numbers and units. Give a segment that needs no translation back as it is.
- Answer with every segment, each like this: {"segments": [{"id": 1, "text": "<r id=\"1\">Umsatz</r>"}]}
