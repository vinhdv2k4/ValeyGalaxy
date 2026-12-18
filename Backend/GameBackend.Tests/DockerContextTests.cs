using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

/// <summary>
/// The Railway image is built from the repository root with an allow-list .dockerignore: every
/// file GameBackend.csproj links must get through it, and secrets and data must not.
/// Matching follows Docker's rules: the last matching line wins, and a line that matches a
/// parent directory matches everything under it.
/// </summary>
public sealed class DockerContextTests
{
    private static string RepoRoot([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", ".."));

    private static Func<string, bool> Excluded(string root)
    {
        var rules = File.ReadAllLines(Path.Combine(root, ".dockerignore"))
            .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => (Negated: line.StartsWith('!'), Pattern: ToRegex(line.TrimStart('!'))))
            .ToArray();
        return path =>
        {
            var parts = path.Split('/');
            var prefixes = Enumerable.Range(1, parts.Length).Select(n => string.Join('/', parts.Take(n))).ToArray();
            bool excluded = false;
            foreach (var (negated, pattern) in rules)
                if (prefixes.Any(pattern.IsMatch)) excluded = !negated;
            return excluded;
        };
    }

    private static Regex ToRegex(string pattern)
    {
        pattern = pattern.Trim('/');
        var text = new System.Text.StringBuilder("^");
        for (int i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] == '*' && i + 1 < pattern.Length && pattern[i + 1] == '*')
            {
                bool slash = i + 2 < pattern.Length && pattern[i + 2] == '/';
                text.Append(slash ? "(?:.*/)?" : ".*");
                i += slash ? 2 : 1;
            }
            else if (pattern[i] == '*') text.Append("[^/]*");
            else if (pattern[i] == '?') text.Append("[^/]");
            else text.Append(Regex.Escape(pattern[i].ToString()));
        }
        return new Regex(text.Append('$').ToString());
    }

    [Fact]
    public void DockerContextCarriesEveryLinkedFileAndNoSecrets()
    {
        string root = RepoRoot();
        var excluded = Excluded(root);
        string project = Path.Combine(root, "Backend", "GameBackend");
        var needed = new HashSet<string>(StringComparer.Ordinal) { "Backend/GameBackend/appsettings.json" };
        foreach (var element in XDocument.Load(Path.Combine(project, "GameBackend.csproj")).Descendants())
        {
            if (element.Name.LocalName is "Compile" or "Content" && element.Attribute("Include") is { } include)
                foreach (string item in include.Value.Split(';'))
                {
                    string path = Path.GetFullPath(Path.Combine(project, item));
                    string[] files = [path];
                    if (item.Contains('*'))
                    {
                        files = Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path));
                        Assert.NotEmpty(files);
                    }
                    foreach (string file in files) needed.Add(Path.GetRelativePath(root, file).Replace('\\', '/'));
                }
            if (element.Name.LocalName == "Content" && element.Attribute("Update") is { } update &&
                element.Attribute("CopyToPublishDirectory")?.Value != "Never")
                needed.Add("Backend/GameBackend/" + update.Value);
        }
        foreach (string file in Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (!relative.Contains("/bin/") && !relative.Contains("/obj/")) needed.Add(relative);
        }

        Assert.Empty(needed.Where(path => excluded(path) || !File.Exists(Path.Combine(root, path))));
        foreach (string secret in new[]
                 {
                     "Backend/GameBackend/appsettings.Local.json", "Backend/GameBackend/appsettings.Development.json",
                     "Backend/GameBackend/data/game.db", "Backend/server-data/game.db", "Backend/server-data/hash-secret.txt",
                     "Backend/GameBackend/bin/Debug/x.cs", "Backend/GameBackend.Tests/SecurityAuditTests.cs",
                     "Assets/Scripts/Runtime/StartupApiClient.cs", "Assets/Content/Maps/Farm.tbin"
                 })
            Assert.True(excluded(secret), secret + " must stay out of the Docker build context.");
    }
}
