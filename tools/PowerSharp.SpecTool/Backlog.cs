namespace PowerSharp.SpecTool;

/// <summary>Backlog item level.</summary>
internal enum ItemKind
{
    /// <summary>An epic (<c>ENN</c>, level-1 heading).</summary>
    Epic,

    /// <summary>A story (<c>SNN.MM</c>, level-3 heading).</summary>
    Story,

    /// <summary>A task (<c>TNN.MM.KK</c>, level-4 heading).</summary>
    Task,
}

/// <summary>A <c>- Name: value</c> field of a backlog item, with continuation lines joined by newlines.</summary>
/// <param name="Name">Field name.</param>
/// <param name="Value">Field value.</param>
/// <param name="Line">1-based line of the field bullet.</param>
internal sealed record BacklogField(string Name, string Value, int Line);

/// <summary>An epic, story or task parsed from an epic file.</summary>
internal sealed class BacklogItem
{
    private List<BacklogItem>? _tasks;

    /// <summary>Initializes a new instance of the <see cref="BacklogItem"/> class.</summary>
    /// <param name="kind">Item level.</param>
    /// <param name="id">Item ID.</param>
    /// <param name="title">Heading title.</param>
    /// <param name="file">Repository-relative file path.</param>
    /// <param name="line">1-based heading line.</param>
    public BacklogItem(ItemKind kind, string id, string title, string file, int line)
    {
        Kind = kind;
        Id = id;
        Title = title;
        File = file;
        Line = line;
    }

    /// <summary>Gets the item level.</summary>
    public ItemKind Kind { get; }

    /// <summary>Gets the item ID.</summary>
    public string Id { get; }

    /// <summary>Gets the heading title.</summary>
    public string Title { get; }

    /// <summary>Gets the repository-relative file path.</summary>
    public string File { get; }

    /// <summary>Gets the file name without directory.</summary>
    public string FileName => Path.GetFileName(File);

    /// <summary>Gets the 1-based heading line.</summary>
    public int Line { get; }

    /// <summary>Gets or sets the containing epic (for stories) or story (for tasks).</summary>
    public BacklogItem? Parent { get; set; }

    /// <summary>Gets the stories of an epic or the tasks of a story, in file order.</summary>
    public List<BacklogItem> Children { get; } = [];

    /// <summary>Gets the fields by name.</summary>
    public Dictionary<string, BacklogField> Fields { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the status keyword (<c>todo</c>, <c>in-progress</c>, …) or the raw text when invalid.</summary>
    public string Status { get; set; } = string.Empty;

    /// <summary>Gets or sets the story milestone or the task's own milestone override (0–7).</summary>
    public int? Milestone { get; set; }

    /// <summary>Gets or sets the milestones listed by an epic's <c>Milestones</c> line.</summary>
    public IReadOnlyList<int> Milestones { get; set; } = [];

    /// <summary>Gets or sets the epic or story priority, or the task's own priority override (0–3).</summary>
    public int? Priority { get; set; }

    /// <summary>Gets or sets the task estimate (<c>XS</c>, <c>S</c>, <c>M</c>, <c>L</c>).</summary>
    public string? Estimate { get; set; }

    /// <summary>Gets the IDs of the <c>Depends on</c> line as written (empty for <c>none</c>).</summary>
    public List<string> DependsOn { get; } = [];

    /// <summary>Gets or sets the line of the <c>Depends on</c> field.</summary>
    public int DependsOnLine { get; set; }

    /// <summary>Gets the story of a task.</summary>
    public BacklogItem? Story => Kind == ItemKind.Task ? Parent : null;

    /// <summary>Gets the milestone a task lands in (override, else its story's), or a story's milestone.</summary>
    public int? EffectiveMilestone => Kind == ItemKind.Task ? Milestone ?? Parent?.Milestone : Milestone;

    /// <summary>Gets a task's priority (override, else its story's), or an epic's or story's priority.</summary>
    public int? EffectivePriority => Kind == ItemKind.Task ? Priority ?? Parent?.Priority : Priority;

    /// <summary>Gets a value indicating whether the status is <c>done</c> or <c>wont-do</c>.</summary>
    public bool IsClosed => Status is "done" or "wont-do";

    /// <summary>Gets the tasks this item stands for: all tasks of an epic, the tasks of a story, or the task itself.</summary>
    public IReadOnlyList<BacklogItem> Tasks
    {
        get
        {
            _tasks ??= Kind switch
            {
                ItemKind.Task => [this],
                ItemKind.Story => [.. Children],
                _ => [.. Children.SelectMany(s => s.Children)],
            };
            return _tasks;
        }
    }
}

/// <summary>The parsed backlog: every epic file under <c>docs/backlog</c>.</summary>
internal sealed class Backlog
{
    /// <summary>Initializes a new instance of the <see cref="Backlog"/> class.</summary>
    /// <param name="items">All items in file and line order.</param>
    /// <param name="files">Repository-relative epic files read.</param>
    /// <param name="diagnostics">Format findings from parsing.</param>
    public Backlog(IReadOnlyList<BacklogItem> items, IReadOnlyList<string> files, DiagnosticBag diagnostics)
    {
        Items = items;
        Files = files;
        Diagnostics = diagnostics;
        Dictionary<string, BacklogItem> byId = new(StringComparer.Ordinal);
        foreach (BacklogItem item in items)
        {
            byId.TryAdd(item.Id, item);
        }

        ById = byId;
        Epics = [.. items.Where(i => i.Kind == ItemKind.Epic)];
        Stories = [.. items.Where(i => i.Kind == ItemKind.Story)];
        Tasks = [.. items.Where(i => i.Kind == ItemKind.Task)];
    }

    /// <summary>Gets all items in file and line order.</summary>
    public IReadOnlyList<BacklogItem> Items { get; }

    /// <summary>Gets the repository-relative epic files read.</summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>Gets the parse findings; <see cref="BacklogValidator"/> adds the semantic ones.</summary>
    public DiagnosticBag Diagnostics { get; }

    /// <summary>Gets the items by ID (first definition wins).</summary>
    public IReadOnlyDictionary<string, BacklogItem> ById { get; }

    /// <summary>Gets the epics.</summary>
    public IReadOnlyList<BacklogItem> Epics { get; }

    /// <summary>Gets the stories.</summary>
    public IReadOnlyList<BacklogItem> Stories { get; }

    /// <summary>Gets the tasks.</summary>
    public IReadOnlyList<BacklogItem> Tasks { get; }
}
