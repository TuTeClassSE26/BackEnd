namespace TuteClass.Application.Services.Assignments.Validators;

public interface IExamImportFileValidator
{
    void Validate(Stream stream, string fileName, string contentType, long length);
}
