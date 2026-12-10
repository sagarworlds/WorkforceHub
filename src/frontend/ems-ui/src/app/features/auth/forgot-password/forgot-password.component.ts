import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { FormBuilder, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AuthService } from '../../../core/services/auth.service';

@Component({
  selector: 'app-forgot-password',
  standalone: true,
  imports: [CommonModule, ReactiveFormsModule, RouterLink],
  template: `
    <div class="login-container">
      <div class="login-card">
        <h2>Forgot Password</h2>
        <p style="color: var(--text-muted); font-size: 0.9rem; margin-bottom: 1.25rem;">
          Enter your work email address to receive a password reset token.
        </p>

        <form [formGroup]="form" (ngSubmit)="onSubmit()">
          <div class="form-group">
            <label for="email">Work Email</label>
            <input id="email" type="email" formControlName="email" placeholder="you@company.com" autocomplete="email">
            <div *ngIf="form.get('email')?.invalid && form.get('email')?.touched" class="error-msg">
              Enter a valid email address.
            </div>
          </div>

          <p *ngIf="errorMessage" class="error">{{ errorMessage }}</p>
          <p *ngIf="successMessage" class="success">{{ successMessage }}</p>

          <button type="submit" [disabled]="isLoading">
            {{ isLoading ? 'Sending...' : 'Send Reset Token' }}
          </button>
        </form>

        <p class="auth-switch">
          Already have a token? <a routerLink="/reset-password">Reset password</a> &middot;
          <a routerLink="/login">Back to Login</a>
        </p>
      </div>
    </div>
  `,
  styleUrls: ['../login/login.component.scss']
})
export class ForgotPasswordComponent implements OnInit {
  private fb = inject(FormBuilder);
  private authService = inject(AuthService);
  private router = inject(Router);

  form!: FormGroup;
  isLoading = false;
  errorMessage = '';
  successMessage = '';

  ngOnInit(): void {
    if (this.authService.isAuthenticated()) {
      this.router.navigate(['/dashboard']);
      return;
    }

    this.form = this.fb.group({
      email: ['', [Validators.required, Validators.email, Validators.maxLength(255)]]
    });
  }

  onSubmit(): void {
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }

    this.isLoading = true;
    this.errorMessage = '';
    this.successMessage = '';

    this.authService.forgotPassword(this.form.value.email).subscribe({
      next: (res) => {
        this.isLoading = false;
        this.successMessage = res.message;
      },
      error: (err) => {
        this.isLoading = false;
        this.errorMessage = err?.error?.detail || 'Unable to process request.';
      }
    });
  }
}
