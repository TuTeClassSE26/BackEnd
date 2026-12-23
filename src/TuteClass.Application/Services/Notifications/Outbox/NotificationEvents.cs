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

    public static NotificationOutboxEnqueueCommand ClassCompleted(
        Guid classId,
        string className,
        DateTime completedAtUtc,
        IReadOnlyList<Guid> studentUserIds)
        => new(
            NotificationEventTypes.ClassCompleted,
            $"class.completed:{classId:D}:{completedAtUtc.Ticks}",
            NotificationCategory.Membership,
            "Lớp đã kết thúc",
            $"Lớp {className} đã được giáo viên đánh dấu hoàn thành.",
            $"Giáo viên đã đánh dấu lớp {className} là hoàn thành. Bạn vẫn có thể xem lại thông tin của lớp.",
            className,
            "Class",
            classId,
            classId,
            studentUserIds);

    /// <summary>Báo cho giáo viên và học sinh đang học khi quản trị viên huỷ lớp, kèm lý do.</summary>
    public static NotificationOutboxEnqueueCommand ClassCancelled(
        Guid classId,
        string className,
        string reason,
        DateTime cancelledAtUtc,
        IReadOnlyList<Guid> recipientUserIds)
        => new(
            NotificationEventTypes.ClassCancelled,
            $"class.cancelled:{classId:D}:{cancelledAtUtc.Ticks}",
            NotificationCategory.Membership,
            "Lớp học đã bị huỷ",
            $"Lớp {className} đã bị quản trị viên huỷ.",
            $"Quản trị viên đã huỷ lớp {className}. Lý do: {reason} Bạn vẫn có thể xem lại thông tin của lớp nhưng không thể chỉnh sửa.",
            className,
            "Class",
            classId,
            classId,
            recipientUserIds);

    /// <summary>Báo cho giáo viên và học sinh đang học khi quản trị viên mở lại lớp đã huỷ.</summary>
    public static NotificationOutboxEnqueueCommand ClassReopened(
        Guid classId,
        string className,
        DateTime reopenedAtUtc,
        IReadOnlyList<Guid> recipientUserIds)
        => new(
            NotificationEventTypes.ClassReopened,
            $"class.reopened:{classId:D}:{reopenedAtUtc.Ticks}",
            NotificationCategory.Membership,
            "Lớp học đã được mở lại",
            $"Lớp {className} đã được quản trị viên mở lại.",
            $"Quản trị viên đã mở lại lớp {className}. Lớp hoạt động trở lại bình thường.",
            className,
            "Class",
            classId,
            classId,
            recipientUserIds);

    public static NotificationOutboxEnqueueCommand ScheduleChanged(
        string eventType,
        string operationKey,
        Guid classId,
        string className,
        IReadOnlyList<Guid> studentUserIds,
        string title,
        string summary,
        Guid? sessionId = null)
        => new(
            eventType,
            operationKey,
            NotificationCategory.Schedule,
            title,
            summary,
            summary,
            className,
            sessionId is null ? "Class" : "ClassSession",
            sessionId ?? classId,
            classId,
            studentUserIds);

    public static string BuildScheduleCreatedBody(string className, int sessionCount, DateTime firstStartUtc, DateTime firstEndUtc)
        => sessionCount > 1
            ? $"Lớp {className} vừa có {sessionCount} buổi học mới, buổi đầu tiên {FormatVietnamRange(firstStartUtc, firstEndUtc)}."
            : $"Lớp {className} vừa có buổi học mới {FormatVietnamRange(firstStartUtc, firstEndUtc)}.";

    public static string BuildScheduleDeletedBody(
        string className,
        DateTime startUtc,
        DateTime endUtc)
        => $"Buổi học lớp {className} {FormatVietnamRange(startUtc, endUtc)} đã bị xóa khỏi lịch.";

    public static string BuildSchedulesDeletedBody(
        string className,
        int sessionCount,
        DateTime firstStartUtc,
        bool wholeSeries)
        => wholeSeries
            ? $"Lớp {className} đã hủy {sessionCount} buổi học còn lại của lịch học định kỳ."
            : $"Lớp {className} đã hủy {sessionCount} buổi học từ {VietnamDateTime.ToLocalDateTime(firstStartUtc):dd/MM/yyyy}.";

    public static string BuildSameWeekdaySchedulesDeletedBody(
        string className,
        int sessionCount,
        DateTime firstStartUtc)
    {
        var firstLocal = VietnamDateTime.ToLocalDateTime(firstStartUtc);
        return $"Lớp {className} đã hủy {sessionCount} buổi học {FormatVietnamWeekday(firstLocal.DayOfWeek)} từ {firstLocal:dd/MM/yyyy}.";
    }

    public static string BuildPatternUpdatedBody(string className, DateTime firstStartUtc, DateTime firstEndUtc)
        => $"Lịch học định kỳ của lớp {className} đã thay đổi. Buổi gần nhất: {FormatVietnamRange(firstStartUtc, firstEndUtc)}.";

    public static NotificationOutboxEnqueueCommand AssignmentDueSoon(
        Guid assignmentId,
        Guid classId,
        string className,
        string assignmentTitle,
        DateTime deadlineUtc,
        IReadOnlyList<Guid> studentUserIds)
    {
        var summary = $"Bài \"{assignmentTitle}\" của lớp {className} sắp hết hạn nộp lúc {FormatVietnamInstant(deadlineUtc)}.";
        return new(
            NotificationEventTypes.AssignmentDueSoon,
            $"assignment.due_soon:{assignmentId:D}:{deadlineUtc.Ticks}",
            NotificationCategory.Assignment,
            "Bài tập sắp hết hạn",
            summary,
            summary,
            assignmentTitle,
            "Assignment",
            assignmentId,
            classId,
            studentUserIds);
    }

    public static NotificationOutboxEnqueueCommand AssignmentDeadlinePassed(
        Guid assignmentId,
        Guid classId,
        string className,
        string assignmentTitle,
        DateTime deadlineUtc,
        int submittedCount,
        int studentCount,
        Guid teacherUserId)
        => new(
            NotificationEventTypes.AssignmentDeadlinePassed,
            $"assignment.deadline_passed:{assignmentId:D}:{deadlineUtc.Ticks}",
            NotificationCategory.Submission,
            "Bài tập đã hết hạn nộp, cần chấm bài",
            $"\"{assignmentTitle}\" - lớp {className}: {submittedCount}/{studentCount} học sinh đã làm bài.",
            $"Bài \"{assignmentTitle}\" của lớp {className} đã hết hạn nộp lúc {FormatVietnamInstant(deadlineUtc)}. "
                + $"{submittedCount}/{studentCount} học sinh đã làm bài. Bấm để vào trang chấm bài.",
            assignmentTitle,
            "Assignment",
            assignmentId,
            classId,
            [teacherUserId]);

    public static NotificationOutboxEnqueueCommand AssignmentGraded(
        Guid attemptId,
        Guid classId,
        string className,
        string assignmentTitle,
        Guid studentUserId)
        => new(
            NotificationEventTypes.AssignmentGraded,
            $"assignment.graded:{attemptId:D}",
            NotificationCategory.Result,
            "Bài tập đã được chấm",
            $"Bài \"{assignmentTitle}\" của lớp {className} đã chấm xong.",
            $"Giáo viên đã chấm xong bài \"{assignmentTitle}\" của lớp {className}. Bấm để xem điểm bài làm của bạn.",
            assignmentTitle,
            "AssignmentAttempt",
            attemptId,
            classId,
            [studentUserId]);

    public static NotificationOutboxEnqueueCommand AttendanceAbsenceWarning(
        Guid classStudentId,
        Guid classId,
        string className,
        int milestonePercent,
        int absentCount,
        int totalSessions,
        Guid studentUserId)
        => new(
            NotificationEventTypes.AttendanceAbsenceWarning,
            $"attendance.absence:{classId:D}:{classStudentId:D}:{milestonePercent}",
            NotificationCategory.Attendance,
            $"Cảnh báo nghỉ học: đạt mốc {milestonePercent}%",
            $"Bạn đã nghỉ {absentCount}/{totalSessions} buổi của lớp {className}.",
            $"Bạn đã nghỉ {absentCount}/{totalSessions} buổi của lớp {className}, đạt mốc {milestonePercent}% tổng số buổi. "
                + "Nghỉ quá 25% tổng số buổi sẽ được báo cho giáo viên.",
            className,
            "ClassStudent",
            classStudentId,
            classId,
            [studentUserId]);

    public static NotificationOutboxEnqueueCommand AttendanceAbsenceExceeded(
        Guid classStudentId,
        Guid studentId,
        Guid classId,
        string className,
        string studentName,
        int absentCount,
        int totalSessions,
        Guid teacherUserId)
        => new(
            NotificationEventTypes.AttendanceAbsenceExceeded,
            $"attendance.absence_exceeded:{classId:D}:{classStudentId:D}",
            NotificationCategory.Attendance,
            "Học sinh nghỉ quá 25% số buổi",
            $"{studentName} đã nghỉ {absentCount}/{totalSessions} buổi của lớp {className}.",
            $"Học sinh {studentName} đã nghỉ {absentCount}/{totalSessions} buổi của lớp {className}, vượt 25% tổng số buổi của lớp.",
            studentName,
            "Student",
            studentId,
            classId,
            [teacherUserId]);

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

    internal static string FormatVietnamWeekday(DayOfWeek day)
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

    public static NotificationOutboxEnqueueCommand SessionMaterialAdded(
        Guid sessionId,
        Guid materialId,
        Guid classId,
        string materialTitle,
        DateTime sessionStartUtc,
        DateTime sessionEndUtc,
        IReadOnlyList<Guid> studentUserIds)
    {
        var summary = $"Tài liệu \"{materialTitle}\" đã được thêm vào buổi {FormatVietnamRange(sessionStartUtc, sessionEndUtc)}.";
        return new(
            NotificationEventTypes.SessionMaterialAdded,
            $"session.material.added:{sessionId:D}:{materialId:D}",
            NotificationCategory.Material,
            "Tài liệu mới",
            summary,
            summary,
            materialTitle,
            "LearningMaterial",
            materialId,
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

    public static NotificationOutboxEnqueueCommand SessionCommentCreated(
        Guid commentId,
        Guid sessionId,
        Guid classId,
        string className,
        string authorDisplayName,
        string content,
        bool isReply,
        IReadOnlyList<Guid> recipientUserIds)
    {
        var summary = content.Trim();
        if (summary.Length > 160)
        {
            summary = summary[..157] + "...";
        }

        var author = string.IsNullOrWhiteSpace(authorDisplayName) ? "Thành viên" : authorDisplayName.Trim();
        return new(
            NotificationEventTypes.SessionCommentCreated,
            $"session.comment.created:{commentId:D}",
            NotificationCategory.Schedule,
            "Bình luận mới trong buổi học",
            $"{author}: {summary}",
            isReply
                ? $"{author} đã trả lời bình luận trong buổi học của lớp {className}: {summary}"
                : $"{author} đã bình luận trong buổi học của lớp {className}: {summary}",
            className,
            "ClassSession",
            sessionId,
            classId,
            recipientUserIds);
    }
}
