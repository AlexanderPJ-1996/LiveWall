using System.IO;
using LiveWall.Core.Services;
using Xunit;

namespace LiveWall.Core.Tests;

/// <summary>
/// Pruebas de comparación de versiones del UpdaterService.
/// </summary>
public class UpdaterServiceTests
{
    [Theory]
    [InlineData("2.0.0", "1.9.9", true)]
    [InlineData("1.0.1", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("0.9.0", "1.0.0", false)]
    [InlineData("10.0.0", "9.0.0", true)]
    [InlineData("1.2.3", "1.2.3", false)]
    [InlineData("1.2.4", "1.2.3", true)]
    public void IsNewerVersion_ComparesSemVer(string remote, string local, bool expected)
    {
        Assert.Equal(expected, UpdaterService.IsNewerVersion(remote, local));
    }

    [Fact]
    public void IsNewerVersion_HandlesDifferentLengths()
    {
        Assert.True(UpdaterService.IsNewerVersion("1.0.0.1", "1.0.0"));
        Assert.False(UpdaterService.IsNewerVersion("1.0", "1.0.1"));
    }

    [Theory]
    [InlineData("v2.0.0", "1.0.0", true)]
    [InlineData("V2.0.0", "1.0.0", true)]
    public void IsNewerVersion_StripsVPrefix(string remote, string local, bool expected)
    {
        Assert.Equal(expected, UpdaterService.IsNewerVersion(remote, local));
    }
}

