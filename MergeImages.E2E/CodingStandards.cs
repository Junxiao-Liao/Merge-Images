using System.Xml.Linq;

internal static class CodingStandards
{
    public static void Run()
    {
        var root = FindRepositoryRoot();
        var extensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".cs", ".fs", ".axaml", ".csproj", ".fsproj"
        };
        var unitTestConstructs = new[]
        {
            string.Concat("[Fa", "ct]"),
            string.Concat("[The", "ory]"),
            string.Concat("[Te", "st]"),
            string.Concat("[<Fa", "ct>]"),
            string.Concat("[<The", "ory>]"),
            string.Concat("[Test", "Method]"),
            string.Concat("Xu", "nit"),
            string.Concat("NU", "nit"),
            string.Concat("MS", "Test")
        };
        var failures = new List<string>();
        foreach (var path in EnumerateRepositoryFiles(root))
        {
            if (!extensions.Contains(Path.GetExtension(path))) continue;
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            var text = File.ReadAllText(path);
            if (HasComment(text, Path.GetExtension(path)))
            {
                failures.Add($"{relative}: source comment");
            }
            var lowered = relative.ToLowerInvariant();
            if (lowered.EndsWith(".tests.csproj") || lowered.EndsWith(".tests.fsproj") || lowered.Contains(".tests/"))
            {
                failures.Add($"{relative}: unit test project location");
            }
            if (unitTestConstructs.Any(construct => text.Contains(construct, StringComparison.OrdinalIgnoreCase)))
            {
                failures.Add($"{relative}: unit test construct");
            }
        }
        if (failures.Count > 0)
        {
            throw new InvalidOperationException("Coding standards failed:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
        }
        Console.WriteLine("coding standards passed");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MergeImages.sln")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        throw new InvalidOperationException("Repository root was not found");
    }

    private static IEnumerable<string> EnumerateRepositoryFiles(string root)
    {
        var skippedDirectories = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".git", "bin", "obj", "publish", "artifacts"
        };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            foreach (var file in Directory.EnumerateFiles(current))
            {
                yield return file;
            }
            foreach (var directory in Directory.EnumerateDirectories(current))
            {
                if (!skippedDirectories.Contains(Path.GetFileName(directory)))
                {
                    pending.Push(directory);
                }
            }
        }
    }

    private static bool HasComment(string text, string extension)
    {
        if (extension is ".axaml" or ".csproj" or ".fsproj")
        {
            try
            {
                return XDocument.Parse(text).DescendantNodes().OfType<XComment>().Any();
            }
            catch
            {
                return true;
            }
        }

        var state = 0;
        var escaped = false;
        for (var index = 0; index < text.Length; index++)
        {
            var current = text[index];
            var next = index + 1 < text.Length ? text[index + 1] : '\0';
            if (state != 0)
            {
                if (escaped)
                {
                    escaped = false;
                }
                else if (current == '\\')
                {
                    escaped = true;
                }
                else if ((state == 1 && current == '\'') || (state == 2 && current == '"'))
                {
                    state = 0;
                }
                continue;
            }
            if (current == '\'')
            {
                state = 1;
            }
            else if (current == '"')
            {
                state = 2;
            }
            else if (((current == '/' && next is '/' or '*') || (current == '(' && next == '*')) || (index + 3 < text.Length && current == '<' && text[index + 1] == '!' && text[index + 2] == '-' && text[index + 3] == '-'))
            {
                return true;
            }
        }
        return false;
    }
}
