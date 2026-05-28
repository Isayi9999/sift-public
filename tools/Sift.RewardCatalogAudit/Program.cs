using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sift.Core.Models;
using Sift.Core.Services;

var repoRoot = PathHelpers.FindRepoRoot(Environment.CurrentDirectory);

CliOptions options;
try
{
    options = CliOptions.Parse(args, repoRoot);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    Console.Error.WriteLine();
    Console.Error.WriteLine(CliOptions.HelpText);
    return 1;
}

if (options.ShowHelp)
{
    Console.WriteLine(CliOptions.HelpText);
    return 0;
}

try
{
    var snapshot = await SourceSnapshot.LoadAsync(options.SourcePath);
    var audit = RewardCatalogAuditor.Audit(snapshot, LevelingRewardCatalog.Rewards, options.StrictExtras);
    var patchScan = options.PatchNotesPathOrUrl is null
        ? null
        : await PatchNoteScanner.ScanAsync(options.PatchNotesPathOrUrl, options.MaxPatchLines);

    var report = ReportWriter.Build(audit, patchScan, options);
    var outputDirectory = Path.GetDirectoryName(options.OutputPath);
    if (!string.IsNullOrWhiteSpace(outputDirectory))
    {
        Directory.CreateDirectory(outputDirectory);
    }

    await File.WriteAllTextAsync(options.OutputPath, report, Encoding.UTF8);

    Console.WriteLine($"Reward catalog audit written to {options.OutputPath}");
    Console.WriteLine($"Expected rewards: {audit.ExpectedCount}");
    Console.WriteLine($"Catalog rewards: {audit.CatalogCount}");
    Console.WriteLine($"Missing expected rewards: {audit.Missing.Count}");
    Console.WriteLine($"Field mismatches: {audit.Mismatches.Count}");
    Console.WriteLine($"Catalog-only rewards: {audit.CatalogOnly.Count}");
    Console.WriteLine($"Duplicate catalog IDs: {audit.DuplicateCatalogIds.Count}");
    Console.WriteLine($"Duplicate catalog rows: {audit.DuplicateCatalogRows.Count}");
    Console.WriteLine($"Duplicate source rows: {audit.DuplicateSourceRows.Count}");
    Console.WriteLine($"Ambiguous source matches: {audit.AmbiguousMatches.Count}");

    if (patchScan is not null)
    {
        Console.WriteLine($"Patch-note impact categories with hits: {patchScan.CategoryHits.Count(c => c.Hits.Count > 0)}");
    }

    return options.FailOnDrift && audit.HasBlockingDrift ? 2 : 0;
}
catch (Exception ex) when (ex is IOException or JsonException or HttpRequestException or InvalidOperationException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

internal sealed record CliOptions(
    string SourcePath,
    string OutputPath,
    string? PatchNotesPathOrUrl,
    bool FailOnDrift,
    bool StrictExtras,
    int MaxPatchLines,
    bool ShowHelp)
{
    public const string HelpText = """
        Sift.RewardCatalogAudit

        Compares the checked-in leveling reward catalog against an internal source snapshot
        and optionally scans patch notes for likely season-start review areas.

        Usage:
          dotnet run --project .\tools\Sift.RewardCatalogAudit -- [options]

        Options:
          --source <path>         Source snapshot JSON. Defaults to tools\Sift.RewardCatalogAudit\reward-catalog-source.json.
          --output <path>         Markdown report path. Defaults to artifacts\reward-catalog-audit.md.
          --patch-notes <path>    Local patch notes file to scan.
          --patch-notes-url <url> Patch notes URL to fetch and scan.
          --fail-on-drift         Exit 2 when expected rewards are missing or field mismatches are found.
          --strict-extras         Treat catalog-only rewards as drift too.
          --max-lines <count>     Max patch-note hits shown per category. Default: 15.
          --help                  Show this help.
        """;

    public static CliOptions Parse(string[] args, string? repoRoot)
    {
        string? source = null;
        string? output = null;
        string? patchNotes = null;
        var failOnDrift = false;
        var strictExtras = false;
        var maxLines = 15;
        var showHelp = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--source":
                    source = RequireValue(args, ref i, arg);
                    break;
                case "--output":
                    output = RequireValue(args, ref i, arg);
                    break;
                case "--patch-notes":
                case "--patch-notes-url":
                    patchNotes = RequireValue(args, ref i, arg);
                    break;
                case "--fail-on-drift":
                    failOnDrift = true;
                    break;
                case "--strict-extras":
                    strictExtras = true;
                    break;
                case "--max-lines":
                    var rawMaxLines = RequireValue(args, ref i, arg);
                    if (!int.TryParse(rawMaxLines, out maxLines) || maxLines < 1)
                    {
                        throw new ArgumentException("--max-lines must be a positive integer.");
                    }
                    break;
                case "--help":
                case "-h":
                case "/?":
                    showHelp = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {arg}");
            }
        }

        var sourcePath = source is null
            ? PathHelpers.DefaultSourcePath(repoRoot)
            : PathHelpers.ResolvePath(source);

        var outputPath = output is null
            ? Path.Combine(repoRoot ?? Environment.CurrentDirectory, "artifacts", "reward-catalog-audit.md")
            : PathHelpers.ResolvePath(output);

        var resolvedPatchNotes = patchNotes is null || Uri.TryCreate(patchNotes, UriKind.Absolute, out var patchUri) && patchUri.Scheme.StartsWith("http", StringComparison.OrdinalIgnoreCase)
            ? patchNotes
            : PathHelpers.ResolvePath(patchNotes);

        return new CliOptions(
            sourcePath,
            outputPath,
            resolvedPatchNotes,
            failOnDrift,
            strictExtras,
            maxLines,
            showHelp);
    }

    private static string RequireValue(string[] args, ref int index, string optionName)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"{optionName} requires a value.");
        }

        var value = args[++index];
        if (value.StartsWith("--", StringComparison.Ordinal))
        {
            throw new ArgumentException($"{optionName} requires a value.");
        }

        return value;
    }
}

