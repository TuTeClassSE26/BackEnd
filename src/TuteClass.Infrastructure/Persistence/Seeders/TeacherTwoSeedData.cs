namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Giáo viên 2 + lớp Toán 9C + 20 học sinh (student21 → student40), theo file bàn giao
/// "tai-khoan-giao-vien-moi.md" (03/12/2026). Id là UUID v4 tạo sẵn trong file — không đổi.
/// Các giá trị "[BỔ SUNG SAU]" đang dùng giá trị tạm.
/// </summary>
public static class TeacherTwoSeedData
{
    /// <summary>Config key; on Docker set env var <c>TeacherTwoSeed__Password</c>.</summary>
    public const string PasswordConfigKey = "TeacherTwoSeed:Password";

    public static readonly Guid TeacherUserId = Guid.Parse("ac51e957-86c1-46a7-93f2-2b240d0f5a8e");
    public static readonly Guid TeacherProfileId = Guid.Parse("b37127ea-6307-4370-ac41-d6416a04d1b9");
    public static readonly Guid TeacherSubjectToanId = Guid.Parse("b77645ed-3be8-4e89-8547-41f5add5eea8");
    public const string TeacherEmail = "teacher2@tuteclass.local";
    public const string TeacherFullName = "Giáo viên 2";

    public static readonly Guid ClassId = Guid.Parse("1c902014-8543-4ac1-8bff-37cbd4b3484f");
    public const string ClassName = "Toán 9C";

    /// <summary>Tạm: 01/12/2026 07:00 giờ Việt Nam.</summary>
    public static readonly DateTime JoinedAtUtc = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    public sealed record Student(
        Guid UserId,
        Guid ProfileId,
        Guid ClassStudentId,
        string FullName,
        string Email);

