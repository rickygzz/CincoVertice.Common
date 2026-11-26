using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace CincoVertice.Common.Application.Calculator.Functions;

/// <summary>
///     The calculator's hashes and encodings: md5, sha1 and sha256 of a text's UTF-8 bytes, base64 both ways, and whole
///     numbers in hexadecimal and binary both ways.
/// </summary>
public static class Encodings
{
    private static readonly BigInteger _largest = new(decimal.MaxValue);

    /// <returns>The hash, as lowercase hexadecimal: md5("abc") is 900150983cd24fb0d6963f7d28e17f72.</returns>
    public static string Hash(string algorithm, string text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        byte[] hash = algorithm.ToLowerInvariant() switch
        {
            "md5" => MD5.HashData(bytes),
            "sha1" => SHA1.HashData(bytes),
            _ => SHA256.HashData(bytes),
        };

        return Convert.ToHexStringLower(hash);
    }

    /// <returns>The text's UTF-8 bytes in base64.</returns>
    public static string ToBase64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    /// <summary>
    ///     The bytes base64 stands for: with or without its = at the end, in the URL-safe alphabet too (- and _), with
    ///     spaces and line breaks, and after a data: prefix such as data:application/pdf;base64,.
    /// </summary>
    /// <exception cref="ArithmeticException">It isn't base64.</exception>
    public static byte[] FromBase64(string base64)
    {
        string text = base64.Trim();
        int comma = text.IndexOf(',');

        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && comma > 0)
        {
            text = text[(comma + 1)..];
        }

        var clean = new StringBuilder(text.Length + 3);

        foreach (char c in text)
        {
            if (!char.IsWhiteSpace(c))
            {
                clean.Append(c switch { '-' => '+', '_' => '/', _ => c });
            }
        }

        while (clean.Length % 4 != 0)
        {
            clean.Append('=');
        }

        try
        {
            return Convert.FromBase64String(clean.ToString());
        }
        catch (FormatException)
        {
            throw new ArithmeticException("That isn't base64");
        }
    }

    /// <returns>The UTF-8 text base64 stands for.</returns>
    /// <exception cref="ArithmeticException">It isn't base64, or it stands for what isn't text, as a file.</exception>
    public static string TextFromBase64(string base64)
    {
        byte[] bytes = FromBase64(base64);

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            throw new ArithmeticException("That base64 isn't text: it may be a file, such as a PDF for base64topdf()");
        }
    }

    /// <returns>A whole number in hexadecimal or binary, with its prefix: 0xFF, 0b101, -0x1A.</returns>
    /// <param name="toBase">16 or 2.</param>
    /// <exception cref="ArithmeticException">It isn't whole.</exception>
    public static string ToBase(decimal number, int toBase)
    {
        if (number != decimal.Truncate(number))
        {
            throw new ArithmeticException($"{(toBase == 16 ? "hex" : "bin")}() needs a whole number");
        }

        var whole = BigInteger.Abs(new BigInteger(number));
        string digits = toBase == 16 ? whole.ToString("X", CultureInfo.InvariantCulture).TrimStart('0') : Binary(whole);

        string sign = number < 0 ? "-" : string.Empty;
        string prefix = toBase == 16 ? "0x" : "0b";

        return $"{sign}{prefix}{(digits.Length == 0 ? "0" : digits)}";
    }

    /// <returns>The number a text writes in hexadecimal or binary, with or without its prefix: "FF", "0b101".</returns>
    /// <param name="toBase">16 or 2.</param>
    /// <exception cref="ArithmeticException">It isn't such a number, or is too large.</exception>
    public static decimal FromBase(string text, int fromBase)
    {
        string digits = text.Trim().Replace("_", string.Empty, StringComparison.Ordinal);
        bool negative = digits.StartsWith('-');
        digits = negative ? digits[1..] : digits;
        string prefix = fromBase == 16 ? "0x" : "0b";

        if (digits.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            digits = digits[2..];
        }

        string name = fromBase == 16 ? "hexadecimal" : "binary";

        if (digits.Length == 0 || !digits.All(c => fromBase == 16 ? char.IsAsciiHexDigit(c) : c is '0' or '1'))
        {
            throw new ArithmeticException($"'{text}' isn't a {name} number");
        }

        BigInteger value = fromBase == 16
            ? BigInteger.Parse("0" + digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture)
            : digits.Aggregate(BigInteger.Zero, (total, c) => (total * 2) + (c - '0'));

        if (value > _largest)
        {
            throw new ArithmeticException($"'{text}' is too large");
        }

        return negative ? -(decimal)value : (decimal)value;
    }

    private static string Binary(BigInteger value)
    {
        var digits = new StringBuilder();

        while (value > 0)
        {
            digits.Insert(0, value.IsEven ? '0' : '1');
            value >>= 1;
        }

        return digits.ToString();
    }
}