internal static class RewardCatalogAuditor
{
    public static AuditResult Audit(SourceSnapshot snapshot, IReadOnlyList<LevelingReward> catalog, bool strictExtras)
    {
        var missing = new List<ExpectedReward>();
        var mismatches = new List<RewardMismatch>();
        var ambiguousMatches = new List<AmbiguousRewardMatch>();

        var duplicateCatalogIds = catalog
            .GroupBy(reward => reward.Id, StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateCatalogGroup(group.Key, group.OrderBy(r => r.Order).ToList()))
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var duplicateCatalogRows = catalog
            .GroupBy(RewardKey.Create)
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateCatalogGroup(group.Key, group.OrderBy(r => r.Order).ToList()))
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();

        var duplicateSourceRows = snapshot.ExpectedRewards
            .GroupBy(RewardKey.Create)
            .Where(group => group.Count() > 1)
            .Select(group => new DuplicateExpectedGroup(group.Key, group.ToList()))
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .ToList();

        foreach (var expected in snapshot.ExpectedRewards)
        {
            var matches = catalog
                .Where(reward => RewardKey.Matches(expected, reward))
                .ToList();

            if (matches.Count == 0)
            {
                missing.Add(expected);
                continue;
            }

            if (matches.Count > 1)
            {
                ambiguousMatches.Add(new AmbiguousRewardMatch(expected, matches.OrderBy(r => r.Order).ToList()));
            }

            var match = matches[0];
            if (expected.Kind is { Length: > 0 } &&
                Enum.TryParse<LevelingRewardKind>(expected.Kind, ignoreCase: true, out var expectedKind) &&
                match.Kind != expectedKind)
            {
                mismatches.Add(new RewardMismatch(expected, match, "Kind", expected.Kind, match.Kind.ToString()));
            }

            if (expected.GemLevel is not null && match.GemLevel != expected.GemLevel)
            {
                mismatches.Add(new RewardMismatch(
                    expected,
                    match,
                    "Gem level",
                    expected.GemLevel.Value.ToString(),
                    match.GemLevel?.ToString() ?? "none"));
            }
        }

