using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules;

public interface ISchedulePatternGenerator
{
    IReadOnlyList<ScheduleOccurrence> Generate(GeneratePatternOccurrencesInput input);
}
