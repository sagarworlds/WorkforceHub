import { CommonModule } from '@angular/common';
import { Component, OnInit, inject } from '@angular/core';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import {
  STRONG_PASSWORD_HINT,
  strongPasswordValidator,
} from '../../../core/validators/password.validator';

@Component({
  selector: 'app-register-organization',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, RouterLink],
  templateUrl: './register-organization.component.html',
  styleUrls: ['../login/login.component.scss'],
})
export class RegisterOrganizationComponent implements OnInit {
  private fb = inject(FormBuilder);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  orgForm!: FormGroup;
  errorMessage = '';
  isLoading = false;
  readonly passwordHint = STRONG_PASSWORD_HINT;

  ngOnInit(): void {
    if (this.authService.isAuthenticated()) {
      this.router.navigate(['/dashboard']);
      return;
    }

    this.orgForm = this.fb.group({
      organizationName: ['', [Validators.required, Validators.maxLength(150)]],
      organizationSlug: [
        '',
        [
          Validators.required,
          Validators.minLength(2),
          Validators.maxLength(80),
          Validators.pattern(/^[a-z0-9-]+$/),
        ],
      ],
      fullName: ['', [Validators.required, Validators.maxLength(150)]],
      adminEmail: ['', [Validators.required, Validators.email, Validators.maxLength(255)]],
      adminUsername: [
        '',
        [
          Validators.required,
          Validators.minLength(3),
          Validators.maxLength(100),
          Validators.pattern(/^[a-zA-Z0-9._-]+$/),
        ],
      ],
      password: ['', [Validators.required, strongPasswordValidator()]],
    });
  }

  onOrganizationNameInput(): void {
    const slugCtrl = this.orgForm.get('organizationSlug');
    const orgName = String(this.orgForm.get('organizationName')?.value ?? '');
    if (slugCtrl && !slugCtrl.dirty) {
      const suggested = orgName
        .toLowerCase()
        .trim()
        .replace(/[^a-z0-9]+/g, '-')
        .replace(/^-+|-+$/g, '')
        .slice(0, 80);
      slugCtrl.setValue(suggested, { emitEvent: false });
    }
  }

  onSubmit(): void {
    if (this.orgForm.invalid || this.isLoading) {
      this.orgForm.markAllAsTouched();
      return;
    }

    this.isLoading = true;
    this.errorMessage = '';

    const val = this.orgForm.value;
    this.authService
      .registerOrganization({
        organizationName: String(val.organizationName).trim(),
        organizationSlug: String(val.organizationSlug).trim().toLowerCase(),
        fullName: String(val.fullName).trim(),
        adminEmail: String(val.adminEmail).trim(),
        adminUsername: String(val.adminUsername).trim(),
        password: String(val.password),
      })
      .subscribe({
        next: (res) => {
          this.isLoading = false;
          this.toastService.showSuccess(
            `Workspace "${res.organizationName || res.organizationSlug}" created.`,
          );
          this.router.navigate(['/dashboard']);
        },
        error: (err) => {
          this.isLoading = false;
          this.errorMessage =
            err?.error?.detail || 'Failed to register organization. Please check the fields.';
        },
      });
  }

  isFieldInvalid(fieldName: string): boolean {
    const field = this.orgForm.get(fieldName);
    return !!(field && field.invalid && (field.dirty || field.touched));
  }
}
