namespace TuteClass.Application.Services.AiCredits;

/// <summary>
/// OpenAI usage reported by AI-Services (response headers for HTTP calls, message headers for jobs).
/// </summary>
public sealed record AiUsage(
    int InputTokens,
    int OutputTokens,
    int CachedTokens,
    decimal CostUsd,
    int UnpricedTokens)
{
    public static readonly AiUsage None = new(0, 0, 0, 0m, 0);

    public int TotalTokens => InputTokens + OutputTokens;

    public bool IsEmpty => TotalTokens == 0;

    public AiUsage Add(AiUsage other) => new(
        InputTokens + other.InputTokens,
        OutputTokens + other.OutputTokens,
        CachedTokens + other.CachedTokens,
        CostUsd + other.CostUsd,
        UnpricedTokens + other.UnpricedTokens);
}

/// <summary>
/// Collects the usage of every AI HTTP call made inside it (across awaits), so a service can
/// settle credits without each AI client returning usage explicitly.
/// </summary>
public sealed class AiUsageScope : IDisposable
{
    private static readonly AsyncLocal<AiUsageScope?> CurrentScope = new();

    private readonly AiUsageScope? _parent;
    private readonly object _gate = new();
    private AiUsage _usage = AiUsage.None;

    private AiUsageScope(AiUsageScope? parent, bool isBilling)
    {
        _parent = parent;
        IsBilling = isBilling;
    }

    public static AiUsageScope? Current => CurrentScope.Value;

    /// <summary>True for the scope of an operation that settles credits (see <see cref="BeginBilling"/>).</summary>
    public bool IsBilling { get; }

    /// <summary>
    /// True when an enclosing operation already bills the AI usage of this flow, so nested
    /// operations must neither reserve again nor charge it a second time.
    /// </summary>
    public static bool IsBillingActive
    {
        get
        {
            for (var scope = CurrentScope.Value; scope is not null; scope = scope._parent)
                if (scope.IsBilling) return true;
            return false;
        }
    }

    /// <summary>True once any AI response reported usage (even zero tokens).</summary>
    public bool Reported { get; private set; }

    public AiUsage Usage
    {
        get { lock (_gate) return _usage; }
    }

    public static AiUsageScope Begin() => Push(isBilling: false);

    /// <summary>Scope of an operation that will settle credits for everything recorded inside it.</summary>
    public static AiUsageScope BeginBilling() => Push(isBilling: true);

    private static AiUsageScope Push(bool isBilling)
    {
        var scope = new AiUsageScope(CurrentScope.Value, isBilling);
        CurrentScope.Value = scope;
        return scope;
    }

    /// <summary>Adds usage to the innermost scope and every enclosing one.</summary>
    public static void Record(AiUsage usage)
    {
        for (var scope = CurrentScope.Value; scope is not null; scope = scope._parent)
        {
            lock (scope._gate)
            {
                scope._usage = scope._usage.Add(usage);
                scope.Reported = true;
            }
        }
    }

    public void Dispose()
    {
        if (ReferenceEquals(CurrentScope.Value, this)) CurrentScope.Value = _parent;
    }
}
