# Theme operations

The operations on themes (spec 08 section 12). Each section has a request and the result that PowerSharp gave for it on a new deck with one slide that holds one rectangle. Read the theme colors, fonts and color variants of each master from the TemplateView before you change them. The refs are those of the example deck.

## applyTheme

Replaces the theme of masters (all of them without `masters`) with a built-in theme, a theme blob or the theme of another deck.

Request:

```json
{ "ops": [ { "op": "applyTheme", "theme": { "builtIn": "PowerSharp" } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "applyTheme",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 5
  }
}
```

## applyDesign

Takes the masters and layouts of a template deck that the host opened; `useTemplateSlideSize` also takes its slide size.

Request:

```json
{ "ops": [ { "op": "applyDesign", "template": { "deck": "brand" } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "applyDesign",
      "id": null,
      "status": "applied",
      "created": [
        "master:2147483660"
      ],
      "changed": [
        "slide:256"
      ],
      "deleted": [
        "master:2147483648"
      ],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [
      {
        "ruleId": "PSL3801",
        "severity": "warning",
        "ref": "slide:256",
        "message": "Slide has no title (title placeholder empty or missing). The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.",
        "values": {},
        "thresholds": {},
        "suggestedOps": []
      },
      {
        "ruleId": "PSL3829",
        "severity": "info",
        "ref": "slide:256/shape:2",
        "message": "Font or color outside the theme (off-brand). The color #4472C4 is not a color of the theme.",
        "values": {
          "color": "#4472C4"
        },
        "thresholds": {
          "maxDeltaE": 1
        },
        "suggestedOps": []
      }
    ],
    "notes": [],
    "version": 5
  },
  "diff": [
    {
      "ref": "master:2147483660",
      "after": {
        "ref": "master:2147483660",
        "name": "PowerSharp",
        "layouts": [
          {
            "ref": "layout:2147483661",
            "name": "Title Slide",
            "type": "title",
            "placeholders": [
              {
                "type": "ctrTitle",
                "index": 0,
                "boundsEmu": {
                  "x": 914400,
                  "y": 1828800,
                  "cx": 9734550,
                  "cy": 1828800
                },
                "prompt": "Add a title"
              },
              {
                "type": "subTitle",
                "index": 1,
                "boundsEmu": {
                  "x": 914400,
                  "y": 3810000,
                  "cx": 9734550,
                  "cy": 990600
                },
                "prompt": "Add a subtitle"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483662",
            "name": "Title and Content",
            "type": "obj",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 381000,
                  "cx": 10972800,
                  "cy": 1066800
                },
                "prompt": "Add a title"
              },
              {
                "type": "obj",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 1600200,
                  "cx": 10972800,
                  "cy": 4419600
                },
                "prompt": "Add content"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483663",
            "name": "Section Header",
            "type": "secHead",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 1905000,
                  "cx": 7239000,
                  "cy": 1752600
                },
                "prompt": "Add a title"
              },
              {
                "type": "body",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 3962400,
                  "cx": 7239000,
                  "cy": 1143000
                },
                "prompt": "Add text"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483664",
            "name": "Two Content",
            "type": "twoObj",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 381000,
                  "cx": 10972800,
                  "cy": 1066800
                },
                "prompt": "Add a title"
              },
              {
                "type": "obj",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 1600200,
                  "cx": 5372100,
                  "cy": 4419600
                },
                "prompt": "Add content"
              },
              {
                "type": "obj",
                "index": 2,
                "boundsEmu": {
                  "x": 6210300,
                  "y": 1600200,
                  "cx": 5372100,
                  "cy": 4419600
                },
                "prompt": "Add content"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483665",
            "name": "Comparison",
            "type": "twoTxTwoObj",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 381000,
                  "cx": 10972800,
                  "cy": 1066800
                },
                "prompt": "Add a title"
              },
              {
                "type": "body",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 1600200,
                  "cx": 5372100,
                  "cy": 609600
                },
                "prompt": "Add text"
              },
              {
                "type": "obj",
                "index": 2,
                "boundsEmu": {
                  "x": 609600,
                  "y": 2286000,
                  "cx": 5372100,
                  "cy": 3733800
                },
                "prompt": "Add content"
              },
              {
                "type": "body",
                "index": 3,
                "boundsEmu": {
                  "x": 6210300,
                  "y": 1600200,
                  "cx": 5372100,
                  "cy": 609600
                },
                "prompt": "Add text"
              },
              {
                "type": "obj",
                "index": 4,
                "boundsEmu": {
                  "x": 6210300,
                  "y": 2286000,
                  "cx": 5372100,
                  "cy": 3733800
                },
                "prompt": "Add content"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483666",
            "name": "Title Only",
            "type": "titleOnly",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 381000,
                  "cx": 10972800,
                  "cy": 1066800
                },
                "prompt": "Add a title"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483667",
            "name": "Blank",
            "type": "blank",
            "placeholders": [
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483668",
            "name": "Content with Caption",
            "type": "objTx",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 609600,
                  "cx": 3505200,
                  "cy": 1600200
                },
                "prompt": "Add a title"
              },
              {
                "type": "obj",
                "index": 1,
                "boundsEmu": {
                  "x": 4343400,
                  "y": 609600,
                  "cx": 7239000,
                  "cy": 5410200
                },
                "prompt": "Add content"
              },
              {
                "type": "body",
                "index": 2,
                "boundsEmu": {
                  "x": 609600,
                  "y": 2362200,
                  "cx": 3505200,
                  "cy": 3657600
                },
                "prompt": "Add text"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483669",
            "name": "Picture with Caption",
            "type": "picTx",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 8077200,
                  "y": 609600,
                  "cx": 3505200,
                  "cy": 1600200
                },
                "prompt": "Add a title"
              },
              {
                "type": "pic",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 609600,
                  "cx": 7239000,
                  "cy": 5410200
                },
                "prompt": "Add a picture"
              },
              {
                "type": "body",
                "index": 2,
                "boundsEmu": {
                  "x": 8077200,
                  "y": 2362200,
                  "cx": 3505200,
                  "cy": 3657600
                },
                "prompt": "Add text"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483670",
            "name": "Title and Vertical Text",
            "type": "vertTx",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 609600,
                  "y": 381000,
                  "cx": 10972800,
                  "cy": 1066800
                },
                "prompt": "Add a title"
              },
              {
                "type": "body",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 1600200,
                  "cx": 10972800,
                  "cy": 4419600
                },
                "prompt": "Add text"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          },
          {
            "ref": "layout:2147483671",
            "name": "Vertical Title and Text",
            "type": "vertTitleAndTx",
            "placeholders": [
              {
                "type": "title",
                "index": 0,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 609600,
                  "cx": 2571750,
                  "cy": 5410200
                },
                "prompt": "Add a title"
              },
              {
                "type": "body",
                "index": 1,
                "boundsEmu": {
                  "x": 609600,
                  "y": 609600,
                  "cx": 8172450,
                  "cy": 5410200
                },
                "prompt": "Add text"
              },
              {
                "type": "dt",
                "index": 10,
                "boundsEmu": {
                  "x": 609600,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "Date"
              },
              {
                "type": "ftr",
                "index": 11,
                "boundsEmu": {
                  "x": 3409950,
                  "y": 6248400,
                  "cx": 5372100,
                  "cy": 304800
                }
              },
              {
                "type": "sldNum",
                "index": 12,
                "boundsEmu": {
                  "x": 9010650,
                  "y": 6248400,
                  "cx": 2571750,
                  "cy": 304800
                },
                "prompt": "#"
              }
            ]
          }
        ]
      }
    },
    {
      "ref": "slide:256",
      "before": {
        "layout": {
          "ref": "layout:2147483655",
          "name": "Blank",
          "type": "blank"
        }
      },
      "after": {
        "layout": {
          "ref": "layout:2147483667",
          "name": "Blank",
          "type": "blank"
        }
      }
    }
  ]
}
```

