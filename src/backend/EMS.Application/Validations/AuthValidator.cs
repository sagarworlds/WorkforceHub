using System;
using System.Collections.Generic;
using System.Linq;
using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    internal static class PasswordValidationRules
    {
        private static readonly HashSet<string> WeakPasswords = new(StringComparer.OrdinalIgnoreCase)
        {
            "Password1234!",
            "Admin123456!",
            "Welcome1234!",
            "Qwerty12345!"
        };

        public static IRuleBuilderOptions<T, string> ApplyStrongPasswordRules<T>(
            this IRuleBuilder<T, string> ruleBuilder,
            string fieldLabel = "Password")
        {
            return ruleBuilder
                .NotEmpty()
                .MinimumLength(12)
                .MaximumLength(200)
                .Matches("[A-Z]").WithMessage($"{fieldLabel} must contain at least one uppercase letter.")
                .Matches("[a-z]").WithMessage($"{fieldLabel} must contain at least one lowercase letter.")
                .Matches("[0-9]").WithMessage($"{fieldLabel} must contain at least one digit.")
                .Matches("[^a-zA-Z0-9]").WithMessage($"{fieldLabel} must contain at least one special character.")
                .Must(p => !WeakPasswords.Contains(p)).WithMessage($"{fieldLabel} is too common; choose a stronger password.");
        }
    }

    public class LoginDtoValidator : AbstractValidator<LoginDto>
    {
        public LoginDtoValidator()
        {
            RuleFor(x => x.Username).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
            RuleFor(x => x.OrganizationSlug).MaximumLength(100);
        }
    }

    public class RegisterDtoValidator : AbstractValidator<RegisterDto>
    {
        public RegisterDtoValidator()
        {
            RuleFor(x => x.Username)
                .NotEmpty()
                .MinimumLength(3)
                .MaximumLength(100)
                .Matches("^[a-zA-Z0-9._-]+$")
                .WithMessage("Username may only contain letters, numbers, dots, underscores, and hyphens.");

            RuleFor(x => x.Email)
                .NotEmpty()
                .EmailAddress()
                .MaximumLength(255);

            RuleFor(x => x.Password)
                .ApplyStrongPasswordRules("Password");

            RuleFor(x => x.FullName)
                .NotEmpty()
                .MaximumLength(150);

            RuleFor(x => x.InviteCode)
                .MaximumLength(128);

            RuleFor(x => x.OrganizationSlug)
                .MaximumLength(100);
        }
    }

    public class RegisterOrganizationDtoValidator : AbstractValidator<RegisterOrganizationDto>
    {
        public RegisterOrganizationDtoValidator()
        {
            RuleFor(x => x.OrganizationName)
                .NotEmpty()
                .MinimumLength(2)
                .MaximumLength(150);

            RuleFor(x => x.OrganizationSlug)
                .NotEmpty()
                .MinimumLength(2)
                .MaximumLength(100)
                .Matches("^[a-z0-9-]+$")
                .WithMessage("Organization slug may only contain lowercase letters, digits, and hyphens.");

            RuleFor(x => x.AdminUsername)
                .NotEmpty()
                .MinimumLength(3)
                .MaximumLength(100)
                .Matches("^[a-zA-Z0-9._-]+$")
                .WithMessage("Username may only contain letters, numbers, dots, underscores, and hyphens.");

            RuleFor(x => x.AdminEmail)
                .NotEmpty()
                .EmailAddress()
                .MaximumLength(255);

            RuleFor(x => x.Password)
                .ApplyStrongPasswordRules("Password");

            RuleFor(x => x.FullName)
                .NotEmpty()
                .MaximumLength(150);
        }
    }

    public class AdminCreateUserDtoValidator : AbstractValidator<AdminCreateUserDto>
    {
        private static readonly string[] AllowedRoles = { "Admin", "Manager", "Employee" };

        public AdminCreateUserDtoValidator()
        {
            RuleFor(x => x.Username)
                .NotEmpty()
                .MinimumLength(3)
                .MaximumLength(100)
                .Matches("^[a-zA-Z0-9._-]+$")
                .WithMessage("Username may only contain letters, numbers, dots, underscores, and hyphens.");

            RuleFor(x => x.Email)
                .NotEmpty()
                .EmailAddress()
                .MaximumLength(255);

            RuleFor(x => x.Password)
                .ApplyStrongPasswordRules("Password");

            RuleFor(x => x.FullName)
                .NotEmpty()
                .MaximumLength(150);

            RuleFor(x => x.RoleName)
                .NotEmpty()
                .Must(role => AllowedRoles.Contains(role))
                .WithMessage("RoleName must be 'Admin', 'Manager', or 'Employee'.");
        }
    }

    public class UpdateUserRoleDtoValidator : AbstractValidator<UpdateUserRoleDto>
    {
        private static readonly string[] AllowedRoles = { "Admin", "Manager", "Employee" };

        public UpdateUserRoleDtoValidator()
        {
            RuleFor(x => x.RoleName)
                .NotEmpty()
                .Must(role => AllowedRoles.Contains(role))
                .WithMessage("RoleName must be 'Admin', 'Manager', or 'Employee'.");
        }
    }

    public class ChangePasswordDtoValidator : AbstractValidator<ChangePasswordDto>
    {
        public ChangePasswordDtoValidator()
        {
            RuleFor(x => x.CurrentPassword)
                .NotEmpty()
                .MaximumLength(200);

            RuleFor(x => x.NewPassword)
                .ApplyStrongPasswordRules("New password")
                .NotEqual(x => x.CurrentPassword)
                .WithMessage("New password must be different from your current password.");
        }
    }

    public class ForgotPasswordDtoValidator : AbstractValidator<ForgotPasswordDto>
    {
        public ForgotPasswordDtoValidator()
        {
            RuleFor(x => x.Email)
                .NotEmpty()
                .EmailAddress()
                .MaximumLength(255);
        }
    }

    public class ResetPasswordDtoValidator : AbstractValidator<ResetPasswordDto>
    {
        public ResetPasswordDtoValidator()
        {
            RuleFor(x => x.Email)
                .NotEmpty()
                .EmailAddress()
                .MaximumLength(255);

            RuleFor(x => x.Token)
                .NotEmpty()
                .MaximumLength(128);

            RuleFor(x => x.NewPassword)
                .ApplyStrongPasswordRules("New password");
        }
    }

    public class VerifyTwoFactorDtoValidator : AbstractValidator<VerifyTwoFactorDto>
    {
        public VerifyTwoFactorDtoValidator()
        {
            RuleFor(x => x.ChallengeToken).NotEmpty().MaximumLength(128);
            RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        }
    }

    public class EnableTwoFactorDtoValidator : AbstractValidator<EnableTwoFactorDto>
    {
        public EnableTwoFactorDtoValidator()
        {
            RuleFor(x => x.Code).NotEmpty().MaximumLength(16);
        }
    }

    public class DisableTwoFactorDtoValidator : AbstractValidator<DisableTwoFactorDto>
    {
        public DisableTwoFactorDtoValidator()
        {
            RuleFor(x => x.CurrentPassword).NotEmpty().MaximumLength(200);
            RuleFor(x => x.Code).NotEmpty().MaximumLength(32);
        }
    }
}
