using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace EMS.Application.Helpers
{
    public static class TotpHelper
    {
        private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        private const int TimeStepSeconds = 30;
        private const int Digits = 6;

        public static string GenerateSecret(int byteCount = 20)
        {
            var bytes = RandomNumberGenerator.GetBytes(byteCount);
            return Base32Encode(bytes);
        }

        public static string BuildOtpAuthUri(string issuer, string accountEmail, string base32Secret)
        {
            var escapedIssuer = Uri.EscapeDataString(issuer);
            var escapedAccount = Uri.EscapeDataString(accountEmail);
            return $"otpauth://totp/{escapedIssuer}:{escapedAccount}?secret={base32Secret}&issuer={escapedIssuer}&digits={Digits}&period={TimeStepSeconds}";
        }

        public static string ComputeCode(string base32Secret, DateTimeOffset timestamp)
        {
            var secretBytes = Base32Decode(base32Secret);
            var step = timestamp.ToUnixTimeSeconds() / TimeStepSeconds;
            return ComputeCodeForStep(secretBytes, step);
        }

        public static bool VerifyCode(string? base32Secret, string? code, DateTimeOffset? utcNow = null)
        {
            if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code))
                return false;

            var normalizedCode = code.Trim().Replace(" ", string.Empty);
            if (normalizedCode.Length != Digits || !normalizedCode.All(char.IsDigit))
                return false;

            byte[] secretBytes;
            try
            {
                secretBytes = Base32Decode(base32Secret);
            }
            catch (FormatException)
            {
                return false;
            }

            var currentStep = (utcNow ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds() / TimeStepSeconds;
            var providedBytes = Encoding.ASCII.GetBytes(normalizedCode);

            for (long offset = -1; offset <= 1; offset++)
            {
                var candidate = ComputeCodeForStep(secretBytes, currentStep + offset);
                var candidateBytes = Encoding.ASCII.GetBytes(candidate);
                if (CryptographicOperations.FixedTimeEquals(providedBytes, candidateBytes))
                    return true;
            }

            return false;
        }

        public static (List<string> PlainCodes, string HashedJson) GenerateRecoveryCodes(int count = 8)
        {
            var plainCodes = new List<string>(count);
            var hashes = new List<string>(count);

            for (var i = 0; i < count; i++)
            {
                var raw = InviteCodeHelper.GenerateCode(4); // 8 hex chars
                var formatted = $"{raw[..4]}-{raw[4..]}";
                plainCodes.Add(formatted);
                hashes.Add(InviteCodeHelper.HashCode(raw));
            }

            return (plainCodes, JsonSerializer.Serialize(hashes));
        }

        public static bool TryConsumeRecoveryCode(
            string? providedCode,
            string? storedHashesJson,
            out string updatedHashesJson)
        {
            updatedHashesJson = storedHashesJson ?? "[]";
            if (string.IsNullOrWhiteSpace(providedCode) || string.IsNullOrWhiteSpace(storedHashesJson))
                return false;

            List<string>? hashes;
            try
            {
                hashes = JsonSerializer.Deserialize<List<string>>(storedHashesJson);
            }
            catch (JsonException)
            {
                return false;
            }

            if (hashes == null || hashes.Count == 0)
                return false;

            var normalized = providedCode.Trim().Replace("-", string.Empty).Replace(" ", string.Empty);
            var candidateHashBytes = Convert.FromHexString(InviteCodeHelper.HashCode(normalized));

            var matchedIndex = -1;
            for (var i = 0; i < hashes.Count; i++)
            {
                try
                {
                    var storedBytes = Convert.FromHexString(hashes[i]);
                    if (CryptographicOperations.FixedTimeEquals(candidateHashBytes, storedBytes))
                    {
                        matchedIndex = i;
                        break;
                    }
                }
                catch (FormatException)
                {
                    // Skip malformed hash entries cleanly
                }
            }

            if (matchedIndex < 0)
                return false;

            hashes.RemoveAt(matchedIndex);
            updatedHashesJson = JsonSerializer.Serialize(hashes);
            return true;
        }

        public static int CountRemainingRecoveryCodes(string? storedHashesJson)
        {
            if (string.IsNullOrWhiteSpace(storedHashesJson))
                return 0;

            try
            {
                return JsonSerializer.Deserialize<List<string>>(storedHashesJson)?.Count ?? 0;
            }
            catch (JsonException)
            {
                return 0;
            }
        }

        private static string ComputeCodeForStep(byte[] secretBytes, long step)
        {
            Span<byte> counterBytes = stackalloc byte[8];
            BinaryPrimitives.WriteInt64BigEndian(counterBytes, step);

            Span<byte> hash = stackalloc byte[20];
            HMACSHA1.HashData(secretBytes, counterBytes, hash);

            var offset = hash[19] & 0x0f;
            var binaryCode =
                ((hash[offset] & 0x7f) << 24) |
                (hash[offset + 1] << 16) |
                (hash[offset + 2] << 8) |
                hash[offset + 3];

            var otp = binaryCode % 1_000_000;
            return otp.ToString("D6");
        }

        public static string Base32Encode(byte[] data)
        {
            if (data.Length == 0) return string.Empty;

            var outputLength = (data.Length * 8 + 4) / 5;
            var sb = new StringBuilder(outputLength);
            var buffer = 0;
            var bitsLeft = 0;

            foreach (var b in data)
            {
                buffer = (buffer << 8) | b;
                bitsLeft += 8;
                while (bitsLeft >= 5)
                {
                    bitsLeft -= 5;
                    sb.Append(Base32Alphabet[(buffer >> bitsLeft) & 0x1f]);
                }
            }

            if (bitsLeft > 0)
            {
                sb.Append(Base32Alphabet[(buffer << (5 - bitsLeft)) & 0x1f]);
            }

            return sb.ToString();
        }

        public static byte[] Base32Decode(string base32)
        {
            var cleaned = base32.Trim().TrimEnd('=').Replace(" ", string.Empty).Replace("-", string.Empty).ToUpperInvariant();
            if (cleaned.Length == 0) return Array.Empty<byte>();

            var result = new List<byte>(cleaned.Length * 5 / 8);
            var buffer = 0;
            var bitsLeft = 0;

            foreach (var c in cleaned)
            {
                var value = Base32Alphabet.IndexOf(c);
                if (value < 0)
                    throw new FormatException($"Invalid Base32 character '{c}'.");

                buffer = (buffer << 5) | value;
                bitsLeft += 5;

                if (bitsLeft >= 8)
                {
                    bitsLeft -= 8;
                    result.Add((byte)((buffer >> bitsLeft) & 0xff));
                }
            }

            return result.ToArray();
        }
    }
}
