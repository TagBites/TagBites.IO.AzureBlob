using Xunit;

namespace TagBites.IO.AzureBlob.Tests;

public class AzureBlobFileSystemOperationsTests
{
    [Fact]
    public async Task Move_CompletedCopy_DeletesTheSourceAsync()
    {
        using var server = new FakeBlobServer();
        server.Add("summary.txt", "summary");
        server.Add("2026/january.txt", "january");
        var fileSystem = server.CreateFileSystem();

        await fileSystem.GetFile("/summary.txt").MoveAsync(fileSystem.GetFile("/report.txt"));
        await fileSystem.GetDirectory("/2026").MoveAsync(fileSystem.GetDirectory("/archive"));

        Assert.Equal(["archive/january.txt", "report.txt"], server.Names);
        Assert.Equal("summary", server.GetContent("report.txt"));
    }

    [Theory]
    [InlineData("failed")]
    [InlineData("aborted")]
    public async Task Move_FailedCopy_ThrowsAndKeepsTheSourceAsync(string copyStatus)
    {
        using var server = new FakeBlobServer { CopyStatus = copyStatus };
        server.Add("summary.txt", "summary");
        server.Add("2026/january.txt", "january");
        var fileSystem = server.CreateFileSystem();

        await Assert.ThrowsAsync<IOException>(() => fileSystem.GetFile("/summary.txt").MoveAsync(fileSystem.GetFile("/report.txt")));
        await Assert.ThrowsAsync<IOException>(() => fileSystem.GetDirectory("/2026").MoveAsync(fileSystem.GetDirectory("/archive")));

        Assert.Equal("summary", server.GetContent("summary.txt"));
        Assert.Equal("january", server.GetContent("2026/january.txt"));
    }

    [Fact]
    public async Task Move_CopyReplacedByAnotherOne_KeepsTheSourceAsync()
    {
        using var server = new FakeBlobServer { CopyStatus = "failed", ReplacesFinishedCopies = true };
        server.Add("summary.txt", "summary");
        var fileSystem = server.CreateFileSystem();

        await Assert.ThrowsAsync<IOException>(() => fileSystem.GetFile("/summary.txt").MoveAsync(fileSystem.GetFile("/report.txt")));

        Assert.Equal("summary", server.GetContent("summary.txt"));
    }
}
