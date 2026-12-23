using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;

namespace Shared.Application.Extensions;

public static class AuthExtension
{
    public static string GenerateRandomPassword(PasswordOptions? options = null)
    {
        options ??= new PasswordOptions
        {
            RequiredLength = 6,
            RequiredUniqueChars = 0,
            RequireUppercase = false,
            RequireLowercase = false,
            RequireDigit = false,
            RequireNonAlphanumeric = false
        };

        string[] groups = ["ABCDEFGHJKLMNOPQRSTUVWXYZ", "abcdefghijkmnopqrstuvwxyz", "0123456789", "!@$?_-"];
        string alphabet = string.Concat(groups);
        if (options.RequiredUniqueChars > alphabet.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "The required unique character count exceeds the password alphabet.");
        }

        bool[] required = [options.RequireUppercase, options.RequireLowercase, options.RequireDigit, options.RequireNonAlphanumeric];
        List<char> password = [];
        for (int i = 0; i < groups.Length; i++)
        {
            if (required[i])
            {
                password.Add(groups[i][RandomNumberGenerator.GetInt32(groups[i].Length)]);
            }
        }

        while (password.Distinct().Count() < options.RequiredUniqueChars)
        {
            char[] unused = alphabet.Except(password).ToArray();
            password.Add(unused[RandomNumberGenerator.GetInt32(unused.Length)]);
        }

        while (password.Count < options.RequiredLength)
        {
            password.Add(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
        }

        char[] result = password.ToArray();
        RandomNumberGenerator.Shuffle(result.AsSpan());
        return new string(result);
    }
}