using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LiveWall.Core.Logging;
using LiveWall.Core.Models;

namespace LiveWall.Core.Services;

/// <summary>
/// Gestor de playlists EDL de mpv.
/// Permite cargar, guardar, agregar/quitar items y obtener el siguiente item
/// con soporte para modo loop y shuffle.
/// </summary>
public sealed class PlaylistManager : IDisposable
{
    private readonly ILogService? _log;
    private readonly List<PlaylistItem> _items = new();
    private int _currentIndex = -1;
    private bool _disposed;
    private Random? _rng;

    /// <summary>Ruta del archivo EDL actualmente cargado (si se cargó desde disco).</summary>
    public string? EdlFilePath { get; private set; }

    /// <summary>Items de la playlist (solo lectura).</summary>
    public IReadOnlyList<PlaylistItem> Items => _items.AsReadOnly();

    /// <summary>Índice del item actual (0-based) o -1 si no hay ninguno.</summary>
    public int CurrentIndex => _currentIndex;

    /// <summary>Item actualmente seleccionado o null.</summary>
    public PlaylistItem? CurrentItem =>
        _currentIndex >= 0 && _currentIndex < _items.Count ? _items[_currentIndex] : null;

    /// <summary>Número de items en la playlist.</summary>
    public int Count => _items.Count;

    /// <summary>Indica si la playlist está en modo loop (repetir al finalizar).</summary>
    public bool Loop { get; set; }

    /// <summary>Indica si está en modo shuffle (aleatorio).</summary>
    public bool Shuffle { get; set; }

    /// <summary>Evento que se dispara cuando cambia el item actual.</summary>
    public event EventHandler<PlaylistItemChangedEventArgs>? ItemChanged;

    public PlaylistManager(ILogService? log = null)
    {
        _log = log;
        _rng = new Random();
    }

    #region Carga y guardado de archivos EDL

    /// <summary>
    /// Carga un archivo EDL desde disco.
    /// </summary>
    public bool Load(string edlFilePath)
    {
        if (string.IsNullOrWhiteSpace(edlFilePath))
            throw new ArgumentException("La ruta del archivo EDL no puede estar vacía.", nameof(edlFilePath));

        if (!File.Exists(edlFilePath))
        {
            _log?.Warn($"El archivo EDL no existe: {edlFilePath}");
            return false;
        }

        try
        {
            var lines = File.ReadAllLines(edlFilePath);
            var items = new List<PlaylistItem>();
            int index = 0;

            foreach (var rawLine in lines)
            {
                var line = rawLine.Trim();
                // Ignorar líneas vacías y comentarios
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#"))
                    continue;

                var item = ParseEdlLine(line, index);
                if (item != null)
                {
                    items.Add(item);
                    index++;
                }
            }

            _items.Clear();
            _items.AddRange(items);
            _currentIndex = _items.Count > 0 ? 0 : -1;
            EdlFilePath = edlFilePath;

            _log?.Info($"Playlist EDL cargada: {edlFilePath} ({_items.Count} items)");
            ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
            return true;
        }
        catch (Exception ex)
        {
            _log?.Error($"Error cargando playlist EDL: {edlFilePath}", ex);
            return false;
        }
    }

    /// <summary>
    /// Guarda la playlist actual a un archivo EDL.
    /// </summary>
    public bool Save(string edlFilePath)
    {
        if (string.IsNullOrWhiteSpace(edlFilePath))
            throw new ArgumentException("La ruta del archivo EDL no puede estar vacía.", nameof(edlFilePath));

        try
        {
            var dir = Path.GetDirectoryName(edlFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var lines = new List<string> { "# mpv EDL v0" };
            lines.AddRange(_items.Select(i => i.ToEdlLine()));

            File.WriteAllLines(edlFilePath, lines);
            EdlFilePath = edlFilePath;

            _log?.Info($"Playlist EDL guardada: {edlFilePath} ({_items.Count} items)");
            return true;
        }
        catch (Exception ex)
        {
            _log?.Error($"Error guardando playlist EDL: {edlFilePath}", ex);
            return false;
        }
    }

    /// <summary>
    /// Guarda la playlist al archivo EDL actualmente cargado.
    /// </summary>
    public bool Save()
    {
        if (string.IsNullOrEmpty(EdlFilePath))
            return false;
        return Save(EdlFilePath);
    }

    #endregion

    #region Gestión de items

    /// <summary>
    /// Agrega un item al final de la playlist.
    /// </summary>
    public void Add(PlaylistItem item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));

