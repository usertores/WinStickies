using WinStickies.Core.Models;

namespace WinStickies.Core.Services;

/// <summary>
/// Thread-safe privacy filter that excludes sensitive apps (e.g. password managers),
/// excluded domains/subdomains, and private browsing windows from contextual tracking.
/// </summary>
public sealed class PrivacyFilter
{
    public static IReadOnlyList<string> DefaultExcludedApps { get; } =
    [
        "1password",
        "keepass",
        "keepassxc",
        "bitwarden",
        "lastpass",
        "dashlane"
    ];

    private static readonly HashSet<string> KnownBrowserProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome",
        "msedge",
        "brave",
        "firefox",
        "opera",
        "vivaldi",
        "arc",
        "chromium",
        "waterfox",
        "librewolf",
        "zen",
        "floorp",
        "tor",
        "iexplore",
        "duckduckgo"
    };

    private static readonly string[] PrivateBrowsingMarkers =
    [
        "InPrivate",
        "Incognito",
        "Incógnito",
        "Private Browsing",
        "Navegación privada",
        "Private Window",
        "Ventana privada"
    ];

    private sealed record RuleSnapshot(
        HashSet<string> ExcludedApps,
        string[] ExcludedDomains,
        bool IgnorePrivateBrowsingWindows);

    private volatile RuleSnapshot _rules;

    public PrivacyFilter(
        IEnumerable<string>? excludedApps = null,
        IEnumerable<string>? excludedDomains = null,
        bool ignorePrivateBrowsingWindows = true)
    {
        _rules = BuildSnapshot(
            excludedApps ?? DefaultExcludedApps,
            excludedDomains ?? [],
            ignorePrivateBrowsingWindows);
    }

    public bool IgnorePrivateBrowsingWindows => _rules.IgnorePrivateBrowsingWindows;

    public IReadOnlyCollection<string> ExcludedApps => _rules.ExcludedApps;

    public IReadOnlyList<string> ExcludedDomains => _rules.ExcludedDomains;

    public void UpdateRules(
        IEnumerable<string> excludedApps,
        IEnumerable<string> excludedDomains,
        bool ignorePrivateBrowsingWindows = true)
    {
        _rules = BuildSnapshot(
            excludedApps ?? [],
            excludedDomains ?? [],
            ignorePrivateBrowsingWindows);
    }

    public bool IsExcluded(ActiveContext context)
    {
        if (context is null || context.IsEmpty)
        {
            return false;
        }

        var rules = _rules;

        if (rules.ExcludedApps.Count > 0)
        {
            var processName = NormalizeAppName(context.ProcessName);
            if (!string.IsNullOrEmpty(processName) && rules.ExcludedApps.Contains(processName))
            {
                return true;
            }

            if (!string.IsNullOrWhiteSpace(context.ExecutablePath))
            {
                var exeName = NormalizeAppName(context.ExecutablePath);
                if (!string.IsNullOrEmpty(exeName) && rules.ExcludedApps.Contains(exeName))
                {
                    return true;
                }
            }
        }

        if (rules.ExcludedDomains.Length > 0)
        {
            var domain = NormalizeDomain(context.Domain) ??
                         NormalizeDomain(ContextMatcher.ExtractDomain(context.Url));

            if (!string.IsNullOrEmpty(domain))
            {
                foreach (var excluded in rules.ExcludedDomains)
                {
                    if (string.Equals(domain, excluded, StringComparison.OrdinalIgnoreCase) ||
                        domain.EndsWith("." + excluded, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }

        if (rules.IgnorePrivateBrowsingWindows &&
            !string.IsNullOrWhiteSpace(context.WindowTitle) &&
            IsKnownBrowserProcess(context))
        {
            foreach (var marker in PrivateBrowsingMarkers)
            {
                if (context.WindowTitle.Contains(marker, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsKnownBrowserProcess(ActiveContext context)
    {
        var processName = NormalizeAppName(context.ProcessName);
        if (!string.IsNullOrEmpty(processName) && KnownBrowserProcesses.Contains(processName))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(context.ExecutablePath))
        {
            var exeName = NormalizeAppName(context.ExecutablePath);
            if (!string.IsNullOrEmpty(exeName) && KnownBrowserProcesses.Contains(exeName))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<string> ParseList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();

        foreach (var segment in raw.Split([',', ';', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var trimmed = segment.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
            {
                result.Add(trimmed);
            }
        }

        return result;
    }

    public static string SerializeList(IEnumerable<string> items)
    {
        if (items is null)
        {
            return string.Empty;
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cleaned = new List<string>();

        foreach (var item in items)
        {
            var trimmed = item?.Trim();
            if (!string.IsNullOrEmpty(trimmed) && seen.Add(trimmed))
            {
                cleaned.Add(trimmed);
            }
        }

        return string.Join(", ", cleaned);
    }

    private static RuleSnapshot BuildSnapshot(
        IEnumerable<string> excludedApps,
        IEnumerable<string> excludedDomains,
        bool ignorePrivateBrowsingWindows)
    {
        var apps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var app in excludedApps)
        {
            var normalized = NormalizeAppName(app);
            if (!string.IsNullOrEmpty(normalized))
            {
                apps.Add(normalized);
            }
        }

        var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in excludedDomains)
        {
            var normalized = NormalizeDomain(domain);
            if (!string.IsNullOrEmpty(normalized))
            {
                domains.Add(normalized);
            }
        }

        return new RuleSnapshot(apps, domains.ToArray(), ignorePrivateBrowsingWindows);
    }

    private static string NormalizeAppName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var value = raw.Trim().Trim('"');
        if (value.Contains('\\') || value.Contains('/'))
        {
            value = Path.GetFileName(value);
        }

        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            value = value[..^4];
        }

        return value.Trim();
    }

    private static string? NormalizeDomain(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var value = raw.Trim();
        if (value.Contains("://", StringComparison.Ordinal))
        {
            value = ContextMatcher.ExtractDomain(value) ?? value;
        }

        if (value.StartsWith("*.", StringComparison.Ordinal))
        {
            value = value[2..];
        }

        value = value.TrimStart('.');

        var slashIdx = value.IndexOfAny(['/', '?', '#']);
        if (slashIdx >= 0)
        {
            value = value[..slashIdx];
        }

        var colonIdx = value.IndexOf(':');
        if (colonIdx >= 0)
        {
            value = value[..colonIdx];
        }

        value = value.Trim().ToLowerInvariant();
        if (value.StartsWith("www.", StringComparison.Ordinal))
        {
            value = value[4..];
        }

        return string.IsNullOrWhiteSpace(value) ? null : value;
    }
}
