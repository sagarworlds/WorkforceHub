using FluentValidation;
using EMS.Application.DTOs;

namespace EMS.Application.Validations
{
    public class CreateHolidayDtoValidator : AbstractValidator<CreateHolidayDto>
    {
        public CreateHolidayDtoValidator()
        {
            RuleFor(x => x.Name).NotEmpty().MaximumLength(150);
            RuleFor(x => x.Date).NotEmpty();
            RuleFor(x => x.Description).MaximumLength(500);
        }
    }
}
