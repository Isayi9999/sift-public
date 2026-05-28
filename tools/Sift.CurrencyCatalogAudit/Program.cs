using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Sift.Core.Services;

var repoRoot = FindRepoRoot(Environment.CurrentDirectory);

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
    var htmlDocuments = new List<string>();
    if (options.InputHtmlPath is not null)
    {
        htmlDocuments.Add(await File.ReadAllTextAsync(options.InputHtmlPath));
    }
    else
    {
        foreach (var sourceUrl in options.SourceUrls)
            htmlDocuments.Add(await FetchAsync(sourceUrl));
    }

    var sourceItems = htmlDocuments
        .SelectMany(StackableCurrencyParser.Parse)
        .GroupBy(item => item.ItemId, StringComparer.Ordinal)
        .Select(group => group.First())
        .OrderBy(item => item.ItemId, StringComparer.Ordinal)
        .ToList();
    if (sourceItems.Count == 0)
        throw new InvalidOperationException("No currency or rune rows were parsed from the source.");

    var audit = CurrencyCatalogAuditor.Audit(sourceItems);
    var report = ReportWriter.Build(audit, options);

    var outputDirectory = Path.GetDirectoryName(options.OutputPath);
    if (!string.IsNullOrWhiteSpace(outputDirectory))
        Directory.CreateDirectory(outputDirectory);

    await File.WriteAllTextAsync(options.OutputPath, report, Encoding.UTF8);

    Console.WriteLine($"Currency catalog audit written to {options.OutputPath}");
    Console.WriteLine($"Source items: {audit.SourceCount}");
    Console.WriteLine($"Missing mappings: {audit.Missing.Count}");
    Console.WriteLine($"Name mismatches: {audit.NameMismatches.Count}");

    return options.FailOnDrift && audit.HasDrift ? 2 : 0;
}
catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidOperationException)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

static async Task<string> FetchAsync(string url)
{
    using var client = new HttpClient();
    client.DefaultRequestHeaders.UserAgent.ParseAdd("Sift.CurrencyCatalogAudit/1.0");
    return await client.GetStringAsync(url);
}

static string? FindRepoRoot(string start)
{
    var dir = new DirectoryInfo(start);
    while (dir is not null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "Sift.sln")))
            return dir.FullName;
        dir = dir.Parent;
    }

    return null;
}

internal sealed record CliOptions(
    IReadOnlyList<string> SourceUrls,
    string? InputHtmlPath,
    string OutputPath,
    bool FailOnDrift,
    bool ShowHelp)
{
    private static readonly string[] DefaultSourceUrls =
    [
        "https://poe2db.tw/Stackable_Currency",
        "https://poe2db.tw/us/Augment"
    ];

    public const string HelpText = """
        Sift.CurrencyCatalogAudit

        Scrapes current PoE2DB stackable currency and rune pages, then compares the
        item IDs against Sift's CurrencyItemCatalog. Intended as an internal
        season-start scanner.

        Usage:
          dotnet run --project .\tools\Sift.CurrencyCatalogAudit -- [options]

        Options:
          --source-url <url>  Override with one source page.
          --input-html <path> Local HTML snapshot instead of fetching.
          --output <path>    Markdown report path. Defaults to artifacts\currency-catalog-audit.md.
          --fail-on-drift    Exit 2 when missing mappings or name mismatches are found.
          --help             Show this help.
        """;

    public static CliOptions Parse(string[] args, string? repoRoot)
    {
        IReadOnlyList<string> sourceUrls = DefaultSourceUrls;
        string? inputHtml = null;
        string? output = null;
        var failOnDrift = false;
        var showHelp = false;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--source-url":
                    sourceUrls = [RequireValue(args, ref i, arg)];
                    break;
                case "--input-html":
                    inputHtml = ResolvePath(RequireValue(args, ref i, arg), repoRoot);
                    break;
                case "--output":
                    output = ResolvePath(RequireValue(args, ref i, arg), repoRoot);
                    break;
                case "--fail-on-drift":
                    failOnDrift = true;
                    break;
                case "--help":
                case "-h":
                    showHelp = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown option: {arg}");
            }
        }

        output ??= ResolvePath(Path.Combine("artifacts", "currency-catalog-audit.md"), repoRoot);
        return new CliOptions(sourceUrls, inputHtml, output, failOnDrift, showHelp);
    }

    private static string RequireValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException($"{option} requires a value.");
        return args[++index];
    }

    private static string ResolvePath(string path, string? repoRoot) =>
        Path.IsPathRooted(path)
            ? path
            : Path.GetFullPath(Path.Combine(repoRoot ?? Environment.CurrentDirectory, path));
}

internal sealed record SourceCurrencyItem(string ItemId, string Name, string SourcePath);
internal sealed record NameMismatch(string ItemId, string SourceName, string CatalogName);
internal sealed record CurrencyCatalogAudit(
    int SourceCount,
    IReadOnlyList<SourceCurrencyItem> Missing,
    IReadOnlyList<NameMismatch> NameMismatches)
{
    public bool HasDrift => Missing.Count > 0 || NameMismatches.Count > 0;
}