## applyColorVariant

Makes a color variant of the theme current. The TemplateView lists the variants of each master by name; give the name or the index.

Request:

```json
{ "ops": [ { "op": "applyColorVariant", "variant": 0 } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "applyColorVariant",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 5
  }
}
```

## renameTheme

Renames the theme of a master.

Request:

```json
{ "ops": [ { "op": "renameTheme", "master": "master:2147483648", "name": "Contoso" } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "renameTheme",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 5
  }
}
```

## setThemeColors

Sets theme color slots; slots that are not named keep their color.

Request:

```json
{ "ops": [ { "op": "setThemeColors", "colors": { "accent1": "#2E5AAC", "accent2": "#C0504D" } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 6,
  "operations": [
    {
      "index": 0,
      "op": "setThemeColors",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 6
  }
}
```

## setThemeFonts

Sets the heading (`major`) and body (`minor`) fonts of a theme.

Request:

```json
{ "ops": [ { "op": "setThemeFonts", "major": { "latin": "Georgia" }, "minor": { "latin": "Verdana", "scripts": { "Jpan": "Meiryo" } } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 6,
  "operations": [
    {
      "index": 0,
      "op": "setThemeFonts",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 6
  }
}
```

## setThemeFormatStyle

Replaces one entry of a format style list of the theme; `index` counts from 1.

