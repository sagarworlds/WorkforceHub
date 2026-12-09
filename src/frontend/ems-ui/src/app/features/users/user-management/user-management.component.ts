import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, FormsModule, ReactiveFormsModule, Validators } from '@angular/forms';
import { UserService, UserSummary } from '../user.service';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { PaginationComponent } from '../../../shared/components/pagination/pagination.component';
import { strongPasswordValidator, STRONG_PASSWORD_HINT } from '../../../core/validators/password.validator';

@Component({
  selector: 'app-user-management',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule, PaginationComponent],
  templateUrl: './user-management.component.html'
})
export class UserManagementComponent implements OnInit {
  private userService = inject(UserService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private fb = inject(FormBuilder);

  users: UserSummary[] = [];
  searchTerm = '';
  roleFilter = '';
  currentPage = 1;
  readonly pageSize = 10;

  isLoading = false;
  isCreating = false;
  showCreateForm = false;
  errorMessage = '';
  currentUserId: string | null = null;
  readonly passwordHint = STRONG_PASSWORD_HINT;

  createUserForm!: FormGroup;

  ngOnInit(): void {
    this.currentUserId = this.authService.getUserId();
    this.createUserForm = this.fb.group({
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      username: ['', [Validators.required, Validators.minLength(3), Validators.maxLength(100), Validators.pattern(/^[a-zA-Z0-9._-]+$/)]],
      email: ['', [Validators.required, Validators.email, Validators.maxLength(255)]],
      password: ['', [Validators.required, strongPasswordValidator()]],
      roleName: ['Employee', [Validators.required]]
    });
    this.loadUsers();
  }

  get filteredUsers(): UserSummary[] {
    const query = this.searchTerm.trim().toLowerCase();
    return this.users.filter(u => {
      const matchesRole = !this.roleFilter || u.role === this.roleFilter;
      const matchesQuery = !query ||
        u.userName.toLowerCase().includes(query) ||
        u.email.toLowerCase().includes(query) ||
        u.fullName.toLowerCase().includes(query) ||
        (u.linkedEmployeeName?.toLowerCase().includes(query) ?? false);
      return matchesRole && matchesQuery;
    });
  }

  get pagedUsers(): UserSummary[] {
    const start = (this.currentPage - 1) * this.pageSize;
    return this.filteredUsers.slice(start, start + this.pageSize);
  }

  loadUsers(): void {
    this.isLoading = true;
    this.errorMessage = '';
    this.userService.getUsers().subscribe({
      next: (data) => {
        this.users = data;
        this.isLoading = false;
      },
      error: (err) => {
        this.errorMessage = err?.error?.detail || 'Failed to load user accounts.';
        this.isLoading = false;
      }
    });
  }

  onFilterChange(): void {
    this.currentPage = 1;
  }

  toggleCreateForm(): void {
    this.showCreateForm = !this.showCreateForm;
    if (!this.showCreateForm) {
      this.createUserForm.reset({ roleName: 'Employee' });
    }
  }

  onCreateUser(): void {
    if (this.createUserForm.invalid) {
      this.createUserForm.markAllAsTouched();
      return;
    }

    this.isCreating = true;
    this.userService.createUser(this.createUserForm.value).subscribe({
      next: (res) => {
        this.isCreating = false;
        this.showCreateForm = false;
        this.createUserForm.reset({ roleName: 'Employee' });
        this.toastService.showSuccess(`User '${res.userName}' (${res.role}) created.`);
        this.loadUsers();
      },
      error: (err) => {
        this.isCreating = false;
        this.toastService.showError(err?.error?.detail || 'Failed to create user account.');
      }
    });
  }

  toggleStatus(user: UserSummary): void {
    const nextActive = !user.isActive;
    this.userService.updateUserStatus(user.id, nextActive).subscribe({
      next: () => {
        user.isActive = nextActive;
        this.toastService.showSuccess(`User '${user.userName}' marked ${nextActive ? 'Active' : 'Inactive'}.`);
      },
      error: (err) => {
        this.toastService.showError(err?.error?.detail || 'Failed to update user status.');
      }
    });
  }

  isFieldInvalid(fieldName: string): boolean {
    const field = this.createUserForm.get(fieldName);
    return !!(field && field.invalid && (field.dirty || field.touched));
  }
}
