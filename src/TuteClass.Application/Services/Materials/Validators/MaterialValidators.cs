using FluentValidation;
using TuteClass.Application.Services.Materials.Models;
namespace TuteClass.Application.Services.Materials.Validators;
public sealed class MaterialTitleValidator : AbstractValidator<MaterialTitleInput>
{
    public MaterialTitleValidator()
    {
        RuleFor(x => x.Title).Must(title => title is not null && title.Trim().Length is >= 1 and <= 255 && !title.Trim().Any(char.IsControl))
            .WithMessage("T?n t?i li?u ph?i t? 1 ??n 255 k? t?.");
    }
}
public sealed class MaterialFilterValidator : AbstractValidator<MaterialFilterInput>
{
    public MaterialFilterValidator()
    {
        RuleFor(x => x.Page).InclusiveBetween(1, 100000);
        RuleFor(x => x.Search).MaximumLength(255);
        RuleFor(x => x.Kind).Must(kind => kind is null or "media" or "docs" or "links").WithMessage("B? l?c t?i li?u kh?ng h?p l?.");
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
            .WithMessage("Link ph?i l? ??a ch? HTTP ho?c HTTPS h?p l? (t?i ?a 500 k? t?).");
    }
}
