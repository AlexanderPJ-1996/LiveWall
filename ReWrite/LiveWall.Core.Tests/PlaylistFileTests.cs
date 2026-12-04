using System.IO;
using LiveWall.Core.Models;
using LiveWall.Core.Services;
using Xunit;

namespace LiveWall.Core.Tests;

/// <summary>
/// Pruebas de carga/guardado de archivos EDL.
/// </summary>
public class PlaylistFileTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".edl");

    public void Dispose() => File.Delete(_path);

    [Fact]
    public void Load_WithCommentsAndEmptyLines_ParsesCorrectly()
    {
        File.WriteAllLines(_path, new[]
        {
            "# mpv EDL v0",
            "",
            "a.mp4",
            "b.mp4,5,10",
            "# comment",
        });

        var pm = new PlaylistManager();
        Assert.True(pm.Load(_path));
        Assert.Equal(2, pm.Count);
        Assert.Equal("a.mp4", pm.Items[0].FilePath);
        Assert.Equal(5, pm.Items[1].Start);
        Assert.Equal(10, pm.Items[1].End);
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        var pm = new PlaylistManager();
        pm.Add(new PlaylistItem("a.mp4", start: 3));
        pm.Add(new PlaylistItem("b.mp4", start: 1, end: 7));
        Assert.True(pm.Save(_path));

        var pm2 = new PlaylistManager();
        Assert.True(pm2.Load(_path));
        Assert.Equal(2, pm2.Count);
        Assert.Equal(3, pm2.Items[0].Start);
        Assert.Equal(1, pm2.Items[1].Start);
        Assert.Equal(7, pm2.Items[1].End);
    }

    [Fact]
    public void Load_NonExistentFile_ReturnsFalse()
    {
        var pm = new PlaylistManager();
        Assert.False(pm.Load("Z:\\no\\existo\\nunca.edl"));
    }

    [Fact]
    public void Move_UpdatesIndicesAndCurrent()
    {
        var pm = new PlaylistManager();
        pm.Add(new PlaylistItem("a.mp4"));
        pm.Add(new PlaylistItem("b.mp4"));
        pm.Add(new PlaylistItem("c.mp4"));
        pm.Select(2);

        pm.Move(2, 0);

        Assert.Equal(0, pm.CurrentIndex);
        Assert.Equal("c.mp4", pm.CurrentItem!.FilePath);
    }
}

