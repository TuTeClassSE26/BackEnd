namespace TuteClass.Domain.Enums;

public enum OutboxMessageStatus
{
    Pending = 1,
    Publishing = 2,
    Published = 3,
    Failed = 4
}
