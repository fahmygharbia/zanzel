using System.Text.Json.Serialization;
using Nazzel.Core.Localization;
using Nazzel.Core.Models;

namespace Nazzel.Core.Services;

/// <summary>
/// Source-generated JSON metadata. The app ships trimmed, and trimming removes the
/// reflection that System.Text.Json uses by default, so every type that crosses the API
/// or the settings/jobs files is listed here.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    GenerationMode = JsonSourceGenerationMode.Default)]
[JsonSerializable(typeof(AppSettingsModel))]
[JsonSerializable(typeof(SettingsDto))]
[JsonSerializable(typeof(HealthDto))]
[JsonSerializable(typeof(ApiError))]
[JsonSerializable(typeof(InspectRequest))]
[JsonSerializable(typeof(CreateJobsRequest))]
[JsonSerializable(typeof(OpenFolderRequest))]
[JsonSerializable(typeof(SegmentRange))]
[JsonSerializable(typeof(DownloadJob))]
[JsonSerializable(typeof(List<DownloadJob>))]
[JsonSerializable(typeof(MediaInfo))]
[JsonSerializable(typeof(MediaFormat))]
[JsonSerializable(typeof(PlaylistEntry))]
[JsonSerializable(typeof(LanguageInfo))]
[JsonSerializable(typeof(List<LanguageInfo>))]
[JsonSerializable(typeof(IReadOnlyList<LanguageInfo>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(JobsResponse))]
[JsonSerializable(typeof(RemovedResponse))]
[JsonSerializable(typeof(OpenedResponse))]
public sealed partial class NazzelJsonContext : JsonSerializerContext
{
}
