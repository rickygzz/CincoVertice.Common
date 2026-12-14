using System.Text.Json;
using System.Text.Json.Serialization;

namespace CincoVertice.Common.Utils.Helpers;

/// <summary>
///     A program's settings in a JSON file a person may also edit: names in camelCase, enums as their names, comments
///     and trailing commas allowed. Settings are never worth stopping a program for, so a file that's missing, can't be
///     read or isn't valid reads as none, and a write that fails is given up (<see cref="AtomicFile" />, so never half a
///     file).
/// </summary>
public static class JsonSettingsFile
{
    public static JsonSerializerOptions Options { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <returns>The file's settings; null when there's no file, or it can't be read or isn't valid.</returns>
    /// <param name="options">How the file is written, when not <see cref="Options" />.</param>
    public static T? Read<T>(string path, JsonSerializerOptions? options = null)
        where T : class
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path), options ?? Options) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the settings, making the file's folder when it isn't there.</summary>
    /// <returns>False when they couldn't be written; the file is then as it was.</returns>
    /// <param name="options">How to write the file, when not <see cref="Options" />.</param>
    public static bool Write<T>(string path, T settings, JsonSerializerOptions? options = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            AtomicFile.WriteAllText(path, JsonSerializer.Serialize(settings, options ?? Options));

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
