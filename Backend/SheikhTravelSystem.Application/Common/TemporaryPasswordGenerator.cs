using System.Security.Cryptography;

namespace SheikhTravelSystem.Application.Common;

/// <summary>
/// A temporary password that staff hand to a user once: 12 characters with an upper-case letter,
/// a lower-case letter, a digit and a symbol, from a cryptographic random source. Letters that
/// are easy to misread (I, l, O, 0, 1) are left out.
/// </summary>
public static class TemporaryPasswordGenerator
{
    public const int Length = 12;

    public static string Generate()
    {
        const string uppercase = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lowercase = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "!@#$%";
        const string all = uppercase + lowercase + digits + symbols;

        var chars = new char[Length];
        chars[0] = uppercase[RandomNumberGenerator.GetInt32(uppercase.Length)];
        chars[1] = lowercase[RandomNumberGenerator.GetInt32(lowercase.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = symbols[RandomNumberGenerator.GetInt32(symbols.Length)];

        for (var i = 4; i < Length; i++)
            chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];

        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }
}
