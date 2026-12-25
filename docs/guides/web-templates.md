# Web templates

The pages of the HTML and HTML5 exports are templates. Replace one by its key; the others stay. A template is your own markup, and it is not checked, so never build one from text of a deck or a user.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Templating;
static Presentation presentation = null!;
static Stream output = null!;
-->

## Replace a template

```csharp
HtmlTemplateSet templates = HtmlTemplateSet.Default.With(
    HtmlTemplateSet.Foot,
    "<footer>{{deckTitle}}</footer>" + HtmlTemplateSet.Default.GetText(HtmlTemplateSet.Foot));
_ = presentation.SaveAsHtml(output, new HtmlExportOptions { Templates = templates });
```

`HtmlTemplateSet.Keys` lists the keys: the pages (`Document`, `SlideShow`, `Index`, `Slide`) and the parts they include (`Head`, `Header`, `SlideList`, `Slides`, `Controls`, `Steps`, `Foot`). `Html5TemplateSet` has those of the HTML5 page; set it as `Html5ExportOptions.Templates`.

## The language

| Form | Meaning |
|---|---|
| `{{name}}` | the value, escaped for the place where it stands |
| `{{{html}}}` | markup that the export itself made |
| `{{#if id}} ... {{/if}}` | written when the value is there |
| `{{#each slides}} ... {{/each}}` | once for each item |
| `{{> html-head}}` | another template of the set |

Templates cannot run code, use reflection or read files.

## The values

Every template reads the same object: `title`, `deckTitle`, `description`, `language`, `interfaceLanguage`, `generator`, `bodyClass`, `slideCount`, the list `slides` (`title`, `number`, `ref`, `href`), and the list `groups` of the slides of the page by section (`id`, `name`, `slides`). A page of one slide also has `first`, `previous`, `next` and `index`. `styles`, `start`, `end`, `fonts` and `script` are markup for `{{{ }}}`.

A style sheet or script that a template adds is not part of the content security policy of the result.

Sample: [Templates](../../samples/WebExport/Templates/Program.cs).
