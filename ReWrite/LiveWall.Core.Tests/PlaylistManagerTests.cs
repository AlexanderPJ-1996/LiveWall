using System.IO;
using LiveWall.Core.Models;
using LiveWall.Core.Services;
using Xunit;

namespace LiveWall.Core.Tests;

/// <summary>
/// Pruebas del gestor de playlists EDL.
/// </summary>
public class PlaylistManagerTests
{
    [Fact]
    public void Add_SingleItem_CountIsOne()
    {
        var pm = new PlaylistManager();
        pm.Add(new PlaylistItem("a.mp4"));
        Assert.Equal(1, pm.Count);
    }

    [Fact]
    public void Add_Null_Throws()
    {
        var pm = new PlaylistManager();
        Assert.Throws<ArgumentNullException>(() => pm.Add(null!));
    }

    [Fact]
    public void RemoveAt_ReindexesItems()
    {
        var pm = new PlaylistManager();
        pm.Add(new PlaylistItem("a.mp4"));
        pm.Add(new PlaylistItem("b.mp4"));
        pm.Add(new PlaylistItem("c.mp4"));

        pm.RemoveAt(1);

        Assert.Equal(2, pm.Count);
        Assert.Equal(0, pm.Items[0].Index);
        Assert.Equal(1, pm.Items[1].Index);
    }

    [Fact]
    public void Next_WithoutLoop_StopsAtLast()
    {
        var pm = new PlaylistManager();
        pm.Loop = false;
        pm.Add(new PlaylistItem("a.mp4"));
        pm.Add(new PlaylistItem("b.mp4"));

        pm.Next();
        pm.Next();

        Assert.Equal(1, pm.CurrentIndex);
    }

    [Fact]
    public void Next_WithLoop_WrapsAround()
    {
        var pm = new PlaylistManager();
        pm.Loop = true;
        pm.Add(new PlaylistItem("a.mp4"));
        pm.Add(new PlaylistItem("b.mp4"));

        pm.Next();
        pm.Next();

        Assert.Equal(0, pm.CurrentIndex);
    }

    [Fact]
    public void Shuffle_NeverRepeatsSameItemConsecutively()
    {
        var pm = new PlaylistManager();
        pm.Shuffle = true;
        pm.Loop = true;
        for (int i = 0; i < 5; i++)
            pm.Add(new PlaylistItem($"v{i}.mp4"));

        var first = pm.CurrentIndex;
        for (int i = 0; i < 20; i++)
        {
            pm.Next();
            Assert.NotEqual(first, pm.CurrentIndex);
            first = pm.CurrentIndex;
        }
    }
}

