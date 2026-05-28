using Xunit;

namespace Sift.UI.Tests;

public class HostPageTests
{
    [Fact]
    public void MainHostPageDefinesRootBaseHrefBeforeAssets()
    {
        var repoRoot = FindRepoRoot();
        var hostPage = Path.Combine(repoRoot, "src", "Sift.App", "wwwroot", "index.html");
        var html = File.ReadAllText(hostPage);

        var baseIndex = html.IndexOf("<base href=\"/\" />", StringComparison.OrdinalIgnoreCase);
        var stylesheetIndex = html.IndexOf("<link rel=\"stylesheet\"", StringComparison.OrdinalIgnoreCase);
        var scriptIndex = html.IndexOf("blazor.webview.js", StringComparison.OrdinalIgnoreCase);

        Assert.True(baseIndex >= 0, "The main BlazorWebView host page must define a root base href.");
        Assert.True(baseIndex < stylesheetIndex, "The base href must be declared before relative stylesheet URLs.");
        Assert.True(baseIndex < scriptIndex, "The base href must be declared before the Blazor WebView script URL.");
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Sift.sln")))
                return directory.FullName;

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }
}
