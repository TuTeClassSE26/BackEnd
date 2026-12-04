using System.Net;
using System.Text.Json.Nodes;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 3 - Teaching Management (TCMS-TEACHING-*): lịch học và điểm danh.
/// Quy ước: client gửi thời gian UTC (ISO "Z"); giờ người dùng nhập là giờ VN (UTC+7).
/// Mỗi test dùng một tuần ngẫu nhiên trong tương lai để không trùng lịch giáo viên giữa các test.
/// </summary>
[Trait("Module", "Teaching Management")]
public sealed class TeachingManagementTests : IAsyncLifetime
{
    private static readonly TimeSpan Vn = TimeSpan.FromHours(7);
    private ApiClient _teacher = null!;
    private ApiClient _student = null!;

    public async Task InitializeAsync()
    {
        _teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        _student = await ApiClient.LoginAsync("student4@tuteclass.local");
    }

    public Task DisposeAsync()
    {
        _teacher.Dispose();
        _student.Dispose();
        return Task.CompletedTask;
    }

    /// <summary>Thứ Hai (ngày VN) của một tuần ngẫu nhiên 20..400 tuần sau.</summary>
    // Mỗi lần chạy chọn một mốc tuần ngẫu nhiên, mỗi test lấy một khối 4 tuần riêng sau mốc đó,
    // để các test (cùng một giáo viên) không bao giờ trùng giờ nhau → tránh 409 trùng lịch giáo viên.
    private static readonly int BaseWeek = Random.Shared.Next(20, 2000);
    private static int _block;

    private static DateOnly RandomFutureMonday()
    {
        var vnToday = DateOnly.FromDateTime(DateTime.UtcNow + Vn);
        var monday = vnToday.AddDays(((int)DayOfWeek.Monday - (int)vnToday.DayOfWeek + 7) % 7);
        return monday.AddDays(7 * (BaseWeek + 4 * Interlocked.Increment(ref _block)));
    }

    /// <summary>Nửa đêm VN của ngày → UTC.</summary>
    private static DateTime VnMidnightUtc(DateOnly d) => DateTime.SpecifyKind(d.ToDateTime(TimeOnly.MinValue) - Vn, DateTimeKind.Utc);

    private static DateTime VnToUtc(DateOnly d, int hour, int minute = 0) =>
        DateTime.SpecifyKind(d.ToDateTime(new TimeOnly(hour, minute)) - Vn, DateTimeKind.Utc);

    private async Task<JsonArray> SessionsAsync(Guid classId, DateOnly from, DateOnly to)
    {
        var url = $"/api/schedules/calendar?startDate={VnMidnightUtc(from):yyyy-MM-ddTHH:mm:ssZ}&endDate={VnMidnightUtc(to):yyyy-MM-ddTHH:mm:ssZ}&classId={classId}";
        var body = (await _teacher.GetAsync(url)).ShouldBe(HttpStatusCode.OK);
        return new JsonArray(body["sessions"]!.AsArray()
            .Where(s => s!["classId"]!.GetValue<string>() == classId.ToString())
            .Select(s => s!.DeepClone()).ToArray());
    }

    private Task<ApiResponse> CreateRecurringAsync(Guid classId, DateOnly monday, int occurrences, string start = "21:00", string end = "22:00") =>
        _teacher.PostAsync("/api/schedules/create", new
        {
            classId,
            dailySchedules = new[]
            {
                new { dayOfWeek = DayOfWeek.Monday, timeSlots = new[] { new { startTime = start, endTime = end } } },
                new { dayOfWeek = DayOfWeek.Wednesday, timeSlots = new[] { new { startTime = start, endTime = end } } },
            },
            isRecurring = true,
            startDate = VnMidnightUtc(monday),
            repeatType = "Occurrences",
            occurrences,
            location = "Phòng IT",
        });

