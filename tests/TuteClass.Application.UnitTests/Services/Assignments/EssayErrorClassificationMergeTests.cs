using System.Text.Json;
using TuteClass.Application.Services.Assignments.Helpers;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class EssayErrorClassificationMergeTests
{
    private const string Persisted = """
        {
          "suggested_score": 7,
          "overallFeedback": "keep-me",
          "step_evaluations": [
            {
              "stepNumber": 1,
              "status": "LOGIC_ERROR",
              "teacherVerified": false,
              "errors": [
                {
                  "errorId": "err-a",
                  "errorCode": "FACTORISATION_ERROR",
                  "category": "ALGEBRAIC_ERROR",
                  "evidence": "(x-2)(x-2)",
                  "verificationStatus": "AI_DETECTED"
                },
                {
                  "errorId": "err-b",
                  "errorCode": "ARITHMETIC_BASIC_ERROR",
                  "category": "CALCULATION_ERROR",
                  "evidence": "2+2=5",
                  "verificationStatus": "AI_DETECTED"
                }
              ]
            }
          ]
        }
        """;

    [Fact]
    public void ForgedTeacherVerified_IsIgnoredWithoutAction()
    {
        var client = """
            {
              "step_evaluations": [
                {
                  "errors": [
                    {
                      "errorId": "err-a",
                      "errorCode": "FACTORISATION_ERROR",
                      "category": "ALGEBRAIC_ERROR",
                      "evidence": "(x-2)(x-2)",
                      "verificationStatus": "TEACHER_VERIFIED",
                      "teacherAction": "KEEP"
                    }
                  ]
                }
              ]
            }
            """;
        var merged = EssayErrorClassificationMerge.Merge(Persisted, client)!;
        using var doc = JsonDocument.Parse(merged);
        var errA = doc.RootElement.GetProperty("step_evaluations")[0].GetProperty("errors")
            .EnumerateArray().First(e => e.GetProperty("errorId").GetString() == "err-a");
        Assert.Equal("AI_DETECTED", errA.GetProperty("verificationStatus").GetString());
        Assert.Equal("keep-me", doc.RootElement.GetProperty("overallFeedback").GetString());
    }

    [Fact]
    public void CorrectAndReject_DeriveStatus_MissingIdKept()
    {
        var client = """
            {
              "step_evaluations": [
                {
                  "errors": [
                    {
                      "errorId": "err-a",
                      "errorCode": "LIKE_TERMS_ERROR",
                      "category": "ALGEBRAIC_ERROR",
                      "teacherAction": "CORRECT",
                      "teacherNote": "Sai thu gọn"
                    },
                    {
                      "errorId": "err-b",
                      "teacherAction": "REJECT",
                      "teacherNote": "AI nhầm"
                    }
                  ]
                }
              ]
            }
            """;
        var merged = EssayErrorClassificationMerge.Merge(Persisted, client)!;
        using var doc = JsonDocument.Parse(merged);
        var errors = doc.RootElement.GetProperty("step_evaluations")[0].GetProperty("errors");
        Assert.Equal(2, errors.GetArrayLength());
        var errA = errors.EnumerateArray().First(e => e.GetProperty("errorId").GetString() == "err-a");
        var errB = errors.EnumerateArray().First(e => e.GetProperty("errorId").GetString() == "err-b");
        Assert.Equal("TEACHER_CORRECTED", errA.GetProperty("verificationStatus").GetString());
        Assert.Equal("LIKE_TERMS_ERROR", errA.GetProperty("errorCode").GetString());
        Assert.Equal("REJECTED", errB.GetProperty("verificationStatus").GetString());
    }

    [Fact]
    public void Stamp_DoesNotOverwriteCorrectedOrRejected()
    {
        var client = """
            {
              "step_evaluations": [
                {
                  "errors": [
                    { "errorId": "err-a", "errorCode": "LIKE_TERMS_ERROR", "teacherAction": "CORRECT" },
                    { "errorId": "err-b", "teacherAction": "REJECT" }
                  ]
                }
              ]
            }
            """;
        var merged = EssayErrorClassificationMerge.Merge(Persisted, client)!;
        var stamped = EssayErrorClassificationStamp.StampIfRequested(merged, confirmErrorClassifications: true)!;
        using var doc = JsonDocument.Parse(stamped);
        var errors = doc.RootElement.GetProperty("step_evaluations")[0].GetProperty("errors");
        Assert.Equal("TEACHER_CORRECTED", errors[0].GetProperty("verificationStatus").GetString());
        Assert.Equal("REJECTED", errors[1].GetProperty("verificationStatus").GetString());
    }
}
