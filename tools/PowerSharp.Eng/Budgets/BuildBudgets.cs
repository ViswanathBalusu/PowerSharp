// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Budgets;

/// <summary>How a measured time stands to its budget.</summary>
internal enum BudgetVerdict
{
    Pass,

    /// <summary>At 90% of the budget or more, or not under a budget that is not enforced.</summary>
    Warn,

    /// <summary>Not under a budget that is enforced.</summary>
    Fail,
}

/// <summary>One entry of <c>eng/build-budgets.json</c>.</summary>
internal sealed record BuildBudget(string Id, string Requirement, double Seconds, bool Enforced)
{
    /// <summary>The part of the budget from which on a time is a warning.</summary>
    public const double WarnShare = 0.9;

    /// <summary>Judges a time. The requirements say "under", so the budget itself does not meet it.</summary>
    public BudgetVerdict Judge(double seconds)
    {
        return seconds < Seconds * WarnShare ? BudgetVerdict.Pass
            : seconds < Seconds || !Enforced ? BudgetVerdict.Warn
            : BudgetVerdict.Fail;
    }
}

/// <summary>The budgets for the time of a build (T02.09.01).</summary>
internal static class BuildBudgets
{
    /// <summary>Reads the text of <c>eng/build-budgets.json</c>.</summary>
    /// <exception cref="JsonException">The text is no budget file: a part is missing or of another type, an ID is there twice, or a time is not above zero.</exception>
    public static IReadOnlyList<BuildBudget> Parse(string json)
    {
        List<BuildBudget> budgets = [];
        try
        {
            using var document = JsonDocument.Parse(json);
            foreach (JsonElement item in document.RootElement.GetProperty("budgets").EnumerateArray())
            {
                BuildBudget budget = new(Text(item, "id"), Text(item, "requirement"), item.GetProperty("seconds").GetDouble(), item.GetProperty("enforced").GetBoolean());
                if (!(budget.Seconds > 0) || budgets.Any(other => other.Id == budget.Id))
                {
                    throw new JsonException($"the budget '{budget.Id}' is there twice or has no time above zero");
                }

                budgets.Add(budget);
            }
        }
        catch (Exception exception) when (exception is KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new JsonException("the budget file is not valid: " + exception.Message, exception);
        }

        return budgets;
    }

    private static string Text(JsonElement item, string name)
    {
        return item.GetProperty(name).GetString() is { Length: > 0 } text ? text : throw new JsonException($"a budget has no {name}");
    }
}
