using System.Globalization;
using System.Text;

namespace eFinanzer.Features.ManageReceipts.Tasks.ManageReceiptSignatures;

/// <summary>
/// Text to hash or sign, one <c>name=length:value</c> line per field. The length in UTF-8 bytes keeps values from
/// imitating other fields. Existing hashes and signatures depend on this format.
/// </summary>
public class CanonicalText
{
    private readonly StringBuilder _text = new();

    public CanonicalText Add(string name, string? value)
    {
        _text.Append(name).Append('=');
        if (value is null)
            _text.Append('-');
        else
            _text.Append(CultureInfo.InvariantCulture, $"{Encoding.UTF8.GetByteCount(value)}:{value}");
        _text.Append('\n');
        return this;
    }

    public CanonicalText Add(string name, int value) => Add(name, value.ToString(CultureInfo.InvariantCulture));

    public CanonicalText Add(string name, DateOnly value) => Add(name, value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    /// <summary>
    /// At least two decimals, so <c>10.0</c> and <c>10.00</c> are equal, but never rounded
    /// </summary>
    public CanonicalText Add(string name, decimal value)
        => Add(name, value.ToString("0.00##########################", CultureInfo.InvariantCulture));

    /// <summary>
    /// In UTC with microseconds, the precision of PostgreSQL
    /// </summary>
    public CanonicalText Add(string name, DateTimeOffset value)
        => Add(name, Format(value));

    public static string Format(DateTimeOffset value)
        => value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffffZ", CultureInfo.InvariantCulture);

    public byte[] ToBytes() => Encoding.UTF8.GetBytes(_text.ToString());
}
