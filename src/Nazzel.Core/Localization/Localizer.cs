using System.Reflection;
using System.Text.Json;
using Nazzel.Core.Services;

namespace Nazzel.Core.Localization;

/// <summary>
/// Loads UI strings from one JSON file per language. Adding a language means adding
/// i18n/xx.json: next to the executable, or in Localization/i18n inside the assembly.
/// No code changes, no rebuild when the file sits beside the app.
/// </summary>
public sealed class Localizer
{
    private readonly Dictionary<string, Dictionary<string, string>> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public static readonly string[] PreferredOrder = { "ar", "en", "es", "fr" };

    public IReadOnlyList<LanguageInfo> Available()
    {
        var codes = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var code in PreferredOrder) codes.Add(code);

        try
        {
            if (Directory.Exists(AppPaths.I18nDir))
                foreach (var file in Directory.GetFiles(AppPaths.I18nDir, "*.json"))
                    codes.Add(Path.GetFileNameWithoutExtension(file));
        }
        catch { }

        foreach (var name in Assembly.GetExecutingAssembly().GetManifestResourceNames())
        {
            var marker = ".i18n.";
            var index = name.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (index < 0 || !name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) continue;
            var code = name[(index + marker.Length)..^5];
            codes.Add(code);
        }

        var list = new List<LanguageInfo>();
        foreach (var code in codes)
        {
            var strings = Get(code);
            if (strings.Count == 0) continue;
            list.Add(new LanguageInfo
            {
                Code = code,
                Name = strings.TryGetValue("__meta.name", out var name) ? name : code,
                Dir = strings.TryGetValue("__meta.dir", out var dir) ? dir : "ltr"
            });
        }

        return list
            .OrderBy(l => Array.IndexOf(PreferredOrder, l.Code) is var i && i >= 0 ? i : 99)
            .ThenBy(l => l.Code)
            .ToList();
    }

    public Dictionary<string, string> Get(string? language)
    {
        var code = Normalize(language);

        lock (_gate)
        {
            if (_cache.TryGetValue(code, out var cached)) return cached;

            var strings = LoadFromDisk(code) ?? LoadFromAssembly(code) ?? LoadFromAssembly("en") ?? new();
            _cache[code] = strings;
            return strings;
        }
    }

    public static string Normalize(string? language)
    {
        if (string.IsNullOrWhiteSpace(language)) return "en";
        var code = language.Trim().ToLowerInvariant();
        var dash = code.IndexOfAny(new[] { '-', '_' });
        if (dash > 0) code = code[..dash];
        return code.Length is 2 or 3 ? code : "en";
    }

    private static Dictionary<string, string>? LoadFromDisk(string code)
    {
        try
        {
            var path = Path.Combine(AppPaths.I18nDir, code + ".json");
            if (!File.Exists(path)) return null;
            return Parse(File.ReadAllText(path));
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, string>? LoadFromAssembly(string code)
    {
        try
        {
            var assembly = Assembly.GetExecutingAssembly();
            var name = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith($".i18n.{code}.json", StringComparison.OrdinalIgnoreCase));
            if (name is null) return null;
            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null) return null;
            using var reader = new StreamReader(stream);
            return Parse(reader.ReadToEnd());
        }
        catch
        {
            return null;
        }
    }

    private static Dictionary<string, string> Parse(string json)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json);
        foreach (var property in doc.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                foreach (var inner in property.Value.EnumerateObject())
                    result[$"{property.Name}.{inner.Name}"] = inner.Value.GetString() ?? "";
            }
            else if (property.Value.ValueKind == JsonValueKind.String)
            {
                result[property.Name] = property.Value.GetString() ?? "";
            }
        }
        return result;
    }
}

public sealed class LanguageInfo
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string Dir { get; set; } = "ltr";
}
