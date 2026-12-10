import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { of } from 'rxjs';
import { LeaveListComponent } from './leave-list.component';
import { LeaveService, LeaveRequest } from '../leave.service';
import { EmployeeService } from '../../employees/employee.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';

describe('LeaveListComponent', () => {
  const sampleLeaves: LeaveRequest[] = [
    {
      id: 'leave-1',
      employeeId: 'emp-1',
      employeeName: 'John Doe',
      leaveType: 'Casual',
      startDate: '2026-09-01T00:00:00Z',
      endDate: '2026-09-02T00:00:00Z',
      totalDays: 2,
      reason: 'Vacation',
      status: 'Pending',
      approvedByUserId: null,
      approvalDate: null
    },
    {
      id: 'leave-2',
      employeeId: 'admin-emp',
      employeeName: 'System Admin',
      leaveType: 'Sick',
      startDate: '2026-09-10T00:00:00Z',
      endDate: '2026-09-10T00:00:00Z',
      totalDays: 1,
      reason: 'Checkup',
      status: 'Pending',
      approvedByUserId: null,
      approvalDate: null
    },
    {
      id: 'leave-3',
      employeeId: 'emp-1',
      employeeName: 'John Doe',
      leaveType: 'Earned',
      startDate: '2026-08-01T00:00:00Z',
      endDate: '2026-08-02T00:00:00Z',
      totalDays: 2,
      reason: 'Family',
      status: 'Approved',
      approvedByUserId: 'admin-user',
      approvalDate: '2026-07-28T00:00:00Z'
    }
  ];

  it('defaults Admin to Pending Queue and exposes Admin self-service My Requests tab', async () => {
    const mockLeaveService = {
      getAll: () => of(sampleLeaves),
      getPaged: (_page: number, _pageSize: number, employeeId?: string, status?: string) => {
        let items = sampleLeaves;
        if (employeeId) items = items.filter(l => l.employeeId === employeeId);
        if (status) items = items.filter(l => l.status === status);
        return of({ items, totalCount: items.length, page: 1, pageSize: 10, totalPages: 1 });
      },
      getPendingCount: () => of({ count: sampleLeaves.filter(l => l.status === 'Pending').length }),
      getByEmployee: () => of([]),
      getBalances: () => of([
        { leaveType: 'Casual', year: 2026, annualAllowance: 12, usedDays: 0, pendingDays: 1, remainingDays: 11 }
      ]),
      exportCsv: () => of(new Blob(['Employee,LeaveType\n'])),
      updateLeaveStatus: () => of(undefined),
      deleteLeave: () => of(undefined)
    };

    const mockEmployeeService = {
      getEmployees: () => of([]),
      getMe: () => of({
        id: 'admin-emp',
        firstName: 'System',
        lastName: 'Admin',
        email: 'admin@ems.com',
        phone: '111',
        dateOfBirth: '1990-01-01',
        gender: 'Other',
        dateOfJoining: '2020-01-01',
        departmentId: 'd1',
        designationId: 'g1',
        salary: 9000,
        address: null,
        status: 'Active',
        isActive: true,
        departmentName: 'IT',
        designationName: 'Admin'
      })
    };

    await TestBed.configureTestingModule({
      imports: [LeaveListComponent],
      providers: [
        provideRouter([]),
        { provide: LeaveService, useValue: mockLeaveService },
        { provide: EmployeeService, useValue: mockEmployeeService },
        { provide: AuthService, useValue: { isAdmin: () => true } },
        ToastService
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(LeaveListComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const comp = fixture.componentInstance;
    expect(comp.adminTab).toBe('queue');
    expect(comp.pendingQueueCount).toBe(2);
    expect(comp.records.map(r => r.id)).toEqual(['leave-1', 'leave-2']);

    comp.switchAdminTab('mine');
    expect(comp.records.map(r => r.id)).toEqual(['leave-2']);
    expect(comp.canCancel(sampleLeaves[1])).toBe(true);
  });
});