        var catalogOnly = catalog
            .Where(reward => !snapshot.ExpectedRewards.Any(expected => RewardKey.Matches(expected, reward)))
            .OrderBy(r => r.Order)
            .ToList();

        return new AuditResult(
            snapshot,
            catalog.Count,
            snapshot.ExpectedRewards.Count,
            missing,
            mismatches,
            catalogOnly,
            duplicateCatalogIds,
            duplicateCatalogRows,
            duplicateSourceRows,
            ambiguousMatches,
            strictExtras);
    }
}

internal static class ReportWriter
{
    public static string Build(AuditResult audit, PatchScanResult? patchScan, CliOptions options)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Reward Catalog Audit");
        sb.AppendLine();
        sb.AppendLine($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Snapshot: {Cell(audit.Snapshot.SnapshotName)}");
        sb.AppendLine($"Last verified: {Cell(audit.Snapshot.LastVerified)}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Check | Count |");
        sb.AppendLine("| --- | ---: |");
        sb.AppendLine($"| Source expected rewards | {audit.ExpectedCount} |");
        sb.AppendLine($"| Catalog rewards | {audit.CatalogCount} |");
        sb.AppendLine($"| Missing expected rewards | {audit.Missing.Count} |");
        sb.AppendLine($"| Field mismatches | {audit.Mismatches.Count} |");
        sb.AppendLine($"| Catalog-only rewards | {audit.CatalogOnly.Count} |");
        sb.AppendLine($"| Duplicate catalog IDs | {audit.DuplicateCatalogIds.Count} |");
        sb.AppendLine($"| Duplicate catalog rows | {audit.DuplicateCatalogRows.Count} |");
        sb.AppendLine($"| Duplicate source rows | {audit.DuplicateSourceRows.Count} |");
        sb.AppendLine($"| Ambiguous source matches | {audit.AmbiguousMatches.Count} |");
        sb.AppendLine($"| Blocking drift | {(audit.HasBlockingDrift ? "yes" : "no")} |");
        sb.AppendLine();
        sb.AppendLine(options.StrictExtras
            ? "Catalog-only rewards are treated as blocking drift for this run."
            : "Catalog-only rewards are informational for this run. Release audits should use `--strict-extras` so new leveling rows must be source-anchored.");
        sb.AppendLine();

        WriteMissing(sb, audit.Missing);
        WriteMismatches(sb, audit.Mismatches);
        WriteCatalogOnly(sb, audit.CatalogOnly);
        WriteDuplicateCatalogIds(sb, audit.DuplicateCatalogIds);
        WriteDuplicateCatalogRows(sb, audit.DuplicateCatalogRows);
        WriteDuplicateSourceRows(sb, audit.DuplicateSourceRows);
        WriteAmbiguousMatches(sb, audit.AmbiguousMatches);
        WritePatchScan(sb, patchScan);
        WriteSources(sb, audit.Snapshot.Sources);

        return sb.ToString();
    }

