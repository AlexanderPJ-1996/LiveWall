using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using LiveWall.Core.Logging;
using LiveWall.Core.Models;

namespace LiveWall.Core.Services;

/// <summary>
/// Servicio para verificar actualizaciones desde GitHub Releases.
/// </summary>
public sealed class UpdaterService : IUpdaterService, IDisposable
{
    private readonly ILogService _log;
    private readonly HttpClient _httpClient;
    private const string GitHubApiBase = "https://api.github.com";

    /// <summary>Dueño del repositorio de releases.</summary>
    public const string Owner = "AlexanderPJ-1996";

    /// <summary>Nombre del repositorio de releases.</summary>
    public const string Repo = "LiveWall";

    public UpdaterService(ILogService log)
    {
        _log = log ?? throw new ArgumentNullException(nameof(log));
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("LiveWall-Updater/1.0");
    }

    /// <inheritdoc />
    public UpdateInfo? CheckForUpdates(string owner, string repo, string localVersion)
    {
        try
        {
            _log.Info($"Comprobando actualizaciones en {owner}/{repo} (versión local: {localVersion})...");

            // Llamada síncrona para compatibilidad con la interfaz
            var updateInfo = CheckForUpdatesAsync(owner, repo, localVersion).GetAwaiter().GetResult();

            if (updateInfo != null && updateInfo.IsNewer)
            {
                _log.Info($"Nueva versión disponible: {updateInfo.TagName}");
            }
            else
            {
                _log.Info("No hay actualizaciones disponibles.");
            }

            return updateInfo;
        }
        catch (Exception ex)
        {
            _log.Error("Error comprobando actualizaciones.", ex);
            return null;
        }
    }

