using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using TuteClass.Application.Common.Behaviors;
using ValidationException = TuteClass.Application.Common.Exceptions.ValidationException;

namespace TuteClass.Application.UnitTests.Common.Behaviors;

public sealed class ValidationBehaviorTests
{
    [Fact]
    public async Task Handle_NoValidators_CallsNext()
    {
        var behavior = new ValidationBehavior<TestRequest, TestResponse>([]);
        var nextCalled = false;

        var result = await behavior.Handle(
            new TestRequest(),
            _ =>
            {
                nextCalled = true;
                return Task.FromResult(new TestResponse("ok"));
            },
            CancellationToken.None);

        nextCalled.Should().BeTrue();
        result.Value.Should().Be("ok");
    }

    [Fact]
    public async Task Handle_ValidationFails_ThrowsValidationException()
    {
        var validator = new FailingTestRequestValidator();
        var behavior = new ValidationBehavior<TestRequest, TestResponse>([validator]);

        var act = () => behavior.Handle(
            new TestRequest(),
            _ => Task.FromResult(new TestResponse("ok")),
            CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>()
            .Where(ex => ex.Errors.ContainsKey("Name"));
    }

    public sealed record TestRequest : IRequest<TestResponse>;

    public sealed record TestResponse(string Value);

    private sealed class FailingTestRequestValidator : AbstractValidator<TestRequest>
    {
        public FailingTestRequestValidator()
        {
            RuleFor(x => x).Custom((_, context) =>
                context.AddFailure(new ValidationFailure("Name", "Name is required")));
        }
    }
}
