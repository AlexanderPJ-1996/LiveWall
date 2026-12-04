using System.IO;
using LiveWall.Core.Configuration;
using LiveWall.Core.Models;
using Xunit;

namespace LiveWall.Core.Tests;

/// <summary>
/// Pruebas del servicio de configuración INI.
/// </summary>
public class IniConfigServiceTests : IDisposable
{
    private readonly string _iniPath;
    private readonly string _jsonPath;
    private readonly IniConfigService _svc;

    public IniConfigServiceTests()
    {
        var dir = Path.Combine(Path.GetTempPath(), "LiveWallTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        _iniPath = Path.Combine(dir, "config.ini");
        _jsonPath = Path.Combine(dir, "config.json");
        _svc = new IniConfigService(_iniPath, _jsonPath);
    }

    public void Dispose()
    {
        _svc.Dispose();
        var dir = Path.GetDirectoryName(_iniPath)!;
        if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
    }

    [Fact]
    public void Load_NoFile_UsesDefaults()
    {
        _svc.Load();
        Assert.True(_svc.Config.AutoPauseFeature);
        Assert.Equal(0, _svc.Config.MpvVolume);
        Assert.True(File.Exists(_iniPath), "Load debe crear el INI inicial");
    }

    [Fact]
    public void Save_ThenLoad_RoundTrips()
    {
        _svc.Config.MpvVolume = 42;
        _svc.Config.AutoPauseFeature = false;
        _svc.Config.MpvHwDec = "cuda";
        _svc.Save();

        var svc2 = new IniConfigService(_iniPath, _jsonPath);
        svc2.Load();
        Assert.Equal(42, svc2.Config.MpvVolume);
        Assert.False(svc2.Config.AutoPauseFeature);
        Assert.Equal("cuda", svc2.Config.MpvHwDec);
    }

    [Fact]
    public void SetValue_UpdatesAndRaisesEvent()
    {
        _svc.Load();
        ConfigChangedEventArgs? received = null;
        _svc.ConfigChanged += (_, e) => received = e;

        var changed = _svc.SetValue("MpvVolume", 55);

        Assert.True(changed);
        Assert.Equal(55, _svc.Config.MpvVolume);
        Assert.NotNull(received);
        Assert.Equal("MpvVolume", received!.Key);
    }

    [Fact]
    public void SetValue_SameValue_ReturnsFalse()
    {
        _svc.Load();
        var changed = _svc.SetValue("MpvVolume", _svc.Config.MpvVolume);
        Assert.False(changed);
    }

    [Fact]
    public void ResetToDefaults_RestoresInitialValues()
    {
        _svc.Load();
        _svc.Config.MpvVolume = 99;
        _svc.Save();

        _svc.ResetToDefaults();

        Assert.Equal(0, _svc.Config.MpvVolume);
        Assert.True(_svc.Config.AutoPauseFeature);
    }
}

