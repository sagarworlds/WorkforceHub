import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';

export const STRONG_PASSWORD_HINT =
  'At least 12 characters including uppercase, lowercase, number, and symbol.';

export function strongPasswordValidator(): ValidatorFn {
  return (control: AbstractControl): ValidationErrors | null => {
    const value = control.value as string | null | undefined;
    if (!value) {
      return null;
    }

    const hasUpper = /[A-Z]/.test(value);
    const hasLower = /[a-z]/.test(value);
    const hasDigit = /[0-9]/.test(value);
    const hasSpecial = /[^a-zA-Z0-9]/.test(value);

    if (value.length < 12 || value.length > 200 || !hasUpper || !hasLower || !hasDigit || !hasSpecial) {
      return { weakPassword: true };
    }

    return null;
  };
}
