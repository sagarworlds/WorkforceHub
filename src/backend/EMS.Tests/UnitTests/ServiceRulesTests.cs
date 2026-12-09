using System;
using System.Linq;
using System.Threading.Tasks;
using EMS.Application.DTOs;
using EMS.Application.Exceptions;
using EMS.Application.Services;
using EMS.Domain.Entities;
using EMS.Infrastructure.Persistence;
using EMS.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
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
