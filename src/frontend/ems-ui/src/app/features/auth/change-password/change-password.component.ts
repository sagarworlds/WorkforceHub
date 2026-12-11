import { Component, OnInit, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { AbstractControl, FormBuilder, FormGroup, FormsModule, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { catchError, of } from 'rxjs';
import { encode } from 'uqr';
import { UserService } from '../../users/user.service';
import { AuthService, TwoFactorSetupResponse } from '../../../core/services/auth.service';
import { ToastService } from '../../../core/services/toast.service';
import { strongPasswordValidator, STRONG_PASSWORD_HINT } from '../../../core/validators/password.validator';

@Component({
  selector: 'app-change-password',
  standalone: true,
  imports: [CommonModule, FormsModule, ReactiveFormsModule],
  templateUrl: './change-password.component.html'
})
export class ChangePasswordComponent implements OnInit {
  private fb = inject(FormBuilder);
  private userService = inject(UserService);
  private authService = inject(AuthService);
  private toastService = inject(ToastService);
  private router = inject(Router);

  passwordForm!: FormGroup;
  isSubmitting = false;
  errorMessage = '';
  isForcedRotation = false;
  readonly passwordHint = STRONG_PASSWORD_HINT;

  // Two-Factor Authentication state
  twoFactorEnabled = false;
  remainingRecoveryCodes = 0;
  mfaSetup: TwoFactorSetupResponse | null = null;
  qrSize = 0;
  qrPath = '';
  enableCode = '';
  recoveryCodes: string[] = [];
  disablePassword = '';
  disableCode = '';
  mfaError = '';
  isMfaBusy = false;

  ngOnInit(): void {
    this.isForcedRotation = this.authService.mustChangePassword();
    this.passwordForm = this.fb.group({
      currentPassword: ['', [Validators.required]],
      newPassword: ['', [Validators.required, strongPasswordValidator()]],
      confirmNewPassword: ['', [Validators.required]]
    }, { validators: this.matchPasswords });

    this.loadTwoFactorStatus();
  }

  private matchPasswords(group: AbstractControl): ValidationErrors | null {
    const next = group.get('newPassword')?.value;
    const confirm = group.get('confirmNewPassword')?.value;
    return next && confirm && next !== confirm ? { mismatch: true } : null;
  }

  onSubmit(): void {
    if (this.passwordForm.invalid) {
      this.passwordForm.markAllAsTouched();
      return;
    }

    this.isSubmitting = true;
    this.errorMessage = '';
    const { currentPassword, newPassword } = this.passwordForm.value;

    this.userService.changePassword({ currentPassword, newPassword }).subscribe({
      next: () => {
        this.isSubmitting = false;
        this.passwordForm.reset();
        this.authService.clearSession();
        this.toastService.showSuccess('Password updated! Please sign in again with your new password.');
        this.router.navigate(['/login']);
      },
      error: (err) => {
        this.isSubmitting = false;
        this.errorMessage = err?.error?.detail || 'Failed to update password.';
      }
    });
  }

  loadTwoFactorStatus(): void {
    this.authService
      .getTwoFactorStatus()
      .pipe(catchError(() => of(null)))
      .subscribe(status => {
        if (status) {
          this.twoFactorEnabled = status.enabled;
          this.remainingRecoveryCodes = status.remainingRecoveryCodes;
        }
      });
  }

  startTwoFactorSetup(): void {
    if (this.isMfaBusy) return;
    this.isMfaBusy = true;
    this.mfaError = '';
    this.recoveryCodes = [];
    this.authService.setupTwoFactor().subscribe({
      next: (setup) => {
        this.isMfaBusy = false;
        this.mfaSetup = setup;
        const qr = this.buildQrSvgPath(setup.otpAuthUri);
        this.qrSize = qr.size;
        this.qrPath = qr.path;
        this.enableCode = '';
      },
      error: (err) => {
        this.isMfaBusy = false;
        this.mfaError = err?.error?.detail || 'Failed to start two-factor setup.';
      }
    });
  }

  confirmEnableTwoFactor(): void {
    if (this.isMfaBusy || !this.enableCode.trim()) return;
    this.isMfaBusy = true;
    this.mfaError = '';
    this.authService.enableTwoFactor(this.enableCode.trim()).subscribe({
      next: (res) => {
        this.isMfaBusy = false;
        this.twoFactorEnabled = true;
        this.mfaSetup = null;
        this.qrPath = '';
        this.qrSize = 0;
        this.enableCode = '';
        this.recoveryCodes = res.recoveryCodes;
        this.remainingRecoveryCodes = res.recoveryCodes.length;
        this.toastService.showSuccess('Two-factor authentication is now enabled.');
      },
      error: (err) => {
        this.isMfaBusy = false;
        this.mfaError = err?.error?.detail || 'Verification code invalid.';
      }
    });
  }

  confirmDisableTwoFactor(): void {
    if (this.isMfaBusy || !this.disablePassword || !this.disableCode.trim()) return;
    this.isMfaBusy = true;
    this.mfaError = '';
    this.authService.disableTwoFactor(this.disablePassword, this.disableCode.trim()).subscribe({
      next: () => {
        this.isMfaBusy = false;
        this.twoFactorEnabled = false;
        this.recoveryCodes = [];
        this.remainingRecoveryCodes = 0;
        this.disablePassword = '';
        this.disableCode = '';
        this.toastService.showSuccess('Two-factor authentication has been disabled.');
      },
      error: (err) => {
        this.isMfaBusy = false;
        this.mfaError = err?.error?.detail || 'Unable to disable two-factor authentication.';
      }
    });
  }

  confirmRegenerateRecoveryCodes(): void {
    if (this.isMfaBusy || !this.disablePassword || !this.disableCode.trim()) return;
    this.isMfaBusy = true;
    this.mfaError = '';
    this.authService.regenerateRecoveryCodes(this.disablePassword, this.disableCode.trim()).subscribe({
      next: (res) => {
        this.isMfaBusy = false;
        this.recoveryCodes = res.recoveryCodes;
        this.remainingRecoveryCodes = res.recoveryCodes.length;
        this.disablePassword = '';
        this.disableCode = '';
        this.toastService.showSuccess('New backup recovery codes generated. Previous codes are now invalid.');
      },
      error: (err) => {
        this.isMfaBusy = false;
        this.mfaError = err?.error?.detail || 'Unable to regenerate backup recovery codes.';
      }
    });
  }

  private buildQrSvgPath(uri: string): { size: number; path: string } {
    const qr = encode(uri, { ecc: 'M', border: 2 });
    const parts: string[] = [];
    for (let y = 0; y < qr.size; y++) {
      for (let x = 0; x < qr.size; x++) {
        if (qr.data[y][x]) {
          parts.push(`M${x} ${y}h1v1h-1z`);
        }
      }
    }
    return { size: qr.size, path: parts.join('') };
  }

  isFieldInvalid(fieldName: string): boolean {
    const field = this.passwordForm.get(fieldName);
    return !!(field && field.invalid && (field.dirty || field.touched));
  }
}