Request:

```json
{ "ops": [ { "op": "setThemeFormatStyle", "list": "fill", "index": 2, "value": "#2E5AAC" } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "setThemeFormatStyle",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "master:2147483648"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 5
  }
}
```

## setColorMap

Sets the color map of a master, or the override of a page (`"master"` removes the override).

Request:

```json
{ "ops": [ { "op": "setColorMap", "target": "slide:256", "map": "inverted" } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 5,
  "operations": [
    {
      "index": 0,
      "op": "setColorMap",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "slide:256"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [
      {
        "ruleId": "PSL3801",
        "severity": "warning",
        "ref": "slide:256",
        "message": "Slide has no title (title placeholder empty or missing). The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.",
        "values": {},
        "thresholds": {},
        "suggestedOps": []
      },
      {
        "ruleId": "PSL3829",
        "severity": "info",
        "ref": "slide:256/shape:2",
        "message": "Font or color outside the theme (off-brand). The color #4472C4 is not a color of the theme.",
        "values": {
          "color": "#4472C4"
        },
        "thresholds": {
          "maxDeltaE": 1
        },
        "suggestedOps": []
      }
    ],
    "notes": [],
    "version": 5
  },
  "diff": [
    {
      "ref": "slide:256",
      "before": {
        "background": {
          "source": "style",
          "fill": {
            "type": "solid",
            "color": {
              "theme": "bg1",
              "hex": "#FFFFFF"
            }
          }
        }
      },
      "after": {
        "background": {
          "source": "style",
          "fill": {
            "type": "solid",
            "color": {
              "theme": "bg1",
              "hex": "#1C2230"
            }
          }
        }
      }
    }
  ]
}
```

## setThemeOverride

Gives a slide, layout or notes page its own colors, fonts or formats.

Request:

