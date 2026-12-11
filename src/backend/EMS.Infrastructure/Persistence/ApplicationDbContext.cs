using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EMS.Application.Interfaces;
using EMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace EMS.Infrastructure.Persistence
{
    public class ApplicationDbContext : DbContext
    {
        private readonly ICurrentUserService? _currentUserService;
        private Guid? CurrentOrganizationId => _currentUserService?.OrganizationId;

        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            ICurrentUserService? currentUserService = null) : base(options)
        {
            _currentUserService = currentUserService;
        }

        public DbSet<Organization> Organizations { get; set; } = null!;
        public DbSet<CompanyHoliday> CompanyHolidays { get; set; } = null!;
        public DbSet<Employee> Employees { get; set; } = null!;
        public DbSet<Department> Departments { get; set; } = null!;
        public DbSet<Designation> Designations { get; set; } = null!;
        public DbSet<Attendance> Attendances { get; set; } = null!;
        public DbSet<LeaveRequest> LeaveRequests { get; set; } = null!;
        public DbSet<ApplicationUser> Users { get; set; } = null!;
        public DbSet<ApplicationRole> Roles { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;
        public DbSet<RefreshToken> RefreshTokens { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Department
            modelBuilder.Entity<Department>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            });

            // Designation
            modelBuilder.Entity<Designation>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            });

            // Employee
            modelBuilder.Entity<Employee>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.FirstName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.LastName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(255);
                entity.Property(e => e.Phone).HasMaxLength(20);
                entity.Property(e => e.Status).HasMaxLength(50);
                entity.Property(e => e.InviteTokenHash).HasMaxLength(128);

                entity.HasOne(e => e.Department)
                      .WithMany(d => d.Employees)
                      .HasForeignKey(e => e.DepartmentId);

                entity.HasOne(e => e.Designation)
                      .WithMany(d => d.Employees)
                      .HasForeignKey(e => e.DesignationId);
            });

            // Attendance
            modelBuilder.Entity<Attendance>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Status).HasMaxLength(50);
            });

            // LeaveRequest
            modelBuilder.Entity<LeaveRequest>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Status).HasMaxLength(50);
                entity.Property(e => e.LeaveType).HasMaxLength(100);
            });

            // ApplicationRole
            modelBuilder.Entity<ApplicationRole>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(100);
            });

            modelBuilder.Entity<ApplicationRole>().HasData(
                new ApplicationRole { Id = Guid.Parse("00000000-0000-0000-0000-000000000001"), Name = "Admin" },
                new ApplicationRole { Id = Guid.Parse("00000000-0000-0000-0000-000000000002"), Name = "Employee" },
                new ApplicationRole { Id = Guid.Parse("00000000-0000-0000-0000-000000000003"), Name = "Manager" }
            );

            // ApplicationUser
            modelBuilder.Entity<ApplicationUser>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(255);
                entity.Property(e => e.PasswordResetTokenHash).HasMaxLength(128);
                entity.Property(e => e.TotpSecret).HasMaxLength(512);
                entity.Property(e => e.PendingTotpSecret).HasMaxLength(512);
                entity.Property(e => e.MfaChallengeTokenHash).HasMaxLength(128);

                entity.HasOne(u => u.Role)
                      .WithMany(r => r.Users)
                      .HasForeignKey(u => u.RoleId);
            });

            // RefreshToken
            modelBuilder.Entity<RefreshToken>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.TokenHash).IsRequired().HasMaxLength(128);
                entity.Property(e => e.ReplacedByTokenHash).HasMaxLength(128);
                entity.Property(e => e.CreatedByIp).HasMaxLength(64);
                entity.HasIndex(e => e.TokenHash).IsUnique();

                entity.HasOne(r => r.User)
                      .WithMany(u => u.RefreshTokens)
                      .HasForeignKey(r => r.UserId)
                      .OnDelete(DeleteBehavior.Cascade);
            });

            // AuditLog
            modelBuilder.Entity<AuditLog>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Action).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TableName).IsRequired().HasMaxLength(100);
            });

            // Organization
            modelBuilder.Entity<Organization>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Slug).IsRequired().HasMaxLength(100);
                entity.HasIndex(e => e.Slug).IsUnique();
            });

            modelBuilder.Entity<Organization>().HasData(
                new Organization
                {
                    Id = SystemOrganizationIds.DefaultOrganizationId,
                    Name = SystemOrganizationIds.DefaultOrganizationName,
                    Slug = SystemOrganizationIds.DefaultOrganizationSlug,
                    IsActive = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                });

            // CompanyHoliday
            modelBuilder.Entity<CompanyHoliday>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Name).IsRequired().HasMaxLength(150);
                entity.Property(e => e.Description).HasMaxLength(500);
            });

            // Enforce multi-tenant OrganizationId defaults, indexing, and EF Core global query filters
            ConfigureTenantEntity<Department>(modelBuilder);
            ConfigureTenantEntity<Designation>(modelBuilder);
            ConfigureTenantEntity<Employee>(modelBuilder);
            ConfigureTenantEntity<Attendance>(modelBuilder);
            ConfigureTenantEntity<LeaveRequest>(modelBuilder);
            ConfigureTenantEntity<ApplicationUser>(modelBuilder);
            ConfigureTenantEntity<RefreshToken>(modelBuilder);
            ConfigureTenantEntity<AuditLog>(modelBuilder);
            ConfigureTenantEntity<CompanyHoliday>(modelBuilder);
        }

        private void ConfigureTenantEntity<T>(ModelBuilder modelBuilder) where T : class, ITenantScoped
        {
            modelBuilder.Entity<T>(entity =>
            {
                entity.Property(e => e.OrganizationId)
                    .HasDefaultValue(SystemOrganizationIds.DefaultOrganizationId);
                entity.HasIndex(e => e.OrganizationId);
                entity.HasQueryFilter(e => CurrentOrganizationId == null || e.OrganizationId == CurrentOrganizationId);
            });
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var fallbackOrgId = _currentUserService?.OrganizationId ?? SystemOrganizationIds.DefaultOrganizationId;
            foreach (var tenantEntry in ChangeTracker.Entries<ITenantScoped>()
                .Where(e => e.State == EntityState.Added && e.Entity.OrganizationId == Guid.Empty))
            {
                tenantEntry.Entity.OrganizationId = fallbackOrgId;
            }

            var entries = ChangeTracker.Entries()
                .Where(e => e.Entity is not AuditLog && e.Entity is not RefreshToken && e.Entity is not Organization &&
                    (e.State == EntityState.Added || e.State == EntityState.Modified || e.State == EntityState.Deleted))
                .ToList();

            var auditLogs = new List<AuditLog>(entries.Count);
            foreach (var entry in entries)
            {
                auditLogs.Add(BuildAuditLog(entry));
            }

            if (auditLogs.Count > 0)
            {
                await AuditLogs.AddRangeAsync(auditLogs, cancellationToken);
            }

            return await base.SaveChangesAsync(cancellationToken);
        }

        private AuditLog BuildAuditLog(EntityEntry entry)
        {
            var keyProp = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
            var recordId = keyProp?.CurrentValue?.ToString();

            Dictionary<string, object?>? oldValues = null;
            Dictionary<string, object?>? newValues = null;

            if (entry.State == EntityState.Added)
            {
                newValues = SerializeProperties(entry, useOriginal: false);
            }
            else if (entry.State == EntityState.Deleted)
            {
                oldValues = SerializeProperties(entry, useOriginal: true);
            }
            else if (entry.State == EntityState.Modified)
            {
                oldValues = SerializeProperties(entry, useOriginal: true, modifiedOnly: true);
                newValues = SerializeProperties(entry, useOriginal: false, modifiedOnly: true);
            }

            return new AuditLog
            {
                Id = Guid.NewGuid(),
                OrganizationId = (entry.Entity as ITenantScoped)?.OrganizationId
                    ?? _currentUserService?.OrganizationId
                    ?? SystemOrganizationIds.DefaultOrganizationId,
                UserId = _currentUserService?.UserId,
                IpAddress = _currentUserService?.IpAddress,
                TableName = entry.Entity.GetType().Name,
                Action = entry.State.ToString(),
                RecordId = recordId,
                OldValue = oldValues is { Count: > 0 } ? JsonSerializer.Serialize(oldValues) : null,
                NewValue = newValues is { Count: > 0 } ? JsonSerializer.Serialize(newValues) : null,
                Timestamp = DateTime.UtcNow
            };
        }

        private static Dictionary<string, object?> SerializeProperties(
            EntityEntry entry,
            bool useOriginal,
            bool modifiedOnly = false)
        {
            var dict = new Dictionary<string, object?>();
            foreach (var prop in entry.Properties)
            {
                if (modifiedOnly && !prop.IsModified) continue;

                var name = prop.Metadata.Name;
                if (string.Equals(name, "PasswordHash", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "InviteTokenHash", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "PasswordResetTokenHash", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "TotpSecret", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "PendingTotpSecret", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "RecoveryCodesHashesJson", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "MfaChallengeTokenHash", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(name, "Salary", StringComparison.OrdinalIgnoreCase))
                {
                    dict[name] = "[REDACTED]";
                    continue;
                }

                dict[name] = useOriginal ? prop.OriginalValue : prop.CurrentValue;
            }
            return dict;
        }
    }
}
