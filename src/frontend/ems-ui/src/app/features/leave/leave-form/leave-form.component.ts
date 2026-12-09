import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, Validators, ReactiveFormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { catchError, forkJoin, of } from 'rxjs';
import { LeaveService, CreateLeaveRequest, LeaveBalance } from '../leave.service';
import { EmployeeService, Employee } from '../../employees/employee.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';

@Component({
  selector: 'app-leave-form',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, RouterLink],
  templateUrl: './leave-form.component.html',
  styleUrls: ['./leave-form.component.scss']
})
export class LeaveFormComponent implements OnInit {
  private fb = inject(FormBuilder);
  private leaveService = inject(LeaveService);
  private employeeService = inject(EmployeeService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  leaveForm!: FormGroup;
  employees: Employee[] = [];
  currentEmployee: Employee | null = null;
  balances: LeaveBalance[] = [];
  isAdmin = false;
  isLoading = false;
  isSubmitting = false;
  errorMessage = '';

  ngOnInit(): void {
    this.isAdmin = this.authService.isAdmin();
    this.initForm();

    this.leaveForm.get('employeeId')?.valueChanges.subscribe((empId: string) => {
      if (empId) {
        this.loadBalances(empId);
      } else {
        this.balances = [];
      }
    });

    if (this.isAdmin) {
      this.loadAllEmployees();
    } else {
      this.loadSelfEmployee();
    }
  }

  get selectedTypeBalance(): LeaveBalance | null {
    const selectedType = this.leaveForm?.get('leaveType')?.value;
    if (!selectedType) return null;
    return this.balances.find(b => b.leaveType === selectedType) ?? null;
  }

  private initForm(): void {
    this.leaveForm = this.fb.group({
      employeeId: ['', [Validators.required]],
      leaveType: ['', [Validators.required]],
      startDate: ['', [Validators.required]],
      endDate: ['', [Validators.required]],
      reason: ['', [Validators.required, Validators.maxLength(500)]]
    });
  }

  private loadAllEmployees(): void {
    this.isLoading = true;
    forkJoin({
      emps: this.employeeService.getEmployees(),
      self: this.employeeService.getMe().pipe(catchError(() => of(null)))
    }).subscribe({
      next: ({ emps, self }) => {
        this.employees = emps;
        this.currentEmployee = self;
        if (self) {
          this.leaveForm.patchValue({ employeeId: self.id });
        }
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Failed to load employee options', err);
        this.errorMessage = err?.error?.detail || 'Failed to load employee profiles.';
        this.isLoading = false;
      }
    });
  }

  private loadSelfEmployee(): void {
    this.isLoading = true;
    this.employeeService.getMe().subscribe({
      next: (emp) => {
        this.currentEmployee = emp;
        this.leaveForm.patchValue({ employeeId: emp.id });
        this.isLoading = false;
      },
      error: (err) => {
        console.error('Failed to load profile', err);
        this.errorMessage = err?.error?.detail || 'Failed to load your employee profile details.';
        this.isLoading = false;
      }
    });
  }

  private loadBalances(employeeId: string): void {
    this.leaveService.getBalances(employeeId).pipe(catchError(() => of([]))).subscribe({
      next: (data) => {
        this.balances = data;
      }
    });
  }

  onSubmit(): void {
    if (this.leaveForm.invalid) {
      this.leaveForm.markAllAsTouched();
      return;
    }

    this.isSubmitting = true;
    this.errorMessage = '';
    const formValue = this.leaveForm.value;

    const start = new Date(formValue.startDate);
    const end = new Date(formValue.endDate);

    if (end.getTime() < start.getTime()) {
      this.errorMessage = 'End date cannot be earlier than start date.';
      this.isSubmitting = false;
      return;
    }

    const diffTime = Math.abs(end.getTime() - start.getTime());
    const totalDays = Math.ceil(diffTime / (1000 * 60 * 60 * 24)) + 1;

    const payload: CreateLeaveRequest = {
      employeeId: formValue.employeeId,
      leaveType: formValue.leaveType,
      startDate: start.toISOString(),
      endDate: end.toISOString(),
      totalDays,
      reason: formValue.reason
    };

    this.leaveService.applyLeave(payload).subscribe({
      next: () => {
        this.isSubmitting = false;
        this.toastService.showSuccess('Leave request submitted.');
        this.router.navigate(['/leave']);
      },
      error: (err) => {
        console.error('Failed to submit leave request', err);
        this.errorMessage = err?.error?.detail || 'Failed to submit leave request. Please check values.';
        this.isSubmitting = false;
      }
    });
  }

  isFieldInvalid(fieldName: string): boolean {
    const field = this.leaveForm.get(fieldName);
    return !!(field && field.invalid && (field.dirty || field.touched));
  }
}
