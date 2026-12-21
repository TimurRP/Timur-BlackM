using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Guidebook;

internal sealed class FieldManualRussian
{
    private static readonly string[] Files =
    {
        "field-manual.ftl",
        "field-manual-topics.ftl",
        "field-manual-topics-lab.ftl",
        "field-manual-topics-operations.ftl",
        "field-manual-topics-production.ftl",
        "field-manual-topics-feedback.ftl",
        "field-manual-service-additions.ftl",
    };

    private readonly Dictionary<string, string> _entries = new(StringComparer.Ordinal);

    public FieldManualRussian(IResourceManager resources)
    {
        foreach (var file in Files)
        {
            using var reader = resources.ContentFileReadText(new ResPath($"/Locale/ru-RU/_BlackM/{file}"));
            while (reader.ReadLine() is { } line)
            {
                if (!line.StartsWith("field-manual-", StringComparison.Ordinal))
                    continue;
                var split = line.IndexOf('=');
                if (split <= 0)
                    continue;
                var id = line[..split].TrimEnd();
                var value = Unquote(line[(split + 1)..].Trim());
                if (value.Length > 0)
                    _entries.TryAdd(id, value);
            }
        }
    }

    public string Get(string id) => _entries.TryGetValue(id, out var value) ? value : "Текст недоступен";

    public static string Unquote(string value) =>
        value.Replace("«", "").Replace("»", "").Replace("\"", "").Replace("„", "").Replace("“", "").Replace("”", "");
}
