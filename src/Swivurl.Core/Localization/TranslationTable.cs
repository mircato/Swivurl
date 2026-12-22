using System.Text.Json;

namespace Swivurl.Core.Localization;

/// <summary>
/// One language's texts, looked up by the English text. The file is a flat JSON object: the English text, then
/// its translation. A text with a count may have an object of forms instead:
/// "{0} links": { "one": "{0} Link", "other": "{0} Links" }.
/// </summary>
public sealed class TranslationTable
{
    private readonly Dictionary<string, string?[]> _texts = new(StringComparer.Ordinal);
    private readonly UiLanguage _language;

    private TranslationTable(UiLanguage language) => _language = language;

    /// <summary>The English texts that have a translation here.</summary>
    public IReadOnlyCollection<string> Keys => _texts.Keys;

    /// <exception cref="JsonException">The file is damaged, names an unknown form or has a text twice.</exception>
    public static TranslationTable Parse(ReadOnlySpan<byte> json, UiLanguage language)
    {
        var table = new TranslationTable(language);
        var reader = new Utf8JsonReader(json);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("A translation file is one JSON object.");
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string key = reader.GetString()!;
            reader.Read();
            var forms = new string?[4];
            if (reader.TokenType == JsonTokenType.StartObject)
            {
                while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
                {
                    int form = reader.GetString() switch
                    {
                        "one" => (int)PluralForm.One,
                        "few" => (int)PluralForm.Few,
                        "many" => (int)PluralForm.Many,
                        "other" => (int)PluralForm.Other,
                        var name => throw new JsonException($"Unknown form \"{name}\" in \"{key}\"."),
                    };
                    reader.Read();
                    forms[form] = reader.GetString();
                }
            }
            else
            {
                forms[(int)PluralForm.Other] = reader.GetString();
            }
            if (!table._texts.TryAdd(key, forms))
                throw new JsonException($"\"{key}\" is there twice.");
        }
        return table;
    }

    /// <summary>The translation of an English text, or null when there is none (the caller then shows the English).</summary>
    public string? Find(string english, int? count = null)
    {
        if (!_texts.TryGetValue(english, out var forms))
            return null;
        string? text = count is { } n ? forms[(int)_language.Plural(n)] : null;
        text ??= forms[(int)PluralForm.Other] ?? forms[(int)PluralForm.Many];
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Every form of a text, for the checks.</summary>
    public IEnumerable<(PluralForm Form, string Text)> Forms(string english)
    {
        if (_texts.TryGetValue(english, out var forms))
            for (int i = 0; i < forms.Length; i++)
                if (forms[i] is { } text)
                    yield return ((PluralForm)i, text);
    }
}
