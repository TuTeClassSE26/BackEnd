using System.Reflection;
using System.Text.Json;
using TuteClass.Application.Services.Analytics;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Analytics;

public class EssayTaxonomyErrorParseTests
{
    [Fact]
    public void ParseEssaySteps_CountsOnlyVerifiedRootErrors_PerErrorId()
    {
        var json = """
            {
              "step_evaluations": [
                {
                  "stepName": "S1",
                  "status": "LOGIC_ERROR",
                  "teacherVerified": true,
                  "errors": [
                    {
                      "errorId": "err-root",
                      "errorCode": "FACTORISATION_ERROR",
                      "category": "ALGEBRAIC_ERROR",
                      "evidence": "(x-2)(x-2)",
                      "verificationStatus": "TEACHER_VERIFIED",
                      "rootErrorId": null
                    },
                    {
                      "errorId": "err-rejected",
                      "errorCode": "ARITHMETIC_BASIC_ERROR",
                      "category": "CALCULATION_ERROR",
                      "evidence": "1+1=3",
                      "verificationStatus": "REJECTED"
                    },
                    {
                      "errorId": "err-ai",
                      "errorCode": "LIKE_TERMS_ERROR",
                      "category": "ALGEBRAIC_ERROR",
                      "evidence": "3x+2x",
                      "verificationStatus": "AI_DETECTED"
                    },
                    {
                      "errorId": "err-child",
                      "errorCode": "ARITHMETIC_BASIC_ERROR",
                      "category": "CALCULATION_ERROR",
                      "evidence": "carry",
                      "verificationStatus": "TEACHER_VERIFIED",
                      "rootErrorId": "err-root"
                    },
                    {
                      "errorId": "err-broken",
                      "errorCode": "FORMULA_RECALL_ERROR",
                      "category": "FORMULA_ERROR",
                      "evidence": "broken root",
                      "verificationStatus": "TEACHER_VERIFIED",
                      "rootErrorId": "missing-root"
                    }
                  ]
                }
              ]
            }
            """;

        var steps = InvokeParse(json);
        var verified = steps.Where(s => s.IsVerified).ToList();
        Assert.Single(verified);
        Assert.Equal("err-root", verified[0].ErrorId);
        Assert.Equal("ALGEBRAIC_ERROR", verified[0].Category);
        Assert.DoesNotContain(steps, s => s.ErrorId == "err-broken" && s.IsVerified);
        Assert.DoesNotContain(steps, s => s.ErrorId == "err-rejected" && s.IsVerified);
        // teacherVerified on step must not verify AI_DETECTED / REJECTED rows
        Assert.Contains(steps, s => s.ErrorId == "err-ai" && !s.IsVerified);
    }

    private static IReadOnlyList<RawEssayStep> InvokeParse(string aiFeedbackJson)
    {
        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            QuestionType = "ESSAY",
            Score = 10
        };
        var answer = new StudentAnswer
        {
            AnswerId = Guid.NewGuid(),
            QuestionId = question.QuestionId,
            AiFeedbackJson = aiFeedbackJson,
            GradedBy = GradedByTypes.AiAssistedApproved,
            GradingStatus = "TEACHER_CONFIRMED"
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            GradesPublishedAt = DateTime.UtcNow
        };

        var method = typeof(AssessmentRawDataLoader).GetMethod(
            "ParseEssaySteps",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        var result = method!.Invoke(null, [question, answer, attempt]);
        return Assert.IsAssignableFrom<IReadOnlyList<RawEssayStep>>(result);
    }
}