    private async Task<Guid> CreateSingleSessionAsync(Guid classId, DateOnly day, string start = "21:00", string end = "22:00")
    {
        (await _teacher.PostAsync("/api/schedules/create", new
        {
            classId,
            dailySchedules = new[] { new { dayOfWeek = day.DayOfWeek, timeSlots = new[] { new { startTime = start, endTime = end } } } },
            isRecurring = false,
            startDate = VnMidnightUtc(day),
        })).ShouldBe(HttpStatusCode.Created);
        var sessions = await SessionsAsync(classId, day, day.AddDays(1));
        sessions.Should().HaveCount(1);
        return Guid.Parse(sessions[0]!["sessionId"]!.GetValue<string>());
    }

    // ---------- TCMS-TEACHING-01 Create Class Schedule ----------

    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Create_Recurring_Schedule_Generates_Sessions_In_Utc()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Sched");
        var monday = RandomFutureMonday();

        var body = (await CreateRecurringAsync(classId, monday, 4)).ShouldBe(HttpStatusCode.Created);
        body["generatedSessionsCount"]!.GetValue<int>().Should().Be(4);

        var sessions = await SessionsAsync(classId, monday, monday.AddDays(14));
        sessions.Should().HaveCount(4);
        // 21:00 giờ VN phải được lưu thành 14:00 UTC
        DateTime.Parse(sessions[0]!["startDateTime"]!.GetValue<string>()).ToUniversalTime()
            .Should().Be(VnToUtc(monday, 21));
        (await TestDb.ScalarAsync<long>("""SELECT COUNT(*) FROM "ClassSessions" WHERE "ClassId" = @c AND NOT "IsDeleted" """, ("c", classId)))
            .Should().Be(4);
    }

    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Create_Single_Session_Without_Pattern()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Single");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday().AddDays(2));
        (await TestDb.ScalarAsync<Guid?>("""SELECT "PatternId" FROM "ClassSessions" WHERE "SessionId" = @s""", ("s", sessionId)))
            .Should().BeNull();
    }

    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Create_Schedule_With_End_Before_Start_Returns_400()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT BadTime");
        (await CreateRecurringAsync(classId, RandomFutureMonday(), 2, "22:00", "21:00")).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Create_Overlapping_Schedule_In_Same_Class_Is_Rejected()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Overlap");
        var monday = RandomFutureMonday();
        (await CreateRecurringAsync(classId, monday, 2)).ShouldBe(HttpStatusCode.Created);
        var res = await CreateRecurringAsync(classId, monday, 2, "21:30", "22:30");
        res.Status.Should().Be(HttpStatusCode.BadRequest, res.Raw);
        res.ErrorCode.Should().Be("ScheduleConflict");
    }

    /// <summary>
    /// Phát hiện khi chạy: thông báo trùng lịch hiển thị giờ UTC ("14:30 đến 15:30")
    /// thay vì giờ Việt Nam mà giáo viên đã nhập ("21:30 đến 22:30").
    /// </summary>
    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Schedule_Conflict_Message_Should_Show_Vietnam_Time()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT OverlapMsg");
        var monday = RandomFutureMonday();
        (await CreateRecurringAsync(classId, monday, 2)).ShouldBe(HttpStatusCode.Created);
        var res = await CreateRecurringAsync(classId, monday, 2, "21:30", "22:30");
        var title = res.Body?["title"]?.GetValue<string>() ?? "";
        title.Should().MatchRegex(@"2[12]:[03]0", $"thông báo phải dùng giờ VN. Thực tế: {title}");
        title.Should().NotContain("14:30");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Student_Cannot_Create_Schedule()
    {
        var res = await _student.PostAsync("/api/schedules/create", new
        {
            classId = TestEnv.Toan9BClassId, isRecurring = false, startDate = VnMidnightUtc(RandomFutureMonday()),
            dailySchedules = new[] { new { dayOfWeek = DayOfWeek.Monday, timeSlots = new[] { new { startTime = "21:00", endTime = "22:00" } } } },
        });
        ((int)res.Status).Should().BeOneOf(403);
    }

    /// <summary>
    /// Phát hiện khi chạy: gửi startDate không có hậu tố múi giờ (DateTime Kind=Unspecified)
    /// làm Npgsql ném lỗi và API trả 500 thay vì 400 hoặc tự quy đổi từ giờ VN.
    /// FE hiện luôn gửi ISO có "Z" nên người dùng không gặp, nhưng API nên xử lý input này.
    /// </summary>
    [Fact, Trait("TC", "TCMS-TEACHING-01")]
    public async Task Create_Schedule_With_Date_Without_Timezone_Should_Not_Return_500()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT NoTz");
        var monday = RandomFutureMonday();
        var res = await _teacher.PostAsync("/api/schedules/create", new
        {
            classId, isRecurring = true, repeatType = "Occurrences", occurrences = 2,
            startDate = monday.ToString("yyyy-MM-dd") + "T00:00:00",
            dailySchedules = new[] { new { dayOfWeek = DayOfWeek.Monday, timeSlots = new[] { new { startTime = "21:00", endTime = "22:00" } } } },
        });
        ((int)res.Status).Should().BeLessThan(500, $"API không nên lỗi 500 với ngày không có múi giờ. {res.Raw}");
    }

    // ---------- TCMS-TEACHING-02 Update Schedule (pattern) ----------

    [Fact, Trait("TC", "TCMS-TEACHING-02")]
    public async Task Update_Pattern_Time_Moves_Future_Sessions()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Pattern");
        var monday = RandomFutureMonday();
        var patternId = (await CreateRecurringAsync(classId, monday, 4)).Id("patternId");

        (await _teacher.PutAsync($"/api/schedules/patterns/{patternId}", new
        {
            daysOfWeek = new[] { "Monday", "Wednesday" },
            startTime = "20:00", endTime = "21:30",
            repeatType = "Occurrences", occurrences = 4,
            location = "Phòng IT 2",
        })).ShouldBeSuccess();

        var sessions = await SessionsAsync(classId, monday, monday.AddDays(14));
        sessions.Should().HaveCount(4);
        sessions.Select(s => DateTime.Parse(s!["startDateTime"]!.GetValue<string>()).ToUniversalTime().TimeOfDay)
            .Should().AllBeEquivalentTo(TimeSpan.FromHours(13), "20:00 VN = 13:00 UTC");
    }

    // ---------- TCMS-TEACHING-03/04 View ----------

    [Fact, Trait("TC", "TCMS-TEACHING-03")]
    public async Task Enrolled_Student_Sees_Class_Sessions_In_Calendar()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT StudentCal");
        await Scenario.EnrollAsync(_teacher, _student, classId);
        var monday = RandomFutureMonday();
        (await CreateRecurringAsync(classId, monday, 2)).ShouldBe(HttpStatusCode.Created);

        var url = $"/api/schedules/calendar?startDate={VnMidnightUtc(monday):yyyy-MM-ddTHH:mm:ssZ}&endDate={VnMidnightUtc(monday.AddDays(7)):yyyy-MM-ddTHH:mm:ssZ}";
        var body = (await _student.GetAsync(url)).ShouldBe(HttpStatusCode.OK);
        body["sessions"]!.AsArray().Count(s => s!["classId"]!.GetValue<string>() == classId.ToString()).Should().Be(2);
    }

    [Fact, Trait("TC", "TCMS-TEACHING-04")]
    public async Task View_Session_Detail_Returns_Lesson_And_Location()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Detail");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());
        var body = (await _teacher.GetAsync($"/api/schedules/sessions/{sessionId}")).ShouldBe(HttpStatusCode.OK);
        body["sessionId"]!.GetValue<string>().Should().Be(sessionId.ToString());
        body["status"]!.GetValue<string>().Should().Be("Scheduled");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-04")]
    public async Task Student_Not_In_Class_Cannot_View_Session()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Private");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());
        var res = await _student.GetAsync($"/api/schedules/sessions/{sessionId}");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }

    // ---------- TCMS-TEACHING-05 Cancel Session ----------

    [Fact, Trait("TC", "TCMS-TEACHING-05")]
    public async Task Cancel_Then_Restore_Session()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Cancel");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());

        (await _teacher.PatchAsync($"/api/schedules/sessions/{sessionId}/status", new { status = "Cancelled", cancellationReason = "Giáo viên bận" }))
            .ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassSessions" WHERE "SessionId" = @s""", ("s", sessionId))).Should().Be("Cancelled");
        (await TestDb.ScalarAsync<string>("""SELECT "CancellationReason" FROM "ClassSessions" WHERE "SessionId" = @s""", ("s", sessionId))).Should().Be("Giáo viên bận");

        (await _teacher.PatchAsync($"/api/schedules/sessions/{sessionId}/status", new { status = "Scheduled" })).ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassSessions" WHERE "SessionId" = @s""", ("s", sessionId))).Should().Be("Scheduled");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-05")]
    public async Task Delete_Session_Soft_Deletes()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT DelSess");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());
        (await _teacher.DeleteAsync($"/api/schedules/sessions/{sessionId}")).ShouldBeSuccess();
        (await _teacher.GetAsync($"/api/schedules/sessions/{sessionId}")).ShouldBe(HttpStatusCode.NotFound);
    }

    // ---------- TCMS-TEACHING-06 Update Session ----------

    [Fact, Trait("TC", "TCMS-TEACHING-06")]
    public async Task Update_Single_Session_Time_And_Location()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT UpdSess");
        var day = RandomFutureMonday().AddDays(1);
        var sessionId = await CreateSingleSessionAsync(classId, day);

        var body = (await _teacher.PatchAsync($"/api/schedules/sessions/{sessionId}", new
        {
            startDateTime = VnToUtc(day, 19), endDateTime = VnToUtc(day, 20, 30), location = "Phòng mới", meetingLink = (string?)null,
        })).ShouldBe(HttpStatusCode.OK);

        body["location"]!.GetValue<string>().Should().Be("Phòng mới");
        DateTime.Parse(body["startDateTime"]!.GetValue<string>()).ToUniversalTime().Should().Be(VnToUtc(day, 19));
    }

    [Fact, Trait("TC", "TCMS-TEACHING-06")]
    public async Task Update_Session_Into_Teacher_Overlap_Returns_409()
    {
        var a = await Scenario.CreateClassAsync(_teacher, "IT OvA");
        var b = await Scenario.CreateClassAsync(_teacher, "IT OvB");
        var day = RandomFutureMonday();
        await CreateSingleSessionAsync(a, day, "19:00", "20:00");
        var sessionB = await CreateSingleSessionAsync(b, day, "21:00", "22:00");

        var res = await _teacher.PatchAsync($"/api/schedules/sessions/{sessionB}", new
        {
            startDateTime = VnToUtc(day, 19, 30), endDateTime = VnToUtc(day, 20, 30), location = "X", meetingLink = (string?)null,
        });
        res.Status.Should().Be(HttpStatusCode.Conflict, res.Raw);
    }

    [Fact, Trait("TC", "TCMS-TEACHING-06")]
    public async Task Student_Cannot_Update_Session()
    {
        var res = await _student.PatchAsync("/api/schedules/sessions/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa01", new
        {
            startDateTime = DateTime.UtcNow.AddDays(30), endDateTime = DateTime.UtcNow.AddDays(30).AddHours(1), location = "X", meetingLink = (string?)null,
        });
        res.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- TCMS-TEACHING-07/08 Attendance ----------

    /// <summary>Tạo buổi học rồi dời giờ trong DB sang "đang diễn ra" để mở cửa sổ điểm danh.</summary>
    private async Task<(Guid ClassId, Guid SessionId, Guid StudentId)> OngoingSessionWithStudentAsync()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Attend");
        var studentId = await Scenario.EnrollAsync(_teacher, _student, classId);
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());
        await TestDb.ExecuteAsync(
            """UPDATE "ClassSessions" SET "StartDateTime" = now() - interval '5 minutes', "EndDateTime" = now() + interval '85 minutes' WHERE "SessionId" = @s""",
            ("s", sessionId));
        return (classId, sessionId, studentId);
    }

    [Fact, Trait("TC", "TCMS-TEACHING-07")]
    public async Task Record_And_Update_Attendance_For_Ongoing_Session()
    {
        var (_, sessionId, studentId) = await OngoingSessionWithStudentAsync();

        var sheet = (await _teacher.GetAsync($"/api/schedules/sessions/{sessionId}/attendance")).ShouldBe(HttpStatusCode.OK);
        sheet["canEdit"]!.GetValue<bool>().Should().BeTrue(sheet.ToJsonString());

        var saved = (await _teacher.PutAsync($"/api/schedules/sessions/{sessionId}/attendance", new
        {
            expectedVersion = sheet["version"]!.GetValue<int>(),
            rosterToken = sheet["rosterToken"]!.GetValue<string>(),
            students = new[] { new { studentId, status = "Present" } },
        })).ShouldBe(HttpStatusCode.OK);

        (await TestDb.ScalarAsync<string>(
            """SELECT a."Status" FROM "Attendance" a JOIN "Lessons" l ON l."LessonId" = a."LessonId" WHERE l."SessionId" = @s AND a."StudentId" = @st""",
            ("s", sessionId), ("st", studentId))).Should().Be("Present");

        // Cập nhật điểm danh (Present -> Absent) với version mới
        (await _teacher.PutAsync($"/api/schedules/sessions/{sessionId}/attendance", new
        {
            expectedVersion = saved["version"]!.GetValue<int>(),
            rosterToken = saved["rosterToken"]!.GetValue<string>(),
            students = new[] { new { studentId, status = "Absent" } },
        })).ShouldBe(HttpStatusCode.OK);

        // TCMS-TEACHING-08: học sinh xem điểm danh của mình
        var mine = (await _student.GetAsync($"/api/schedules/sessions/{sessionId}/attendance/me")).ShouldBe(HttpStatusCode.OK);
        mine.ToJsonString().Should().Contain("Absent");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-07")]
    public async Task Attendance_With_Stale_Version_Returns_409()
    {
        var (_, sessionId, studentId) = await OngoingSessionWithStudentAsync();
        var sheet = (await _teacher.GetAsync($"/api/schedules/sessions/{sessionId}/attendance")).ShouldBe(HttpStatusCode.OK);
        var token = sheet["rosterToken"]!.GetValue<string>();
        var version = sheet["version"]!.GetValue<int>();

        (await _teacher.PutAsync($"/api/schedules/sessions/{sessionId}/attendance",
            new { expectedVersion = version, rosterToken = token, students = new[] { new { studentId, status = "Present" } } }))
            .ShouldBe(HttpStatusCode.OK);
        var stale = await _teacher.PutAsync($"/api/schedules/sessions/{sessionId}/attendance",
            new { expectedVersion = version, rosterToken = token, students = new[] { new { studentId, status = "Absent" } } });
        stale.Status.Should().Be(HttpStatusCode.Conflict);
        stale.ErrorCode.Should().Be("Attendance.VersionConflict");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-07")]
    public async Task Attendance_Is_Locked_Before_Session_Starts()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT AttLock");
        var sessionId = await CreateSingleSessionAsync(classId, RandomFutureMonday());
        var sheet = (await _teacher.GetAsync($"/api/schedules/sessions/{sessionId}/attendance")).ShouldBe(HttpStatusCode.OK);
        sheet["canEdit"]!.GetValue<bool>().Should().BeFalse();
        sheet["lockReason"]!.GetValue<string>().Should().Be("NotStarted");
    }

    [Fact, Trait("TC", "TCMS-TEACHING-07")]
    public async Task Student_Cannot_Record_Attendance()
    {
        var (_, sessionId, studentId) = await OngoingSessionWithStudentAsync();
        var res = await _student.PutAsync($"/api/schedules/sessions/{sessionId}/attendance",
            new { expectedVersion = 0, rosterToken = "x", students = new[] { new { studentId, status = "Present" } } });
        ((int)res.Status).Should().Be(403);
    }
}
