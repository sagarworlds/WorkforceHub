import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AbstractControl, FormBuilder, FormGroup, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';
import { strongPasswordValidator, STRONG_PASSWORD_HINT } from '../../../core/validators/password.validator';

@Component({
  selector: 'app-reset-password',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, RouterLink],
  template: `
    <div class="login-container">
      <div class="login-card">
        <h2>Reset Password</h2>
        <form [formGroup]="form" (ngSubmit)="onSubmit()">
          <div class="form-group">
            <label for="email">Work Email</label>
            <input id="email" type="email" formControlName="email" placeholder="you@company.com" autocomplete="email">
            <div *ngIf="isFieldInvalid('email')" class="error-msg">Enter a valid email address.</div>
          </div>

          <div class="form-group">
            <label for="token">Reset Token</label>
            <input id="token" type="text" formControlName="token" placeholder="Paste your reset token" autocomplete="off">
            <div *ngIf="isFieldInvalid('token')" class="error-msg">Reset token is required.</div>
          </div>

          <div class="form-group">
            <label for="newPassword">New Password</label>
            <input id="newPassword" type="password" formControlName="newPassword" autocomplete="new-password">
            <div *ngIf="isFieldInvalid('newPassword')" class="error-msg">{{ passwordHint }}</div>
          </div>

          <div class="form-group">
            <label for="confirmPassword">Confirm New Password</label>
            <input id="confirmPassword" type="password" formControlName="confirmPassword" autocomplete="new-password">
            <div *ngIf="form.errors?.['mismatch'] && form.get('confirmPassword')?.touched" class="error-msg">
              Passwords do not match.
            </div>
          </div>

          <p *ngIf="errorMessage" class="error">{{ errorMessage }}</p>
          <p *ngIf="successMessage" class="success">{{ successMessage }}</p>

          <button type="submit" [disabled]="isLoading">
            {{ isLoading ? 'Resetting...' : 'Reset Password' }}
          </button>
        </form>

        <p class="auth-switch">
          <a routerLink="/login">Back to Login</a>
        </p>
      </div>
    </div>
  `,
  styleUrls: ['../login/login.component.scss']
})
export class ResetPasswordComponent implements OnInit {
  private fb = inject(FormBuilder);
  private authService = inject(AuthService);
  private route = inject(ActivatedRoute);
  private router = inject(Router);

  form!: FormGroup;
  isLoading = false;
  errorMessage = '';
  successMessage = '';
  readonly passwordHint = STRONG_PASSWORD_HINT;

  ngOnInit(): void {
    const email = this.route.snapshot.queryParamMap.get('email') ?? '';
    const token = this.route.snapshot.queryParamMap.get('token') ?? '';

    this.form = this.fb.group({
      email: [email, [Validators.required, Validators.email, Validators.maxLength(255)]],
      token: [token, [Validators.required, Validators.maxLength(128)]],
      newPassword: ['', [Validators.required, strongPasswordValidator()]],
      confirmPassword: ['', [Validators.required]]
    }, { validators: this.matchPasswords });
  }

  private matchPasswords(group: AbstractControl): ValidationErrors | null {
    const p1 = group.get('newPassword')?.value;
    const p2 = group.get('confirmPassword')?.value;
    return p1 && p2 && p1 !== p2 ? { mismatch: true } : null;
  }

  isFieldInvalid(name: string): boolean {
    const field = this.form.get(name);
    return !!(field && field.invalid && (field.dirty || field.touched));
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isLoading = true;
    this.errorMessage = '';
    this.successMessage = '';

    const { email, token, newPassword } = this.form.value;
    this.authService.resetPassword({ email, token, newPassword }).subscribe({
      next: (res) => {
        this.isLoading = false;
        this.successMessage = res.message;
        setTimeout(() => this.router.navigate(['/login']), 1200);
      },
      error: (err) => {
        this.isLoading = false;
        this.errorMessage = err?.error?.detail || 'Reset failed. Check your email and token.';
      }
    });
  }
}
