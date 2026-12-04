namespace TuteClass.Domain.Enums;

/// <summary>Mức độ tư duy của câu (4 mức của CT GDPT 2018 và ma trận đề): nhận biết, thông hiểu, vận dụng, vận dụng cao.</summary>
public enum CognitiveLevel
{
    Recognize = 1,
    Understand = 2,
    Apply = 3,

    /// <summary>Vận dụng cao: nhiều bước hoặc cách giải không theo mẫu (vấn đề phức hợp, không quen thuộc).</summary>
    ApplyHigh = 4
}

public static class CognitiveLevelExtensions
{
    /// <summary>
    /// The student assessment reports three groups (Nhận biết / Thông hiểu / Vận dụng): Vận dụng cao counts in
    /// Vận dụng there, so dashboards, popups and AI insight contracts keep their shape.
    /// </summary>
    public static CognitiveLevel ToAssessmentGroup(this CognitiveLevel level) =>
        level == CognitiveLevel.ApplyHigh ? CognitiveLevel.Apply : level;
}
