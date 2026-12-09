import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { AuditLogListComponent } from './audit-log-list.component';
import { AuditLogService, AuditLog } from '../audit-log.service';

describe('AuditLogListComponent', () => {
  const sampleLogs: AuditLog[] = [
    {
      id: 'log-1',
      userId: 'u1',
      userName: 'admin',
      action: 'Added',
      tableName: 'Employee',
      recordId: 'emp-1',
      oldValue: null,
      newValue: '{"FirstName":"John"}',
      timestamp: '2026-12-09T10:00:00Z',
      ipAddress: '127.0.0.1'
    },
    {
      id: 'log-2',
      userId: 'u1',
      userName: 'admin',
      action: 'Modified',
      tableName: 'LeaveRequest',
      recordId: 'leave-1',
      oldValue: '{"Status":"Pending"}',
      newValue: '{"Status":"Approved"}',
      timestamp: '2026-12-09T11:00:00Z',
      ipAddress: '127.0.0.1'
    }
  ];

  it('filters audit logs by table/action and inspects payload', async () => {
    await TestBed.configureTestingModule({
      imports: [AuditLogListComponent],
      providers: [
        { provide: AuditLogService, useValue: { getLogs: () => of(sampleLogs) } }
      ]
    }).compileComponents();

    const fixture = TestBed.createComponent(AuditLogListComponent);
    fixture.detectChanges();
    await fixture.whenStable();

    const comp = fixture.componentInstance;
    expect(comp.filteredLogs.length).toBe(2);

    comp.tableFilter = 'LeaveRequest';
    comp.actionFilter = 'Modified';
    comp.onFilterChange();
    expect(comp.filteredLogs.map(l => l.id)).toEqual(['log-2']);

    comp.inspect(sampleLogs[1]);
    expect(comp.inspectedLog?.id).toBe('log-2');
    expect(comp.formatJson(sampleLogs[1].newValue)).toContain('"Status": "Approved"');
  });
});
