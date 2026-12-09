using System;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EMS.Infrastructure.Persistence
{
    public static class DatabaseInitializer
    {
        public static async Task InitializeAsync(IServiceProvider serviceProvider)
        {
            using var scope = serviceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();

            if (context.Database.IsRelational())
            {
                await context.Database.MigrateAsync();
            }
            else
            {
                await context.Database.EnsureCreatedAsync();
            }

            var changed = false;

            // Upgrade any legacy plaintext user passwords to PBKDF2 hashes
            var users = await context.Users.ToListAsync();
            foreach (var user in users)
            {
                if (!passwordHasher.IsHashed(user.PasswordHash) && !string.IsNullOrEmpty(user.PasswordHash))
                {
                    user.PasswordHash = passwordHasher.HashPassword(user.PasswordHash);
                    changed = true;
                }
            }

            // Link any unlinked employees whose email matches an existing user account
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
                        u.Email.Equals(emp.Email, StringComparison.OrdinalIgnoreCase) &&
                        !linkedUserIds.Contains(u.Id));

                    if (matchingUser != null)
                    {
                        emp.ApplicationUserId = matchingUser.Id;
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
    }
}
