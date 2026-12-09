using System.Linq;
using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class CreateLeaveRequestValidator : AbstractValidator<CreateLeaveRequestDto>
    {
        public CreateLeaveRequestValidator()
        {
            RuleFor(x => x.EmployeeId).NotEmpty();
            RuleFor(x => x.LeaveType).NotEmpty().MaximumLength(100);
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
