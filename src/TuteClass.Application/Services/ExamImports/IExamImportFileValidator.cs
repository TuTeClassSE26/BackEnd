namespace TuteClass.Application.Services.ExamImports;

public interface IExamImportFileValidator
{
    void Validate(Stream stream, string fileName, string contentType, long length);
}
