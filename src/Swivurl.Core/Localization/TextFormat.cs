using System.Runtime.CompilerServices;
using System.Text;

namespace Swivurl.Core.Localization;

/// <summary>
/// An interpolated text that remembers its shape: $"from {app}" keeps "from {0}" and the app's name apart.
/// The shape is what translations are looked up by, so call sites stay ordinary interpolated strings.
/// </summary>
[InterpolatedStringHandler]
public sealed class TextFormat(int literalLength, int formattedCount)
{
    private readonly StringBuilder _shape = new(literalLength + formattedCount * 3);
    private readonly List<(object? Value, string? Format)> _values = new(formattedCount);

    /// <summary>The text with {0}, {1} … in place of the values.</summary>
    public string Shape => _shape.ToString();

    public void AppendLiteral(string text) => _shape.Append(text);

    public void AppendFormatted<T>(T value) => AppendFormatted(value, null);

    public void AppendFormatted<T>(T value, string? format)
    {
        _shape.Append('{').Append(_values.Count).Append('}');
        _values.Add((value, format));
    }

    /// <summary>The text as written in the code.</summary>
    public override string ToString() => Fill(Shape, null);

    /// <summary>
    /// Puts the values into <paramref name="template"/>, a translation of <see cref="Shape"/>. Not string.Format:
    /// a stray brace in a translation must not throw.
    /// </summary>
    public string Fill(string template, IFormatProvider? culture)
    {
        var result = new StringBuilder(template.Length + 32);
        for (int i = 0; i < template.Length; i++)
        {
            int end = template[i] == '{' ? template.IndexOf('}', i) : -1;
            if (end > 0 && int.TryParse(template.AsSpan(i + 1, end - i - 1), out int n) && n >= 0 && n < _values.Count)
            {
                var (value, format) = _values[n];
                result.Append(value is IFormattable f ? f.ToString(format, culture) : value?.ToString());
                i = end;
            }
            else
            {
                result.Append(template[i]);
            }
        }
        return result.ToString();
    }
}
