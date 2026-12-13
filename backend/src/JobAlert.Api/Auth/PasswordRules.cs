using System.Text.RegularExpressions;

namespace JobAlert.Api.Auth;

/// <summary>What a new password and username must look like. The sign-up screen shows the same five password rules.</summary>
public static partial class PasswordRules
{
    /// <summary>Longer text only costs time to hash.</summary>
    public const int MaxLength = 128;

    /// <summary>Returns what is missing, as a message for the user, or null if the password is fine.</summary>
    public static string? Check(string password)
    {
        if (password.Length > MaxLength) return $"Use at most {MaxLength} characters for the password.";

        var missing = new List<string>();
        if (password.Length < 8) missing.Add("at least 8 characters");
        if (!password.Any(char.IsLower)) missing.Add("a lower-case letter");
        if (!password.Any(char.IsUpper)) missing.Add("an upper-case letter");
        if (!password.Any(char.IsDigit)) missing.Add("a number");
        if (password.All(char.IsLetterOrDigit)) missing.Add("a symbol");
        return missing.Count == 0 ? null : $"The password needs {string.Join(", ", missing)}.";
    }

    /// <summary>
    /// 3 to 30 lower-case letters, digits, dots and underscores, starting and ending with a letter or digit.
    /// There is no "@", so a username can never look like someone's email.
    /// </summary>
    public static bool IsUsername(string username) => UsernamePattern().IsMatch(username);

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9._]{1,28}[a-z0-9]\z")]
    private static partial Regex UsernamePattern();
}
