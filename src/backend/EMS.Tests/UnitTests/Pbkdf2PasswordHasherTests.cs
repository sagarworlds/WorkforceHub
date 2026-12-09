using EMS.Infrastructure.Security;
using Xunit;

namespace EMS.Tests.UnitTests
{
    public class Pbkdf2PasswordHasherTests
    {
        private readonly Pbkdf2PasswordHasher _hasher = new();

        [Fact]
        public void HashPassword_ProducesUniqueSaltedHash_AndVerifiesSuccessfully()
        {
            var hash1 = _hasher.HashPassword("StrongPass123!");
            var hash2 = _hasher.HashPassword("StrongPass123!");

            Assert.NotEqual(hash1, hash2);
            Assert.True(_hasher.IsHashed(hash1));
            Assert.True(_hasher.VerifyPassword("StrongPass123!", hash1));
            Assert.False(_hasher.VerifyPassword("WrongPass!", hash1));
        }

        [Fact]
        public void VerifyPassword_RejectsPlaintextOrMalformedStrings()
        {
            Assert.False(_hasher.IsHashed("Admin123!"));
            Assert.False(_hasher.VerifyPassword("Admin123!", "Admin123!"));
            Assert.False(_hasher.VerifyPassword("Admin123!", "PBKDF2$SHA256$100000$invalid$invalid"));
        }

        [Theory]
        [InlineData("Admin123!", "PBKDF2$SHA256$100000$RU1TX0FkbWluX1NhbHQwMQ==$H5cJGi+HUir1BJGN7aC1bPaNXygDeLl5M1q/7dJRDMo=")]
        [InlineData("User123!", "PBKDF2$SHA256$100000$RU1TX1VzZXIxX1NhbHQwMg==$aIJVVzgZt10TwlaQgg7NgYoRUiS2e3eCKazbIkmOUoE=")]
        [InlineData("User123!", "PBKDF2$SHA256$100000$RU1TX1VzZXIyX1NhbHQwMw==$cAPp8bXgGHTE8hMqBqd9GiRqI7wYguY52kx+VvV6zWQ=")]
        public void VerifyPassword_ValidatesSeededHashes(string plainPassword, string seededHash)
        {
            Assert.True(_hasher.IsHashed(seededHash));
            Assert.True(_hasher.VerifyPassword(plainPassword, seededHash));
        }
    }
}
