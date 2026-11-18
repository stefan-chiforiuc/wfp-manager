using System.Text.Json;
using System.Text.Json.Serialization;
using WfpManager.Core.Model;

namespace WfpManager.Core.Storage;

/// <summary>System.Text.Json source-generated metadata for everything the app persists.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(WfpSnapshot))]
[JsonSerializable(typeof(DisabledFilterRecord))]
[JsonSerializable(typeof(SnapshotDiffResult))]
[JsonSerializable(typeof(FilterInfo))]
[JsonSerializable(typeof(SubLayerInfo))]
[JsonSerializable(typeof(ProviderInfo))]
[JsonSerializable(typeof(CalloutInfo))]
[JsonSerializable(typeof(ProviderContextInfo))]
[JsonSerializable(typeof(LayerInfo))]
[JsonSerializable(typeof(EngineOptionsInfo))]
[JsonSerializable(typeof(List<WfpAuditEvent>))]
public sealed partial class WfpJsonContext : JsonSerializerContext;

/// <summary>Atomic JSON file helpers.</summary>
public static class JsonFile
{
    public static void Write<T>(string path, T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(stream, value, typeInfo);
            stream.Flush(flushToDisk: true);
        }

        File.Move(temp, path, overwrite: true);
    }

    public static T? Read<T>(string path, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize(stream, typeInfo);
    }
}
