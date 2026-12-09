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

        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options,
            ICurrentUserService? currentUserService = null) : base(options)
        {
            _currentUserService = currentUserService;
        }

        public DbSet<Employee> Employees { get; set; } = null!;
        public DbSet<Department> Departments { get; set; } = null!;
        public DbSet<Designation> Designations { get; set; } = null!;
        public DbSet<Attendance> Attendances { get; set; } = null!;
        public DbSet<LeaveRequest> LeaveRequests { get; set; } = null!;
        public DbSet<ApplicationUser> Users { get; set; } = null!;
        public DbSet<ApplicationRole> Roles { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs { get; set; } = null!;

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
                new ApplicationRole { Id = Guid.Parse("00000000-0000-0000-0000-000000000002"), Name = "Employee" }
            );

            // ApplicationUser
            modelBuilder.Entity<ApplicationUser>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.UserName).IsRequired().HasMaxLength(100);
                entity.Property(e => e.Email).IsRequired().HasMaxLength(255);

                entity.HasOne(u => u.Role)
                      .WithMany(r => r.Users)
                      .HasForeignKey(u => u.RoleId);
            });

            modelBuilder.Entity<ApplicationUser>().HasData(
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000003"),
                    UserName = "admin",
                    Email = "admin@ems.com",
                    PasswordHash = "PBKDF2$SHA256$100000$RU1TX0FkbWluX1NhbHQwMQ==$H5cJGi+HUir1BJGN7aC1bPaNXygDeLl5M1q/7dJRDMo=",
                    FullName = "System Administrator",
                    RoleId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                    IsActive = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000004"),
                    UserName = "user1",
                    Email = "user1@ems.com",
                    PasswordHash = "PBKDF2$SHA256$100000$RU1TX1VzZXIxX1NhbHQwMg==$aIJVVzgZt10TwlaQgg7NgYoRUiS2e3eCKazbIkmOUoE=",
                    FullName = "John Doe",
                    RoleId = Guid.Parse("00000000-0000-0000-0000-000000000002"),
                    IsActive = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000005"),
                    UserName = "user2",
                    Email = "user2@ems.com",
                    PasswordHash = "PBKDF2$SHA256$100000$RU1TX1VzZXIyX1NhbHQwMw==$cAPp8bXgGHTE8hMqBqd9GiRqI7wYguY52kx+VvV6zWQ=",
                    FullName = "Jane Smith",
                    RoleId = Guid.Parse("00000000-0000-0000-0000-000000000002"),
                    IsActive = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                }
            );

            // AuditLog
            modelBuilder.Entity<AuditLog>(entity =>
            {
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Action).IsRequired().HasMaxLength(100);
                entity.Property(e => e.TableName).IsRequired().HasMaxLength(100);
            });
        }

        public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            var entries = ChangeTracker.Entries()
                .Where(e => e.Entity is not AuditLog &&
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
                if (string.Equals(name, "PasswordHash", StringComparison.OrdinalIgnoreCase))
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
