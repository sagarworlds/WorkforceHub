using System;
using System.Security.Cryptography;
using System.Text;
using EMS.Application.Interfaces.Services;
using Microsoft.Extensions.Configuration;

namespace EMS.Infrastructure.Security
{
    public class AesGcmSecretProtector : ISecretProtector
    {
        private const string Prefix = "ENC$AESGCM$";
        private readonly byte[] _key;

        public AesGcmSecretProtector(IConfiguration configuration)
        {
            var masterKey = configuration["Security:EncryptionKey"];
            if (string.IsNullOrWhiteSpace(masterKey))
            {
                masterKey = configuration["Jwt:Key"];
            }

            if (string.IsNullOrWhiteSpace(masterKey) || masterKey.Length < 32)
            {
                throw new InvalidOperationException("Encryption key material (Security:EncryptionKey or Jwt:Key) must be at least 32 characters.");
            }

            _key = HKDF.DeriveKey(
                HashAlgorithmName.SHA256,
                Encoding.UTF8.GetBytes(masterKey),
                32,
                info: "WorkforceHub.TotpSecretProtector.v1"u8.ToArray());
        }

        public string Protect(string plaintext)
        {
            var plainBytes = Encoding.UTF8.GetBytes(plaintext);
            var nonce = RandomNumberGenerator.GetBytes(AesGcm.NonceByteSizes.MaxSize); // 12 bytes
            var ciphertext = new byte[plainBytes.Length];
            var tag = new byte[AesGcm.TagByteSizes.MaxSize]; // 16 bytes

            using var aes = new AesGcm(_key, AesGcm.TagByteSizes.MaxSize);
            aes.Encrypt(nonce, plainBytes, ciphertext, tag);

            var combined = new byte[nonce.Length + tag.Length + ciphertext.Length];
            Buffer.BlockCopy(nonce, 0, combined, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, combined, nonce.Length, tag.Length);
            Buffer.BlockCopy(ciphertext, 0, combined, nonce.Length + tag.Length, ciphertext.Length);

            return Prefix + Convert.ToBase64String(combined);
        }

        public string Unprotect(string protectedText)
        {
            if (!protectedText.StartsWith(Prefix, StringComparison.Ordinal))
                throw new InvalidOperationException("Invalid encrypted secret format.");

            var payload = Convert.FromBase64String(protectedText[Prefix.Length..]);
            const int nonceSize = 12;
            const int tagSize = 16;
            if (payload.Length < nonceSize + tagSize)
                throw new InvalidOperationException("Encrypted secret payload is truncated.");

            var nonce = payload.AsSpan(0, nonceSize);
            var tag = payload.AsSpan(nonceSize, tagSize);
            var ciphertext = payload.AsSpan(nonceSize + tagSize);
            var plaintext = new byte[ciphertext.Length];

            using var aes = new AesGcm(_key, tagSize);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);

            return Encoding.UTF8.GetString(plaintext);
        }
    }
}
