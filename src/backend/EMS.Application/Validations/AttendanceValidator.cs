using System;
using System.Linq;
using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class CreateAttendanceValidator : AbstractValidator<CreateAttendanceDto>
    {
        private static readonly string[] AllowedStatuses = { "Present", "Absent", "Late", "HalfDay" };

        public CreateAttendanceValidator()
        {
            RuleFor(x => x.EmployeeId).NotEmpty();
            RuleFor(x => x.Status)
                .Must(s => string.IsNullOrWhiteSpace(s) || AllowedStatuses.Contains(s))
                .WithMessage("Status must be Present, Absent, Late, or HalfDay.");
            RuleFor(x => x.Remarks).MaximumLength(500);
        }
    }

    public class UpdateAttendanceValidator : AbstractValidator<UpdateAttendanceDto>
    {
        private static readonly string[] AllowedStatuses = { "Present", "Absent", "Late", "HalfDay" };

        public UpdateAttendanceValidator()
        {
            RuleFor(x => x.Status)
                .Must(s => string.IsNullOrWhiteSpace(s) || AllowedStatuses.Contains(s))
                .WithMessage("Status must be Present, Absent, Late, or HalfDay.");
            RuleFor(x => x.Remarks).MaximumLength(500);
        }
    }
}
