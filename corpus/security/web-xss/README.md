# Script injection corpus of the web exports

`payloads.json` has texts and addresses that would run a script in a page that writes them without care: elements and attributes that run something, the ends of every context that a page
has (attribute, title, style, script, JSON, comment, CDATA), character references, template syntax, and the spellings of `javascript:` that browsers accept. Each has an ID that a failed test names.
The payloads were written for this repository. All of them only call `alert`, which the tests record in place of the dialog.

`tests/PowerSharp.Export.Web.Tests/Visual/WebSecurityTests.cs` (T30.27.05, TR-WEB-013) makes a deck with a slide for each text, which stands in the text, the alternative text, the screen tip of a
link, a table, a chart, the notes, a comment and its author, the names of shapes and sections and the title of the deck, and with a link for each address. It exports the deck in every layout of
the HTML export, in the HTML5 export, with templates that write values of the model into every context, and as HTML of a text. It opens every page and every picture beside it in Chromium,
Firefox and WebKit, sends the events that inline handlers wait for, and fails when a dialog was opened, a script failed, something was written to the console as an error, the policy of the page was violated,
or the page has an element, an attribute or an address that can run a script.

| Export | Opened in a browser |
|---|---|
| HTML: document, slide show, a file for each slide; the pictures beside the page | yes |
| HTML5 | yes |
| HTML of a text | yes, inside a page of the test |
| Markdown | no: a browser shows the file as text. The escaping is checked by the Markdown tests |
| XAML, GIF, frames | no: they have no context of HTML |

To add a payload, add an entry with a new ID. Nothing else has to change.
