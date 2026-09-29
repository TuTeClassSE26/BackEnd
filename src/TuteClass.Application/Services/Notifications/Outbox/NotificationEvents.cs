using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Notifications.Outbox;

public static class NotificationEvents
{
    public static NotificationOutboxEnqueueCommand MembershipRequested(
        Guid classStudentId,
        Guid classId,
        string className,
        Guid teacherUserId)
        => new(
            NotificationEventTypes.MembershipRequested,
            $"membership.requested:{classStudentId:D}",
            NotificationCategory.Membership,
            "Yêu cầu tham gia lớp",
            $"Một học sinh xin vào lớp {className}.",
            $"Có học sinh gửi yêu cầu tham gia lớp {className}.",
            className,
            "ClassStudent",
            classStudentId,
            classId,
            [teacherUserId]);

    public static NotificationOutboxEnqueueCommand MembershipResolved(
        Guid classStudentId,
        Guid classId,
        string className,
        Guid studentUserId,
        bool approved)
        => new(
            approved ? NotificationEventTypes.MembershipApproved : NotificationEventTypes.MembershipRejected,
            $"membership.resolved:{classStudentId:D}:{(approved ? "Approved" : "Rejected")}",
            NotificationCategory.Membership,
            approved ? "Yêu cầu tham gia đã được duyệt" : "Yêu cầu tham gia bị từ chối",
            approved
                ? $"Bạn đã được duyệt vào lớp {className}."
                : $"Yêu cầu vào lớp {className} đã bị từ chối.",
            approved
                ? $"Giáo viên đã duyệt yêu cầu tham gia lớp {className}."
                : $"Giáo viên đã từ chối yêu cầu tham gia lớp {className}.",
            className,
            "ClassStudent",
            classStudentId,
            classId,
            [studentUserId]);

    public static NotificationOutboxEnqueueCommand ScheduleChanged(
        string eventType,
        string operationKey,
        Guid classId,
        string className,
        IReadOnlyList<Guid> studentUserIds,
        string title,
        string summary)
        => new(
            eventType,
            operationKey,
            NotificationCategory.Schedule,
            title,
            summary,
            summary,
            className,
            "Class",
            classId,
            classId,
            studentUserIds);

    public static string BuildScheduleUpdatedBody(
        string className,
        DateTime oldStartUtc,
        DateTime oldEndUtc,
        DateTime newStartUtc,
        DateTime newEndUtc,
        string? oldLocation,
        string? newLocation,
        string? oldMeetingLink,
        string? newMeetingLink)
    {
        var timeChanged = oldStartUtc != newStartUtc || oldEndUtc != newEndUtc;
        var locationChanged = !string.Equals(oldLocation, newLocation, StringComparison.Ordinal);
        var linkChanged = !string.Equals(oldMeetingLink, newMeetingLink, StringComparison.Ordinal);

        if (!timeChanged && !locationChanged && !linkChanged)
        {
            return $"Buổi học của lớp {className} đã được cập nhật thời gian hoặc địa điểm.";
        }

        if (timeChanged && locationChanged)
        {
            var locationPart = newLocation is null
                ? "địa điểm đã được bỏ"
                : $"địa điểm: {newLocation}";
            return $"Buổi học lớp {className} chuyển sang {FormatVietnamRange(newStartUtc, newEndUtc)}, {locationPart}.";
        }

        if (timeChanged)
        {
            return $"Buổi học lớp {className} chuyển sang {FormatVietnamRange(newStartUtc, newEndUtc)}.";
        }

        if (locationChanged)
        {
            return newLocation is null
                ? $"Địa điểm buổi học lớp {className} đã được bỏ."
                : $"Địa điểm buổi học lớp {className}: {newLocation}.";
        }

        return $"Link học buổi lớp {className} đã được cập nhật.";
    }

    public static string BuildScheduleCancelledBody(
        string className,
        DateTime startUtc,
        DateTime endUtc)
        => $"Buổi học lớp {className} {FormatVietnamRange(startUtc, endUtc)} đã bị hủy.";

