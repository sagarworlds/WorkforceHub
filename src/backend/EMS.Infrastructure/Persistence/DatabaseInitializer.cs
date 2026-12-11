using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using EMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EMS.Infrastructure.Persistence
{
    public static class DatabaseInitializer
    {
        private static readonly Guid AdminRoleId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        private static readonly Guid EmployeeRoleId = Guid.Parse("00000000-0000-0000-0000-000000000002");
        private static readonly Guid ManagerRoleId = Guid.Parse("00000000-0000-0000-0000-000000000003");

        private static readonly HashSet<string> BannedDefaultPasswords = new(StringComparer.OrdinalIgnoreCase)
        {
            "Admin123!",
            "User123!",
            "Password123!",
            "admin",
            "password"
        };

        public static async Task InitializeAsync(
            IServiceProvider serviceProvider,
            bool isDevelopment = true,
            IConfiguration? configuration = null)
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            configuration ??= scope.ServiceProvider.GetService<IConfiguration>();
            var logger = scope.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger("DatabaseInitializer");

            var isSqlite = string.Equals(
                context.Database.ProviderName,
                "Microsoft.EntityFrameworkCore.Sqlite",
                StringComparison.OrdinalIgnoreCase);

            if (isSqlite)
            {
                await context.Database.MigrateAsync();
            }
            else
            {
                await context.Database.EnsureCreatedAsync();
            }

            var changed = false;

            if (!await context.Organizations.AnyAsync(o => o.Id == SystemOrganizationIds.DefaultOrganizationId))
            {
                context.Organizations.Add(new Organization
                {
                    Id = SystemOrganizationIds.DefaultOrganizationId,
                    Name = SystemOrganizationIds.DefaultOrganizationName,
                    Slug = SystemOrganizationIds.DefaultOrganizationSlug,
                    IsActive = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                });
                await context.SaveChangesAsync();
            }

            var systemRoles = new (Guid Id, string Name)[]
            {
                (AdminRoleId, "Admin"),
                (EmployeeRoleId, "Employee"),
                (ManagerRoleId, "Manager")
            };

            var existingRoleNames = (await context.Roles.Select(r => r.Name).ToListAsync())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missingRoles = systemRoles
                .Where(r => !existingRoleNames.Contains(r.Name))
                .Select(r => new ApplicationRole { Id = r.Id, Name = r.Name })
                .ToList();

            if (missingRoles.Count > 0)
            {
                context.Roles.AddRange(missingRoles);
                await context.SaveChangesAsync();
            }

            var users = await context.Users.ToListAsync();
            foreach (var user in users)
            {
                if (!passwordHasher.IsHashed(user.PasswordHash) && !string.IsNullOrEmpty(user.PasswordHash))
                {
                    user.PasswordHash = passwordHasher.HashPassword(user.PasswordHash);
                    changed = true;
                }
            }

            if (isDevelopment)
            {
                changed |= SeedDevelopmentUsers(context, passwordHasher, users);
            }
            else if (configuration != null)
            {
                changed |= BootstrapProductionAdmin(context, passwordHasher, configuration, users, logger);
            }

            // Link only verified user accounts to unlinked employees with matching emails
            var unlinkedEmployees = await context.Employees
                .Where(e => e.ApplicationUserId == null)
                .ToListAsync();

            if (unlinkedEmployees.Count > 0)
            {
                var linkedUserIds = await context.Employees
                    .Where(e => e.ApplicationUserId != null)
                    .Select(e => e.ApplicationUserId!.Value)
                    .ToHashSetAsync();

                foreach (var emp in unlinkedEmployees)
                {
                    var matchingUser = users.FirstOrDefault(u =>
                        u.IsEmailVerified &&
                        u.OrganizationId == emp.OrganizationId &&
                        u.Email.Equals(emp.Email, StringComparison.OrdinalIgnoreCase) &&
                        !linkedUserIds.Contains(u.Id));

                    if (matchingUser != null)
                    {
                        emp.ApplicationUserId = matchingUser.Id;
                        emp.InviteTokenHash = null;
                        emp.InviteTokenExpiresAt = null;
                        linkedUserIds.Add(matchingUser.Id);
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                await context.SaveChangesAsync();
            }
        }

        private static bool SeedDevelopmentUsers(
            ApplicationDbContext context,
            IPasswordHasher passwordHasher,
            List<ApplicationUser> users)
        {
            var addedAny = false;
            var devUsers = new[]
            {
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000003"),
                    UserName = "admin",
                    Email = "admin@ems.com",
                    PasswordHash = passwordHasher.HashPassword("Admin123!"),
                    FullName = "System Administrator",
                    RoleId = AdminRoleId,
                    IsActive = true,
                    IsEmailVerified = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000004"),
                    UserName = "user1",
                    Email = "user1@ems.com",
                    PasswordHash = passwordHasher.HashPassword("User123!"),
                    FullName = "John Doe",
                    RoleId = EmployeeRoleId,
                    IsActive = true,
                    IsEmailVerified = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000005"),
                    UserName = "user2",
                    Email = "user2@ems.com",
                    PasswordHash = passwordHasher.HashPassword("User123!"),
                    FullName = "Jane Smith",
                    RoleId = EmployeeRoleId,
                    IsActive = true,
                    IsEmailVerified = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            };

            foreach (var candidate in devUsers)
            {
                var exists = users.Any(u =>
                    u.Id == candidate.Id ||
                    u.UserName.Equals(candidate.UserName, StringComparison.OrdinalIgnoreCase) ||
                    u.Email.Equals(candidate.Email, StringComparison.OrdinalIgnoreCase));
                if (!exists)
                {
                    context.Users.Add(candidate);
                    users.Add(candidate);
                    addedAny = true;
                }
            }

            return addedAny;
        }

        private static bool BootstrapProductionAdmin(
            ApplicationDbContext context,
            IPasswordHasher passwordHasher,
            IConfiguration configuration,
            List<ApplicationUser> users,
            ILogger? logger)
        {
            if (users.Any(u => u.RoleId == AdminRoleId && u.IsActive))
                return false;

            var username = configuration["BootstrapAdmin:Username"];
            var email = configuration["BootstrapAdmin:Email"];
            var password = configuration["BootstrapAdmin:Password"];

            if (string.IsNullOrWhiteSpace(username) ||
                string.IsNullOrWhiteSpace(email) ||
                string.IsNullOrWhiteSpace(password))
            {
                logger?.LogWarning(
                    "No active Admin user found in non-Development environment. Configure BootstrapAdmin:Username, BootstrapAdmin:Email, and BootstrapAdmin:Password to bootstrap an administrator.");
                return false;
            }

            if (password.Length < 12 || BannedDefaultPasswords.Contains(password))
            {
                throw new InvalidOperationException(
                    "BootstrapAdmin:Password must be at least 12 characters long and must not be a default demo password.");
            }

            var adminUser = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = username.Trim(),
                Email = email.Trim(),
                PasswordHash = passwordHasher.HashPassword(password),
                FullName = "System Administrator",
                RoleId = AdminRoleId,
                IsActive = true,
                IsEmailVerified = true,
                MustChangePassword = true,
                CreatedDate = DateTime.UtcNow
            };

            context.Users.Add(adminUser);
            users.Add(adminUser);
            return true;
        }
    }
}