    public static readonly Student[] Students =
    [
        new(Guid.Parse("46b54022-8f45-405a-94e2-a12a8b2bcc2a"), Guid.Parse("dbd026a5-1d48-4225-9c05-839f78e52ff8"), Guid.Parse("ea1bb6d9-3ba6-4b5a-9bfb-b6aa3334d6fe"), "Trần Minh Châu", "student21@tuteclass.local"),
        new(Guid.Parse("88e329d1-061a-4574-aa68-806c08b7cf6f"), Guid.Parse("fc338df9-6e58-41b0-8dd2-899384ffd0eb"), Guid.Parse("9d5ebf01-b01d-49d3-b4c7-d8453a618678"), "Lê Hoàng Long", "student22@tuteclass.local"),
        new(Guid.Parse("ee692a97-3eea-4581-b1e7-ba28748e656c"), Guid.Parse("cffbb221-b4e3-437d-9560-b28230c76795"), Guid.Parse("2f25228e-163c-4c1e-b2db-af0fde5588e0"), "Phạm Thu Trang", "student23@tuteclass.local"),
        new(Guid.Parse("68e7cb6d-7ad5-4a60-859b-04023cdba6b2"), Guid.Parse("72c14573-ca4a-4d9c-b55f-520e518e7b94"), Guid.Parse("c74cb7b3-2a28-4531-a5e9-946d1b1081c9"), "Nguyễn Đăng Khoa", "student24@tuteclass.local"),
        new(Guid.Parse("d13ddc9c-245f-4097-87b9-0eb80380493b"), Guid.Parse("cf06fd9f-e186-40b3-acf5-9a08cd202822"), Guid.Parse("680457ff-3b82-49df-a693-f50e84e8a2f2"), "Võ Ngọc Hân", "student25@tuteclass.local"),
        new(Guid.Parse("32364408-62b0-4fa0-ae25-1441c6477a0a"), Guid.Parse("594539b0-9d0b-423c-9738-67ce5e703d4e"), Guid.Parse("d9d087c2-ebb3-4c9f-93dc-f73c119dccd7"), "Đặng Gia Huy", "student26@tuteclass.local"),
        new(Guid.Parse("2b245888-2dc8-4144-be61-810861ac5ddd"), Guid.Parse("7edcd6d7-fddc-45d7-9c5f-4785b3da7a73"), Guid.Parse("5a3bf199-0f4c-493e-8c85-4d9fb7890d01"), "Bùi Khánh Linh", "student27@tuteclass.local"),
        new(Guid.Parse("153d5d45-a46b-459e-891c-f91ef19c6aef"), Guid.Parse("f76684d9-4957-484f-a44d-c25c2b794f98"), Guid.Parse("92e63e37-9db8-4dd8-a409-2a6bf082c7ec"), "Huỳnh Tấn Phát", "student28@tuteclass.local"),
        new(Guid.Parse("2345256d-8f53-4cfb-a7fd-99de79aaf825"), Guid.Parse("8b9d7d39-98f1-4556-837b-955138d52f68"), Guid.Parse("c52c79f9-a2bd-44fe-8a2e-caeddacaffe5"), "Đỗ Thùy Dương", "student29@tuteclass.local"),
        new(Guid.Parse("181c1ff6-157a-4eec-94dc-ebeb7081e827"), Guid.Parse("2d732477-c651-4e52-a068-360bec37e606"), Guid.Parse("02f1bbe8-8c3e-48c2-abd4-5419b9b893da"), "Ngô Anh Tuấn", "student30@tuteclass.local"),
        new(Guid.Parse("3018bda7-3349-4e1c-988c-6a67d61efdcf"), Guid.Parse("182f3bce-ae3a-4580-b83c-82685f710779"), Guid.Parse("1adcce41-7f55-433a-ab6c-b83eb0bb1896"), "Dương Bảo Ngọc", "student31@tuteclass.local"),
        new(Guid.Parse("697e96e3-612b-4a6b-bedf-328d4e3458f2"), Guid.Parse("0e40c781-eb06-4977-a0f5-d88b12ed4dce"), Guid.Parse("ec84f715-3994-4d42-94c4-9475e9cbc58e"), "Lý Thành Đạt", "student32@tuteclass.local"),
        new(Guid.Parse("51d310be-e98b-43b0-b327-b1042cc477f3"), Guid.Parse("fb661df1-6e37-42ca-91e7-a3e941c14e43"), Guid.Parse("d1ca5e00-5d59-401d-9652-05c920996da6"), "Trịnh Mỹ Duyên", "student33@tuteclass.local"),
        new(Guid.Parse("b2e3ef19-a932-47ce-9034-a98ffdfdd20b"), Guid.Parse("e93db296-8d79-454b-956e-645c2672dd6c"), Guid.Parse("4ec719dd-3992-448b-ba38-661d9e42d1a4"), "Phan Văn Hiếu", "student34@tuteclass.local"),
        new(Guid.Parse("ccb6b4a9-d31d-41f3-816a-6f67b77ecbc5"), Guid.Parse("52d18639-be12-4a64-8566-1d61fbbfbabd"), Guid.Parse("0be4ab18-39db-4f7e-be65-571bd67bc542"), "Cao Thị Yến", "student35@tuteclass.local"),
        new(Guid.Parse("fd102d8b-f060-4a99-91e4-71616607e2f3"), Guid.Parse("9cf22499-e188-4053-ad56-e289ec973e7f"), Guid.Parse("b10e5748-ccbf-422a-bfbf-9997fc6272ba"), "Mai Đức Thịnh", "student36@tuteclass.local"),
        new(Guid.Parse("cb2273fc-321c-410e-91fc-11b9acdf11d8"), Guid.Parse("e74b8a21-568a-4960-9579-bc963ef121c8"), Guid.Parse("305c5464-a85c-4fc2-8ee7-d9fc13bb8062"), "Tạ Quỳnh Như", "student37@tuteclass.local"),
        new(Guid.Parse("bc631ae0-7e24-4153-8b43-41112b836cf1"), Guid.Parse("2953dd3f-889d-4198-810e-f74257716db8"), Guid.Parse("da7866db-1128-469b-9873-57c18e202420"), "Hồ Minh Trí", "student38@tuteclass.local"),
        new(Guid.Parse("51ff0714-a7e3-4770-849c-1d762bcc4d7a"), Guid.Parse("bae33249-7d2b-4f2a-9a70-af9e533e4bd8"), Guid.Parse("97f0c35c-43d2-4f1c-b453-b2853a8ac386"), "Lâm Hải Đăng", "student39@tuteclass.local"),
        new(Guid.Parse("d1461e68-3cfc-41fd-8c82-124e497e176a"), Guid.Parse("60a01a87-3806-48a8-9264-caff05fdcdea"), Guid.Parse("2047490a-308a-46b4-9f59-2f68c7cb415f"), "Châu Kim Ngân", "student40@tuteclass.local")
    ];
}
