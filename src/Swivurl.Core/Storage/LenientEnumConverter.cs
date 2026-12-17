using System.Text.Json;
using System.Text.Json.Serialization;

namespace Swivurl.Core.Storage;

/// <summary>
/// Enums written by name, like the built-in string converter, but a name this version does not know (a
/// newer Swivurl added it, or a hand edit) reads as the default value instead of failing. Failing would make
/// the whole settings file look corrupt, and the user would lose every setting for one unknown word.
/// </summary>
internal sealed class LenientEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var named) && Enum.IsDefined(named) ? named : default;
            case JsonTokenType.Number when reader.TryGetInt32(out int number):
                var value = (T)Enum.ToObject(typeof(T), number);
                return Enum.IsDefined(value) ? value : default;
            default:
                reader.Skip();
                return default;
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
