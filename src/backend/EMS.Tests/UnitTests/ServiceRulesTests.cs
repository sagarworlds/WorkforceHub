using System;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Helpers;
using EMS.Application.Services;
using EMS.Domain.Entities;
using EMS.Infrastructure.Persistence;
using EMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace EMS.Tests.UnitTests
{
    public class ServiceRulesTests : IDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ApplicationDbContext _context;

        public ServiceRulesTests()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseSqlite(_connection)
                .Options;

            _context = new ApplicationDbContext(options);
            _context.Database.EnsureCreated();

            // Seed test users explicitly since demo users are no longer hardcoded in HasData
            _context.Users.AddRange(
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000003"),
                    UserName = "admin",
                    Email = "admin@ems.com",
                    PasswordHash = "hash",
                    FullName = "System Administrator",
                    RoleId = Guid.Parse("00000000-0000-0000-0000-000000000001"),
                    IsActive = true,
                    IsEmailVerified = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                },
                new ApplicationUser
                {
                    Id = Guid.Parse("00000000-0000-0000-0000-000000000004"),
                    UserName = "user1",
                    Email = "user1@ems.com",
                    PasswordHash = "hash",
                    FullName = "John Doe",
                    RoleId = Guid.Parse("00000000-0000-0000-0000-000000000002"),
                    IsActive = true,
                    IsEmailVerified = true,
                    CreatedDate = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)
                });
            _context.SaveChanges();
        }

        [Fact]
        public async Task EmployeeService_AutoLinksByEmail_AndRejectsDuplicateEmail()
        {
            var dept = new Department { Id = Guid.NewGuid(), Name = "Engineering", IsActive = true };
            var desig = new Designation { Id = Guid.NewGuid(), Name = "Developer", IsActive = true };
            _context.Departments.Add(dept);
            _context.Designations.Add(desig);
            await _context.SaveChangesAsync();

            var service = new EmployeeService(
                new GenericRepository<Employee>(_context),
                new GenericRepository<Department>(_context),
                new GenericRepository<Designation>(_context),
                new GenericRepository<ApplicationUser>(_context));

            var created = await service.CreateAsync(new CreateEmployeeDto
            {
                FirstName = "John",
                LastName = "Doe",
                Email = "USER1@EMS.COM",
                Phone = "555-0100",
                DateOfBirth = new DateTime(1995, 5, 1),
                Gender = "Male",
                DateOfJoining = new DateTime(2025, 1, 10),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 5000
            });

            Assert.Equal("Engineering", created.DepartmentName);
            Assert.Equal("Developer", created.DesignationName);

            var linked = await service.GetByUserIdAsync(Guid.Parse("00000000-0000-0000-0000-000000000004"));
            Assert.NotNull(linked);
            Assert.Equal(created.Id, linked!.Id);

            await Assert.ThrowsAsync<ConflictException>(() => service.CreateAsync(new CreateEmployeeDto
            {
                FirstName = "Duplicate",
                LastName = "User",
                Email = "user1@ems.com",
                Phone = "555-0101",
                DateOfBirth = new DateTime(1994, 1, 1),
                Gender = "Male",
                DateOfJoining = DateTime.UtcNow,
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 4000
            }));
        }

        [Fact]
        public async Task DepartmentService_PreventsDeletingDepartmentWithEmployees()
        {
            var dept = new Department { Id = Guid.NewGuid(), Name = "Finance", IsActive = true };
            var desig = new Designation { Id = Guid.NewGuid(), Name = "Analyst", IsActive = true };
            _context.Departments.Add(dept);
            _context.Designations.Add(desig);
            _context.Employees.Add(new Employee
            {
                Id = Guid.NewGuid(),
                FirstName = "Alice",
                LastName = "Ng",
                Email = "alice@ems.com",
                Phone = "123",
                DateOfBirth = new DateTime(1990, 1, 1),
                Gender = "Female",
                DateOfJoining = DateTime.UtcNow,
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 4500
            });
            await _context.SaveChangesAsync();

            var deptService = new DepartmentService(
                new GenericRepository<Department>(_context),
                new GenericRepository<Employee>(_context));

            await Assert.ThrowsAsync<ConflictException>(() => deptService.DeleteAsync(dept.Id));
        }

        [Fact]
        public async Task LeaveService_CalculatesDays_DetectsOverlap_AndGuardsTransitions()
        {
            var (emp, _) = await SeedEmployeeAsync("leave.user@ems.com");
            var leaveService = new LeaveService(
                new GenericRepository<LeaveRequest>(_context),
                new GenericRepository<Employee>(_context));

            // Client tries to spoof TotalDays = 0; server calculates 3 days
            var created = await leaveService.ApplyLeaveAsync(new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2026, 8, 10),
                EndDate = new DateTime(2026, 8, 12),
                TotalDays = 0,
                Reason = "Family trip"
            });

            Assert.Equal(3m, created.TotalDays);
            Assert.Equal("Pending", created.Status);

            // Overlapping dates rejected
            await Assert.ThrowsAsync<ConflictException>(() => leaveService.ApplyLeaveAsync(new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Sick",
                StartDate = new DateTime(2026, 8, 12),
                EndDate = new DateTime(2026, 8, 13),
                TotalDays = 2,
                Reason = "Overlap"
            }));

            var adminId = Guid.Parse("00000000-0000-0000-0000-000000000003");
            Assert.True(await leaveService.UpdateLeaveStatusAsync(created.Id, "Approved", adminId));

            // Re-approving/rejecting already processed leave throws Conflict
            await Assert.ThrowsAsync<ConflictException>(() =>
                leaveService.UpdateLeaveStatusAsync(created.Id, "Rejected", adminId));

            // Non-admin cannot cancel approved leave
            await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
                leaveService.DeleteLeaveRequestAsync(created.Id, isAdmin: false));
        }

        [Fact]
        public async Task AttendanceService_BlocksDuplicateDailyCheckIn_AndInvalidCheckOut()
        {
            var (emp, _) = await SeedEmployeeAsync("att.user@ems.com");
            var attService = new AttendanceService(
                new GenericRepository<Attendance>(_context),
                new GenericRepository<Employee>(_context));

            var checkIn = await attService.RecordAttendanceAsync(new CreateAttendanceDto
            {
                EmployeeId = emp.Id,
                Remarks = "Morning check-in"
            });

            Assert.Contains(checkIn.Status, new[] { "Present", "Late" });

            // Second clock-in same day fails
            await Assert.ThrowsAsync<ConflictException>(() => attService.RecordAttendanceAsync(new CreateAttendanceDto
            {
                EmployeeId = emp.Id
            }));

            // Admin attempting checkout before check-in fails
            await Assert.ThrowsAsync<BusinessRuleException>(() => attService.UpdateAttendanceAsync(
                checkIn.Id,
                new UpdateAttendanceDto
                {
                    CheckOutTime = checkIn.CheckInTime.AddHours(-2),
                    Status = "Present"
                },
                isAdmin: true));

            // Employee checks out cleanly
            Assert.True(await attService.UpdateAttendanceAsync(
                checkIn.Id,
                new UpdateAttendanceDto { Remarks = "Finished tasks" },
                isAdmin: false));

            // Second non-admin check-out fails
            await Assert.ThrowsAsync<ConflictException>(() => attService.UpdateAttendanceAsync(
                checkIn.Id,
                new UpdateAttendanceDto { Remarks = "Retry" },
                isAdmin: false));
        }

        [Fact]
        public async Task LeaveService_EnforcesAnnualAllowance_AndComputesBalances()
        {
            var (emp, _) = await SeedEmployeeAsync("quota.user@ems.com");
            var leaveService = new LeaveService(
                new GenericRepository<LeaveRequest>(_context),
                new GenericRepository<Employee>(_context));

            var targetYear = 2027;
            // Exceeding 12 Casual days in a single request fails
            await Assert.ThrowsAsync<BusinessRuleException>(() => leaveService.ApplyLeaveAsync(new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(targetYear, 1, 1),
                EndDate = new DateTime(targetYear, 1, 22),
                TotalDays = 22,
                Reason = "Too long"
            }));

            // Apply 5 Casual days (Pending) + approve
            var req1 = await leaveService.ApplyLeaveAsync(new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(targetYear, 2, 1),
                EndDate = new DateTime(targetYear, 2, 5),
                TotalDays = 5,
                Reason = "Break"
            });

            var balancesWhilePending = (await leaveService.GetBalancesAsync(emp.Id, targetYear)).ToList();
            var casualPending = balancesWhilePending.First(b => b.LeaveType == "Casual");
            Assert.Equal(12m, casualPending.AnnualAllowance);
            Assert.Equal(0m, casualPending.UsedDays);
            Assert.Equal(5m, casualPending.PendingDays);
            Assert.Equal(7m, casualPending.RemainingDays);

            await leaveService.UpdateLeaveStatusAsync(req1.Id, "Approved", Guid.Parse("00000000-0000-0000-0000-000000000003"));

            var balancesAfterApprove = (await leaveService.GetBalancesAsync(emp.Id, targetYear)).ToList();
            var casualApproved = balancesAfterApprove.First(b => b.LeaveType == "Casual");
            Assert.Equal(5m, casualApproved.UsedDays);
            Assert.Equal(0m, casualApproved.PendingDays);
            Assert.Equal(7m, casualApproved.RemainingDays);

            // Unpaid stays uncapped
            var unpaid = balancesAfterApprove.First(b => b.LeaveType == "Unpaid");
            Assert.Null(unpaid.AnnualAllowance);
            Assert.Null(unpaid.RemainingDays);
        }

        [Fact]
        public async Task AuditLogService_And_CsvExporter_WorkCorrectly()
        {
            await SeedEmployeeAsync("audit.user@ems.com");
            var auditService = new AuditLogService(
                new GenericRepository<AuditLog>(_context),
                new GenericRepository<ApplicationUser>(_context));

            var empLogs = (await auditService.GetLogsAsync(tableName: nameof(Employee), action: "Added")).ToList();
            Assert.NotEmpty(empLogs);
            Assert.All(empLogs, l => Assert.Equal("Employee", l.TableName));

            // CSV formula injection defense (including leading whitespace) & RFC 4180 quoting
            Assert.Equal("'=cmd()", CsvExporter.EscapeCell("=cmd()"));
            Assert.Equal("\"' =HYPERLINK(\"\"http://example.com\"\")\"", CsvExporter.EscapeCell(" =HYPERLINK(\"http://example.com\")"));
            Assert.Equal("' =1+1", CsvExporter.EscapeCell(" =1+1"));
            Assert.Equal("'\t+cmd()", CsvExporter.EscapeCell("\t+cmd()"));
            Assert.Equal("\"hello, \"\"world\"\"\"", CsvExporter.EscapeCell("hello, \"world\""));
        }

        [Fact]
        public async Task DatabaseInitializer_DoesNotSeedDemoPasswordsInProduction()
        {
            await using var conn = new SqliteConnection("DataSource=:memory:");
            await conn.OpenAsync();
            var opts = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(conn).Options;
            await using var ctx = new ApplicationDbContext(opts);

            var services = new ServiceCollection();
            services.AddSingleton(ctx);
            services.AddSingleton<EMS.Application.Interfaces.IPasswordHasher, EMS.Infrastructure.Security.Pbkdf2PasswordHasher>();
            var sp = services.BuildServiceProvider();

            var emptyConfig = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
            await DatabaseInitializer.InitializeAsync(sp, isDevelopment: false, configuration: emptyConfig);
            Assert.False(await ctx.Users.AnyAsync());

            var prodConfig = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
                {
                    ["BootstrapAdmin:Username"] = "rootadmin",
                    ["BootstrapAdmin:Email"] = "rootadmin@ems.com",
                    ["BootstrapAdmin:Password"] = "ProdBootstrap#2026!"
                })
                .Build();

            await DatabaseInitializer.InitializeAsync(sp, isDevelopment: false, configuration: prodConfig);
            var rootAdmin = await ctx.Users.FirstOrDefaultAsync(u => u.UserName == "rootadmin");
            Assert.NotNull(rootAdmin);
            Assert.True(rootAdmin!.MustChangePassword);
            Assert.True(rootAdmin.IsEmailVerified);
        }

        [Fact]
        public void TotpHelper_And_AesGcmSecretProtector_WorkEndToEnd()
        {
            var secret = TotpHelper.GenerateSecret();
            Assert.True(secret.Length >= 32);

            var otpAuthUri = TotpHelper.BuildOtpAuthUri("WorkforceHub", "user@ems.com", secret);
            Assert.StartsWith("otpauth://totp/WorkforceHub:user%40ems.com?secret=", otpAuthUri);

            var now = DateTimeOffset.UtcNow;
            var code = TotpHelper.ComputeCode(secret, now);
            Assert.Equal(6, code.Length);
            Assert.True(TotpHelper.VerifyCode(secret, code, now));
            Assert.True(TotpHelper.VerifyCode(secret, code, now.AddSeconds(30)));
            var wrongCode = code == "000000" ? "111111" : "000000";
            Assert.False(TotpHelper.VerifyCode(secret, wrongCode, now));

            var (plainCodes, hashedJson) = TotpHelper.GenerateRecoveryCodes(8);
            Assert.Equal(8, plainCodes.Count);
            Assert.Equal(8, TotpHelper.CountRemainingRecoveryCodes(hashedJson));

            Assert.True(TotpHelper.TryConsumeRecoveryCode(plainCodes[0], hashedJson, out var updatedJson));
            Assert.Equal(7, TotpHelper.CountRemainingRecoveryCodes(updatedJson));
            Assert.False(TotpHelper.TryConsumeRecoveryCode(plainCodes[0], updatedJson, out _));

            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
                {
                    ["Jwt:Key"] = "Fallback_Jwt_Signing_Key_At_Least_32_Chars!",
                    ["Security:EncryptionKey"] = "Dedicated_Encryption_Key_At_Least_32_Chars!"
                })
                .Build();
            var protector = new EMS.Infrastructure.Security.AesGcmSecretProtector(config);

            var encrypted1 = protector.Protect(secret);
            var encrypted2 = protector.Protect(secret);
            Assert.StartsWith("ENC$AESGCM$", encrypted1);
            Assert.NotEqual(encrypted1, encrypted2);
            Assert.Equal(secret, protector.Unprotect(encrypted1));

            // Tampering with ciphertext must fail GCM authentication
            var tampered = encrypted1[..^2] + (encrypted1.EndsWith("AA", StringComparison.Ordinal) ? "BB" : "AA");
            Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => protector.Unprotect(tampered));

            // Distinct Jwt:Key alone must not decrypt Security:EncryptionKey ciphertexts
            var fallbackOnlyConfig = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new System.Collections.Generic.Dictionary<string, string?>
                {
                    ["Jwt:Key"] = "Fallback_Jwt_Signing_Key_At_Least_32_Chars!"
                })
                .Build();
            var fallbackProtector = new EMS.Infrastructure.Security.AesGcmSecretProtector(fallbackOnlyConfig);
            Assert.ThrowsAny<System.Security.Cryptography.CryptographicException>(() => fallbackProtector.Unprotect(encrypted1));
        }

        [Fact]
        public async Task AuditLogService_GetPagedAsync_FiltersAndSearchesServerSide()
        {
            var auditRepo = new GenericRepository<AuditLog>(_context);
            var userRepo = new GenericRepository<ApplicationUser>(_context);
            var role = new ApplicationRole { Id = Guid.NewGuid(), Name = "Employee" };
            var actor = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = "auditactor",
                Email = "auditactor@ems.com",
                PasswordHash = "hash",
                FullName = "Audit Actor",
                RoleId = role.Id,
                IsActive = true
            };
            _context.Roles.Add(role);
            _context.Users.Add(actor);
            _context.AuditLogs.AddRange(
                new AuditLog { Id = Guid.NewGuid(), UserId = actor.Id, TableName = "Employee", Action = "Added", RecordId = "emp-1", NewValue = "{\"name\":\"Alpha\"}", Timestamp = DateTime.UtcNow.AddMinutes(-3) },
                new AuditLog { Id = Guid.NewGuid(), UserId = actor.Id, TableName = "Employee", Action = "Added", RecordId = "emp-2", NewValue = "{\"name\":\"Beta\"}", Timestamp = DateTime.UtcNow.AddMinutes(-2) },
                new AuditLog { Id = Guid.NewGuid(), UserId = actor.Id, TableName = "Department", Action = "Modified", RecordId = "dept-1", NewValue = "{\"name\":\"Ops\"}", Timestamp = DateTime.UtcNow.AddMinutes(-1) }
            );
            await _context.SaveChangesAsync();

            var auditService = new AuditLogService(auditRepo, userRepo);
            var page1 = await auditService.GetPagedAsync(1, 1, tableName: "Employee", action: "Added", search: "auditactor");
            Assert.Equal(2, page1.TotalCount);
            Assert.Single(page1.Items);
            Assert.Equal("auditactor", page1.Items[0].UserName);

            var payloadFiltered = await auditService.GetPagedAsync(1, 10, search: "Beta");
            Assert.Equal(1, payloadFiltered.TotalCount);
            Assert.Equal("emp-2", payloadFiltered.Items[0].RecordId);
        }

        [Fact]
        public void NpgsqlModel_BuildsWithoutProviderConflicts()
        {
            var opts = new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql("Host=localhost;Database=ems_model_check;Username=ems;Password=test")
                .Options;

            using var pgContext = new ApplicationDbContext(opts);
            var entityNames = pgContext.Model.GetEntityTypes().Select(e => e.ClrType.Name).ToList();

            Assert.Contains(nameof(ApplicationUser), entityNames);
            Assert.Contains(nameof(RefreshToken), entityNames);
            Assert.Contains(nameof(AuditLog), entityNames);
            Assert.Contains(nameof(Employee), entityNames);
        }

        [Fact]
        public void CalendarExportHelper_BuildsEscapedAllDayRfc5545Event()
        {
            var dto = new LeaveRequestDto
            {
                Id = Guid.Parse("11111111-2222-3333-4444-555555555555"),
                EmployeeName = "Jane, Doe; Lead",
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 5, 10),
                EndDate = new DateTime(2027, 5, 11),
                TotalDays = 2m,
                Reason = "Family trip\nNotes; check-in",
                Status = "Approved"
            };

            var bytes = CalendarExportHelper.BuildLeaveEventIcs(dto);
            var ics = System.Text.Encoding.UTF8.GetString(bytes);

            Assert.Contains("BEGIN:VCALENDAR\r\n", ics);
            Assert.Contains("DTSTART;VALUE=DATE:20270510\r\n", ics);
            Assert.Contains("DTEND;VALUE=DATE:20270512\r\n", ics);
            Assert.Contains("SUMMARY:Jane\\, Doe\\; Lead - Casual Leave\r\n", ics);
            Assert.Contains("Reason: Family trip Notes\\; check-in\r\n", ics);
            Assert.Contains("END:VCALENDAR\r\n", ics);
        }

        [Fact]
        public async Task RealtimeNotificationService_EnforcesUserAndDepartmentVisibilityIsolation()
        {
            var deptA = Guid.NewGuid();
            var deptB = Guid.NewGuid();
            var adminId = Guid.NewGuid();
            var mgrAId = Guid.NewGuid();
            var empAId = Guid.NewGuid();

            var hub = new EMS.Infrastructure.Services.RealtimeNotificationService();
            using var adminSub = hub.Subscribe(adminId, "Admin", null);
            using var mgrASub = hub.Subscribe(mgrAId, "Manager", deptA);
            using var empASub = hub.Subscribe(empAId, "Employee", deptA);

            var deptBRequest = new NotificationEventDto
            {
                Type = "LeaveRequested",
                Title = "Leave Requested",
                Message = "Dept B worker requested leave"
            };
            await hub.PublishAsync(deptBRequest, targetDepartmentId: deptB, notifyManagersAndAdmins: true);

            Assert.True(adminSub.Reader.TryRead(out var adminSaw));
            Assert.Equal(deptBRequest.Id, adminSaw!.Id);
            Assert.False(mgrASub.Reader.TryRead(out _));
            Assert.False(empASub.Reader.TryRead(out _));

            var deptARequest = new NotificationEventDto
            {
                Type = "LeaveRequested",
                Title = "Leave Requested",
                Message = "Dept A worker requested leave"
            };
            await hub.PublishAsync(deptARequest, targetDepartmentId: deptA, notifyManagersAndAdmins: true);

            Assert.True(mgrASub.Reader.TryRead(out var mgrSaw));
            Assert.Equal(deptARequest.Id, mgrSaw!.Id);
            Assert.False(empASub.Reader.TryRead(out _));

            var personalDecision = new NotificationEventDto
            {
                Type = "LeaveDecision",
                Title = "Approved",
                Message = "Your leave was approved"
            };
            await hub.PublishAsync(personalDecision, targetUserId: empAId);

            Assert.True(empASub.Reader.TryRead(out var empSaw));
            Assert.Equal(personalDecision.Id, empSaw!.Id);
            Assert.Single(hub.GetRecent(empAId, "Employee", deptA));
        }

        [Fact]
        public async Task LeaveService_GetApprovedCalendarAsync_ExcludesPendingAndFiltersDepartment()
        {
            var (emp1, dept1) = await SeedEmployeeAsync("cal1@ems.com");
            var (emp2, _) = await SeedEmployeeAsync("cal2@ems.com");

            _context.LeaveRequests.AddRange(
                new LeaveRequest
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp1.Id,
                    LeaveType = "Casual",
                    StartDate = new DateTime(2027, 6, 10),
                    EndDate = new DateTime(2027, 6, 12),
                    TotalDays = 3m,
                    Reason = "Approved trip",
                    Status = "Approved"
                },
                new LeaveRequest
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp1.Id,
                    LeaveType = "Sick",
                    StartDate = new DateTime(2027, 6, 15),
                    EndDate = new DateTime(2027, 6, 15),
                    TotalDays = 1m,
                    Reason = "Pending medical",
                    Status = "Pending"
                },
                new LeaveRequest
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp2.Id,
                    LeaveType = "Earned",
                    StartDate = new DateTime(2027, 6, 20),
                    EndDate = new DateTime(2027, 6, 21),
                    TotalDays = 2m,
                    Reason = "Other dept",
                    Status = "Approved"
                });
            await _context.SaveChangesAsync();

            var leaveService = new LeaveService(
                new GenericRepository<LeaveRequest>(_context),
                new GenericRepository<Employee>(_context),
                departmentRepository: new GenericRepository<Department>(_context));

            var allJune = (await leaveService.GetApprovedCalendarAsync(2027, 6)).ToList();
            Assert.Equal(2, allJune.Count);
            Assert.All(allJune, item => Assert.NotEqual("Sick", item.LeaveType));

            var dept1June = (await leaveService.GetApprovedCalendarAsync(2027, 6, dept1.Id)).ToList();
            Assert.Single(dept1June);
            Assert.Equal(emp1.Id, dept1June[0].EmployeeId);
        }

        [Fact]
        public async Task WorkingDaysHelper_HolidayService_And_MonthlyTimesheet_WorkCorrectly()
        {
            var holidayRepo = new GenericRepository<CompanyHoliday>(_context);
            var holidayService = new HolidayService(holidayRepo);

            var fixedHoliday = await holidayService.CreateAsync(new CreateHolidayDto
            {
                Name = "Company Founding Day",
                Date = new DateTime(2027, 3, 3, 0, 0, 0, DateTimeKind.Utc),
                IsRecurringAnnually = false,
                Description = "Single-year break"
            });

            await holidayService.CreateAsync(new CreateHolidayDto
            {
                Name = "Annual Heritage Day",
                Date = new DateTime(2025, 3, 4, 0, 0, 0, DateTimeKind.Utc),
                IsRecurringAnnually = true,
                Description = "Repeats every March 4"
            });

            await Assert.ThrowsAsync<ConflictException>(() => holidayService.CreateAsync(new CreateHolidayDto
            {
                Name = "Duplicate",
                Date = new DateTime(2027, 3, 3, 0, 0, 0, DateTimeKind.Utc)
            }));

            var holidays2027 = (await holidayService.GetAllAsync(2027)).ToList();
            Assert.Equal(2, holidays2027.Count);
            Assert.Contains(holidays2027, h => h.Name == "Annual Heritage Day" && h.Date.Year == 2027);

            var rawHolidays = await _context.CompanyHolidays.ToListAsync();
            // Weekend-only range yields 0 working days
            Assert.Equal(0m, WorkingDaysHelper.CountWorkingDays(new DateTime(2027, 3, 6), new DateTime(2027, 3, 7), rawHolidays));
            // Mon Mar 1 .. Fri Mar 5 = 5 weekdays minus 2 holidays (Mar 3 + Mar 4 recurring) = 3 working days
            Assert.Equal(3m, WorkingDaysHelper.CountWorkingDays(new DateTime(2027, 3, 1), new DateTime(2027, 3, 5), rawHolidays));

            var (emp, _) = await SeedEmployeeAsync("timesheet@ems.com");
            _context.Attendances.AddRange(
                new Attendance
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp.Id,
                    Date = new DateTime(2027, 3, 1),
                    CheckInTime = new DateTime(2027, 3, 1, 9, 0, 0, DateTimeKind.Utc),
                    CheckOutTime = new DateTime(2027, 3, 1, 17, 0, 0, DateTimeKind.Utc),
                    Status = "Present"
                },
                new Attendance
                {
                    Id = Guid.NewGuid(),
                    EmployeeId = emp.Id,
                    Date = new DateTime(2027, 3, 2),
                    CheckInTime = new DateTime(2027, 3, 2, 9, 30, 0, DateTimeKind.Utc),
                    CheckOutTime = new DateTime(2027, 3, 2, 13, 30, 0, DateTimeKind.Utc),
                    Status = "Late"
                });

            _context.LeaveRequests.Add(new LeaveRequest
            {
                Id = Guid.NewGuid(),
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 3, 8),
                EndDate = new DateTime(2027, 3, 9),
                TotalDays = 2m,
                Reason = "March leave",
                Status = "Approved"
            });
            await _context.SaveChangesAsync();

            var attendanceService = new AttendanceService(
                new GenericRepository<Attendance>(_context),
                new GenericRepository<Employee>(_context),
                new GenericRepository<Department>(_context),
                new GenericRepository<LeaveRequest>(_context),
                holidayRepo);

            var rows = (await attendanceService.GetMonthlyTimesheetAsync(2027, 3)).ToList();
            var empRow = rows.Single(r => r.EmployeeId == emp.Id);
            Assert.Equal(1, empRow.PresentDays);
            Assert.Equal(1, empRow.LateDays);
            Assert.Equal(12.00m, empRow.TotalHoursWorked);
            Assert.Equal(2m, empRow.ApprovedLeaveDays);
            Assert.True(empRow.WorkingDaysInMonth < 23m);

            Assert.True(await holidayService.DeleteAsync(fixedHoliday.Id));
            Assert.False(await holidayService.DeleteAsync(fixedHoliday.Id));
        }

        private async Task<(Employee emp, Department dept)> SeedEmployeeAsync(string email)
        {
            var dept = new Department { Id = Guid.NewGuid(), Name = $"Dept-{Guid.NewGuid():N}", IsActive = true };
            var desig = new Designation { Id = Guid.NewGuid(), Name = $"Desig-{Guid.NewGuid():N}", IsActive = true };
            var emp = new Employee
            {
                Id = Guid.NewGuid(),
                FirstName = "Test",
                LastName = "Employee",
                Email = email,
                Phone = "1234567890",
                DateOfBirth = new DateTime(1992, 4, 5),
                Gender = "Other",
                DateOfJoining = new DateTime(2024, 1, 1),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 6000
            };

            _context.Departments.Add(dept);
            _context.Designations.Add(desig);
            _context.Employees.Add(emp);
            await _context.SaveChangesAsync();

            return (emp, dept);
        }

        public void Dispose()
        {
            _context.Dispose();
            _connection.Dispose();
        }
    }
}
