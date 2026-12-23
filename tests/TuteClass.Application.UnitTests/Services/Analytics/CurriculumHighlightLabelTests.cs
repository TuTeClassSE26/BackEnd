using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Analytics.Models;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public class CurriculumHighlightLabelTests
{
    private static AssessmentItem Item(
        string assessmentId,
        string targetRef,
        string displayLabel) =>
        new(
            assessmentId,
            AssessmentDimension.KNOWLEDGE,
            targetRef,
            AssessmentStatus.EVALUATED,
            MasteryLabel.GOOD,
            null,
            null,
            0.9,
            5,
            displayLabel,
            [],
            [],
            []);

    [Fact]
    public void Lesson_IncludesChapterPrefix()
    {
        var chapter = Item(
            "CHAPTER:cd.ch01",
            "cd.ch01",
            "Chương 1: Đại số: Cần cải thiện");
        var lesson = Item(
            "LESSON:cd.ch01.b02",
            "cd.ch01.b02",
            "Bài 2: Phương trình bậc nhất hai ẩn: Tốt");

        var label = CurriculumHighlightLabel.ForKnowledgeNode(lesson, [chapter, lesson]);

        Assert.Equal("Chương 1 Bài 2: Phương trình bậc nhất hai ẩn", label);
    }

    [Fact]
    public void Knowledge_IncludesChapterAndLessonPrefix()
    {
        var chapter = Item(
            "CHAPTER:cd.ch01",
            "cd.ch01",
            "Chương 1: Đại số");
        var lesson = Item(
            "LESSON:cd.ch01.b01",
            "cd.ch01.b01",
            "Bài 1: Dạng bài phương trình");
        var knowledge = Item(
            "KNOWLEDGE:cd.ch01.b01.k03",
            "cd.ch01.b01.k03",
            "Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản.: Cần cải thiện");

        var label = CurriculumHighlightLabel.ForKnowledgeNode(
            knowledge, [chapter, lesson, knowledge]);

        Assert.Equal(
            "Chương 1 Bài 1: Dạng bài Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản.",
            label);
    }

    [Fact]
    public void Chapter_KeepsOwnLabel()
    {
        var chapter = Item(
            "CHAPTER:cd.ch03",
            "cd.ch03",
            "Chương 3: Căn thức: Tốt");

        var label = CurriculumHighlightLabel.ForKnowledgeNode(chapter, [chapter]);

        Assert.Equal("Chương 3: Căn thức", label);
    }
}
