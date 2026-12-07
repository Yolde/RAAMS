using FluentValidation;

namespace RAAMS.Application.Actions.Validators;

public class CloseActionValidator : AbstractValidator<CloseActionDto>
{
    public CloseActionValidator()
    {
        RuleFor(x => x.Comments).MaximumLength(500);
    }
}
