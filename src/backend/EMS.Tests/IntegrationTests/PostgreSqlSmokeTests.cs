using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace EMS.Tests.IntegrationTests
{
    public class PostgreSqlSmokeTests
    {
        [Fact]
        public async Task PostgreSqlProvider_FullApiCrudAuditAndMfa_Works_WhenConfigured()
        {
            var connString = Environment.GetEnvironmentVariable("EMS_TEST_POSTGRES_CONNECTION");
            if (string.IsNullOrWhiteSpace(connString))
            {
                // Run in CI via postgres:17-alpine service container (or locally by setting EMS_TEST_POSTGRES_CONNECTION)
                return;
            }

            AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

            // Ensure a clean schema in an isolated schema/database reset if running repeatedly
            await using (var rawConn = new NpgsqlConnection(connString))
            {
                await rawConn.OpenAsync();
                await using var cmd = rawConn.CreateCommand();
                cmd.CommandText = "DROP SCHEMA public CASCADE; CREATE SCHEMA public;";
                await cmd.ExecuteNonQueryAsync();
            }

            using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.ConfigureAppConfiguration((_, config) =>
                {
                    config.AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Database:Provider"] = "PostgreSQL",
                        ["ConnectionStrings:DefaultConnection"] = connString,
                        ["Jwt:Key"] = "Postgres_Smoke_Test_Jwt_Key_With_32_Plus_Chars!",
                        ["Jwt:Issuer"] = "EMS_Issuer",
                        ["Jwt:Audience"] = "EMS_Audience",
                        ["RateLimiting:AuthPermitLimit"] = "50"
                    });
                });
            });

            using var client = factory.CreateClient();

            // 1. Admin login + Department + Designation + Employee creation
            var adminLogin = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "admin",
                Password = "Admin123!"
            });
            adminLogin.EnsureSuccessStatusCode();
            var adminAuth = await adminLogin.Content.ReadFromJsonAsync<AuthResponseDto>();
            Assert.NotNull(adminAuth?.Token);

            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", adminAuth!.Token);

            var deptResp = await client.PostAsJsonAsync("/api/Departments", new CreateDepartmentDto
            {
                Name = "PG Cloud Engineering",
                Description = "PostgreSQL verification department"
            });
            deptResp.EnsureSuccessStatusCode();
            var dept = await deptResp.Content.ReadFromJsonAsync<DepartmentDto>();

            var desigResp = await client.PostAsJsonAsync("/api/Designations", new CreateDesignationDto
            {
                Name = "Database Architect",
                Description = "Npgsql schema designer"
            });
            desigResp.EnsureSuccessStatusCode();
            var desig = await desigResp.Content.ReadFromJsonAsync<DesignationDto>();

            var empResp = await client.PostAsJsonAsync("/api/Employees", new CreateEmployeeDto
            {
                FirstName = "Postgres",
                LastName = "Tester",
                Email = "user1@ems.com",
                Phone = "555-7777",
                DateOfBirth = new DateTime(1992, 5, 10),
                Gender = "Other",
                DateOfJoining = new DateTime(2025, 2, 1),
                DepartmentId = dept!.Id,
                DesignationId = desig!.Id,
                Salary = 8200
            });
            empResp.EnsureSuccessStatusCode();
            var emp = await empResp.Content.ReadFromJsonAsync<EmployeeDto>();

            // 2. Server-side pagination queries against PostgreSQL (Employees + AuditLogs)
            var empPage = await client.GetFromJsonAsync<PagedResult<EmployeeDto>>("/api/Employees/paged?page=1&pageSize=10&search=Postgres");
            Assert.NotNull(empPage);
            Assert.Equal(1, empPage!.TotalCount);

            var auditPage = await client.GetFromJsonAsync<PagedResult<AuditLogDto>>("/api/AuditLogs/paged?page=1&pageSize=10&tableName=Employee&action=Added&search=admin");
            Assert.NotNull(auditPage);
            Assert.True(auditPage!.TotalCount >= 1);

            // 3. Employee clock-in, leave application, and MFA enrollment on PostgreSQL
            var userLogin = await client.PostAsJsonAsync("/api/Auth/login", new LoginDto
            {
                Username = "user1",
                Password = "User123!"
            });
            userLogin.EnsureSuccessStatusCode();
            var userAuth = await userLogin.Content.ReadFromJsonAsync<AuthResponseDto>();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", userAuth!.Token);

            var attResp = await client.PostAsJsonAsync("/api/Attendance", new CreateAttendanceDto
            {
                EmployeeId = emp!.Id,
                Remarks = "PG smoke shift"
            });
            attResp.EnsureSuccessStatusCode();

            var leaveResp = await client.PostAsJsonAsync("/api/LeaveRequests", new CreateLeaveRequestDto
            {
                EmployeeId = emp.Id,
                LeaveType = "Casual",
                StartDate = new DateTime(2027, 8, 2),
                EndDate = new DateTime(2027, 8, 3),
                TotalDays = 2,
                Reason = "PG verification"
            });
            leaveResp.EnsureSuccessStatusCode();

            var setupResp = await client.PostAsync("/api/Auth/2fa/setup", null);
            setupResp.EnsureSuccessStatusCode();
            var setup = await setupResp.Content.ReadFromJsonAsync<TwoFactorSetupDto>();
            var totp = TotpHelper.ComputeCode(setup!.Secret, DateTimeOffset.UtcNow);
            var enableResp = await client.PostAsJsonAsync("/api/Auth/2fa/enable", new EnableTwoFactorDto { Code = totp });
            Assert.Equal(HttpStatusCode.OK, enableResp.StatusCode);

            // 4. Health readiness probe confirms PostgreSQL connectivity
            var readyResp = await client.GetAsync("/health/ready");
            Assert.Equal(HttpStatusCode.OK, readyResp.StatusCode);
        }
    }
}
