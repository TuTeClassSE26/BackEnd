using TuteClass.Application.Common.Exceptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public sealed record AssignmentMatrixRow(
    Guid KnowledgeNodeId,
    int Recognize,
    int Understand,
    int Apply,
    int Mcq,
    int TrueFalse,
    int Essay,
    string? RequirementText = null,
    int ApplyHigh = 0);

public sealed record AssignmentQuestionSlot(
    string Topic,
    string QuestionType,
    string Difficulty,
    Guid KnowledgeNodeId,
    CognitiveLevel CognitiveLevel,
    string? Chapter = null,
    string? Lesson = null);

/// <summary>Chapter and lesson names of a knowledge node, sent with each slot to the AI.</summary>
public sealed record AssignmentKnowledgePlace(string? Chapter, string? Lesson);

public sealed record AssignmentMatrixPlan(
    int McqCount,
    int TrueFalseCount,
    int EssayCount,
    int QuestionCount,
    double Easy,
    double Medium,
    double Hard,
    IReadOnlyList<AssignmentQuestionSlot> QuestionPlan);

public static class AssignmentMatrixPlanner
{
    public const int MaxQuestions = 50;

    public static IReadOnlyList<AssignmentMatrixRow> ActiveRows(IReadOnlyList<AssignmentMatrixRow>? rows)
    {
        if (rows is null || rows.Count == 0)
        {
            throw new BadRequestException("Phải chọn ít nhất một nội dung kiến thức.", "INVALID_TOPICS");
        }

        var active = new List<AssignmentMatrixRow>();
        var seen = new HashSet<Guid>();
        foreach (var row in rows)
        {
            if (row.KnowledgeNodeId == Guid.Empty)
            {
                throw new BadRequestException("Mã kiến thức không hợp lệ.", "INVALID_TOPICS");
            }

            if (!seen.Add(row.KnowledgeNodeId))
            {
                throw new BadRequestException("Mỗi nội dung kiến thức chỉ được xuất hiện một lần.", "INVALID_MATRIX");
            }

            if (row.Recognize < 0 || row.Understand < 0 || row.Apply < 0 || row.ApplyHigh < 0
                || row.Mcq < 0 || row.TrueFalse < 0 || row.Essay < 0)
            {
                throw new BadRequestException("Số câu không được âm.", "INVALID_MATRIX");
            }

            var levelCount = row.Recognize + row.Understand + row.Apply + row.ApplyHigh;
            var typeCount = row.Mcq + row.TrueFalse + row.Essay;
            if (levelCount == 0 && typeCount == 0)
            {
                continue;
            }

            if (levelCount != typeCount)
            {
                throw new BadRequestException(
                    "Số câu theo mức độ phải bằng số câu theo dạng ở từng nội dung kiến thức.",
                    "INVALID_MATRIX");
            }

            active.Add(row);
        }

        var total = active.Sum(row => row.Mcq + row.TrueFalse + row.Essay);
        if (total is < 1 or > MaxQuestions)
        {
            throw new BadRequestException("Tổng số câu phải từ 1 đến 50.", "INVALID_QUESTION_COUNTS");
        }

        return active;
    }

    public static AssignmentMatrixPlan Build(
        IReadOnlyList<AssignmentMatrixRow> rows,
        IReadOnlyDictionary<Guid, string> topicByNodeId,
        IReadOnlyDictionary<Guid, AssignmentKnowledgePlace>? placeByNodeId = null)
    {
        var slots = new List<AssignmentQuestionSlot>();
        foreach (var row in rows)
        {
            if (!topicByNodeId.TryGetValue(row.KnowledgeNodeId, out var catalogTopic) || string.IsNullOrWhiteSpace(catalogTopic))
            {
                throw new BadRequestException(
                    "Kiến thức đã chọn không cùng môn, khối hoặc bộ sách của lớp.",
                    "INVALID_TOPICS");
            }

            var topic = string.IsNullOrWhiteSpace(row.RequirementText)
                ? catalogTopic
                : row.RequirementText.Trim();
            var place = placeByNodeId is not null && placeByNodeId.TryGetValue(row.KnowledgeNodeId, out var found)
                ? found
                : null;

            var types = Repeat("mcq", row.Mcq)
                .Concat(Repeat("true_false", row.TrueFalse))
                .Concat(Repeat("essay", row.Essay));
            var levels = RepeatLevel(CognitiveLevel.Recognize, row.Recognize)
                .Concat(RepeatLevel(CognitiveLevel.Understand, row.Understand))
                .Concat(RepeatLevel(CognitiveLevel.Apply, row.Apply))
                .Concat(RepeatLevel(CognitiveLevel.ApplyHigh, row.ApplyHigh));
            foreach (var pair in types.Zip(levels))
            {
                slots.Add(new AssignmentQuestionSlot(
                    topic,
                    pair.First,
                    QuestionTagPlan.ToDifficulty(pair.Second),
                    row.KnowledgeNodeId,
                    pair.Second,
                    place?.Chapter,
                    place?.Lesson));
            }
        }

        var total = slots.Count;
        var recognize = rows.Sum(row => row.Recognize);
        var understand = rows.Sum(row => row.Understand);
        var easy = recognize / (double)total;
        var medium = understand / (double)total;
        // The AI distribution knows easy / medium / hard: Vận dụng cao counts in hard; each planned slot says
        // "very_hard" itself.
        var hard = 1d - easy - medium;
        if (hard < 0 && hard > -1e-9)
        {
            hard = 0;
        }

        return new AssignmentMatrixPlan(
            rows.Sum(row => row.Mcq),
            rows.Sum(row => row.TrueFalse),
            rows.Sum(row => row.Essay),
            total,
            easy,
            medium,
            hard,
            slots);
    }

    private static IEnumerable<string> Repeat(string value, int count) => Enumerable.Repeat(value, count);

    private static IEnumerable<CognitiveLevel> RepeatLevel(CognitiveLevel value, int count) =>
        Enumerable.Repeat(value, count);
}
