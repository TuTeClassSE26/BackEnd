using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Subjects;

public class Subject : SoftDeletableEntity
{
    public Guid SubjectId { get; set; } = Guid.NewGuid();

    public string SubjectName { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Status { get; set; } = string.Empty;

    public Guid? CreatedByUserId { get; set; }

    public ICollection<ClassEntity> Classes { get; set; } = [];

    public ICollection<TeacherSubject> TeacherSubjects { get; set; } = [];

    public ICollection<Topic> Topics { get; set; } = [];

    public ICollection<SubjectRequest> ApprovedSubjectRequests { get; set; } = [];

    public ICollection<QuestionBankItem> QuestionBankItems { get; set; } = [];
}
