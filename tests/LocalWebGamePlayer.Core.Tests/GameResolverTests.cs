namespace LocalWebGamePlayer.Core.Tests;

public sealed class GameResolverTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void Html_file_is_served_from_its_folder()
    {
        var file = _folder.Write("game/play.html");

        var location = Assert.Single(GameResolver.Resolve(file).Candidates);

        Assert.Equal(Path.GetDirectoryName(file), location.RootDirectory);
        Assert.Equal("play.html", location.EntryFile);
    }

    [Fact]
    public void Folder_prefers_index_html()
    {
        _folder.Write("index.html");
        _folder.Write("other.html");

        var location = Assert.Single(GameResolver.Resolve(_folder.Root).Candidates);

        Assert.Equal("index.html", location.EntryFile);
    }

    [Fact]
    public void Folder_with_several_html_files_and_no_index_asks_the_user()
    {
        _folder.Write("a.html");
        _folder.Write("b.html");

        Assert.Equal(2, GameResolver.Resolve(_folder.Root).Candidates.Count);
    }

    [Fact]
    public void Nested_build_folder_is_found_and_node_modules_is_ignored()
    {
        _folder.Write("node_modules/index.html");
        _folder.Write("Builds/WebGL/index.html");

        var location = Assert.Single(GameResolver.Resolve(_folder.Root).Candidates);

        Assert.Equal(Path.Combine(_folder.Root, "Builds", "WebGL"), location.RootDirectory);
    }

    [Fact]
    public void Npm_project_runs_the_built_output()
    {
        _folder.Write("package.json", "{}");
        _folder.Write("index.html", """<script type="module" src="/src/main.tsx"></script>""");
        _folder.Write("dist/index.html");

        var location = Assert.Single(GameResolver.Resolve(_folder.Root).Candidates);

        Assert.Equal(Path.Combine(_folder.Root, "dist"), location.RootDirectory);
    }

    [Fact]
    public void Unbuilt_npm_project_is_rejected()
    {
        _folder.Write("package.json", "{}");
        _folder.Write("index.html", """<script type="module" src="/src/main.tsx"></script>""");

        Assert.Contains("npm run build", GameResolver.Resolve(_folder.Root).Error);
    }

    [Theory]
    [InlineData("readme.txt")]
    [InlineData("game.zip")]
    public void Non_html_file_is_rejected(string name)
    {
        var file = _folder.Write(name, "x");

        Assert.NotNull(GameResolver.Resolve(file).Error);
    }

    [Fact]
    public void Missing_path_and_empty_folder_are_rejected()
    {
        Assert.NotNull(GameResolver.Resolve(Path.Combine(_folder.Root, "nope")).Error);
        Assert.NotNull(GameResolver.Resolve(_folder.Root).Error);
    }
}
