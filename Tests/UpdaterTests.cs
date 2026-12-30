using System.Text.Json;

namespace ChargeWidget.Tests;

public class UpdaterTests
{
    static readonly string Hash = new('a', 64);

    static Release? Parse(string tag = "v1.2.3", string name = "ChargeWidget.exe", string? digest = null) =>
        Updater.Parse(JsonSerializer.SerializeToElement(new
        {
            tag_name = tag,
            assets = new object[] { new { name = "notes.txt" }, new { name, digest = digest ?? "sha256:" + Hash, browser_download_url = "https://example.com/ChargeWidget.exe" } },
        }));

    [Fact]
    public void Reads_a_release() =>
        Assert.Equal(new Release(new Version(1, 2, 3), new Uri("https://example.com/ChargeWidget.exe"), Hash), Parse());

    [Fact]
    public void Versions_compare_as_numbers() => Assert.True(Parse("v1.0.10")!.Version > Parse("v1.0.9")!.Version);

    [Fact]
    public void Release_without_a_usable_file_is_ignored()
    {
        Assert.Null(Parse(tag: "nightly"));
        Assert.Null(Parse(name: "Other.exe"));
        Assert.Null(Parse(digest: ""));
        Assert.Null(Parse(digest: "sha512:" + Hash));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"tag_name":"v2.0.0","assets":null}""")]
    [InlineData("""{"tag_name":"v2.0.0","assets":[1]}""")]
    public void Unexpected_answer_is_ignored(string json) => Assert.Null(Updater.Parse(JsonDocument.Parse(json).RootElement));

    [Fact]
    public void Ordinary_build_does_not_update_itself() => Assert.False(Updater.Enabled);
}