        item.Index = _items.Count;
        _items.Add(item);
        _log?.Debug($"Item agregado a playlist: {item.FilePath}");

        if (_currentIndex == -1)
            _currentIndex = 0;

        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
    }

    /// <summary>
    /// Agrega múltiples items al final de la playlist.
    /// </summary>
    public void AddRange(IEnumerable<PlaylistItem> items)
    {
        foreach (var item in items)
            Add(item);
    }

    /// <summary>
    /// Quita un item por índice.
    /// </summary>
    public bool RemoveAt(int index)
    {
        if (index < 0 || index >= _items.Count) return false;

        var removed = _items[index];
        _items.RemoveAt(index);

        // Reindexar
        for (int i = 0; i < _items.Count; i++)
            _items[i].Index = i;

        // Ajustar currentIndex
        if (_currentIndex >= index)
        {
            if (_currentIndex >= _items.Count)
                _currentIndex = _items.Count > 0 ? _items.Count - 1 : -1;
        }

        _log?.Debug($"Item removido de playlist: {removed.FilePath}");
        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return true;
    }

    /// <summary>
    /// Quita un item específico.
    /// </summary>
    public bool Remove(PlaylistItem item)
    {
        if (item == null) return false;
        var index = _items.IndexOf(item);
        if (index < 0) return false;
        return RemoveAt(index);
    }

    /// <summary>
    /// Limpia todos los items de la playlist.
    /// </summary>
    public void Clear()
    {
        _items.Clear();
        _currentIndex = -1;
        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(null, -1));
    }

    /// <summary>
    /// Mueve un item de una posición a otra.
    /// </summary>
    public bool Move(int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= _items.Count) return false;
        if (toIndex < 0 || toIndex >= _items.Count) return false;
        if (fromIndex == toIndex) return false;

        var item = _items[fromIndex];
        _items.RemoveAt(fromIndex);
        _items.Insert(toIndex, item);

        for (int i = 0; i < _items.Count; i++)
            _items[i].Index = i;

        // Ajustar currentIndex si se movió el item actual
        if (_currentIndex == fromIndex)
            _currentIndex = toIndex;
        else if (_currentIndex > fromIndex && _currentIndex <= toIndex)
            _currentIndex--;
        else if (_currentIndex < fromIndex && _currentIndex >= toIndex)
            _currentIndex++;

        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return true;
    }

    #endregion

    #region Navegación (siguiente/anterior)

    /// <summary>
    /// Selecciona el primer item de la playlist.
    /// </summary>
    public PlaylistItem? First()
    {
        if (_items.Count == 0) return null;
        _currentIndex = 0;
        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return CurrentItem;
    }

    /// <summary>
    /// Selecciona el último item de la playlist.
    /// </summary>
    public PlaylistItem? Last()
    {
        if (_items.Count == 0) return null;
        _currentIndex = _items.Count - 1;
        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return CurrentItem;
    }

    /// <summary>
    /// Obtiene el siguiente item según modo loop/shuffle.
    /// Retorna null si no hay siguiente y no está en modo loop.
    /// </summary>
    public PlaylistItem? Next()
    {
        if (_items.Count == 0) return null;

        if (Shuffle && _items.Count > 1)
        {
            int next;
            do
            {
                next = _rng!.Next(_items.Count);
            } while (next == _currentIndex && _items.Count > 1);

            _currentIndex = next;
        }
        else
        {
            _currentIndex++;
            if (_currentIndex >= _items.Count)
            {
                if (Loop)
                    _currentIndex = 0;
                else
                {
                    _currentIndex = _items.Count - 1;
                    ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex, endOfPlaylist: true));
                    return CurrentItem;
                }
            }
        }

        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return CurrentItem;
    }

    /// <summary>
    /// Obtiene el item anterior.
    /// </summary>
    public PlaylistItem? Previous()
    {
        if (_items.Count == 0) return null;

        _currentIndex--;
        if (_currentIndex < 0)
        {
            if (Loop)
                _currentIndex = _items.Count - 1;
            else
            {
                _currentIndex = 0;
                ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex, startOfPlaylist: true));
                return CurrentItem;
            }
        }

        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return CurrentItem;
    }

    /// <summary>
    /// Selecciona un item por índice.
    /// </summary>
    public bool Select(int index)
    {
        if (index < 0 || index >= _items.Count) return false;
        _currentIndex = index;
        ItemChanged?.Invoke(this, new PlaylistItemChangedEventArgs(CurrentItem, _currentIndex));
        return true;
    }

    #endregion

    #region Parsing EDL

    /// <summary>
    /// Parsea una línea EDL de mpv a un PlaylistItem.
    /// Soporta formato mpv EDL v0: archivo[,start[,end]]
    /// Y formato legacy: archivo [--start=N] [--end=N] [--length=N] [args...]
    /// </summary>
    private static PlaylistItem? ParseEdlLine(string line, int index)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        // Formato mpv EDL v0: archivo,start,end
        if (line.Contains(','))
        {
            var parts = line.Split(',');
            var filePath = parts[0].Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(filePath)) return null;

            var edl = new PlaylistItem(filePath, index: index);

            if (parts.Length > 1 &&
                double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var start))
                edl.Start = start;

            if (parts.Length > 2 &&
                double.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var end))
                edl.End = end;

            return edl;
        }

        // Formato legacy: archivo [--start=N] [--end=N] [--length=N] [args...]
        var tokens = TokenizeEdlLine(line);
        if (tokens.Count == 0) return null;

        var path = tokens[0].Trim('"', ' ');
        if (string.IsNullOrEmpty(path)) return null;

        var item = new PlaylistItem(path, index: index);

        for (int i = 1; i < tokens.Count; i++)
        {
            var token = tokens[i];

            if (token.StartsWith("--start=", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(token.Substring("--start=".Length), out var d)) item.Start = d;
            }
            else if (token.StartsWith("--end=", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(token.Substring("--end=".Length), out var d)) item.End = d;
            }
            else if (token.StartsWith("--length=", StringComparison.OrdinalIgnoreCase))
            {
                if (double.TryParse(token.Substring("--length=".Length), out var d)) item.Length = d;
            }
            else if (token.StartsWith("--", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(item.ExtraArgs)) item.ExtraArgs += " ";
                item.ExtraArgs += token;

                if (i + 1 < tokens.Count && !tokens[i + 1].StartsWith("--"))
                {
                    item.ExtraArgs += " " + tokens[i + 1];
                    i++;
                }
            }
        }

        return item;
    }

    /// <summary>
    /// Tokeniza una línea EDL respetando comillas dobles.
    /// </summary>
    private static List<string> TokenizeEdlLine(string line)
    {
        var tokens = new List<string>();
        var sb = new System.Text.StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            var c = line[i];

            if (c == '"')
            {
                inQuotes = !inQuotes;
                if (!inQuotes)
                {
                    // Fin de comillas, agregar token
                    var t = sb.ToString();
                    if (!string.IsNullOrWhiteSpace(t)) tokens.Add(t);
                    sb.Clear();
                }
                continue;
            }

            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                var t = sb.ToString();
                if (!string.IsNullOrWhiteSpace(t)) tokens.Add(t);
                sb.Clear();
                continue;
            }

            sb.Append(c);
        }

        var last = sb.ToString();
        if (!string.IsNullOrWhiteSpace(last)) tokens.Add(last);

        return tokens;
    }

    #endregion

    /// <summary>
    /// Genera el contenido completo del archivo EDL como string.
    /// </summary>
    public string ToEdlContent()
    {
        var lines = new List<string> { "# mpv EDL v0" };
        lines.AddRange(_items.Select(i => i.ToEdlLine()));
        return string.Join(Environment.NewLine, lines);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Clear();
    }
}

/// <summary>
/// Argumentos del evento de cambio de item de playlist.
/// </summary>
public sealed class PlaylistItemChangedEventArgs : EventArgs
{
    public PlaylistItem? Item { get; }
    public int Index { get; }
    public bool StartOfPlaylist { get; }
    public bool EndOfPlaylist { get; }

    public PlaylistItemChangedEventArgs(PlaylistItem? item, int index, bool startOfPlaylist = false, bool endOfPlaylist = false)
    {
        Item = item;
        Index = index;
        StartOfPlaylist = startOfPlaylist;
        EndOfPlaylist = endOfPlaylist;
    }
}
