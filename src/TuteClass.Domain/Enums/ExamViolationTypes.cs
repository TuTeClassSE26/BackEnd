namespace TuteClass.Domain.Enums;

public static class ExamViolationTypes
{
    public const string TabSwitch = "TAB_SWITCH";
    public const string WindowBlur = "WINDOW_BLUR";
    public const string FullscreenExit = "FULLSCREEN_EXIT";
    public const string CopyAttempt = "COPY_ATTEMPT";
    public const string PasteAttempt = "PASTE_ATTEMPT";
    public const string CutAttempt = "CUT_ATTEMPT";
    public const string ScreenshotAttempt = "SCREENSHOT_ATTEMPT";
    public const string ScreenRecordAttempt = "SCREEN_RECORD_ATTEMPT";

    public static bool IsValid(string? type) => type is TabSwitch or WindowBlur or FullscreenExit
        or CopyAttempt or PasteAttempt or CutAttempt or ScreenshotAttempt or ScreenRecordAttempt;
}
