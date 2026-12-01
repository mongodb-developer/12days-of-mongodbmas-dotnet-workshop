using System.Text.RegularExpressions;

namespace SantasWorkshop.Content.Tests;

/// <summary>
/// index.html links to icons, stylesheets and scripts by relative path. A link to a file that
/// doesn't exist is a silent 404 on every page load — nothing fails, a console just fills with
/// errors (this once happened with a leftover scoped-styles link). These tests make it loud.
/// </summary>
public sealed class IndexHtmlTests
{
    private static readonly string Html = RepoFiles.Read("LandingPage/wwwroot/index.html");

    // Files the Blazor SDK produces at publish time, or that aren't files at all.
    private static bool IsGenerated(string reference) =>
        reference.StartsWith("_framework/", StringComparison.Ordinal)   // fingerprinted at publish
        || reference.Contains("#[")                                     // fingerprint placeholder
        || reference.StartsWith("http", StringComparison.OrdinalIgnoreCase)
        || reference is "" or "." or "/" or "#";

    private static IEnumerable<string> References() =>
        Regex.Matches(Html, @"<(?:link|script|img)\b[^>]*?\b(?:href|src)=""(?<ref>[^""]*)""")
             .Select(m => m.Groups["ref"].Value)
             .Where(r => !IsGenerated(r));

    [Fact]
    public void Every_file_index_html_links_to_exists_in_wwwroot()
    {
        var missing = References().Where(r => !RepoFiles.Exists($"LandingPage/wwwroot/{r}")).ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void The_page_actually_links_a_favicon_set()
    {
        // Guards the test above from passing vacuously, and keeps the icon set complete.
        var links = References().ToList();

        Assert.Contains("favicon.ico", links);
        Assert.Contains("favicon-32.png", links);
        Assert.Contains("favicon-16.png", links);
        Assert.Contains("apple-touch-icon.png", links);
        Assert.Contains("css/app.css", links);
    }

    private static string Meta(string attribute, string name) =>
        Regex.Match(Html, $@"<meta\s+{attribute}=""{name}""\s+content=""(?<c>[^""]*)""").Groups["c"].Value;

    [Fact]
    public void The_description_fits_in_a_search_result()
    {
        // Search engines show roughly 155-160 characters and cut the rest mid-sentence.
        var description = Meta("name", "description");

        Assert.False(string.IsNullOrWhiteSpace(description), "index.html has no meta description.");
        Assert.True(description.Length <= 160, $"The description is {description.Length} characters; search results cut it off at about 160.");
    }

    [Fact]
    public void Link_previews_have_a_title_and_description()
    {
        Assert.False(string.IsNullOrWhiteSpace(Meta("property", "og:title")));
        Assert.False(string.IsNullOrWhiteSpace(Meta("property", "og:description")));
    }

    [Fact]
    public void Link_previews_have_a_picture_with_a_full_address_and_a_card_type()
    {
        // Without og:image a pasted link shows a blank grey box (it once did). The address must be absolute, because a crawler
        // doesn't know which page it is reading relative to: here it is a placeholder that the deploy fills in.
        var image = Meta("property", "og:image");

        Assert.False(string.IsNullOrWhiteSpace(image), "index.html has no og:image, so link previews show no picture.");
        Assert.StartsWith("__SITE_URL__", image);
        Assert.EndsWith("social-card.png", image);
        Assert.False(string.IsNullOrWhiteSpace(Meta("property", "og:image:alt")), "The preview picture needs alt text.");
        Assert.Equal("summary_large_image", Meta("name", "twitter:card"));
    }

    [Fact]
    public void The_deploy_fills_in_the_preview_address_so_the_placeholder_never_ships()
    {
        var workflow = RepoFiles.Read(".github/workflows/pages.yml");

        Assert.Contains("__SITE_URL__", workflow);
        Assert.Contains("github.repository_owner", workflow);
        Assert.Contains("github.event.repository.name", workflow);
    }

    [Fact]
    public void The_preview_picture_is_a_real_png_of_the_size_previews_expect()
    {
        // 1200 x 630 is the shape Slack, LinkedIn, X and Facebook are built around; they also refuse very large files.
        var bytes = File.ReadAllBytes(Path.Combine(RepoFiles.Root, "LandingPage", "wwwroot", "social-card.png"));

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);
        Assert.Equal(1200, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4)));
        Assert.Equal(630, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4)));
        Assert.True(bytes.Length < 1_000_000, $"The preview picture is {bytes.Length / 1024} KB; keep it well under 1 MB.");
    }

    [Theory]
    [InlineData("favicon-16.png", 16)]
    [InlineData("favicon-32.png", 32)]
    [InlineData("apple-touch-icon.png", 180)]
    public void Icons_are_really_the_size_their_name_says(string file, int expected)
    {
        // PNG: 8-byte signature, then the IHDR chunk, whose first two fields are width and height.
        var bytes = File.ReadAllBytes(Path.Combine(RepoFiles.Root, "LandingPage", "wwwroot", file));

        Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes[..8]);

        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));

        Assert.Equal((expected, expected), (width, height));
    }

    [Fact]
    public void The_ico_holds_16_32_and_48_pixel_images()
    {
        var bytes = File.ReadAllBytes(Path.Combine(RepoFiles.Root, "LandingPage", "wwwroot", "favicon.ico"));

        Assert.Equal((0, 1, 3), (BitConverter.ToUInt16(bytes, 0), BitConverter.ToUInt16(bytes, 2), BitConverter.ToUInt16(bytes, 4)));

        var sizes = Enumerable.Range(0, 3).Select(i => (int)bytes[6 + 16 * i]).ToList();   // 0 would mean 256

        Assert.Equal([16, 32, 48], sizes);
    }
}
