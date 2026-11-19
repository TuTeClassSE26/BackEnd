using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayErrorClassificationStampTests
{
    private const string SampleJson = """
        {
          "suggested_score": 7,
          "step_evaluations": [
            {
              "stepNumber": 1,
              "status": "LOGIC_ERROR",
              "teacherVerified": false,
              "errors": [
                {
                  "errorId": "err-s1-01",
                  "errorCode": "FACTORISATION_ERROR",
                  "category": "ALGEBRAIC_ERROR",
                  "evidence": "(x-2)(x-2)",
                  "verificationStatus": "AI_DETECTED"
                },
                {
                  "errorId": "err-s1-02",
                  "errorCode": "ARITHMETIC_BASIC_ERROR",
                  "category": "CALCULATION_ERROR",
                  "evidence": "",
                  "verificationStatus": "AI_DETECTED"
                }
              ]
            }
          ]
        }
        """;

    [Fact]
    public void FlagFalse_LeavesAiDetected()
    {
        var result = EssayErrorClassificationStamp.StampIfRequested(SampleJson, confirmErrorClassifications: false);
        Assert.Same(SampleJson, result);
        using var doc = JsonDocument.Parse(result!);
        var error = doc.RootElement.GetProperty("step_evaluations")[0].GetProperty("errors")[0];
        Assert.Equal("AI_DETECTED", error.GetProperty("verificationStatus").GetString());
        Assert.False(doc.RootElement.GetProperty("step_evaluations")[0].GetProperty("teacherVerified").GetBoolean());
    }

    [Fact]
    public void FlagTrue_StampsOnlyErrorsWithEvidence()
    {
        var result = EssayErrorClassificationStamp.StampIfRequested(SampleJson, confirmErrorClassifications: true);
        Assert.NotNull(result);
        using var doc = JsonDocument.Parse(result!);
        var step = doc.RootElement.GetProperty("step_evaluations")[0];
        Assert.True(step.GetProperty("teacherVerified").GetBoolean());
        Assert.Equal("TEACHER_VERIFIED", step.GetProperty("errors")[0].GetProperty("verificationStatus").GetString());
        Assert.Equal("AI_DETECTED", step.GetProperty("errors")[1].GetProperty("verificationStatus").GetString());
    }

    [Fact]
    public void FlagTrue_AlsoStampsCamelCaseStepEvaluations()
    {
        const string camel = """
            {
              "stepEvaluations": [
                {
                  "stepIndex": 2,
                  "errors": [
                    {
                      "errorId": "e1",
                      "errorCode": "LIKE_TERMS_ERROR",
                      "category": "ALGEBRAIC_ERROR",
                      "evidence": "3x+2x=5x^2",
                      "verificationStatus": "AI_DETECTED"
                    }
                  ]
                }
              ]
            }
            """;
        var result = EssayErrorClassificationStamp.StampIfRequested(camel, true)!;
        using var doc = JsonDocument.Parse(result);
        var step = doc.RootElement.GetProperty("stepEvaluations")[0];
        Assert.True(step.GetProperty("teacherVerified").GetBoolean());
        Assert.Equal("TEACHER_VERIFIED", step.GetProperty("errors")[0].GetProperty("verificationStatus").GetString());
    }
}
