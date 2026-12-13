using System.Text.Json;
using System.Text.Json.Serialization;

namespace Zanzel.Core.Services;

public static class Json
{
    /// <summary>
    /// Shared options backed by source-generated metadata, so the app still works after
    /// trimming. Every serialized type is listed in <see cref="ZanzelJsonContext"/>.
    /// </summary>
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        TypeInfoResolver = ZanzelJsonContext.Default
    };

    /// <summary>Options for files written for a person to read, such as the saved queue.</summary>
    public static readonly JsonSerializerOptions Pretty = new(Options) { WriteIndented = true };

    /// <summary>Options for <c>Results.Json</c>, which does not read the HTTP JSON options.</summary>
    public static JsonSerializerOptions ApiOptions => Options;

    public static T? Deserialize<T>(string json, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        => JsonSerializer.Deserialize(json, typeInfo);

    public static string Serialize<T>(T value, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo)
        => JsonSerializer.Serialize(value, typeInfo);
}
