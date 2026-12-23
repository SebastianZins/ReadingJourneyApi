using System.Security.Cryptography;

namespace ReadingJourneyApi.Helpers;

public static class Secrets
{
    public static string Token()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    }

    public static string Hash(string value)
    {
        return Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(value)));
    }
}
