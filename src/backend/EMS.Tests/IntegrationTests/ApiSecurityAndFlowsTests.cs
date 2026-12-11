using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Helpers;
using EMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace EMS.Tests.IntegrationTests
{
    public class ApiSecurityAndFlowsTests : IDisposable
    {
        private readonly string _dbPath;
        private readonly WebApplicationFactory<Program> _factory;
        private readonly HttpClient _client;

        public ApiSecurityAndFlowsTests()
        {
            _dbPath = Path.Combine(Path.GetTempPath(), $"ems-test-{Guid.NewGuid():N}.db");

            _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["ConnectionStrings:DefaultConnection"] = $"Data Source={_dbPath}",
                        ["Jwt:Key"] = "Integration_Test_Jwt_Key_With_Minimum_32_Characters!",
                        ["Jwt:Issuer"] = "EMS_Issuer",
                        ["Jwt:Audience"] = "EMS_Audience"
                    });
                });
            });

            _client = _factory.CreateClient();
        }

        [Theory]
        [InlineData("/api/Departments")]
        [InlineData("/api/Designations")]
        [InlineData("/api/Employees")]
        [InlineData("/api/LeaveRequests")]
        [InlineData("/api/Dashboard/summary")]
        public async Task ProtectedEndpoints_RequireAuthentication(string url)
        {
            var response = await _client.GetAsync(url);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        [Fact]
        public async Task PublicRegistration_CannotEscalateToAdmin_AndHashesPassword()
        {
            var registerPayload = new
            {
                username = "attacker",
                email = "attacker@ems.com",
                password = "Password123!",
                fullName = "Test Attacker",
                roleId = "00000000-0000-0000-0000-000000000001" // Attempted Admin RoleId
            };

            var regResp = await _client.PostAsJsonAsync("/api/Auth/register", registerPayload);
            Assert.Equal(HttpStatusCode.OK, regResp.StatusCode);

            var regJson = await regResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Employee", regJson.GetProperty("role").GetString());

            // Login verifies Role is Employee and DB does not store plaintext password
            var loginResp = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "attacker",
                Password = "Password123!"
            });
            Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
            var auth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotNull(auth);
            Assert.Equal("Employee", auth!.Role);

            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.FirstAsync(u => u.UserName == "attacker");
            Assert.NotEqual("Password123!", user.PasswordHash);
            Assert.StartsWith("PBKDF2$SHA256$", user.PasswordHash);
        }

        [Fact]
        public async Task FullEndToEndFlow_EnforcesRbac_IdorProtection_Validation_AndDashboardCounts()
        {
            // 1. Admin Login
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 2. FluentValidation rejects invalid Department name
            var invalidDept = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "" });
            Assert.Equal(HttpStatusCode.BadRequest, invalidDept.StatusCode);

            // 3. Create Department, Designation, and Two Employees
            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Platform", Description = "Core team" });
            deptResp.EnsureSuccessStatusCode();
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "Engineer", Description = "SWE" });
            desigResp.EnsureSuccessStatusCode();
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            // Link to seeded user1@ems.com automatically
            var emp1Resp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "John",
                LastName = "Doe",
                Email = "user1@ems.com",
                Phone = "555-0001",
                DateOfBirth = new DateTime(1993, 2, 14),
                Gender = "Male",
                DateOfJoining = new DateTime(2024, 3, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 7000
            });
            emp1Resp.EnsureSuccessStatusCode();
            var emp1 = await emp1Resp.Content.ReadFromJsonAsync<EmployeeDto>();

            var emp2Resp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Jane",
                LastName = "Smith",
                Email = "user2@ems.com",
                Phone = "555-0002",
                DateOfBirth = new DateTime(1994, 7, 20),
                Gender = "Female",
                DateOfJoining = new DateTime(2024, 4, 1),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 7500
            });
            emp2Resp.EnsureSuccessStatusCode();
            var emp2 = await emp2Resp.Content.ReadFromJsonAsync<EmployeeDto>();

            // 4. Employee user1 Login -> verify self-service & RBAC / IDOR blocks
            var user1Token = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);

            // RBAC: Employee blocked from Admin endpoints
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/Employees")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Hack" })).StatusCode);

            // IDOR: Employee blocked from reading emp2's profile/attendance/leave
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/Employees/{emp2!.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/Attendance/employee/{emp2.Id}")).StatusCode);

            // Self-profile works via consolidated /api/Employees/me
            var meResp = await _client.GetAsync("/api/Employees/me");
            meResp.EnsureSuccessStatusCode();
            var me = await meResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.Equal(emp1!.Id, me!.Id);

            // Clock in & out
            var attInResp = await _client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto { EmployeeId = emp1.Id, Remarks = "Start" });
            attInResp.EnsureSuccessStatusCode();
            var attIn = await attInResp.Content.ReadFromJsonAsync<AttendanceDto>();

            var attOutResp = await _client.PutAsJsonAsync($"/api/Attendance/{attIn!.Id}", new UpdateAttendanceDto { Remarks = "Done" });
            Assert.Equal(HttpStatusCode.NoContent, attOutResp.StatusCode);

            // Apply leave
            var leaveResp = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp1.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2026, 9, 1),
                EndDate = new DateTime(2026, 9, 3),
                TotalDays = 99, // ignored by server
                Reason = "Vacation"
            });
            leaveResp.EnsureSuccessStatusCode();
            var leave = await leaveResp.Content.ReadFromJsonAsync<LeaveRequestDto>();
            Assert.Equal(3m, leave!.TotalDays);

            // Employee cannot self-approve
            var selfApproveResp = await _client.PutAsJsonAsync($"/api/LeaveRequests/{leave.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" });
            Assert.Equal(HttpStatusCode.Forbidden, selfApproveResp.StatusCode);

            // Employee dashboard reflects 1 pending leave & real department count
            var empDash = await _client.GetFromJsonAsync<DashboardSummaryDto>("/api/Dashboard/summary");
            Assert.NotNull(empDash);
            Assert.Null(empDash!.EmployeeCount);
            Assert.Equal(1, empDash.DepartmentCount);
            Assert.Equal(1, empDash.PendingLeavesCount);
            Assert.True(empDash.HasLinkedProfile);

            // 5. Admin Dashboard shows real counts (2 employees, 1 pending leave), approves leave, count drops to 0
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var adminDashBefore = await _client.GetFromJsonAsync<DashboardSummaryDto>("/api/Dashboard/summary");
            Assert.Equal(2, adminDashBefore!.EmployeeCount);
            Assert.Equal(1, adminDashBefore.PendingLeavesCount);

            // Verify Admin Employees list includes LinkedUserName and LeaveRequests includes EmployeeName
            var allEmps = await _client.GetFromJsonAsync<List<EmployeeDto>>("/api/Employees");
            Assert.NotNull(allEmps);
            var linkedEmp1 = allEmps!.Find(e => e.Id == emp1.Id);
            Assert.NotNull(linkedEmp1);
            Assert.Equal("user1", linkedEmp1!.LinkedUserName);

            var allLeaves = await _client.GetFromJsonAsync<List<LeaveRequestDto>>("/api/LeaveRequests");
            Assert.NotNull(allLeaves);
            Assert.Equal("John Doe", allLeaves![0].EmployeeName);

            var approveResp = await _client.PutAsJsonAsync($"/api/LeaveRequests/{leave.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" });
            Assert.Equal(HttpStatusCode.NoContent, approveResp.StatusCode);

            var adminDashAfter = await _client.GetFromJsonAsync<DashboardSummaryDto>("/api/Dashboard/summary");
            Assert.Equal(0, adminDashAfter!.PendingLeavesCount);

            // Verify AuditLog recorded UserId (Admin) and RecordId
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var adminId = Guid.Parse("00000000-0000-0000-0000-000000000003");
            var approvedAudit = await db.AuditLogs.FirstOrDefaultAsync(a =>
                a.TableName == nameof(EMS.Domain.Entities.LeaveRequest) &&
                a.Action == "Modified" &&
                a.RecordId == leave.Id.ToString());
            Assert.NotNull(approvedAudit);
            Assert.Equal(adminId, approvedAudit!.UserId);
        }

        [Fact]
        public async Task AdminUserManagement_And_ChangePassword_WorkEndToEnd()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // Create user via Admin endpoint
            var createResp = await _client.PostAsJsonAsync("/api/Auth/users", new AdminCreateUserDto
            {
                Username = "hruser",
                Email = "hruser@ems.com",
                Password = "InitialPass1!",
                FullName = "HR Manager",
                RoleName = "Employee"
            });
            createResp.EnsureSuccessStatusCode();
            var createdJson = await createResp.Content.ReadFromJsonAsync<JsonElement>();
            var newUserId = createdJson.GetProperty("userId").GetGuid();

            // List users includes hruser
            var users = await _client.GetFromJsonAsync<List<UserSummaryDto>>("/api/Auth/users");
            Assert.NotNull(users);
            Assert.Contains(users!, u => u.Id == newUserId && u.UserName == "hruser" && u.IsActive);

            // Admin cannot deactivate self
            var adminId = Guid.Parse("00000000-0000-0000-0000-000000000003");
            var selfDisableResp = await _client.PutAsJsonAsync($"/api/Auth/users/{adminId}/status", new UpdateUserStatusDto { IsActive = false });
            Assert.Equal(HttpStatusCode.BadRequest, selfDisableResp.StatusCode);

            // hruser logs in & changes password
            var hrToken = await LoginAsync("hruser", "InitialPass1!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", hrToken);

            var badChange = await _client.PostAsJsonAsync("/api/Auth/change-password", new ChangePasswordDto
            {
                CurrentPassword = "WrongPassword!",
                NewPassword = "NewStrongPass2!"
            });
            Assert.Equal(HttpStatusCode.BadRequest, badChange.StatusCode);

            var okChange = await _client.PostAsJsonAsync("/api/Auth/change-password", new ChangePasswordDto
            {
                CurrentPassword = "InitialPass1!",
                NewPassword = "NewStrongPass2!"
            });
            okChange.EnsureSuccessStatusCode();

            // Verify login with new password works
            var hrNewToken = await LoginAsync("hruser", "NewStrongPass2!");
            Assert.False(string.IsNullOrWhiteSpace(hrNewToken));

            // Admin deactivates hruser -> login returns 403
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var deactivateResp = await _client.PutAsJsonAsync($"/api/Auth/users/{newUserId}/status", new UpdateUserStatusDto { IsActive = false });
            Assert.Equal(HttpStatusCode.NoContent, deactivateResp.StatusCode);

            var deactivatedLogin = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "hruser",
                Password = "NewStrongPass2!"
            });
            Assert.Equal(HttpStatusCode.Forbidden, deactivatedLogin.StatusCode);
        }

        [Fact]
        public async Task AuditLogs_LeaveBalances_And_CsvExports_EnforcePermissionsAndReturnData()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Ops" });
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();
            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "Lead" });
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var empResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "John",
                LastName = "Doe",
                Email = "user1@ems.com",
                Phone = "555-0111",
                DateOfBirth = new DateTime(1992, 1, 1),
                Gender = "Male",
                DateOfJoining = new DateTime(2024, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 6500
            });
            var emp = await empResp.Content.ReadFromJsonAsync<EmployeeDto>();

            // User1 logs in -> clocks in, applies 2 days of Casual leave, fetches own balances & CSVs
            var user1Token = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);

            // Employee blocked from Admin AuditLogs
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/AuditLogs")).StatusCode);

            await _client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto { EmployeeId = emp!.Id, Remarks = "Shift 1" });
            await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 3, 1),
                EndDate = new DateTime(2027, 3, 2),
                TotalDays = 2,
                Reason = "Rest"
            });

            var balances = await _client.GetFromJsonAsync<List<LeaveBalanceDto>>("/api/LeaveRequests/balances/me?year=2027");
            Assert.NotNull(balances);
            var casual = balances!.Find(b => b.LeaveType == "Casual");
            Assert.NotNull(casual);
            Assert.Equal(12m, casual!.AnnualAllowance);
            Assert.Equal(2m, casual.PendingDays);
            Assert.Equal(10m, casual.RemainingDays);

            // Export CSVs as user1
            var attCsv = await _client.GetAsync("/api/Attendance/export");
            attCsv.EnsureSuccessStatusCode();
            var attCsvText = await attCsv.Content.ReadAsStringAsync();
            Assert.Contains("Employee,Date,CheckInTime,CheckOutTime,Status,Remarks", attCsvText);
            Assert.Contains("John Doe", attCsvText);

            var leaveCsv = await _client.GetAsync("/api/LeaveRequests/export");
            leaveCsv.EnsureSuccessStatusCode();
            var leaveCsvText = await leaveCsv.Content.ReadAsStringAsync();
            Assert.Contains("Employee,LeaveType,StartDate,EndDate,TotalDays,Status,Reason,ApprovalDate", leaveCsvText);
            Assert.Contains("Casual", leaveCsvText);

            // Employee cannot export another random employeeId
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/Attendance/export?employeeId={Guid.NewGuid()}")).StatusCode);

            // Admin can query AuditLogs with filters
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var logs = await _client.GetFromJsonAsync<List<AuditLogDto>>("/api/AuditLogs?tableName=Employee&action=Added");
            Assert.NotNull(logs);
            Assert.Contains(logs!, l => l.UserName == "admin" && l.RecordId == emp.Id.ToString());
        }

        [Fact]
        public async Task PublicRegistration_RequiresInviteCodeToClaimEmployee_AndPreventsPreHijacking()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "SecurityOps" });
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();
            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "Analyst" });
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            // 1. Pre-hijack prevention: outsider registers an unverified email BEFORE HR creates Employee
            var preRegResp = await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "outsider_pre",
                Email = "future.hire@ems.com",
                Password = "StrongPass123!",
                FullName = "Outsider Pre"
            });
            Assert.Equal(HttpStatusCode.OK, preRegResp.StatusCode);

            var futureEmpResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Future",
                LastName = "Hire",
                Email = "future.hire@ems.com",
                Phone = "555-0201",
                DateOfBirth = new DateTime(1993, 3, 3),
                Gender = "Female",
                DateOfJoining = new DateTime(2025, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 8000
            });
            futureEmpResp.EnsureSuccessStatusCode();
            var futureEmp = await futureEmpResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.Null(futureEmp!.ApplicationUserId);

            // 2. Uninvited self-registration matching an existing Employee fails with 403 Forbidden
            var targetEmpResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Invited",
                LastName = "Staff",
                Email = "invited.staff@ems.com",
                Phone = "555-0202",
                DateOfBirth = new DateTime(1994, 4, 4),
                Gender = "Male",
                DateOfJoining = new DateTime(2025, 2, 1),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 8500
            });
            targetEmpResp.EnsureSuccessStatusCode();
            var targetEmp = await targetEmpResp.Content.ReadFromJsonAsync<EmployeeDto>();

            var noInviteReg = await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "attacker_claim",
                Email = "invited.staff@ems.com",
                Password = "StrongPass123!",
                FullName = "Fake Claim"
            });
            Assert.Equal(HttpStatusCode.Forbidden, noInviteReg.StatusCode);

            var badInviteReg = await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "attacker_claim",
                Email = "invited.staff@ems.com",
                Password = "StrongPass123!",
                FullName = "Fake Claim",
                InviteCode = "WRONG-CODE"
            });
            Assert.Equal(HttpStatusCode.Forbidden, badInviteReg.StatusCode);

            // 3. Admin issues single-use invite -> genuine hire registers & links profile
            var inviteResp = await _client.PostAsync($"/api/Employees/{targetEmp!.Id}/invite", null);
            inviteResp.EnsureSuccessStatusCode();
            var invite = await inviteResp.Content.ReadFromJsonAsync<EmployeeInviteDto>();
            Assert.False(string.IsNullOrWhiteSpace(invite!.InviteCode));

            var validReg = await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "invitedstaff",
                Email = "invited.staff@ems.com",
                Password = "StrongPass123!",
                FullName = "Invited Staff",
                InviteCode = invite.InviteCode
            });
            Assert.Equal(HttpStatusCode.OK, validReg.StatusCode);

            var staffToken = await LoginAsync("invitedstaff", "StrongPass123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", staffToken);
            var meResp = await _client.GetAsync("/api/Employees/me");
            meResp.EnsureSuccessStatusCode();
            var me = await meResp.Content.ReadFromJsonAsync<EmployeeDto>();
            Assert.Equal(targetEmp.Id, me!.Id);
        }

        [Fact]
        public async Task PasswordPolicy_AccountLockout_And_RateLimiting_AreEnforced()
        {
            // 1. Weak password rejected by strong password validation
            var weakReg = await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "weakuser",
                Email = "weakuser@ems.com",
                Password = "short",
                FullName = "Weak Password User"
            });
            Assert.Equal(HttpStatusCode.BadRequest, weakReg.StatusCode);

            // 2. 5 failed login attempts lock the account even against the real password
            for (var i = 0; i < 5; i++)
            {
                var failResp = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
                {
                    Username = "user2",
                    Password = "WrongPassword!"
                });
                Assert.Equal(HttpStatusCode.Unauthorized, failResp.StatusCode);
            }

            var lockedResp = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "user2",
                Password = "User123!"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, lockedResp.StatusCode);

            // Admin unlock via status endpoint restores login
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var unlockResp = await _client.PutAsJsonAsync(
                "/api/Auth/users/00000000-0000-0000-0000-000000000005/status",
                new UpdateUserStatusDto { IsActive = true });
            Assert.Equal(HttpStatusCode.NoContent, unlockResp.StatusCode);

            var unlockedToken = await LoginAsync("user2", "User123!");
            Assert.False(string.IsNullOrWhiteSpace(unlockedToken));

            // 3. Auth rate limiter returns 429 TooManyRequests after permit limit
            using var limitedFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, cfg) =>
                {
                    cfg.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:AuthPermitLimit"] = "3"
                    });
                });
            });
            using var limitedClient = limitedFactory.CreateClient();

            for (var i = 0; i < 3; i++)
            {
                var r = await limitedClient.PostAsJsonAsync("/api/Auth/login", new LoginDto
                {
                    Username = "nonexistent",
                    Password = "WrongPassword!"
                });
                Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
            }

            var throttled = await limitedClient.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "nonexistent",
                Password = "WrongPassword!"
            });
            Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        }

        [Fact]
        public async Task TokenRevocation_SecurityHeaders_InactiveEmployeeBlock_And_AuditSanitization_Work()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // 1. Verify security headers on API responses
            var headerResp = await _client.GetAsync("/api/Departments");
            headerResp.EnsureSuccessStatusCode();
            Assert.Equal("nosniff", string.Join(",", headerResp.Headers.GetValues("X-Content-Type-Options")));
            Assert.Equal("DENY", string.Join(",", headerResp.Headers.GetValues("X-Frame-Options")));
            Assert.True(headerResp.Headers.Contains("Content-Security-Policy"));
            Assert.True(headerResp.Headers.Contains("Referrer-Policy"));

            // 2. Verify Salary is masked in AuditLogs and security events are recorded
            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "AuditDept" });
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();
            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "AuditRole" });
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var empResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Salary",
                LastName = "Masked",
                Email = "user1@ems.com",
                Phone = "555-9999",
                DateOfBirth = new DateTime(1990, 1, 1),
                Gender = "Male",
                DateOfJoining = new DateTime(2025, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 98765
            });
            empResp.EnsureSuccessStatusCode();
            var emp = await empResp.Content.ReadFromJsonAsync<EmployeeDto>();

            var empAuditLogs = await _client.GetFromJsonAsync<List<AuditLogDto>>("/api/AuditLogs?tableName=Employee&action=Added");
            Assert.NotNull(empAuditLogs);
            var addedEmpLog = empAuditLogs!.Find(l => l.RecordId == emp!.Id.ToString());
            Assert.NotNull(addedEmpLog);
            Assert.DoesNotContain("98765", addedEmpLog!.NewValue ?? string.Empty);
            Assert.Contains("[REDACTED]", addedEmpLog.NewValue ?? string.Empty);

            // 3. Deactivated Employee cannot record attendance or apply for leave
            var updateEmpResp = await _client.PutAsJsonAsync($"/api/Employees/{emp!.Id}", new UpdateEmployeeDto
            {
                FirstName = emp.FirstName,
                LastName = emp.LastName,
                Email = emp.Email,
                Phone = emp.Phone,
                DateOfBirth = emp.DateOfBirth,
                Gender = emp.Gender,
                DateOfJoining = emp.DateOfJoining,
                DepartmentId = emp.DepartmentId,
                DesignationId = emp.DesignationId,
                Salary = emp.Salary,
                Address = emp.Address,
                Status = "Inactive",
                IsActive = false
            });
            Assert.Equal(HttpStatusCode.NoContent, updateEmpResp.StatusCode);

            var user1Token = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);

            var attBlocked = await _client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto { EmployeeId = emp.Id });
            Assert.Equal(HttpStatusCode.Forbidden, attBlocked.StatusCode);

            var leaveBlocked = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 4, 1),
                EndDate = new DateTime(2027, 4, 2),
                TotalDays = 2,
                Reason = "Blocked test"
            });
            Assert.Equal(HttpStatusCode.Forbidden, leaveBlocked.StatusCode);

            // 4. Changing password immediately revokes previous JWT
            var changeResp = await _client.PostAsJsonAsync("/api/Auth/change-password", new ChangePasswordDto
            {
                CurrentPassword = "User123!",
                NewPassword = "RotatedUserPass1!"
            });
            changeResp.EnsureSuccessStatusCode();

            var staleAfterPwChange = await _client.GetAsync("/api/Employees/me");
            Assert.Equal(HttpStatusCode.Unauthorized, staleAfterPwChange.StatusCode);

            // 5. Deactivating user immediately revokes active JWT
            var user1NewToken = await LoginAsync("user1", "RotatedUserPass1!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var disableResp = await _client.PutAsJsonAsync(
                "/api/Auth/users/00000000-0000-0000-0000-000000000004/status",
                new UpdateUserStatusDto { IsActive = false });
            Assert.Equal(HttpStatusCode.NoContent, disableResp.StatusCode);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1NewToken);
            var staleAfterDisable = await _client.GetAsync("/api/Dashboard/summary");
            Assert.Equal(HttpStatusCode.Unauthorized, staleAfterDisable.StatusCode);
        }

        [Fact]
        public async Task CookieAuth_EnforcesHttpOnlyCookies_CsrfValidation_AndLogoutRevocation()
        {
            using var cookieClient = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

            var loginResp = await cookieClient.PostAsJsonAsync("/api/Auth/login?useCookie=true", new LoginDto
            {
                Username = "admin",
                Password = "Admin123!"
            });
            loginResp.EnsureSuccessStatusCode();

            var auth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotNull(auth);
            Assert.Null(auth!.Token); // JWT must not be exposed in JSON body in cookie mode

            var setCookies = loginResp.Headers.GetValues("Set-Cookie").ToList();
            var authSetCookie = setCookies.First(c => c.StartsWith("ems_token=", StringComparison.Ordinal));
            var xsrfSetCookie = setCookies.First(c => c.StartsWith("XSRF-TOKEN=", StringComparison.Ordinal));
            Assert.Contains("httponly", authSetCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("samesite=strict", authSetCookie, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("httponly", xsrfSetCookie, StringComparison.OrdinalIgnoreCase);

            var authCookiePair = authSetCookie.Split(';')[0];
            var xsrfCookiePair = xsrfSetCookie.Split(';')[0];
            var xsrfValue = xsrfCookiePair[(xsrfCookiePair.IndexOf('=') + 1)..];
            var cookieHeader = $"{authCookiePair}; {xsrfCookiePair}";

            // GET /api/Auth/session succeeds with HttpOnly cookie
            var sessionReq = new HttpRequestMessage(HttpMethod.Get, "/api/Auth/session");
            sessionReq.Headers.Add("Cookie", cookieHeader);
            var sessionResp = await cookieClient.SendAsync(sessionReq);
            sessionResp.EnsureSuccessStatusCode();
            var sessionJson = await sessionResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.True(sessionJson.GetProperty("authenticated").GetBoolean());
            Assert.Equal("admin", sessionJson.GetProperty("userName").GetString());

            // Unsafe POST without X-XSRF-TOKEN header must fail 403 Forbidden
            var missingCsrfReq = new HttpRequestMessage(HttpMethod.Post, "/api/Departments")
            {
                Content = JsonContent.Create(new CreateDepartmentDto { Name = "NoCsrfDept" })
            };
            missingCsrfReq.Headers.Add("Cookie", cookieHeader);
            var missingCsrfResp = await cookieClient.SendAsync(missingCsrfReq);
            Assert.Equal(HttpStatusCode.Forbidden, missingCsrfResp.StatusCode);

            // Unsafe POST with matching X-XSRF-TOKEN succeeds
            var validCsrfReq = new HttpRequestMessage(HttpMethod.Post, "/api/Departments")
            {
                Content = JsonContent.Create(new CreateDepartmentDto { Name = "CsrfOkDept" })
            };
            validCsrfReq.Headers.Add("Cookie", cookieHeader);
            validCsrfReq.Headers.Add("X-XSRF-TOKEN", xsrfValue);
            var validCsrfResp = await cookieClient.SendAsync(validCsrfReq);
            Assert.Equal(HttpStatusCode.Created, validCsrfResp.StatusCode);

            // Logout clears cookies and revokes cookie token on server
            var logoutReq = new HttpRequestMessage(HttpMethod.Post, "/api/Auth/logout");
            logoutReq.Headers.Add("Cookie", cookieHeader);
            logoutReq.Headers.Add("X-XSRF-TOKEN", xsrfValue);
            var logoutResp = await cookieClient.SendAsync(logoutReq);
            Assert.Equal(HttpStatusCode.NoContent, logoutResp.StatusCode);

            var reuseReq = new HttpRequestMessage(HttpMethod.Get, "/api/Departments");
            reuseReq.Headers.Add("Cookie", cookieHeader);
            var reuseResp = await cookieClient.SendAsync(reuseReq);
            Assert.Equal(HttpStatusCode.Unauthorized, reuseResp.StatusCode);
        }

        [Fact]
        public async Task ServerSidePagination_EnforcesFiltering_Permissions_AndPageCounts()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "PagingDept" });
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();
            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "PagingDesig" });
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var emp1Resp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Alpha",
                LastName = "One",
                Email = "user1@ems.com",
                Phone = "555-1001",
                DateOfBirth = new DateTime(1992, 1, 1),
                Gender = "Male",
                DateOfJoining = new DateTime(2024, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 5000
            });
            var emp1 = await emp1Resp.Content.ReadFromJsonAsync<EmployeeDto>();

            var emp2Resp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Beta",
                LastName = "Two",
                Email = "user2@ems.com",
                Phone = "555-1002",
                DateOfBirth = new DateTime(1993, 2, 2),
                Gender = "Female",
                DateOfJoining = new DateTime(2024, 2, 2),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 5500
            });
            var emp2 = await emp2Resp.Content.ReadFromJsonAsync<EmployeeDto>();

            // Employees paged + search filter
            var empPage1 = await _client.GetFromJsonAsync<PagedResult<EmployeeDto>>("/api/Employees/paged?page=1&pageSize=1");
            Assert.NotNull(empPage1);
            Assert.Equal(2, empPage1!.TotalCount);
            Assert.Equal(2, empPage1.TotalPages);
            Assert.Single(empPage1.Items);

            var empSearch = await _client.GetFromJsonAsync<PagedResult<EmployeeDto>>("/api/Employees/paged?page=1&pageSize=10&search=Beta");
            Assert.Single(empSearch!.Items);
            Assert.Equal(emp2!.Id, empSearch.Items[0].Id);

            // Users paged + role filter
            var adminUsersPage = await _client.GetFromJsonAsync<PagedResult<UserSummaryDto>>("/api/Auth/users/paged?page=1&pageSize=10&role=Admin");
            Assert.Single(adminUsersPage!.Items);
            Assert.Equal("admin", adminUsersPage.Items[0].UserName);

            // Employee user1 paged leaves/attendance + IDOR enforcement on employeeId query
            var user1Token = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);

            await _client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto { EmployeeId = emp1!.Id, Remarks = "Paged Shift" });
            await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp1.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 6, 1),
                EndDate = new DateTime(2027, 6, 2),
                TotalDays = 2,
                Reason = "Paged leave"
            });

            var ownAttPage = await _client.GetFromJsonAsync<PagedResult<AttendanceDto>>("/api/Attendance/paged?page=1&pageSize=5");
            Assert.Equal(1, ownAttPage!.TotalCount);

            var ownLeavePage = await _client.GetFromJsonAsync<PagedResult<LeaveRequestDto>>("/api/LeaveRequests/paged?page=1&pageSize=5&status=Pending");
            Assert.Equal(1, ownLeavePage!.TotalCount);

            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/Attendance/paged?employeeId={emp2.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/LeaveRequests/paged?employeeId={emp2.Id}")).StatusCode);
        }

        [Fact]
        public async Task RefreshTokenRotation_ReuseDetection_And_ForgotPasswordReset_Work()
        {
            var sentEmails = new List<(string To, string Subject, string Body)>();
            using var emailFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.AddSingleton<EMS.Application.Interfaces.Services.IEmailSender>(
                        new RecordingEmailSender(sentEmails));
                });
            });
            using var client = emailFactory.CreateClient();

            // 1. Login returns short-lived access token (~15m) + rotating refresh token
            var loginResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "user1",
                Password = "User123!"
            });
            loginResp.EnsureSuccessStatusCode();
            var loginAuth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotNull(loginAuth?.Token);
            Assert.NotNull(loginAuth?.RefreshToken);
            Assert.True(loginAuth!.ExpiresAt <= DateTime.UtcNow.AddMinutes(20));

            // 2. Rotate refresh token -> succeeds and returns new pair
            var refreshResp = await client.PostAsJsonAsync("/api/Auth/refresh", new RefreshTokenRequestDto
            {
                RefreshToken = loginAuth.RefreshToken
            });
            refreshResp.EnsureSuccessStatusCode();
            var rotatedAuth = await refreshResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotEqual(loginAuth.RefreshToken, rotatedAuth!.RefreshToken);

            // 3. Replaying already-used refresh token -> 401 AND revokes all user sessions
            var reuseResp = await client.PostAsJsonAsync("/api/Auth/refresh", new RefreshTokenRequestDto
            {
                RefreshToken = loginAuth.RefreshToken
            });
            Assert.Equal(HttpStatusCode.Unauthorized, reuseResp.StatusCode);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", rotatedAuth.Token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/Dashboard/summary")).StatusCode);
            client.DefaultRequestHeaders.Authorization = null;

            // 4. Forgot-password returns generic 200 OK even for unknown emails, and dispatches token for real users
            var unknownForgot = await client.PostAsJsonAsync("/api/Auth/forgot-password", new ForgotPasswordDto
            {
                Email = "nobody@ems.com"
            });
            Assert.Equal(HttpStatusCode.OK, unknownForgot.StatusCode);
            Assert.Empty(sentEmails);

            var realForgot = await client.PostAsJsonAsync("/api/Auth/forgot-password", new ForgotPasswordDto
            {
                Email = "user1@ems.com"
            });
            Assert.Equal(HttpStatusCode.OK, realForgot.StatusCode);
            Assert.Single(sentEmails);

            var bodyLines = sentEmails[0].Body.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            var resetTokenLine = Array.Find(bodyLines, line => line.Length == 32 && line.All(char.IsLetterOrDigit));
            Assert.False(string.IsNullOrWhiteSpace(resetTokenLine));

            // 5. Reset-password rotates password and clears token (replay fails)
            var resetResp = await client.PostAsJsonAsync("/api/Auth/reset-password", new ResetPasswordDto
            {
                Email = "user1@ems.com",
                Token = resetTokenLine!,
                NewPassword = "ResetStrongPass#2026"
            });
            Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);

            var replayReset = await client.PostAsJsonAsync("/api/Auth/reset-password", new ResetPasswordDto
            {
                Email = "user1@ems.com",
                Token = resetTokenLine!,
                NewPassword = "AnotherStrongPass#2026"
            });
            Assert.Equal(HttpStatusCode.BadRequest, replayReset.StatusCode);

            var newLoginResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "user1",
                Password = "ResetStrongPass#2026"
            });
            Assert.Equal(HttpStatusCode.OK, newLoginResp.StatusCode);
        }

        [Fact]
        public async Task AuditLogs_PagedEndpoint_FiltersByTableActionAndSearch()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var createDept = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto
            {
                Name = "AuditPagedDept",
                Description = "Created to verify server-side audit paging"
            });
            createDept.EnsureSuccessStatusCode();

            var pagedResp = await _client.GetAsync("/api/AuditLogs/paged?page=1&pageSize=5&tableName=Department&action=Added&search=AuditPagedDept");
            pagedResp.EnsureSuccessStatusCode();

            var paged = await pagedResp.Content.ReadFromJsonAsync<PagedResult<AuditLogDto>>();
            Assert.NotNull(paged);
            Assert.True(paged!.TotalCount >= 1);
            Assert.NotEmpty(paged.Items);
            Assert.All(paged.Items, l =>
            {
                Assert.Equal("Department", l.TableName);
                Assert.Equal("Added", l.Action);
                Assert.Equal("admin", l.UserName);
            });

            var userToken = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userToken);
            var forbidden = await _client.GetAsync("/api/AuditLogs/paged");
            Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        }

        [Fact]
        public async Task TwoFactorAuthentication_SetupLoginRecovery_AndAdminReset_Work()
        {
            using var mfaFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["RateLimiting:AuthPermitLimit"] = "30"
                    });
                });
            });
            using var client = mfaFactory.CreateClient();

            // 1. Register and login as a dedicated employee test user
            var registerResp = await client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "mfauser",
                Email = "mfauser@ems.com",
                Password = "MfaStrongPass#2026",
                FullName = "MFA Test User"
            });
            registerResp.EnsureSuccessStatusCode();

            var loginResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "mfauser",
                Password = "MfaStrongPass#2026"
            });
            loginResp.EnsureSuccessStatusCode();
            var initialAuth = await loginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.False(initialAuth!.RequiresTwoFactor);
            Assert.False(string.IsNullOrWhiteSpace(initialAuth.Token));

            // 2. Start 2FA setup & confirm with valid TOTP code
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", initialAuth.Token);
            var setupResp = await client.PostAsync("/api/Auth/2fa/setup", null);
            setupResp.EnsureSuccessStatusCode();
            var setup = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            Assert.NotNull(setup);
            Assert.StartsWith("otpauth://totp/", setup!.OtpAuthUri);

            var badEnableResp = await client.PostAsJsonAsync("/api/Auth/2fa/enable", new EnableTwoFactorDto { Code = "invalid" });
            Assert.Equal(HttpStatusCode.BadRequest, badEnableResp.StatusCode);

            var validCode = TotpHelper.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);
            var enableResp = await client.PostAsJsonAsync("/api/Auth/2fa/enable", new EnableTwoFactorDto { Code = validCode });
            enableResp.EnsureSuccessStatusCode();

            using var enableDoc = JsonDocument.Parse(await enableResp.Content.ReadAsStringAsync());
            var recoveryCodes = new List<string>();
            foreach (var elem in enableDoc.RootElement.GetProperty("recoveryCodes").EnumerateArray())
            {
                recoveryCodes.Add(elem.GetString()!);
            }
            Assert.Equal(8, recoveryCodes.Count);

            // 3. Password login now issues MFA challenge instead of session tokens
            client.DefaultRequestHeaders.Authorization = null;
            var mfaLoginResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "mfauser",
                Password = "MfaStrongPass#2026"
            });
            mfaLoginResp.EnsureSuccessStatusCode();
            var challenge = await mfaLoginResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.True(challenge!.RequiresTwoFactor);
            Assert.True(string.IsNullOrEmpty(challenge.Token));
            Assert.False(string.IsNullOrWhiteSpace(challenge.TwoFactorChallengeToken));

            // 4. Complete login using TOTP code; challenge token becomes single-use
            var totpNow = TotpHelper.ComputeCode(setup.Secret, DateTimeOffset.UtcNow);
            var verifyResp = await client.PostAsJsonAsync("/api/Auth/verify-2fa", new VerifyTwoFactorDto
            {
                ChallengeToken = challenge.TwoFactorChallengeToken!,
                Code = totpNow,
                IsRecoveryCode = false
            });
            verifyResp.EnsureSuccessStatusCode();
            var verifiedAuth = await verifyResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.False(string.IsNullOrWhiteSpace(verifiedAuth!.Token));

            var replayResp = await client.PostAsJsonAsync("/api/Auth/verify-2fa", new VerifyTwoFactorDto
            {
                ChallengeToken = challenge.TwoFactorChallengeToken!,
                Code = totpNow,
                IsRecoveryCode = false
            });
            Assert.Equal(HttpStatusCode.Unauthorized, replayResp.StatusCode);

            // 5. Complete a second login using a backup recovery code (consumes it from 8 -> 7)
            var secondChallengeResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "mfauser",
                Password = "MfaStrongPass#2026"
            });
            var secondChallenge = await secondChallengeResp.Content.ReadFromJsonAsync<AuthResponseDto>();

            var recoveryLoginResp = await client.PostAsJsonAsync("/api/Auth/verify-2fa", new VerifyTwoFactorDto
            {
                ChallengeToken = secondChallenge!.TwoFactorChallengeToken!,
                Code = recoveryCodes[0],
                IsRecoveryCode = true
            });
            recoveryLoginResp.EnsureSuccessStatusCode();
            var recoveryAuth = await recoveryLoginResp.Content.ReadFromJsonAsync<AuthResponseDto>();

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", recoveryAuth!.Token);
            var statusResp = await client.GetFromJsonAsync<TwoFactorStatusDto>("/api/Auth/2fa/status");
            Assert.True(statusResp!.Enabled);
            Assert.Equal(7, statusResp.RemainingRecoveryCodes);

            // Regenerate backup recovery codes -> invalidates previous codes, issues 8 new ones
            var regenResp = await client.PostAsJsonAsync("/api/Auth/2fa/recovery-codes/regenerate", new DisableTwoFactorDto
            {
                CurrentPassword = "MfaStrongPass#2026",
                Code = TotpHelper.ComputeCode(setup.Secret, DateTimeOffset.UtcNow)
            });
            regenResp.EnsureSuccessStatusCode();
            using var regenDoc = JsonDocument.Parse(await regenResp.Content.ReadAsStringAsync());
            var newCodes = new List<string>();
            foreach (var elem in regenDoc.RootElement.GetProperty("recoveryCodes").EnumerateArray())
            {
                newCodes.Add(elem.GetString()!);
            }
            Assert.Equal(8, newCodes.Count);
            Assert.DoesNotContain(recoveryCodes[1], newCodes);

            client.DefaultRequestHeaders.Authorization = null;
            var staleChallengeResp = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "mfauser",
                Password = "MfaStrongPass#2026"
            });
            var staleChallenge = await staleChallengeResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            var staleCodeTry = await client.PostAsJsonAsync("/api/Auth/verify-2fa", new VerifyTwoFactorDto
            {
                ChallengeToken = staleChallenge!.TwoFactorChallengeToken!,
                Code = recoveryCodes[1],
                IsRecoveryCode = true
            });
            Assert.Equal(HttpStatusCode.Unauthorized, staleCodeTry.StatusCode);

            var freshRecoveryTry = await client.PostAsJsonAsync("/api/Auth/verify-2fa", new VerifyTwoFactorDto
            {
                ChallengeToken = staleChallenge.TwoFactorChallengeToken!,
                Code = newCodes[0],
                IsRecoveryCode = true
            });
            freshRecoveryTry.EnsureSuccessStatusCode();

            // 6. Admin can reset 2FA for locked-out MFA users
            var adminToken = await LoginAsync("admin", "Admin123!", client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var resetResp = await client.PostAsync($"/api/Auth/users/{initialAuth.UserId}/reset-2fa", null);
            Assert.Equal(HttpStatusCode.NoContent, resetResp.StatusCode);

            client.DefaultRequestHeaders.Authorization = null;
            var postResetLogin = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "mfauser",
                Password = "MfaStrongPass#2026"
            });
            postResetLogin.EnsureSuccessStatusCode();
            var postResetAuth = await postResetLogin.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.False(postResetAuth!.RequiresTwoFactor);
            Assert.False(string.IsNullOrWhiteSpace(postResetAuth.Token));
        }

        [Fact]
        public async Task LeaveDecision_EmailNotification_AndApprovedIcsExport_EnforceStatusAndOwnership()
        {
            var sentEmails = new List<(string To, string Subject, string Body)>();
            using var emailFactory = _factory.WithWebHostBuilder(builder =>
            {
                builder.ConfigureServices(services =>
                {
                    services.AddSingleton<EMS.Application.Interfaces.Services.IEmailSender>(
                        new RecordingEmailSender(sentEmails));
                });
            });
            using var client = emailFactory.CreateClient();

            var adminToken = await LoginAsync("admin", "Admin123!", client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            var deptResp = await client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "CalendarDept" });
            deptResp.EnsureSuccessStatusCode();
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var desigResp = await client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "CalendarDesig" });
            desigResp.EnsureSuccessStatusCode();
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var emp1Resp = await client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Cal",
                LastName = "Owner",
                Email = "user1@ems.com",
                Phone = "555-2211",
                DateOfBirth = new DateTime(1993, 3, 3),
                Gender = "Male",
                DateOfJoining = new DateTime(2024, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 6000
            });
            emp1Resp.EnsureSuccessStatusCode();
            var emp1 = await emp1Resp.Content.ReadFromJsonAsync<EmployeeDto>();

            var emp2Resp = await client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Other",
                LastName = "Viewer",
                Email = "user2@ems.com",
                Phone = "555-2212",
                DateOfBirth = new DateTime(1994, 4, 4),
                Gender = "Female",
                DateOfJoining = new DateTime(2024, 2, 1),
                DepartmentId = dept.Id,
                DesignationId = desig.Id,
                Salary = 6100
            });
            emp2Resp.EnsureSuccessStatusCode();

            var user1Token = await LoginAsync("user1", "User123!", client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);

            var applyResp = await client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp1!.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 9, 14),
                EndDate = new DateTime(2027, 9, 15),
                TotalDays = 2,
                Reason = "Autumn break"
            });
            applyResp.EnsureSuccessStatusCode();
            var leave = await applyResp.Content.ReadFromJsonAsync<LeaveRequestDto>();

            // Pending leave cannot be exported as .ics
            var pendingIcsResp = await client.GetAsync($"/api/LeaveRequests/{leave!.Id}/ics");
            Assert.Equal(HttpStatusCode.BadRequest, pendingIcsResp.StatusCode);

            // Admin approves leave -> triggers notification email
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);
            var approveResp = await client.PutAsJsonAsync($"/api/LeaveRequests/{leave.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" });
            Assert.Equal(HttpStatusCode.NoContent, approveResp.StatusCode);

            Assert.Single(sentEmails);
            Assert.Equal("user1@ems.com", sentEmails[0].To);
            Assert.Contains("Approved", sentEmails[0].Subject);

            // Owner downloads .ics; another employee is forbidden
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);
            var ownerIcsResp = await client.GetAsync($"/api/LeaveRequests/{leave.Id}/ics");
            ownerIcsResp.EnsureSuccessStatusCode();
            Assert.Contains("text/calendar", ownerIcsResp.Content.Headers.ContentType?.ToString());
            var icsBody = await ownerIcsResp.Content.ReadAsStringAsync();
            Assert.Contains("BEGIN:VCALENDAR", icsBody);
            Assert.Contains("DTSTART;VALUE=DATE:20270914", icsBody);
            Assert.Contains("DTEND;VALUE=DATE:20270916", icsBody);

            var user2Token = await LoginAsync("user2", "User123!", client);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var otherIcsResp = await client.GetAsync($"/api/LeaveRequests/{leave.Id}/ics");
            Assert.Equal(HttpStatusCode.Forbidden, otherIcsResp.StatusCode);
        }

        [Fact]
        public async Task HealthEndpoints_ReportLiveAndDatabaseReadiness()
        {
            var liveResp = await _client.GetAsync("/health/live");
            liveResp.EnsureSuccessStatusCode();
            var liveJson = await liveResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Healthy", liveJson.GetProperty("status").GetString());

            var readyResp = await _client.GetAsync("/health/ready");
            readyResp.EnsureSuccessStatusCode();
            var readyJson = await readyResp.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Healthy", readyJson.GetProperty("status").GetString());
            Assert.Equal("database", readyJson.GetProperty("checks")[0].GetProperty("name").GetString());
            Assert.Equal("Healthy", readyJson.GetProperty("checks")[0].GetProperty("status").GetString());
        }

        [Fact]
        public async Task ManagerRole_ScopedToDepartment_And_CalendarAndNotificationsWork()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // Create two departments, a designation, and 3 employees (Manager A + Emp A in Dept A, Emp B in Dept B)
            var deptAResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Alpha Dept" });
            deptAResp.EnsureSuccessStatusCode();
            var deptA = await deptAResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var deptBResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Beta Dept" });
            deptBResp.EnsureSuccessStatusCode();
            var deptB = await deptBResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "Team Lead" });
            desigResp.EnsureSuccessStatusCode();
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var mgrEmpResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Maya",
                LastName = "Manager",
                Email = "mgra@ems.com",
                Phone = "555-3001",
                DateOfBirth = new DateTime(1990, 1, 10),
                Gender = "Female",
                DateOfJoining = new DateTime(2022, 1, 1),
                DepartmentId = deptA!.Id,
                DesignationId = desig!.Id,
                Salary = 9500
            });
            mgrEmpResp.EnsureSuccessStatusCode();
            var mgrEmp = await mgrEmpResp.Content.ReadFromJsonAsync<EmployeeDto>();

            var empAResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Alice",
                LastName = "DeptA",
                Email = "user1@ems.com",
                Phone = "555-3002",
                DateOfBirth = new DateTime(1993, 2, 10),
                Gender = "Female",
                DateOfJoining = new DateTime(2023, 1, 1),
                DepartmentId = deptA.Id,
                DesignationId = desig.Id,
                Salary = 7000
            });
            empAResp.EnsureSuccessStatusCode();
            var empA = await empAResp.Content.ReadFromJsonAsync<EmployeeDto>();

            var empBResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Bob",
                LastName = "DeptB",
                Email = "user2@ems.com",
                Phone = "555-3003",
                DateOfBirth = new DateTime(1993, 3, 10),
                Gender = "Male",
                DateOfJoining = new DateTime(2023, 2, 1),
                DepartmentId = deptB!.Id,
                DesignationId = desig.Id,
                Salary = 7100
            });
            empBResp.EnsureSuccessStatusCode();
            var empB = await empBResp.Content.ReadFromJsonAsync<EmployeeDto>();

            // Provision user as Employee, then promote via PUT /api/Auth/users/{id}/role -> Manager
            var createMgrResp = await _client.PostAsJsonAsync("/api/Auth/users", new AdminCreateUserDto
            {
                Username = "mgra",
                Email = "mgra@ems.com",
                Password = "MgrStrongPass#2026",
                FullName = "Maya Manager",
                RoleName = "Employee"
            });
            createMgrResp.EnsureSuccessStatusCode();
            using var createMgrDoc = JsonDocument.Parse(await createMgrResp.Content.ReadAsStringAsync());
            var mgrUserId = createMgrDoc.RootElement.GetProperty("userId").GetGuid();

            var promoteResp = await _client.PutAsJsonAsync($"/api/Auth/users/{mgrUserId}/role", new UpdateUserRoleDto
            {
                RoleName = "Manager"
            });
            Assert.Equal(HttpStatusCode.NoContent, promoteResp.StatusCode);

            // Employee A and Employee B submit leave requests
            var user1Token = await LoginAsync("user1", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);
            var leaveAResp = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = empA!.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 10, 5),
                EndDate = new DateTime(2027, 10, 6),
                TotalDays = 2,
                Reason = "Dept A break"
            });
            leaveAResp.EnsureSuccessStatusCode();
            var leaveA = await leaveAResp.Content.ReadFromJsonAsync<LeaveRequestDto>();

            var user2Token = await LoginAsync("user2", "User123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user2Token);
            var leaveBResp = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = empB!.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 10, 12),
                EndDate = new DateTime(2027, 10, 12),
                TotalDays = 1,
                Reason = "Dept B break"
            });
            leaveBResp.EnsureSuccessStatusCode();
            var leaveB = await leaveBResp.Content.ReadFromJsonAsync<LeaveRequestDto>();

            // Manager A logs in -> scoped to Dept A only
            var mgrToken = await LoginAsync("mgra", "MgrStrongPass#2026");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", mgrToken);

            var mgrSummary = await _client.GetFromJsonAsync<DashboardSummaryDto>("/api/Dashboard/summary");
            Assert.Equal(2, mgrSummary!.EmployeeCount);
            Assert.Equal(1, mgrSummary.PendingLeavesCount);

            var mgrEmps = await _client.GetFromJsonAsync<PagedResult<EmployeeDto>>("/api/Employees/paged?page=1&pageSize=10");
            Assert.Equal(2, mgrEmps!.TotalCount);
            Assert.DoesNotContain(mgrEmps.Items, e => e.Id == empB.Id);

            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/Employees/{empB.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/Auth/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync("/api/AuditLogs/paged")).StatusCode);

            // Manager A approves Dept A employee leave -> allowed; Dept B employee leave -> 403 Forbidden
            Assert.Equal(HttpStatusCode.NoContent, (await _client.PutAsJsonAsync($"/api/LeaveRequests/{leaveA!.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" })).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.PutAsJsonAsync($"/api/LeaveRequests/{leaveB!.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" })).StatusCode);

            // Manager A cannot approve own leave request (403 Forbidden)
            var mgrSelfLeaveResp = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = mgrEmp!.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 10, 20),
                EndDate = new DateTime(2027, 10, 20),
                TotalDays = 1,
                Reason = "Manager own leave"
            });
            mgrSelfLeaveResp.EnsureSuccessStatusCode();
            var mgrSelfLeave = await mgrSelfLeaveResp.Content.ReadFromJsonAsync<LeaveRequestDto>();
            Assert.Equal(HttpStatusCode.Forbidden, (await _client.PutAsJsonAsync($"/api/LeaveRequests/{mgrSelfLeave!.Id}/status", new UpdateLeaveStatusDto { Status = "Approved" })).StatusCode);

            // Manager A recent notifications include Dept A request, exclude Dept B request
            var mgrNotifs = await _client.GetFromJsonAsync<List<NotificationEventDto>>("/api/Notifications/recent");
            Assert.NotNull(mgrNotifs);
            Assert.Contains(mgrNotifs!, n => n.Type == "LeaveRequested" && n.Message.Contains("Alice DeptA"));
            Assert.DoesNotContain(mgrNotifs!, n => n.Message.Contains("Bob DeptB"));

            // Employee A sees LeaveDecision notification + approved Team Calendar item
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", user1Token);
            var user1Notifs = await _client.GetFromJsonAsync<List<NotificationEventDto>>("/api/Notifications/recent");
            Assert.Contains(user1Notifs!, n => n.Type == "LeaveDecision" && n.Title.Contains("Approved"));

            var calendar = await _client.GetFromJsonAsync<List<TeamLeaveCalendarItemDto>>("/api/LeaveRequests/calendar?year=2027&month=10");
            Assert.NotNull(calendar);
            Assert.Single(calendar!);
            Assert.Equal("Alice DeptA", calendar[0].EmployeeName);
        }

        [Fact]
        public async Task MultiTenancy_EnforcesStrictDataIsolation_AcrossOrganizations()
        {
            var defaultAdminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", defaultAdminToken);

            var defaultDeptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto
            {
                Name = "Engineering",
                Description = "Default Org Engineering"
            });
            defaultDeptResp.EnsureSuccessStatusCode();
            var defaultDept = await defaultDeptResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var defaultDesigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto
            {
                Name = "Staff Engineer",
                Description = "Default Org Role"
            });
            defaultDesigResp.EnsureSuccessStatusCode();
            var defaultDesig = await defaultDesigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var defaultEmpResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Default",
                LastName = "Worker",
                Email = "default.worker@ems.com",
                Phone = "555-0100",
                DateOfBirth = new DateTime(1992, 1, 1),
                Gender = "Other",
                DateOfJoining = new DateTime(2025, 1, 1),
                DepartmentId = defaultDept!.Id,
                DesignationId = defaultDesig!.Id,
                Salary = 6000
            });
            defaultEmpResp.EnsureSuccessStatusCode();
            var defaultEmp = await defaultEmpResp.Content.ReadFromJsonAsync<EmployeeDto>();

            // Register isolated tenant workspace "acme"
            _client.DefaultRequestHeaders.Authorization = null;
            var orgRegResp = await _client.PostAsJsonAsync("/api/Auth/register-organization", new RegisterOrganizationDto
            {
                OrganizationName = "Acme Corporation",
                OrganizationSlug = "acme",
                AdminUsername = "acmeadmin",
                AdminEmail = "admin@acme.com",
                Password = "AcmePassword#2026!",
                FullName = "Acme Admin"
            });
            orgRegResp.EnsureSuccessStatusCode();
            var acmeAuth = await orgRegResp.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotNull(acmeAuth);
            Assert.Equal("acme", acmeAuth!.OrganizationSlug);
            Assert.Equal("Admin", acmeAuth.Role);

            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acmeAuth.Token);

            // Acme sees 0 default-org departments/employees and receives 404 on cross-tenant direct ID access
            var acmeDepts = await _client.GetFromJsonAsync<List<DepartmentDto>>("/api/Departments");
            Assert.NotNull(acmeDepts);
            Assert.Empty(acmeDepts!);

            var acmeEmps = await _client.GetFromJsonAsync<List<EmployeeDto>>("/api/Employees");
            Assert.NotNull(acmeEmps);
            Assert.Empty(acmeEmps!);

            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/Departments/{defaultDept.Id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/Employees/{defaultEmp!.Id}")).StatusCode);

            // Acme can create an identically named "Engineering" department inside its own tenant scope
            var acmeEngResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto
            {
                Name = "Engineering",
                Description = "Acme Engineering"
            });
            Assert.Equal(HttpStatusCode.Created, acmeEngResp.StatusCode);

            var acmeOrgSummary = await _client.GetFromJsonAsync<OrganizationSummaryDto>("/api/Auth/organization");
            Assert.NotNull(acmeOrgSummary);
            Assert.Equal("acme", acmeOrgSummary!.Slug);
            Assert.Equal("Acme Corporation", acmeOrgSummary.Name);

            // Default admin credentials rejected when scoped to "acme" slug
            _client.DefaultRequestHeaders.Authorization = null;
            var crossTenantLogin = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "admin",
                Password = "Admin123!",
                OrganizationSlug = "acme"
            });
            Assert.Equal(HttpStatusCode.Unauthorized, crossTenantLogin.StatusCode);
        }

        [Fact]
        public async Task Holidays_WorkingDays_MonthlyTimesheet_And_Metrics_WorkEndToEnd()
        {
            var adminToken = await LoginAsync("admin", "Admin123!");
            _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminToken);

            // Metrics denied without Admin role; allowed for Admin
            using var anonClient = _factory.CreateClient();
            Assert.Equal(HttpStatusCode.Unauthorized, (await anonClient.GetAsync("/metrics")).StatusCode);

            await _client.PostAsJsonAsync("/api/Auth/register", new RegisterDto
            {
                Username = "metrics_emp",
                Email = "metrics.emp@ems.com",
                Password = "Password#2026!",
                FullName = "Metrics Emp"
            });
            var empToken = await LoginAsync("metrics_emp", "Password#2026!");
            using var empClient = _factory.CreateClient();
            empClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", empToken);
            Assert.Equal(HttpStatusCode.Forbidden, (await empClient.GetAsync("/metrics")).StatusCode);

            var deptResp = await _client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto { Name = "Operations" });
            deptResp.EnsureSuccessStatusCode();
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var desigResp = await _client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto { Name = "Coordinator" });
            desigResp.EnsureSuccessStatusCode();
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var empResp = await _client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Holiday",
                LastName = "Tester",
                Email = "holiday.tester@ems.com",
                Phone = "555-0200",
                DateOfBirth = new DateTime(1993, 2, 2),
                Gender = "Female",
                DateOfJoining = new DateTime(2025, 1, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 5000
            });
            empResp.EnsureSuccessStatusCode();
            var emp = await empResp.Content.ReadFromJsonAsync<EmployeeDto>();

            // Add Wednesday holiday in Aug 2027 (2027-08-18)
            var holidayResp = await _client.PostAsJsonAsync("/api/Holidays", new CreateHolidayDto
            {
                Name = "Midweek Founder Day",
                Date = new DateTime(2027, 8, 18, 0, 0, 0, DateTimeKind.Utc),
                IsRecurringAnnually = false,
                Description = "Paid founder holiday"
            });
            Assert.Equal(HttpStatusCode.Created, holidayResp.StatusCode);

            // Apply Mon..Fri (5 calendar days) -> working days exclude holiday => TotalDays = 4
            var leaveResp = await _client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp!.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 8, 16),
                EndDate = new DateTime(2027, 8, 20),
                TotalDays = 5,
                Reason = "Summer break"
            });
            leaveResp.EnsureSuccessStatusCode();
            var leave = await leaveResp.Content.ReadFromJsonAsync<LeaveRequestDto>();
            Assert.Equal(4m, leave!.TotalDays);

            // Record an 8-hour attendance shift on 2027-08-17 and export monthly timesheet CSV
            var attResp = await _client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto
            {
                EmployeeId = emp.Id,
                Date = new DateTime(2027, 8, 17),
                CheckInTime = new DateTime(2027, 8, 17, 9, 0, 0, DateTimeKind.Utc),
                Status = "Present",
                Remarks = "Shift"
            });
            attResp.EnsureSuccessStatusCode();
            var att = await attResp.Content.ReadFromJsonAsync<AttendanceDto>();
            var updateAttResp = await _client.PutAsJsonAsync($"/api/Attendance/{att!.Id}", new UpdateAttendanceDto
            {
                CheckOutTime = new DateTime(2027, 8, 17, 17, 0, 0, DateTimeKind.Utc),
                Status = "Present",
                Remarks = "Done"
            });
            Assert.Equal(HttpStatusCode.NoContent, updateAttResp.StatusCode);

            var csvResp = await _client.GetAsync("/api/Attendance/timesheet-export?year=2027&month=8");
            csvResp.EnsureSuccessStatusCode();
            var csvText = await csvResp.Content.ReadAsStringAsync();
            Assert.Contains("WorkingDaysInMonth", csvText);
            Assert.Contains("Holiday Tester,Operations,2027,08,21,1,0,0,0,8,0", csvText);

            var metricsText = await _client.GetStringAsync("/metrics");
            Assert.Contains("ems_http_requests_total", metricsText);
            Assert.Contains("ems_http_request_duration_seconds_count", metricsText);
        }

        [Fact]
        public async Task OidcSso_PkceFlow_ValidatesIdTokenAndAuthenticatesUser()
        {
            using var rsa = RSA.Create(2048);
            var rsaKey = new RsaSecurityKey(rsa) { KeyId = "oidc-test-key-1" };
            var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(rsaKey);
            jwk.Use = "sig";
            jwk.Alg = SecurityAlgorithms.RsaSha256;
            var jwksJson = JsonSerializer.Serialize(new
            {
                keys = new[]
                {
                    new
                    {
                        kty = jwk.Kty,
                        use = jwk.Use,
                        kid = jwk.Kid,
                        alg = jwk.Alg,
                        n = jwk.N,
                        e = jwk.E
                    }
                }
            });

            string? expectedChallenge = null;
            string? capturedNonce = null;

            var handler = new StubOidcHttpMessageHandler(req =>
            {
                var url = req.RequestUri!.ToString();
                if (url == "https://idp.test.local/.well-known/openid-configuration")
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new
                        {
                            issuer = "https://idp.test.local",
                            authorization_endpoint = "https://idp.test.local/authorize",
                            token_endpoint = "https://idp.test.local/token",
                            jwks_uri = "https://idp.test.local/jwks"
                        })
                    };
                }

                if (url == "https://idp.test.local/jwks")
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(jwksJson, Encoding.UTF8, "application/json")
                    };
                }

                if (url == "https://idp.test.local/token" && req.Method == HttpMethod.Post)
                {
                    var body = req.Content!.ReadAsStringAsync().GetAwaiter().GetResult();
                    var form = System.Web.HttpUtility.ParseQueryString(body);
                    var verifier = form["code_verifier"] ?? string.Empty;
                    var computedChallenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
                    Assert.Equal(expectedChallenge, computedChallenge);
                    Assert.Equal("auth-code-123", form["code"]);

                    var tokenHandler = new JwtSecurityTokenHandler();
                    var creds = new SigningCredentials(rsaKey, SecurityAlgorithms.RsaSha256);
                    var token = new JwtSecurityToken(
                        issuer: "https://idp.test.local",
                        audience: "ems-oidc-client",
                        claims: new[]
                        {
                            new Claim("nonce", capturedNonce ?? string.Empty),
                            new Claim("email", "sso.user@ems.com"),
                            new Claim("name", "SSO User")
                        },
                        notBefore: DateTime.UtcNow.AddMinutes(-1),
                        expires: DateTime.UtcNow.AddMinutes(5),
                        signingCredentials: creds);

                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = JsonContent.Create(new
                        {
                            id_token = tokenHandler.WriteToken(token),
                            token_type = "Bearer"
                        })
                    };
                }

                return new HttpResponseMessage(HttpStatusCode.NotFound);
            });

            var oidcDbPath = Path.Combine(Path.GetTempPath(), $"ems-oidc-{Guid.NewGuid():N}.db");
            try
            {
                using var oidcFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
                {
                    builder.UseEnvironment("Development");
                    builder.ConfigureAppConfiguration((_, config) =>
                    {
                        config.AddInMemoryCollection(new Dictionary<string, string?>
                        {
                            ["ConnectionStrings:DefaultConnection"] = $"Data Source={oidcDbPath}",
                            ["Jwt:Key"] = "Integration_Test_Jwt_Key_With_Minimum_32_Characters!",
                            ["Jwt:Issuer"] = "EMS_Issuer",
                            ["Jwt:Audience"] = "EMS_Audience",
                            ["Email:FrontendBaseUrl"] = "http://localhost",
                            ["Oidc:Enabled"] = "true",
                            ["Oidc:ProviderName"] = "Okta Test",
                            ["Oidc:Authority"] = "https://idp.test.local",
                            ["Oidc:ClientId"] = "ems-oidc-client",
                            ["Oidc:RedirectUri"] = "http://localhost/api/Auth/sso/callback",
                            ["Oidc:AutoProvisionUsers"] = "true"
                        });
                    });
                    builder.ConfigureServices(services =>
                    {
                        services.AddSingleton<IHttpClientFactory>(new StubOidcHttpClientFactory(handler));
                    });
                });

                using var client = oidcFactory.CreateClient(new WebApplicationFactoryClientOptions
                {
                    AllowAutoRedirect = false,
                    HandleCookies = true
                });

                var cfg = await client.GetFromJsonAsync<JsonElement>("/api/Auth/sso/config");
                Assert.True(cfg.GetProperty("enabled").GetBoolean());
                Assert.Equal("Okta Test", cfg.GetProperty("providerName").GetString());

                var loginResp = await client.GetAsync("/api/Auth/sso/login");
                Assert.Equal(HttpStatusCode.Redirect, loginResp.StatusCode);

                var idpRedirect = loginResp.Headers.Location!;
                var query = System.Web.HttpUtility.ParseQueryString(idpRedirect.Query);
                var state = query["state"]!;
                capturedNonce = query["nonce"]!;
                expectedChallenge = query["code_challenge"]!;
                Assert.Equal("S256", query["code_challenge_method"]);

                var callbackResp = await client.GetAsync($"/api/Auth/sso/callback?code=auth-code-123&state={Uri.EscapeDataString(state)}");
                Assert.Equal(HttpStatusCode.Redirect, callbackResp.StatusCode);
                Assert.Equal("http://localhost/dashboard", callbackResp.Headers.Location?.ToString());

                var session = await client.GetFromJsonAsync<JsonElement>("/api/Auth/session");
                Assert.True(session.GetProperty("authenticated").GetBoolean());
                Assert.Equal("Employee", session.GetProperty("role").GetString());
                Assert.Equal("default", session.GetProperty("organizationSlug").GetString());
            }
            finally
            {
                Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
                if (File.Exists(oidcDbPath))
                {
                    try { File.Delete(oidcDbPath); } catch { /* ignore cleanup lock */ }
                }
            }
        }

        private sealed class StubOidcHttpClientFactory : IHttpClientFactory
        {
            private readonly HttpMessageHandler _handler;
            public StubOidcHttpClientFactory(HttpMessageHandler handler) => _handler = handler;
            public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false);
        }

        private sealed class StubOidcHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
            public StubOidcHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                Task.FromResult(_responder(request));
        }

        private sealed class RecordingEmailSender : EMS.Application.Interfaces.Services.IEmailSender
        {
            private readonly List<(string To, string Subject, string Body)> _messages;

            public RecordingEmailSender(List<(string To, string Subject, string Body)> messages)
            {
                _messages = messages;
            }

            public Task SendAsync(string toEmail, string subject, string body, System.Threading.CancellationToken cancellationToken = default)
            {
                _messages.Add((toEmail, subject, body));
                return Task.CompletedTask;
            }
        }

        private async Task<string> LoginAsync(string username, string password, HttpClient? httpClient = null)
        {
            var resp = await (httpClient ?? _client).PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = username,
                Password = password
            });
            resp.EnsureSuccessStatusCode();
            var auth = await resp.Content.ReadFromJsonAsync<AuthResponseDto>();
            return auth!.Token ?? string.Empty;
        }

        public void Dispose()
        {
            _client.Dispose();
            _factory.Dispose();
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(_dbPath))
            {
                try { File.Delete(_dbPath); } catch { /* ignore temp cleanup lock */ }
            }
        }
    }
}
