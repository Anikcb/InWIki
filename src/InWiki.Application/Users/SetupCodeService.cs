using System.Security.Cryptography;
using System.Text;
using InWiki.Core;
using Microsoft.Extensions.Logging;

namespace InWiki.Application.Users;

/// <summary>
/// Protects first-time setup. Until the first admin exists, anyone who can reach the server
/// could create it, so setup also needs a one-time code that only the person installing InWiki
/// can see: either InWiki:SetupCode from the configuration, or a random code printed in the
/// server log and kept in the data folder (setup-code.txt) until setup is done.
/// </summary>
public sealed class SetupCodeService(InWikiOptions options, string dataPath, ILogger<SetupCodeService> logger)
{
    // No 0/O, 1/I/L, so the code is easy to read from a log and type.
    private const string Alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";

    private readonly string filePath = Path.Combine(dataPath, "setup-code.txt");
    private string? code;

    /// <summary>Called at startup while there are no users. Logs where to find the code.</summary>
    public void Prepare()
    {
        if (!string.IsNullOrWhiteSpace(options.SetupCode))
        {
            if (Normalize(options.SetupCode).Length < 8)
                throw new InvalidOperationException("InWiki:SetupCode must be at least 8 letters or digits.");
            code = options.SetupCode.Trim();
            logger.LogWarning("InWiki is not set up yet. Open it in a browser and enter the setup code from your configuration (InWiki__SetupCode).");
            return;
        }

        if (File.Exists(filePath)) code = File.ReadAllText(filePath).Trim();
        if (string.IsNullOrEmpty(code))
        {
            code = Generate();
            File.WriteAllText(filePath, code);
        }
        logger.LogWarning("InWiki is not set up yet. Open it in a browser and enter this setup code: {SetupCode}", code);
    }

    /// <summary>Compares in constant time, ignoring letter case, spaces and dashes.</summary>
    public bool IsValid(string? candidate)
    {
        if (code is null || string.IsNullOrWhiteSpace(candidate)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(Normalize(code)), Encoding.UTF8.GetBytes(Normalize(candidate)));
    }

    /// <summary>Called once the first admin exists: the code can't be used again.</summary>
    public void Complete()
    {
        code = null;
        if (File.Exists(filePath)) File.Delete(filePath);
    }

    internal static string Generate()
    {
        var chars = new char[12];
        for (var i = 0; i < chars.Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        var text = new string(chars);
        return $"{text[..4]}-{text[4..8]}-{text[8..]}";
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
}
