using System;
using System.Collections.Generic;

namespace EMS.Domain.Entities
{
    public class ApplicationUser
    {
        public Guid Id { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public Guid? RoleId { get; set; }
        public bool IsActive { get; set; } = true;
        public bool IsEmailVerified { get; set; }
        public int TokenVersion { get; set; }
        public int FailedLoginCount { get; set; }
        public DateTime? LockoutEndUtc { get; set; }
        public bool MustChangePassword { get; set; }
        public string? PasswordResetTokenHash { get; set; }
        public DateTime? PasswordResetExpiresAt { get; set; }
        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        public virtual ApplicationRole? Role { get; set; }
        public virtual ICollection<RefreshToken> RefreshTokens { get; set; } = new List<RefreshToken>();
    }
}