internal static partial class StackableCurrencyParser
{
    public static IReadOnlyList<SourceCurrencyItem> Parse(string html)
    {
        var byId = new Dictionary<string, SourceCurrencyItem>(StringComparer.Ordinal);
        foreach (Match match in CurrencyLinkRegex().Matches(html))
        {
            var path = WebUtility.UrlDecode(match.Groups["path"].Value).Replace('\\', '/');
            var itemId = path.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            var name = WebUtility.HtmlDecode(match.Groups["name"].Value).Trim();

            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(name))
                continue;
            if (!byId.ContainsKey(itemId))
                byId[itemId] = new SourceCurrencyItem(itemId, name, path);
        }

        foreach (Match match in SocketableLinkRegex().Matches(html))
        {
            var itemId = WebUtility.UrlDecode(match.Groups["id"].Value);
            var name = WebUtility.HtmlDecode(match.Groups["name"].Value).Trim();
            var path = $"Metadata/Items/SoulCores/{itemId}";

            if (string.IsNullOrWhiteSpace(itemId) || string.IsNullOrWhiteSpace(name))
                continue;
            if (!byId.ContainsKey(itemId))
                byId[itemId] = new SourceCurrencyItem(itemId, name, path);
        }

        return byId.Values
            .OrderBy(item => item.ItemId, StringComparer.Ordinal)
            .ToList();
    }

    [GeneratedRegex("class=\"item_currency StackableCurrency\" data-hover=\"\\?s=Data%5CBaseItemTypes%2FMetadata%2FItems%2F(?<path>[^\"]+)\" href=\"[^\"]+\"><img[^>]*>(?<name>[^<]+)</a>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyLinkRegex();

    [GeneratedRegex("class=\"whiteitem SoulCore\" data-hover=\"\\?s=Data%5CBaseItemTypes%2FMetadata%2FItems%2FSoulCores%2F(?<id>[^\"]+)\" href=\"[^\"]+\">(?<name>[^<]+)</a>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SocketableLinkRegex();
}

internal static class CurrencyCatalogAuditor
{
    public static CurrencyCatalogAudit Audit(IReadOnlyList<SourceCurrencyItem> sourceItems)
    {
        var missing = new List<SourceCurrencyItem>();
        var mismatches = new List<NameMismatch>();

        foreach (var source in sourceItems)
        {
            if (!CurrencyItemCatalog.TryGetName(source.ItemId, out var catalogName))
            {
                missing.Add(source);
                continue;
            }

            if (!string.Equals(NormalizeName(source.Name), NormalizeName(catalogName), StringComparison.OrdinalIgnoreCase))
                mismatches.Add(new NameMismatch(source.ItemId, source.Name, catalogName));
        }

        return new CurrencyCatalogAudit(sourceItems.Count, missing, mismatches);
    }

    private static string NormalizeName(string name) =>
        name.Replace("’", "'", StringComparison.Ordinal)
            .Replace("`", "'", StringComparison.Ordinal)
            .Trim();
}

internal static class ReportWriter
{
    public static string Build(CurrencyCatalogAudit audit, CliOptions options)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Currency Catalog Audit");
        sb.AppendLine();
        sb.AppendLine($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        sb.AppendLine($"Source: {(options.InputHtmlPath is null ? string.Join(", ", options.SourceUrls) : options.InputHtmlPath)}");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine($"- Source items: {audit.SourceCount}");
        sb.AppendLine($"- Missing mappings: {audit.Missing.Count}");
        sb.AppendLine($"- Name mismatches: {audit.NameMismatches.Count}");
        sb.AppendLine();

        AppendMissing(sb, audit.Missing);
        AppendMismatches(sb, audit.NameMismatches);
        return sb.ToString();
    }

    private static void AppendMissing(StringBuilder sb, IReadOnlyList<SourceCurrencyItem> missing)
    {
        sb.AppendLine("## Missing Mappings");
        sb.AppendLine();
        if (missing.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Item ID | Name | Source path |");
        sb.AppendLine("|---|---|---|");
        foreach (var item in missing)
            sb.AppendLine($"| `{item.ItemId}` | {item.Name} | `{item.SourcePath}` |");
        sb.AppendLine();
    }

    private static void AppendMismatches(StringBuilder sb, IReadOnlyList<NameMismatch> mismatches)
    {
        sb.AppendLine("## Name Mismatches");
        sb.AppendLine();
        if (mismatches.Count == 0)
        {
            sb.AppendLine("None.");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Item ID | Source name | Catalog name |");
        sb.AppendLine("|---|---|---|");
        foreach (var item in mismatches)
            sb.AppendLine($"| `{item.ItemId}` | {item.SourceName} | {item.CatalogName} |");
        sb.AppendLine();
    }
}
