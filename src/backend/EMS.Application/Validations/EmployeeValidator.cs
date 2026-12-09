using System;
using System.Linq;
using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class CreateEmployeeValidator : AbstractValidator<CreateEmployeeDto>
    {
        public CreateEmployeeValidator()
        {
            RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
            RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
            RuleFor(x => x.Phone).NotEmpty().MaximumLength(20);
            RuleFor(x => x.DateOfBirth).LessThan(_ => DateTime.UtcNow.Date);
            RuleFor(x => x.Gender).NotEmpty().MaximumLength(50);
            RuleFor(x => x.DateOfJoining).NotEmpty();
            RuleFor(x => x.DepartmentId).NotEmpty();
            RuleFor(x => x.DesignationId).NotEmpty();
            RuleFor(x => x.Salary).GreaterThan(0);
            RuleFor(x => x.Address).MaximumLength(500);
        }
    }

    public class UpdateEmployeeValidator : AbstractValidator<UpdateEmployeeDto>
    {
        private static readonly string[] AllowedStatuses = { "Active", "Inactive", "Terminated" };

        public UpdateEmployeeValidator()
        {
            RuleFor(x => x.FirstName).NotEmpty().MaximumLength(100);
            RuleFor(x => x.LastName).NotEmpty().MaximumLength(100);
            RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(255);
            RuleFor(x => x.Phone).NotEmpty().MaximumLength(20);
            RuleFor(x => x.DateOfBirth).LessThan(_ => DateTime.UtcNow.Date);
            RuleFor(x => x.Gender).NotEmpty().MaximumLength(50);
            RuleFor(x => x.DateOfJoining).NotEmpty();
            RuleFor(x => x.DepartmentId).NotEmpty();
            RuleFor(x => x.DesignationId).NotEmpty();
            RuleFor(x => x.Salary).GreaterThan(0);
            RuleFor(x => x.Address).MaximumLength(500);
            RuleFor(x => x.Status)
                .NotEmpty()
                .Must(s => AllowedStatuses.Contains(s))
                .WithMessage("Status must be Active, Inactive, or Terminated.");
        }
    }
}