    private static void WriteMissing(StringBuilder sb, IReadOnlyList<ExpectedReward> missing)
    {
        sb.AppendLine("## Missing Expected Rewards");
        sb.AppendLine();
        if (missing.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Act | Zone | Objective | Reward | Kind | Gem | Source |");
        sb.AppendLine("| --- | --- | --- | --- | --- | ---: | --- |");
        foreach (var reward in missing)
        {
            sb.AppendLine($"| {Cell(reward.Act)} | {Cell(reward.Zone)} | {Cell(reward.Objective)} | {Cell(reward.Reward)} | {Cell(reward.Kind)} | {reward.GemLevel?.ToString() ?? ""} | {Cell(reward.Source)} |");
        }
        sb.AppendLine();
    }

    private static void WriteMismatches(StringBuilder sb, IReadOnlyList<RewardMismatch> mismatches)
    {
        sb.AppendLine("## Field Mismatches");
        sb.AppendLine();
        if (mismatches.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Zone | Reward | Field | Expected | Actual |");
        sb.AppendLine("| --- | --- | --- | --- | --- |");
        foreach (var mismatch in mismatches)
        {
            sb.AppendLine($"| {Cell(mismatch.Expected.Zone)} | {Cell(mismatch.Expected.Reward)} | {Cell(mismatch.Field)} | {Cell(mismatch.ExpectedValue)} | {Cell(mismatch.ActualValue)} |");
        }
        sb.AppendLine();
    }

    private static void WriteCatalogOnly(StringBuilder sb, IReadOnlyList<LevelingReward> catalogOnly)
    {
        sb.AppendLine("## Catalog-Only Rewards");
        sb.AppendLine();
        if (catalogOnly.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("These are currently in `LevelingRewardCatalog` but not in the source snapshot. That is expected for lower-risk quest rows unless `--strict-extras` is used.");
        sb.AppendLine();
        sb.AppendLine("| Order | Act | Zone | Reward | Kind | Objective |");
        sb.AppendLine("| ---: | --- | --- | --- | --- | --- |");
        foreach (var reward in catalogOnly)
        {
            sb.AppendLine($"| {reward.Order} | {Cell(reward.Act)} | {Cell(reward.Zone)} | {Cell(reward.Reward)} | {reward.Kind} | {Cell(reward.Objective)} |");
        }
        sb.AppendLine();
    }

    private static void WriteDuplicateCatalogIds(StringBuilder sb, IReadOnlyList<DuplicateCatalogGroup> groups)
    {
        sb.AppendLine("## Duplicate Catalog IDs");
        sb.AppendLine();
        if (groups.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        WriteCatalogDuplicateTable(sb, groups);
    }

    private static void WriteDuplicateCatalogRows(StringBuilder sb, IReadOnlyList<DuplicateCatalogGroup> groups)
    {
        sb.AppendLine("## Duplicate Catalog Rows");
        sb.AppendLine();
        if (groups.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        WriteCatalogDuplicateTable(sb, groups);
    }

    private static void WriteCatalogDuplicateTable(StringBuilder sb, IReadOnlyList<DuplicateCatalogGroup> groups)
    {
        sb.AppendLine("| Duplicate key | Order | ID | Act | Zone | Objective | Reward | Kind | Gem |");
        sb.AppendLine("| --- | ---: | --- | --- | --- | --- | --- | --- | ---: |");
        foreach (var group in groups)
        {
            foreach (var reward in group.Rewards)
            {
                sb.AppendLine($"| {Cell(group.Key)} | {reward.Order} | {Cell(reward.Id)} | {Cell(reward.Act)} | {Cell(reward.Zone)} | {Cell(reward.Objective)} | {Cell(reward.Reward)} | {reward.Kind} | {reward.GemLevel?.ToString() ?? ""} |");
            }
        }
        sb.AppendLine();
    }

    private static void WriteDuplicateSourceRows(StringBuilder sb, IReadOnlyList<DuplicateExpectedGroup> groups)
    {
        sb.AppendLine("## Duplicate Source Rows");
        sb.AppendLine();
        if (groups.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Duplicate key | Act | Zone | Objective | Reward | Kind | Gem | Source |");
        sb.AppendLine("| --- | --- | --- | --- | --- | --- | ---: | --- |");
        foreach (var group in groups)
        {
            foreach (var reward in group.Rewards)
            {
                sb.AppendLine($"| {Cell(group.Key)} | {Cell(reward.Act)} | {Cell(reward.Zone)} | {Cell(reward.Objective)} | {Cell(reward.Reward)} | {Cell(reward.Kind)} | {reward.GemLevel?.ToString() ?? ""} | {Cell(reward.Source)} |");
            }
        }
        sb.AppendLine();
    }

    private static void WriteAmbiguousMatches(StringBuilder sb, IReadOnlyList<AmbiguousRewardMatch> matches)
    {
        sb.AppendLine("## Ambiguous Source Matches");
        sb.AppendLine();
        if (matches.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Source zone | Source objective | Source reward | Matched order | Matched ID | Matched objective |");
        sb.AppendLine("| --- | --- | --- | ---: | --- | --- |");
        foreach (var match in matches)
        {
            foreach (var reward in match.Matches)
            {
                sb.AppendLine($"| {Cell(match.Expected.Zone)} | {Cell(match.Expected.Objective)} | {Cell(match.Expected.Reward)} | {reward.Order} | {Cell(reward.Id)} | {Cell(reward.Objective)} |");
            }
        }
        sb.AppendLine();
    }

    private static void WritePatchScan(StringBuilder sb, PatchScanResult? patchScan)
    {
        sb.AppendLine("## Patch Note Impact Scan");
        sb.AppendLine();
        if (patchScan is null)
        {
            sb.AppendLine("Not requested. Run with `--patch-notes <path>` or `--patch-notes-url <url>`.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine($"Input: {Cell(patchScan.Source)}");
        sb.AppendLine();

        foreach (var category in patchScan.CategoryHits)
        {
            sb.AppendLine($"### {category.Category}");
            sb.AppendLine();
            if (category.Hits.Count == 0)
            {
                sb.AppendLine("No matching lines.");
                sb.AppendLine();
                continue;
            }

            sb.AppendLine("| Line | Terms | Text |");
            sb.AppendLine("| ---: | --- | --- |");
            foreach (var hit in category.Hits)
            {
                sb.AppendLine($"| {hit.LineNumber} | {Cell(string.Join(", ", hit.Terms))} | {Cell(Truncate(hit.Line, 240))} |");
            }
            sb.AppendLine();
        }
    }

    private static void WriteSources(StringBuilder sb, IReadOnlyList<SourceReference> sources)
    {
        sb.AppendLine("## Sources");
        sb.AppendLine();
        foreach (var source in sources)
        {
            sb.AppendLine($"- {source.Name}: {source.Url}");
        }
        sb.AppendLine();
    }

    private static string Cell(string? value)
    {
        return (value ?? string.Empty)
            .Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r", " ", StringComparison.Ordinal)
            .Replace("\n", " ", StringComparison.Ordinal)
            .Trim();
    }

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength ? value : string.Concat(value.AsSpan(0, maxLength - 3), "...");
    }
}

internal static class PatchNoteScanner
{
    private static readonly PatchCategory[] Categories =
    [
        new("Reward catalog risk", ["campaign", "quest", "reward", "guaranteed", "drop", "jeweller", "jeweler", "rune", "skill gem", "support gem", "spirit gem", "act ", "zone"]),
        new("Memory reader risk", ["memory", "area id", "area state", "zone", "instance", "xp", "experience", "map completion", "process", "offset"]),
        new("Economy/crafting risk", ["currency", "orb", "rune", "jeweller", "jeweler", "crafting", "vendor", "drop rate", "stash", "trade", "exchange"]),
        new("Build balance risk", ["skill", "support", "gem", "passive", "ascendancy", "unique", "item", "balance"]),
        new("API/ops risk", ["api", "trade site", "stash tab", "character", "oauth", "rate limit", "login", "authentication", "website", "service"])
    ];

    public static async Task<PatchScanResult> ScanAsync(string pathOrUrl, int maxLinesPerCategory)
    {
        var text = await ReadTextAsync(pathOrUrl);
        var lines = CleanText(text)
            .Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select((line, index) => new { Line = CollapseWhitespace(line), LineNumber = index + 1 })
            .Where(x => x.Line.Length > 0)
            .ToList();

        var categories = new List<CategoryHits>();
        foreach (var category in Categories)
        {
            var hits = lines
                .Select(line => ToHit(category, line.LineNumber, line.Line))
                .Where(hit => hit is not null)
                .Cast<PatchHit>()
                .Take(maxLinesPerCategory)
                .ToList();

            categories.Add(new CategoryHits(category.Name, hits));
        }

        return new PatchScanResult(pathOrUrl, categories);
    }

    private static PatchHit? ToHit(PatchCategory category, int lineNumber, string line)
    {
        var matchedTerms = category.Terms
            .Where(term => line.Contains(term, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return matchedTerms.Length == 0
            ? null
            : new PatchHit(lineNumber, line, matchedTerms);
    }

    private static async Task<string> ReadTextAsync(string pathOrUrl)
    {
        if (Uri.TryCreate(pathOrUrl, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Sift.RewardCatalogAudit/1.0");
            return await client.GetStringAsync(uri);
        }

        if (!File.Exists(pathOrUrl))
        {
            throw new FileNotFoundException($"Patch notes file was not found: {pathOrUrl}", pathOrUrl);
        }

        return await File.ReadAllTextAsync(pathOrUrl);
    }

    private static string CleanText(string text)
    {
        if (!text.Contains('<', StringComparison.Ordinal))
        {
            return text;
        }

        var cleaned = Regex.Replace(text, "<script[\\s\\S]*?</script>", "\n", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, "<style[\\s\\S]*?</style>", "\n", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, "<br\\s*/?>", "\n", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, "</(p|li|div|h[1-6]|tr)>", "\n", RegexOptions.IgnoreCase);
        cleaned = Regex.Replace(cleaned, "<[^>]+>", " ", RegexOptions.IgnoreCase);
        return WebUtility.HtmlDecode(cleaned);
    }

    private static string CollapseWhitespace(string value)
    {
        return Regex.Replace(value.Trim(), "\\s+", " ");
    }
}

internal static class SourceSnapshotLoader
{
    public static async Task<SourceSnapshot> LoadAsync(string sourcePath)
    {
        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException($"Source snapshot was not found: {sourcePath}", sourcePath);
        }

        await using var stream = File.OpenRead(sourcePath);
        var snapshot = await JsonSerializer.DeserializeAsync<SourceSnapshot>(
            stream,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

        if (snapshot is null)
        {
            throw new InvalidOperationException($"Source snapshot could not be read: {sourcePath}");
        }

        if (snapshot.ExpectedRewards.Count == 0)
        {
            throw new InvalidOperationException($"Source snapshot has no expected rewards: {sourcePath}");
        }

        return snapshot;
    }
}

internal static class RewardKey
{
    public static string Create(LevelingReward reward)
    {
        return Create(reward.Act, reward.Zone, reward.Objective, reward.Reward, reward.Kind.ToString(), reward.GemLevel);
    }

    public static string Create(ExpectedReward reward)
    {
        return Create(reward.Act, reward.Zone, reward.Objective, reward.Reward, reward.Kind, reward.GemLevel);
    }

    private static string Create(string act, string zone, string objective, string reward, string kind, int? gemLevel)
    {
        return string.Join(
            "::",
            Normalize(act),
            Normalize(zone),
            Normalize(objective),
            Normalize(reward),
            Normalize(kind),
            gemLevel?.ToString() ?? "");
    }

    public static bool Matches(ExpectedReward expected, LevelingReward actual)
    {
        return EqualsNormalized(expected.Zone, actual.Zone) &&
               EqualsNormalized(expected.Reward, actual.Reward) &&
               (string.IsNullOrWhiteSpace(expected.Objective) || EqualsNormalized(expected.Objective, actual.Objective));
    }

    private static bool EqualsNormalized(string left, string right)
    {
        return string.Equals(Normalize(left), Normalize(right), StringComparison.Ordinal);
    }

    public static string Normalize(string value)
    {
        value = value
            .Replace("\u2019", "'", StringComparison.Ordinal)
            .Replace("’", "'", StringComparison.Ordinal)
            .Replace("`", "'", StringComparison.Ordinal)
            .Replace("jeweller", "jeweler", StringComparison.OrdinalIgnoreCase)
            .Replace("jewellery", "jewelry", StringComparison.OrdinalIgnoreCase);

        var builder = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (char.IsLetterOrDigit(c))
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        return builder.ToString();
    }
}

internal static class PathHelpers
{
    public static string? FindRepoRoot(string startDirectory)
    {
        var directory = new DirectoryInfo(startDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Sift.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    public static string DefaultSourcePath(string? repoRoot)
    {
        var candidates = new[]
        {
            repoRoot is null ? null : Path.Combine(repoRoot, "tools", "Sift.RewardCatalogAudit", "reward-catalog-source.json"),
            Path.Combine(AppContext.BaseDirectory, "reward-catalog-source.json"),
            Path.Combine(Environment.CurrentDirectory, "reward-catalog-source.json")
        };

        foreach (var candidate in candidates)
        {
            if (candidate is not null && File.Exists(candidate))
            {
                return candidate;
            }
        }

        return candidates.First(c => c is not null)!;
    }

    public static string ResolvePath(string path)
    {
        return Path.IsPathFullyQualified(path)
            ? path
            : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, path));
    }
}

internal sealed record AuditResult(
    SourceSnapshot Snapshot,
    int CatalogCount,
    int ExpectedCount,
    IReadOnlyList<ExpectedReward> Missing,
    IReadOnlyList<RewardMismatch> Mismatches,
    IReadOnlyList<LevelingReward> CatalogOnly,
    IReadOnlyList<DuplicateCatalogGroup> DuplicateCatalogIds,
    IReadOnlyList<DuplicateCatalogGroup> DuplicateCatalogRows,
    IReadOnlyList<DuplicateExpectedGroup> DuplicateSourceRows,
    IReadOnlyList<AmbiguousRewardMatch> AmbiguousMatches,
    bool StrictExtras)
{
    public bool HasBlockingDrift =>
        Missing.Count > 0 ||
        Mismatches.Count > 0 ||
        DuplicateCatalogIds.Count > 0 ||
        DuplicateCatalogRows.Count > 0 ||
        DuplicateSourceRows.Count > 0 ||
        AmbiguousMatches.Count > 0 ||
        StrictExtras && CatalogOnly.Count > 0;
}

internal sealed record DuplicateCatalogGroup(string Key, IReadOnlyList<LevelingReward> Rewards);

internal sealed record DuplicateExpectedGroup(string Key, IReadOnlyList<ExpectedReward> Rewards);

internal sealed record AmbiguousRewardMatch(ExpectedReward Expected, IReadOnlyList<LevelingReward> Matches);

internal sealed record RewardMismatch(
    ExpectedReward Expected,
    LevelingReward Actual,
    string Field,
    string ExpectedValue,
    string ActualValue);

internal sealed record PatchCategory(string Name, string[] Terms);

internal sealed record PatchScanResult(string Source, IReadOnlyList<CategoryHits> CategoryHits);

internal sealed record CategoryHits(string Category, IReadOnlyList<PatchHit> Hits);

internal sealed record PatchHit(int LineNumber, string Line, string[] Terms);

internal sealed record SourceSnapshot
{
    public int SchemaVersion { get; init; }
    public string SnapshotName { get; init; } = "";
    public string LastVerified { get; init; } = "";
    public IReadOnlyList<SourceReference> Sources { get; init; } = [];
    public IReadOnlyList<ExpectedReward> ExpectedRewards { get; init; } = [];

    public static Task<SourceSnapshot> LoadAsync(string sourcePath) => SourceSnapshotLoader.LoadAsync(sourcePath);
}

internal sealed record SourceReference
{
    public string Name { get; init; } = "";
    public string Url { get; init; } = "";
    public string? Notes { get; init; }
}

internal sealed record ExpectedReward
{
    public string Act { get; init; } = "";
    public string Zone { get; init; } = "";
    public string Objective { get; init; } = "";
    public string Reward { get; init; } = "";
    public string Kind { get; init; } = "";
    public int? GemLevel { get; init; }
    public string Confidence { get; init; } = "";
    public string Source { get; init; } = "";
    public string? Notes { get; init; }
}
