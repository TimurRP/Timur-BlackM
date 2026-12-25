using Robust.Shared.ContentPack;
using Robust.Shared.Utility;

namespace Content.Client._BlackM.Guidebook;

internal sealed class FieldManualRussian
{
    private static readonly ResPath LocaleDirectory = new("/Locale/ru-RU/_BlackM");

    private readonly Dictionary<string, string> _entries = new(StringComparer.Ordinal);

    public FieldManualRussian(IResourceManager resources)
    {
        foreach (var file in resources.ContentFindFiles(LocaleDirectory))
        {
            if (file.Directory != LocaleDirectory || file.Extension != "ftl")
                continue;

            using var reader = resources.ContentFileReadText(file);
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
