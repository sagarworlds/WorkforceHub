using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class LoginDtoValidator : AbstractValidator<LoginDto>
    {
        public LoginDtoValidator()
        {
            RuleFor(x => x.Username).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Password).NotEmpty().MaximumLength(200);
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
                .NotEmpty()
                .MinimumLength(6)
                .MaximumLength(200);

            RuleFor(x => x.FullName)
                .NotEmpty()
                .MaximumLength(150);
        }
    }

    public class AdminCreateUserDtoValidator : AbstractValidator<AdminCreateUserDto>
    {
        private static readonly string[] AllowedRoles = { "Admin", "Employee" };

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
                .NotEmpty()
                .MinimumLength(6)
                .MaximumLength(200);

            RuleFor(x => x.FullName)
                .NotEmpty()
                .MaximumLength(150);

            RuleFor(x => x.RoleName)
                .NotEmpty()
                .Must(role => AllowedRoles.Contains(role))
                .WithMessage("RoleName must be either 'Admin' or 'Employee'.");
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
                .NotEmpty()
                .MinimumLength(6)
                .MaximumLength(200)
                .NotEqual(x => x.CurrentPassword)
                .WithMessage("New password must be different from your current password.");
        }
    }
}
