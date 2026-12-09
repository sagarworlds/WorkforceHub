using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

        private async Task<string> LoginAsync(string username, string password)
        {
            var resp = await _client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = username,
                Password = password
            });
            resp.EnsureSuccessStatusCode();
            var auth = await resp.Content.ReadFromJsonAsync<AuthResponseDto>();
            return auth!.Token;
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
