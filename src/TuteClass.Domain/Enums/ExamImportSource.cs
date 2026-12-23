namespace TuteClass.Domain.Enums;

public enum ExamImportSource
{
    File = 0,
    AiGenerate = 1,
    /// <summary>A draft made from an assignment of the teacher's bank, edited like an imported exam before publishing.</summary>
    Bank = 2
}