    public static string BuildScheduleRestoredBody(
        string className,
        DateTime startUtc,
        DateTime endUtc)
        => $"Buổi học lớp {className} {FormatVietnamRange(startUtc, endUtc)} đã được khôi phục.";

    public static string BuildAssignmentPublishedBody(
        string assignmentTitle,
        DateTime sessionStartUtc,
        DateTime sessionEndUtc,
        DateTime deadlineUtc)
        => $"Bài \"{assignmentTitle}\" đã được giao cho buổi {FormatVietnamRange(sessionStartUtc, sessionEndUtc)}, hạn nộp {FormatVietnamInstant(deadlineUtc)}.";

    private static string FormatVietnamRange(DateTime startUtc, DateTime endUtc)
    {
        var start = VietnamDateTime.ToLocalDateTime(startUtc);
        var end = VietnamDateTime.ToLocalDateTime(endUtc);
        return $"{start:HH:mm}–{end:HH:mm} {FormatVietnamWeekday(start.DayOfWeek)} {start:dd/MM/yyyy}";
    }

    private static string FormatVietnamInstant(DateTime utc)
    {
        var local = VietnamDateTime.ToLocalDateTime(utc);
        return $"{local:HH:mm} {local:dd/MM/yyyy}";
    }

    private static string FormatVietnamWeekday(DayOfWeek day)
        => day switch
        {
            DayOfWeek.Sunday => "Chủ nhật",
            DayOfWeek.Monday => "Thứ 2",
            DayOfWeek.Tuesday => "Thứ 3",
            DayOfWeek.Wednesday => "Thứ 4",
            DayOfWeek.Thursday => "Thứ 5",
            DayOfWeek.Friday => "Thứ 6",
            DayOfWeek.Saturday => "Thứ 7",
            _ => string.Empty
        };

    public static NotificationOutboxEnqueueCommand AssignmentPublished(
        Guid assignmentId,
        Guid classId,
        string assignmentTitle,
        DateTime sessionStartUtc,
        DateTime sessionEndUtc,
        DateTime deadlineUtc,
        IReadOnlyList<Guid> studentUserIds)
    {
        var summary = BuildAssignmentPublishedBody(
            assignmentTitle,
            sessionStartUtc,
            sessionEndUtc,
            deadlineUtc);
        return new(
            NotificationEventTypes.AssignmentPublished,
            $"assignment.published:{assignmentId:D}",
            NotificationCategory.Assignment,
            "Bài tập mới",
            summary,
            summary,
            assignmentTitle,
            "Assignment",
            assignmentId,
            classId,
            studentUserIds);
    }

    public static NotificationOutboxEnqueueCommand SubmissionSubmitted(
        Guid attemptId,
        Guid classId,
        string assignmentTitle,
        Guid teacherUserId)
        => new(
            NotificationEventTypes.SubmissionSubmitted,
            $"submission.submitted:{attemptId:D}",
            NotificationCategory.Submission,
            "Học sinh đã nộp bài",
            $"Có bài nộp cho \"{assignmentTitle}\".",
            $"Một học sinh vừa nộp bài \"{assignmentTitle}\".",
            assignmentTitle,
            "AssignmentAttempt",
            attemptId,
            classId,
            [teacherUserId]);

    public static NotificationOutboxEnqueueCommand ChatMentioned(
        Guid messageId,
        Guid conversationId,
        Guid classId,
        string className,
        string senderDisplayName,
        string? preview,
        IReadOnlyList<Guid> mentionedUserIds)
    {
        var summary = string.IsNullOrWhiteSpace(preview)
            ? "Bạn được nhắc trong một tin nhắn."
            : preview.Trim();
        if (summary.Length > 160)
        {
            summary = summary[..157] + "...";
        }

        var sender = string.IsNullOrWhiteSpace(senderDisplayName) ? "Thành viên" : senderDisplayName.Trim();
        return new(
            NotificationEventTypes.ChatMentioned,
            $"chat.mentioned:{messageId:D}",
            NotificationCategory.Chat,
            $"{sender} đã nhắc bạn",
            summary,
            summary,
            className,
            "ChatMessage",
            messageId,
            classId,
            mentionedUserIds,
            ConversationId: conversationId);
    }
}
