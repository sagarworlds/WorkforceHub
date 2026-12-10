using System;
using System.Security.Cryptography;
using System.Text;

namespace EMS.Application.Helpers
{
    public static class InviteCodeHelper
    {
        public static string GenerateCode(int byteCount = 16)
        {
            return Convert.ToHexString(RandomNumberGenerator.GetBytes(byteCount));
        }

        public static string HashCode(string code)
        {
            var normalized = code.Trim().ToUpperInvariant();
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return Convert.ToHexString(hash);
        }

        public static bool VerifyCode(string? providedCode, string? storedHash, DateTime? expiresAt)
        {
            if (string.IsNullOrWhiteSpace(providedCode) || string.IsNullOrWhiteSpace(storedHash))
                return false;

            if (!expiresAt.HasValue || expiresAt.Value <= DateTime.UtcNow)
                return false;

            try
            {
                var providedHashBytes = SHA256.HashData(
                    Encoding.UTF8.GetBytes(providedCode.Trim().ToUpperInvariant()));
                var storedHashBytes = Convert.FromHexString(storedHash);
                return CryptographicOperations.FixedTimeEquals(providedHashBytes, storedHashBytes);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
