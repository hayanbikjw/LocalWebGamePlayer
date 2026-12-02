using System.Text.RegularExpressions;

namespace LocalWebGamePlayer.Core;

/// <summary>실행할 게임의 서버 루트 폴더와 시작 HTML 파일.</summary>
public sealed record GameLocation(string RootDirectory, string EntryFile)
{
    public string EntryPath => Path.Combine(RootDirectory, EntryFile);
}

/// <summary>
/// 경로 해석 결과. <see cref="Error"/>가 있으면 실패이고,
/// 후보가 둘 이상이면 사용자가 골라야 한다.
/// </summary>
public sealed record ResolveResult(IReadOnlyList<GameLocation> Candidates, string? Error)
{
    public static ResolveResult Found(params IReadOnlyList<GameLocation> candidates) => new(candidates, null);

    public static ResolveResult Fail(string error) => new([], error);
}

public static partial class GameResolver
{
    private const int MaxSearchDepth = 3;

    public static ResolveResult Resolve(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return ResolveResult.Fail("경로가 비어 있습니다.");
        }

        try
        {
            var fullPath = Path.GetFullPath(path.Trim().Trim('"'));

            if (File.Exists(fullPath))
            {
                if (!IsHtml(fullPath))
                {
                    return ResolveResult.Fail("HTML 파일(.html, .htm) 또는 게임 폴더를 선택해 주세요.\n압축 파일은 먼저 압축을 풀어 주세요.");
                }

                return Validate(new GameLocation(Path.GetDirectoryName(fullPath)!, Path.GetFileName(fullPath)));
            }

            if (Directory.Exists(fullPath))
            {
                return ResolveDirectory(fullPath);
            }

            return ResolveResult.Fail($"경로를 찾을 수 없습니다.\n{fullPath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ResolveResult.Fail($"경로를 읽을 수 없습니다.\n{ex.Message}");
        }
    }

    private static ResolveResult ResolveDirectory(string directory)
    {
        // npm 프로젝트 폴더라면 소스의 index.html보다 빌드 결과물을 우선한다.
        if (File.Exists(Path.Combine(directory, "package.json")))
        {
            foreach (var output in new[] { "dist", "build" })
            {
                var outputDirectory = Path.Combine(directory, output);
                if (FindIndex(outputDirectory) is { } built)
                {
                    return ResolveResult.Found(new GameLocation(outputDirectory, built));
                }
            }
        }

        if (FindIndex(directory) is { } index)
        {
            return Validate(new GameLocation(directory, index));
        }

        var htmlFiles = Directory.EnumerateFiles(directory)
            .Where(IsHtml)
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(file => new GameLocation(directory, Path.GetFileName(file)))
            .ToList();
        if (htmlFiles.Count == 1)
        {
            return Validate(htmlFiles[0]);
        }

        if (htmlFiles.Count > 1)
        {
            return ResolveResult.Found(htmlFiles);
        }

        var nested = SearchSubdirectories(directory);
        return nested.Count > 0
            ? ResolveResult.Found(nested)
            : ResolveResult.Fail("폴더에서 실행할 HTML 파일을 찾지 못했습니다.");
    }

    /// <summary>index.html이 있는 가장 얕은 깊이의 하위 폴더들을 찾는다.</summary>
    private static List<GameLocation> SearchSubdirectories(string directory)
    {
        var options = new EnumerationOptions { IgnoreInaccessible = true };
        var level = new List<string> { directory };

        for (var depth = 1; depth <= MaxSearchDepth && level.Count > 0; depth++)
        {
            level = level
                .SelectMany(parent => Directory.EnumerateDirectories(parent, "*", options))
                .Where(child => !IsIgnoredDirectory(child))
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var found = level
                .Select(child => (Directory: child, Index: FindIndex(child)))
                .Where(item => item.Index is not null)
                .Select(item => new GameLocation(item.Directory, item.Index!))
                .ToList();
            if (found.Count > 0)
            {
                return found;
            }
        }

        return [];
    }

    private static ResolveResult Validate(GameLocation location)
    {
        if (File.Exists(Path.Combine(location.RootDirectory, "package.json"))
            && UnbuiltScriptPattern().IsMatch(File.ReadAllText(location.EntryPath)))
        {
            return ResolveResult.Fail("빌드되지 않은 소스 프로젝트입니다.\n'npm run build'를 실행한 뒤 다시 시도해 주세요.");
        }

        return ResolveResult.Found(location);
    }

    private static string? FindIndex(string directory)
    {
        foreach (var name in new[] { "index.html", "index.htm" })
        {
            if (File.Exists(Path.Combine(directory, name)))
            {
                return name;
            }
        }

        return null;
    }

    private static bool IsIgnoredDirectory(string directory)
    {
        var name = Path.GetFileName(directory);
        return name.StartsWith('.') || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsHtml(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".html", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".htm", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex("""<script\b[^>]*\bsrc\s*=\s*["'][^"']+\.(?:tsx?|jsx)["']""", RegexOptions.IgnoreCase)]
    private static partial Regex UnbuiltScriptPattern();
}