    /// <summary>
    /// Versión asíncrona de la comprobación de actualizaciones.
    /// </summary>
    public async Task<UpdateInfo?> CheckForUpdatesAsync(string owner, string repo, string localVersion)
    {
        var url = $"{GitHubApiBase}/repos/{owner}/{repo}/releases/latest";

        try
        {
            using var response = await _httpClient.GetAsync(url);
            
            if (!response.IsSuccessStatusCode)
            {
                _log.Warn($"GitHub API respondió con código: {response.StatusCode}");
                return null;
            }

            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>();
            if (release == null || string.IsNullOrEmpty(release.TagName))
            {
                _log.Warn("No se pudo parsear la respuesta de GitHub Releases.");
                return null;
            }

            // Comparar versiones (quitar solo el prefijo 'v'/'V' inicial si existe)
            var remoteVersion = release.TagName.TrimStart('v', 'V');
            var local = localVersion.TrimStart('v', 'V');

            var isNewer = IsNewerVersion(remoteVersion, local);

            return new UpdateInfo
            {
                TagName = release.TagName,
                Body = release.Body ?? string.Empty,
                HtmlUrl = release.HtmlUrl,
                IsNewer = isNewer
            };
        }
        catch (HttpRequestException ex)
        {
            _log.Warn($"Error de red comprobando actualizaciones: {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            _log.Error("Error inesperado comprobando actualizaciones.", ex);
            return null;
        }
    }

    /// <inheritdoc />
    public void OpenReleaseUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            };
            Process.Start(psi);
            _log.Info($"Abriendo URL de release: {url}");
        }
        catch (Exception ex)
        {
            _log.Error($"No se pudo abrir la URL: {url}", ex);
        }
    }

    /// <inheritdoc />
    public async Task<string?> DownloadUpdateAsync(string tagName, IProgress<int>? progress = null)
    {
        if (string.IsNullOrWhiteSpace(tagName))
        {
            _log.Warn("DownloadUpdateAsync: tag vacío.");
            return null;
        }

        try
        {
            _log.Info($"Buscando assets del release {tagName}...");

            var url = $"{GitHubApiBase}/repos/{Owner}/{Repo}/releases/tags/{Uri.EscapeDataString(tagName)}";
            using var response = await _httpClient.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                _log.Warn($"GitHub API respondió con código: {response.StatusCode} al buscar assets.");
                return null;
            }

            var release = await response.Content.ReadFromJsonAsync<GitHubRelease>();
            var asset = PickInstallerAsset(release?.Assets);
            if (asset == null || string.IsNullOrEmpty(asset.BrowserDownloadUrl))
            {
                _log.Warn("El release no contiene un instalador descargable (.exe/.msi).");
                return null;
            }

            var fileName = string.IsNullOrEmpty(asset.Name) ? "LiveWall-Setup.exe" : asset.Name;
            var destination = Path.Combine(Path.GetTempPath(), fileName);

            _log.Info($"Descargando {asset.BrowserDownloadUrl} -> {destination}");

            using (var download = await _httpClient.GetAsync(asset.BrowserDownloadUrl, HttpCompletionOption.ResponseHeadersRead))
            {
                download.EnsureSuccessStatusCode();

                var total = download.Content.Headers.ContentLength ?? -1;
                await using var source = await download.Content.ReadAsStreamAsync();
                await using var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                var buffer = new byte[81920];
                long readTotal = 0;
                int read;
                while ((read = await source.ReadAsync(buffer)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read));
                    readTotal += read;
                    if (progress != null && total > 0)
                        progress.Report((int)(readTotal * 100 / total));
                }
            }

            progress?.Report(100);
            _log.Info($"Descarga completada: {destination}");
            return destination;
        }
        catch (Exception ex)
        {
            _log.Error($"Error descargando la actualización {tagName}.", ex);
            return null;
        }
    }

    /// <inheritdoc />
    public bool RunInstaller(string installerPath)
    {
        if (string.IsNullOrWhiteSpace(installerPath) || !File.Exists(installerPath))
        {
            _log.Warn($"RunInstaller: archivo no encontrado: {installerPath}");
            return false;
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = installerPath,
                UseShellExecute = true
            };
            Process.Start(psi);
            _log.Info($"Instalador lanzado: {installerPath}");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error($"No se pudo ejecutar el instalador: {installerPath}", ex);
            return false;
        }
    }

    /// <summary>
    /// Elige el asset que parece ser el instalador de Windows (.exe/.msi).
    /// </summary>
    private static GitHubAsset? PickInstallerAsset(IEnumerable<GitHubAsset>? assets)
    {
        if (assets == null) return null;

        GitHubAsset? firstInstaller = null;
        foreach (var asset in assets)
        {
            var name = asset.Name ?? string.Empty;
            var isInstaller = name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                              name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
            if (!isInstaller) continue;

            firstInstaller ??= asset;
            // Preferir nombres que contengan "setup" o "installer"
            if (name.Contains("setup", StringComparison.OrdinalIgnoreCase) ||
                name.Contains("installer", StringComparison.OrdinalIgnoreCase))
            {
                return asset;
            }
        }
        return firstInstaller;
    }

    /// <summary>
    /// Compara dos versiones semánticas (MAJOR.MINOR.PATCH).
    /// Internal para poder probarla desde LiveWall.Core.Tests.
    /// Acepta prefijos 'v'/'V' (ej: "v2.0.0").
    /// </summary>
    internal static bool IsNewerVersion(string remote, string local)
    {
        try
        {
            // Eliminar prefijo v/V (ej: v2.0.0) y espacios
            var remoteParts = remote.Trim().TrimStart('v', 'V').Split('.');
            var localParts = local.Trim().TrimStart('v', 'V').Split('.');

            var maxLen = Math.Max(remoteParts.Length, localParts.Length);
            Array.Resize(ref remoteParts, maxLen);
            Array.Resize(ref localParts, maxLen);

            for (int i = 0; i < maxLen; i++)
            {
                var r = int.TryParse(remoteParts[i], out var rv) ? rv : 0;
                var l = int.TryParse(localParts[i], out var lv) ? lv : 0;

                if (r > l) return true;
                if (r < l) return false;
            }
            return false; // iguales
        }
        catch
        {
            // En caso de error de parseo, usar comparación de strings
            return string.Compare(remote, local, StringComparison.Ordinal) > 0;
        }
    }

    public void Dispose()
    {
        _httpClient?.Dispose();
    }

    // DTO para deserializar la respuesta de GitHub API
    private sealed class GitHubRelease
    {
        public string TagName { get; set; } = string.Empty;
        public string Body { get; set; } = string.Empty;
        public string HtmlUrl { get; set; } = string.Empty;
        public GitHubAsset[]? Assets { get; set; }
    }

    private sealed class GitHubAsset
    {
        public string Name { get; set; } = string.Empty;
        public long Size { get; set; }
        public string BrowserDownloadUrl { get; set; } = string.Empty;
    }
}