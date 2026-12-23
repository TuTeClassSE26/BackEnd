using FluentValidation;
using TuteClass.Application.Services.Materials.Models;
namespace TuteClass.Application.Services.Materials.Validators;
public sealed class MaterialTitleValidator : AbstractValidator<MaterialTitleInput>
{
    public MaterialTitleValidator()
    {
        RuleFor(x => x.Title).Must(title => title is not null && title.Trim().Length is >= 1 and <= 255 && !title.Trim().Any(char.IsControl))
            .WithMessage("Tên tài liệu phải từ 1 đến 255 ký tự.");
    }
}
public sealed class MaterialFilterValidator : AbstractValidator<MaterialFilterInput>
{
    public MaterialFilterValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100000);
        RuleFor(x => x.Search).MaximumLength(255);
        RuleFor(x => x.Kind).Must(kind => kind is null or "media" or "docs" or "links").WithMessage("Bộ lọc tài liệu không hợp lệ.");
    }
}
public sealed class MaterialLinkValidator : AbstractValidator<MaterialLinkInput>
{
    public MaterialLinkValidator(IValidator<MaterialTitleInput> titleValidator)
    {
        RuleFor(x => new MaterialTitleInput(x.Title)).SetValidator(titleValidator);
        RuleFor(x => x.Url).Must(url => url is not null && url.Trim().Length <= 500 &&
            Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme is "http" or "https") && string.IsNullOrEmpty(uri.UserInfo))
            .WithMessage("Link phải là địa chỉ HTTP hoặc HTTPS hợp lệ (tối đa 500 ký tự).");
    }
}
