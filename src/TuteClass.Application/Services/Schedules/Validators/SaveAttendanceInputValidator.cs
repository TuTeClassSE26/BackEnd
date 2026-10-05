using FluentValidation;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules.Validators;

public sealed class SaveAttendanceInputValidator : AbstractValidator<SaveAttendanceInput>
{
    public SaveAttendanceInputValidator()
    {
        RuleFor(input => input.Students).NotNull().NotEmpty();
        RuleForEach(input => input.Students).Must(student =>
            student is not null && student.Status is null or "Present" or "Absent");
        RuleFor(input => input.Students).Must(students =>
            students is not null && students.All(student => student is not null) &&
            students.Select(student => student.StudentId).Distinct().Count() == students.Count);
    }
}