```json
{ "ops": [ { "op": "setThemeOverride", "target": "slide:256", "colors": { "accent1": "#C00000" } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 7,
  "operations": [
    {
      "index": 0,
      "op": "setThemeOverride",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "slide:256"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [
      {
        "ruleId": "PSL0806",
        "severity": "info",
        "ref": "slide:256",
        "message": "Theme overrides on slides or layouts. The page overrides its theme.",
        "values": {},
        "thresholds": {},
        "suggestedOps": [
          {
            "op": "clearThemeOverride",
            "target": "slide:256"
          }
        ]
      },
      {
        "ruleId": "PSL3801",
        "severity": "warning",
        "ref": "slide:256",
        "message": "Slide has no title (title placeholder empty or missing). The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.",
        "values": {},
        "thresholds": {},
        "suggestedOps": []
      },
      {
        "ruleId": "PSL3829",
        "severity": "info",
        "ref": "slide:256/shape:2",
        "message": "Font or color outside the theme (off-brand). The color #4472C4 is not a color of the theme.",
        "values": {
          "color": "#4472C4"
        },
        "thresholds": {
          "maxDeltaE": 1
        },
        "suggestedOps": []
      }
    ],
    "notes": [],
    "version": 7
  },
  "diff": [
    {
      "ref": "slide:256",
      "before": {
        "shapes": [
          {
            "ref": "slide:256/shape:2",
            "line": {
              "type": "solid",
              "color": {
                "theme": "accent1",
                "hex": "#0D2248"
              },
              "width": 1.25
            }
          }
        ]
      },
      "after": {
        "shapes": [
          {
            "ref": "slide:256/shape:2",
            "line": {
              "type": "solid",
              "color": {
                "theme": "accent1",
                "hex": "#4F0000"
              },
              "width": 1.25
            }
          }
        ]
      }
    }
  ]
}
```

## clearThemeOverride

Removes the override of a page.

Request:

```json
{ "ops": [ { "op": "clearThemeOverride", "target": "slide:256" } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 3,
  "operations": [
    {
      "index": 0,
      "op": "clearThemeOverride",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 3
  }
}
```

## setShapeStyle

Sets the style references of a shape; a part that is absent stays, `null` resets it.

Request:

```json
{ "ops": [ { "op": "setShapeStyle", "shape": "slide:256/shape:2", "line": { "index": 1, "color": "accent2" }, "fill": { "index": 1, "color": "accent2" } } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 6,
  "operations": [
    {
      "index": 0,
      "op": "setShapeStyle",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [
        "slide:256/shape:2"
      ],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [
      {
        "ruleId": "PSL3801",
        "severity": "warning",
        "ref": "slide:256",
        "message": "Slide has no title (title placeholder empty or missing). The slide has no title placeholder. Use a layout that has a title, and fill it with the slide title.",
        "values": {},
        "thresholds": {},
        "suggestedOps": []
      },
      {
        "ruleId": "PSL3829",
        "severity": "info",
        "ref": "slide:256/shape:2",
        "message": "Font or color outside the theme (off-brand). The color #4472C4 is not a color of the theme.",
        "values": {
          "color": "#4472C4"
        },
        "thresholds": {
          "maxDeltaE": 1
        },
        "suggestedOps": []
      }
    ],
    "notes": [],
    "version": 6
  },
  "diff": [
    {
      "ref": "slide:256/shape:2",
      "before": {
        "line": {
          "type": "solid",
          "color": {
            "theme": "accent1",
            "hex": "#0D2248"
          },
          "width": 1.25
        }
      },
      "after": {
        "line": {
          "type": "solid",
          "color": {
            "theme": "accent2",
            "hex": "#B4531F"
          },
          "width": 0.7
        }
      }
    }
  ]
}
```

## convertColorsToTheme

Replaces literal colors that a theme color reproduces by theme references; `maxDeltaE` is the largest CIEDE2000 distance.

Request:

```json
{ "ops": [ { "op": "convertColorsToTheme", "scope": "deck", "maxDeltaE": 2 } ] }
```

Result:

```json
{
  "status": "applied",
  "isDryRun": false,
  "versionBefore": 3,
  "versionAfter": 3,
  "operations": [
    {
      "index": 0,
      "op": "convertColorsToTheme",
      "id": null,
      "status": "applied",
      "created": [],
      "changed": [],
      "deleted": [],
      "diagnostics": [],
      "hasMoreDiagnostics": false
    }
  ],
  "errors": [],
  "hasMoreErrors": false,
  "lint": {
    "layout": "unavailable",
    "findings": [],
    "notes": [],
    "version": 3
  }
}
```
