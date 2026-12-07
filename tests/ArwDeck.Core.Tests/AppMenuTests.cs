using Xunit;
using ArwDeck.Core;

namespace ArwDeck.Core.Tests;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("v1.2.0", "1.2.0.0")]
    [InlineData("1.2.0.57", "1.2.0.57")]
    [InlineData("ArwDeck 1.1.1", "1.1.1.0")]
    [InlineData("v2.0", "2.0.0.0")]
    public void Parses_tags(string tag, string expected) => Assert.Equal(Version.Parse(expected), ReleaseVersion.Parse(tag));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("latest")]
    public void Rejects_tags_without_a_version(string? tag) => Assert.Null(ReleaseVersion.Parse(tag));

    [Theory]
    [InlineData("v1.2.0", "1.1.1.0", true)]
    [InlineData("v1.2.0", "1.2.0.57", false)]   // running the build of that very release
    [InlineData("v1.2.0.60", "1.2.0.57", true)]
    [InlineData("v1.2.0.57", "1.2.0.57", false)]
    [InlineData("v1.1.1", "1.2.0.57", false)]
    [InlineData("nonsense", "1.0.0.0", false)]
    public void Compares_with_the_running_version(string tag, string current, bool newer) =>
        Assert.Equal(newer, ReleaseVersion.IsNewer(tag, Version.Parse(current)));
}

public class RecentFolderTests
{
    [Fact]
    public void Most_recent_first_without_duplicates()
    {
        var s = new AppSettings();
        s.AddRecentFolder(@"D:\Photos\Trip");
        s.AddRecentFolder(@"E:\");
        s.AddRecentFolder(@"d:\photos\trip\");
        Assert.Equal([@"d:\photos\trip", @"E:\"], s.RecentFolders);
    }

    [Fact]
    public void Drive_roots_keep_their_backslash()
    {
        var s = new AppSettings();
        s.AddRecentFolder("E:");
        Assert.Equal(@"E:\", s.RecentFolders[0]);
    }

    [Fact]
    public void Keeps_at_most_the_limit()
    {
        var s = new AppSettings();
        for (int i = 0; i < AppSettings.MaxRecentFolders + 3; i++) s.AddRecentFolder($@"C:\f{i}");
        Assert.Equal(AppSettings.MaxRecentFolders, s.RecentFolders.Count);
        Assert.Equal($@"C:\f{AppSettings.MaxRecentFolders + 2}", s.RecentFolders[0]);
    }
}
