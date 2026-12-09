using System;
using System.Linq;
using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class CreateLeaveRequestValidator : AbstractValidator<CreateLeaveRequestDto>
    {
        private static readonly string[] AllowedTypes = { "Casual", "Sick", "Earned", "Maternity", "Unpaid" };

        public CreateLeaveRequestValidator()
        {
            RuleFor(x => x.EmployeeId).NotEmpty();
            RuleFor(x => x.LeaveType)
                .NotEmpty()
                .MaximumLength(100)
                .Must(type => AllowedTypes.Any(t => t.Equals(type.Trim(), StringComparison.OrdinalIgnoreCase)))
                .WithMessage("LeaveType must be Casual, Sick, Earned, Maternity, or Unpaid.");
            RuleFor(x => x.StartDate).NotEmpty();
            RuleFor(x => x.EndDate)
                .NotEmpty()
                .Must((dto, endDate) => endDate.Date >= dto.StartDate.Date)
                .WithMessage("End date cannot be earlier than start date.");
            RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
        }
    }

    public class UpdateLeaveStatusValidator : AbstractValidator<UpdateLeaveStatusDto>
    {
        private static readonly string[] AllowedStatuses = { "Approved", "Rejected" };

        public UpdateLeaveStatusValidator()
        {
            RuleFor(x => x.Status)
                .NotEmpty()
                .Must(status => AllowedStatuses.Contains(status))
                .WithMessage("Status must be either 'Approved' or 'Rejected'.");
        }
    }
}
