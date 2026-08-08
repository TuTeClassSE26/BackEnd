using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Users;

public class TeacherProfile : SoftDeletableEntity
{
    public Guid TeacherId { get; set; } = Guid.NewGuid();

    public Guid UserId { get; set; }

    public string? Bio { get; set; }

    public bool IsVip { get; set; }

    public string? BankAccountNumber { get; set; }

    public string? BankName { get; set; }

    public string? BankAccountHolderName { get; set; }

    public User User { get; set; } = null!;

    public ICollection<ClassEntity> Classes { get; set; } = [];

    public ICollection<TeacherSubject> TeacherSubjects { get; set; } = [];

    public ICollection<SubjectRequest> SubjectRequests { get; set; } = [];

    public ICollection<QuestionBankItem> QuestionBankItems { get; set; } = [];

    public ICollection<Assignment> Assignments { get; set; } = [];

    public ICollection<Grade> Grades { get; set; } = [];
}
