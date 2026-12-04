using System;

namespace LiveWall.Core.Models;

/// <summary>
/// Representa un item de una playlist EDL de mpv.
/// Cada línea de un archivo EDL corresponde a un video/archivo con parámetros opcionales.
/// Formato EDL de mpv:
///   archivo.mp4
///   archivo2.mp4 --start=10 --end=20
///   archivo3.mp4 --length=30
/// </summary>
public sealed class PlaylistItem
{
    /// <summary>Ruta al archivo de video/audio/GIF (absoluta o relativa).</summary>
    public string FilePath { get; set; } = string.Empty;

    /// <summary>Tiempo de inicio en segundos (opcional).</summary>
    public double? Start { get; set; }

    /// <summary>Tiempo de fin en segundos (opcional).</summary>
    public double? End { get; set; }

    /// <summary>Duración en segundos (opcional, sobresale start/end para calcular).</summary>
    public double? Length { get; set; }

    /// <summary>Parámetros adicionales de mpv (ej: --loop=inf, --no-audio, etc.).</summary>
    public string ExtraArgs { get; set; } = string.Empty;

    /// <summary>Índice del item en la playlist (0-based).</summary>
    public int Index { get; set; }

    /// <summary>Indica si el archivo existe en disco.</summary>
    public bool Exists => !string.IsNullOrEmpty(FilePath) && System.IO.File.Exists(FilePath);

    public PlaylistItem() { }

    public PlaylistItem(string filePath, double? start = null, double? end = null, double? length = null, string extraArgs = "", int index = 0)
    {
        FilePath = filePath ?? string.Empty;
        Start = start;
        End = end;
        Length = length;
        ExtraArgs = extraArgs ?? string.Empty;
        Index = index;
    }

    /// <summary>
    /// Serializa el item al formato mpv EDL v0: archivo,start,end
    /// </summary>
    public string ToEdlLine()
    {
        if (string.IsNullOrWhiteSpace(FilePath))
            return string.Empty;

        if (!Start.HasValue && !End.HasValue && !Length.HasValue)
            return FilePath;

        var start = Start ?? 0;
        double? end = End;
        if (!end.HasValue && Length.HasValue)
            end = start + Length.Value;

        var line = FilePath + "," + start.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (end.HasValue)
            line += "," + end.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

        return line;
    }

    public override string ToString() => $"{Index + 1}. {FilePath}{(Start.HasValue ? $" [start={Start}]" : "")}{(End.HasValue ? $" [end={End}]" : "")}";
}
