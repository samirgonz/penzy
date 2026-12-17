using System.Security.Cryptography;

namespace Penzy.Api.Domain;

public static class InviteCodes
{
    public const int Length = 10;
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(7);

    // No 0/O or 1/I, so a code read aloud or retyped is hard to get wrong.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    public static string New() => RandomNumberGenerator.GetString(Alphabet, Length);

    public static string Normalize(string code) => code.Trim().ToUpperInvariant();
}
