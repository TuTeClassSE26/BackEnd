// TuteClass: single-file DBML. Copy this entire file into dbdiagram.io.
// REVIEW ERD ONLY: monochrome; PK -> FK -> main business fields.
// All 62 tables and 104 relationships remain visible. ONLY chat tables hide audit/technical fields.
// Every other module displays its full column set.
// Hidden fields and dependent indexes are retained as comments for reference/restoration.
// This is a presentation projection, NOT a complete database schema. Do not generate migrations/DDL from it.
// No backend entity, migration or live database has been changed.
// PostgreSQL aliases: timestamptz = timestamp with time zone; varchar(n) = character varying(n).
// Source: ApplicationDbContextModelSnapshot.cs, migration 20260917055731_DropChatNotificationPreferences.
// Tuition/ClassSettings fields and the tuition-payment index were synchronized with
// 20261005165148_AddTuitionSettlement and 20261005201227_AddSessionTuitionCycles on 2026-10-06;
// other modules retain their existing projection.
//
// CANVAS LAYOUT (guidance only; DBML does not store table coordinates or line bend points):
// Put Identity near Classes and Chat, not at the opposite edge of the canvas.
// Arrange Class Management -> Teaching -> Assignments as adjacent clusters.
// Question Bank, Exam Import, Submissions and Grading belong to Assignments; keep Analytics nearby.
// Place Chat beside Identity and Class Management.
// Pack tables into aligned rows inside each group; reserve clear corridors between groups.
// After positioning tables, use Adjustable Relationship Lines to route around table rectangles.
// Save the diagram to preserve canvas positions and routes; pasting DBML alone cannot reproduce them.
// Documentation: https://docs.dbdiagram.io/release-notes/2024-03-adjustable-relationship-lines/
//
TableGroup identity [color: #64748B] {
  Users
  TeacherProfiles
  StudentProfiles
  Roles
  RefreshTokens
  UserTokens
}

TableGroup class_management [color: #64748B] {
  Subjects
  TeacherSubjects
  SubjectRequests
  Classes
  ClassStudents
  ClassSettings
  ClassInvitations
  ClassNotes
  ClassTodos
}

TableGroup teaching [color: #64748B] {
  SchedulePatterns
  ClassSessions
  Lessons
  Attendance
  LearningMaterials
  Comments
}

TableGroup assignments [color: #64748B] {
  QuestionBankItems
  QuestionBankQuestions
  QuestionBankQuestionOptions
  QuestionBankAttachments
  ExamImportJobs
  ExamImportQuestionCorrections
  Assignments
  AssignmentQuestions
  AssignmentQuestionOptions
  AssignmentAttachments
  AssignmentAttempts
  StudentAnswers
  AssignmentSubmissions
  Grades
}

TableGroup learning_analytics [color: #64748B] {
  Topics
  QuestionTopics
  StudentTopicPerformances
  StudentAssessmentComments
  StudentRiskAlerts
}

TableGroup tuition [color: #64748B] {
  TuitionInvoices
  TuitionPayments
}

TableGroup chat [color: #64748B] {
  ChatConversations
  ChatMembershipPeriods
  ChatReadStates
  ChatUserPreferences
  ChatOutbox
  ChatMessages
  ChatAttachments
  ChatMessageLinks
  ChatMessageMentions
  ChatMessagePins
  ChatReactions
  ChatMessageUserStates
}

TableGroup notifications [color: #64748B] {
  Notifications
  NotificationTemplates
  NotificationOutbox
}

TableGroup ai_operations [color: #64748B] {
  AIRequests
  AIUsageLimits
  OutboxMessages
  ProcessedEvents
  ActivityLogs
  __SeedHistory
}

Table Users [headercolor: #475569] {
  UserId uuid [pk, not null]
  RoleId integer [not null]
  AvatarUrl varchar(500)
  Email varchar(255) [not null]
  EmailVerified boolean [not null]
  FullName varchar(255) [not null]
  GoogleId varchar(128)
  LastLoginAt timestamptz
  PasswordHash varchar(512)
  Phone varchar(20)
  Provider varchar(30) [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    Email [name: 'UX_Users_Email', unique]
    RoleId [name: 'IX_Users_RoleId']
  }
}

Table TeacherProfiles [headercolor: #475569] {
  TeacherId uuid [pk, not null]
  UserId uuid [not null]
  BankAccountHolderName varchar(255)
  BankAccountNumber varchar(50)
  BankName varchar(100)
  Bio text
  IsVip boolean [not null]
  TeachingWindowEnd time [not null]
  TeachingWindowStart time [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    UserId [name: 'UX_TeacherProfiles_UserId', unique]
  }
}

Table StudentProfiles [headercolor: #475569] {
  StudentId uuid [pk, not null]
  UserId uuid [not null]
  DateOfBirth timestamptz
  ParentName varchar(255)
  ParentPhone varchar(20)
  SchoolName varchar(255)
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    UserId [name: 'UX_StudentProfiles_UserId', unique]
  }
}

Table Roles [headercolor: #475569] {
  RoleId integer [pk, not null]
  Description text
  RoleName varchar(50) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    RoleName [name: 'UX_Roles_RoleName', unique]
  }
}

Table RefreshTokens [headercolor: #475569] {
  RefreshTokenId uuid [pk, not null]
  UserId uuid [not null]
  CreatedByIp varchar(64)
  ExpiresAt timestamptz [not null]
  ReplacedByTokenHash varchar(512)
  RevokedAt timestamptz
  RevokedByIp varchar(64)
  TokenHash varchar(512) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    TokenHash [name: 'UX_RefreshTokens_TokenHash', unique]
    (UserId, ExpiresAt) [name: 'IX_RefreshTokens_UserId_ExpiresAt']
  }
}

Table UserTokens [headercolor: #475569] {
  UserTokenId uuid [pk, not null]
  UserId uuid [not null]
  ExpiresAt timestamptz [not null]
  RevokedAt timestamptz
  TokenHash varchar(256) [not null]
  TokenType varchar(80) [not null]
  UsedAt timestamptz
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    TokenHash [name: 'UX_UserTokens_TokenHash', unique]
    (TokenType, ExpiresAt) [name: 'IX_UserTokens_TokenType_ExpiresAt']
    (UserId, TokenType) [name: 'IX_UserTokens_UserId_TokenType']
  }
}

Table Subjects [headercolor: #475569] {
  SubjectId uuid [pk, not null]
  Description text
  NormalizedName varchar(255) [not null]
  Status varchar(30) [not null]
  SubjectName varchar(255) [not null]
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    NormalizedName [name: 'UX_Subjects_NormalizedName', unique]
  }
}

Table TeacherSubjects [headercolor: #475569] {
  TeacherSubjectId uuid [pk, not null]
  SubjectId uuid [not null]
  TeacherId uuid [not null]
  IsPrimary boolean [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    SubjectId [name: 'IX_TeacherSubjects_SubjectId']
    (TeacherId, SubjectId) [name: 'UX_TeacherSubjects_TeacherId_SubjectId', unique]
  }
}

Table SubjectRequests [headercolor: #475569] {
  SubjectRequestId uuid [pk, not null]
  ApprovedSubjectId uuid
  RequestedByTeacherId uuid [not null]
  ReviewedByAdminId uuid
  Description text
  NormalizedName varchar(255) [not null]
  ReviewNote text
  ReviewedAt timestamptz
  Status varchar(30) [not null]
  SubjectName varchar(255) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (ApprovedSubjectId, ReviewedByAdminId, Status)
    (ReviewedByAdminId, Status)
    Status [name: 'IX_SubjectRequests_Status']
    (RequestedByTeacherId, NormalizedName) [name: 'UX_SubjectRequests_Teacher_NormalizedName_Pending', unique]
  }
}

Table Classes [headercolor: #475569] {
  ClassId uuid [pk, not null]
  SubjectId uuid [not null]
  TeacherId uuid [not null]
  ClassName varchar(255) [not null]
  Description text
  FeeAmount numeric(12,2) [not null]
  FeeType varchar(30) [not null]
  GradeLevel varchar(20) [not null]
  ImageUrl varchar(1000)
  NormalizedClassName varchar(255) [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    GradeLevel [name: 'IX_Classes_GradeLevel']
    SubjectId [name: 'IX_Classes_SubjectId']
    TeacherId [name: 'IX_Classes_TeacherId']
    (TeacherId, NormalizedClassName) [name: 'UX_Classes_TeacherId_NormalizedClassName', unique]
  }
}

Table ClassStudents [headercolor: #475569] {
  TuitionStartDate date
  TuitionEndDate date
  ClassStudentId uuid [pk, not null]
  ClassId uuid [not null]
  StudentId uuid [not null]
  JoinedAt timestamptz [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (StudentId, ClassId)
    (ClassId, StudentId) [name: 'UX_ClassStudents_ClassId_StudentId', unique]
  }
}

Table ClassSettings [headercolor: #475569] {
  ClassId uuid [pk, not null]
  AllowFeedActivity boolean [not null]
  AllowStudentLeave boolean [not null]
  RequireStudentApproval boolean [not null]
  SessionDurationMinutes integer [not null]
  TuitionCycleMonths integer [not null, default: 1, note: 'Monthly: positive integer 1..120']
  TuitionCycleSessions integer [not null, default: 8, note: 'PerSession: positive integer 1..10000; bill when class completes cycle']
  TuitionStartMonth integer [not null, default: 1]
  TuitionStartDate date
  TuitionEndDate date
  TuitionPerSessionPricing boolean [not null, default: false, note: 'Explicit opt-in; FeeAmount becomes a per-session price']
  TuitionEffectiveFrom timestamptz
}

Table ClassInvitations [headercolor: #475569] {
  InvitationId uuid [pk, not null]
  ClassId uuid [not null]
  CreatedByUserId uuid [not null]
  ExpiresAt timestamptz
  InviteCode varchar(20) [not null]
  InviteToken varchar(128) [not null]
  IsActive boolean [not null]
  MaxUses integer
  UsedCount integer [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (ClassId, CreatedByUserId, InviteCode)
    (CreatedByUserId, InviteCode)
    InviteCode [name: 'UX_ClassInvitations_InviteCode', unique]
    InviteToken [name: 'UX_ClassInvitations_InviteToken', unique]
  }
}

Table ClassNotes [headercolor: #475569] {
  ClassNoteId uuid [pk, not null]
  ClassId uuid [not null]
  CreatedByUserId uuid [not null]
  Content text [not null]
  CreatedAt timestamptz [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    (CreatedByUserId, ClassId, CreatedAt)
    (ClassId, CreatedAt) [name: 'IX_ClassNotes_ClassId_CreatedAt']
  }
}

Table ClassTodos [headercolor: #475569] {
  ClassTodoId uuid [pk, not null]
  ClassId uuid [not null]
  OwnerUserId uuid [not null]
  DueAt timestamptz
  IsCompleted boolean [not null]
  Title varchar(500) [not null]
  CreatedAt timestamptz [not null]
  UpdatedAt timestamptz

  indexes {
    (OwnerUserId, ClassId, IsCompleted, CreatedAt)
    (ClassId, OwnerUserId, IsCompleted, CreatedAt) [name: 'IX_ClassTodos_ClassId_OwnerUserId_IsCompleted_CreatedAt']
  }
}

Table SchedulePatterns [headercolor: #475569] {
  PatternId uuid [pk, not null]
  ClassId uuid [not null]
  DaysOfWeek varchar(64) [not null]
  EndDate timestamptz
  EndTime varchar(8) [not null]
  Occurrences integer
  RepeatEndType varchar(30) [not null]
  StartDate timestamptz [not null]
  StartTime varchar(8) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    ClassId
  }
}

Table ClassSessions [headercolor: #475569] {
  SessionId uuid [pk, not null]
  ClassId uuid [not null]
  PatternId uuid
  CancellationReason varchar(500)
  EndDateTime timestamptz [not null]
  Location varchar(255)
  MeetingLink varchar(500)
  StartDateTime timestamptz [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    PatternId [name: 'IX_ClassSessions_PatternId']
    (ClassId, StartDateTime) [name: 'IX_ClassSessions_ClassId_StartDateTime']
  }
}

Table Lessons [headercolor: #475569] {
  LessonId uuid [pk, not null]
  SessionId uuid [not null]
  ContentSummary text
  TeacherNote text
  Title varchar(255) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    SessionId [name: 'UX_Lessons_SessionId', unique]
  }
}

Table Attendance [headercolor: #475569] {
  AttendanceId uuid [pk, not null]
  LessonId uuid [not null]
  StudentId uuid [not null]
  CheckedAt timestamptz
  Reason text
  Status varchar(20) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (StudentId, LessonId)
    (LessonId, StudentId) [name: 'UX_Attendance_LessonId_StudentId', unique]
  }
}

Table LearningMaterials [headercolor: #475569] {
  MaterialId uuid [pk, not null]
  ClassId uuid [not null]
  LessonId uuid
  UploadedByUserId uuid [not null]
  AIProcessed boolean [not null]
  ExtractedText text
  FileName varchar(255)
  FileUrl varchar(500) [not null]
  MaterialType varchar(50) [not null]
  Summary text
  Title varchar(255) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    ClassId
    LessonId
    UploadedByUserId
  }
}

Table Comments [headercolor: #475569] {
  CommentId uuid [pk, not null]
  AssignmentId uuid
  LessonId uuid
  ParentCommentId uuid
  UserId uuid [not null]
  Content text [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    AssignmentId [name: 'IX_Comments_AssignmentId']
    LessonId [name: 'IX_Comments_LessonId']
    ParentCommentId [name: 'IX_Comments_ParentCommentId']
    UserId
  }
}

Table QuestionBankItems [headercolor: #475569] {
  BankItemId uuid [pk, not null]
  SubjectId uuid
  TeacherId uuid [not null]
  AIGenerated boolean [not null]
  AssignmentType varchar(50)
  Description text
  DurationMinutes integer
  IsExamTemplate boolean [not null]
  Rubric text
  Title varchar(255) [not null]
  TotalScore numeric(5,2)
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    (SubjectId, TeacherId)
    TeacherId [name: 'IX_QuestionBankItems_TeacherId']
    (TeacherId, SubjectId) [name: 'IX_QuestionBankItems_TeacherId_SubjectId']
  }
}

Table QuestionBankQuestions [headercolor: #475569] {
  BankQuestionId uuid [pk, not null]
  BankItemId uuid [not null]
  Content text [not null]
  OrderIndex integer [not null]
  QuestionType varchar(30) [not null]
  Score numeric(5,2) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (BankItemId, OrderIndex) [name: 'IX_QuestionBankQuestions_BankItemId_OrderIndex']
  }
}

Table QuestionBankQuestionOptions [headercolor: #475569] {
  BankOptionId uuid [pk, not null]
  BankQuestionId uuid [not null]
  Content text [not null]
  IsCorrect boolean [not null]
  OrderIndex integer
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    BankQuestionId [name: 'IX_QuestionBankQuestionOptions_BankQuestionId']
  }
}

Table QuestionBankAttachments [headercolor: #475569] {
  BankAttachmentId uuid [pk, not null]
  BankItemId uuid [not null]
  FileName varchar(255) [not null]
  FileType varchar(50) [not null]
  FileUrl varchar(500) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    BankItemId [name: 'IX_QuestionBankAttachments_BankItemId']
  }
}

Table Assignments [headercolor: #475569] {
  AssignmentId uuid [pk, not null]
  ClassId uuid [not null]
  CreatedByTeacherId uuid [not null]
  LessonId uuid
  SessionId uuid
  SourceBankItemId uuid
  AIGenerated boolean [not null]
  AllowLateSubmission boolean [not null]
  AssignmentType varchar(50)
  Deadline timestamptz
  Description text
  DurationMinutes integer
  IsExam boolean [not null]
  Rubric text
  Status varchar(30) [not null]
  Title varchar(255) [not null]
  TotalScore numeric(5,2)
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    (CreatedByTeacherId, LessonId, SessionId, SourceBankItemId)
    (LessonId, SessionId, SourceBankItemId)
    (SessionId, SourceBankItemId)
    SourceBankItemId [name: 'IX_Assignments_SourceBankItemId']
    (ClassId, Deadline) [name: 'IX_Assignments_ClassId_Deadline']
    (ClassId, IsExam) [name: 'IX_Assignments_ClassId_IsExam']
    (ClassId, SessionId) [name: 'IX_Assignments_ClassId_SessionId']
  }
}

Table AssignmentQuestions [headercolor: #475569] {
  QuestionId uuid [pk, not null]
  AssignmentId uuid [not null]
  Content text [not null]
  OrderIndex integer [not null]
  QuestionType varchar(30) [not null]
  Score numeric(5,2) [not null]
  CurriculumNodeId uuid
  CognitiveLevel varchar(20)
  TagSource varchar(20)
  TagConfidence numeric(4,3)
  TagConfirmed boolean [not null, default: false]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (AssignmentId, OrderIndex) [name: 'IX_AssignmentQuestions_AssignmentId_OrderIndex']
    CurriculumNodeId [name: 'IX_AssignmentQuestions_CurriculumNodeId']
  }
}

Table AssignmentQuestionOptions [headercolor: #475569] {
  OptionId uuid [pk, not null]
  QuestionId uuid [not null]
  Content text [not null]
  IsCorrect boolean [not null]
  OrderIndex integer
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    QuestionId [name: 'IX_AssignmentQuestionOptions_QuestionId']
  }
}

Table AssignmentAttachments [headercolor: #475569] {
  AttachmentId uuid [pk, not null]
  AssignmentId uuid [not null]
  FileName varchar(255) [not null]
  FileType varchar(50) [not null]
  FileUrl varchar(500) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    AssignmentId [name: 'IX_AssignmentAttachments_AssignmentId']
  }
}

Table AssignmentAttempts [headercolor: #475569] {
  AttemptId uuid [pk, not null]
  AssignmentId uuid [not null]
  StudentId uuid [not null]
  ConcurrencyToken uuid [not null]
  ExpiresAt timestamptz
  Score numeric(5,2)
  StartedAt timestamptz [not null]
  Status varchar(30) [not null]
  SubmittedAt timestamptz
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    StudentId [name: 'IX_AssignmentAttempts_StudentId']
    (AssignmentId, StudentId) [name: 'IX_AssignmentAttempts_AssignmentId_StudentId']
    (AssignmentId, StudentId) [name: 'UX_AssignmentAttempts_Active_AssignmentId_StudentId', unique]
  }
}

Table StudentAnswers [headercolor: #475569] {
  AnswerId uuid [pk, not null]
  AttemptId uuid [not null]
  QuestionId uuid [not null]
  SelectedOptionId uuid
  AnswerText text
  Feedback text
  Score numeric(5,2)
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (QuestionId, SelectedOptionId, AttemptId)
    (SelectedOptionId, AttemptId, QuestionId)
    (AttemptId, QuestionId) [name: 'UX_StudentAnswers_AttemptId_QuestionId', unique]
  }
}

Table AssignmentSubmissions [headercolor: #475569] {
  SubmissionId uuid [pk, not null]
  AssignmentId uuid [not null]
  StudentId uuid [not null]
  AIReview text
  Content text
  FileName varchar(255)
  FileUrl varchar(500)
  SimilarityScore numeric(5,2)
  Status varchar(30) [not null]
  SubmittedAt timestamptz
  TeacherFeedback text
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (StudentId, AssignmentId)
    (AssignmentId, StudentId) [name: 'UX_AssignmentSubmissions_AssignmentId_StudentId', unique]
  }
}

Table Grades [headercolor: #475569] {
  GradeId uuid [pk, not null]
  GradedByTeacherId uuid
  SubmissionId uuid [not null]
  Feedback text
  GradedAt timestamptz
  MaxScore numeric(5,2)
  Score numeric(5,2) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (GradedByTeacherId, SubmissionId)
    SubmissionId [name: 'UX_Grades_SubmissionId', unique]
  }
}

Table Topics [headercolor: #475569] {
  TopicId uuid [pk, not null]
  SubjectId uuid [not null]
  Description text
  TopicName varchar(255) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (SubjectId, TopicName) [name: 'UX_Topics_SubjectId_TopicName', unique]
  }
}

Table QuestionTopics [headercolor: #475569] {
  QuestionTopicId uuid [pk, not null]
  QuestionId uuid [not null]
  TopicId uuid [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    TopicId [name: 'IX_QuestionTopics_TopicId']
    (QuestionId, TopicId) [name: 'UX_QuestionTopics_QuestionId_TopicId', unique]
  }
}

Table StudentTopicPerformances [headercolor: #475569] {
  PerformanceId uuid [pk, not null]
  StudentId uuid [not null]
  TopicId uuid [not null]
  AvgScore numeric(5,2) [not null]
  MasteryLevel varchar(50) [not null]
  WeaknessLevel varchar(50) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (TopicId, StudentId)
    (StudentId, TopicId) [name: 'UX_StudentTopicPerformance_StudentId_TopicId', unique]
  }
}

Table StudentAssessmentComments [headercolor: #475569] {
  CommentId uuid [pk, not null]
  StudentId uuid [not null]
  SubjectId uuid [not null]
  InputHash varchar(64) [not null]
  OutputJson jsonb [not null]
  GeneratedAt timestamptz [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    SubjectId
    (StudentId, SubjectId) [name: 'UX_StudentAssessmentComments_StudentId_SubjectId', unique]
  }
}

Table StudentRiskAlerts [headercolor: #475569] {
  AlertId uuid [pk, not null]
  ClassId uuid [not null]
  StudentId uuid [not null]
  AlertType varchar(50) [not null]
  IsResolved boolean [not null]
  Reason text [not null]
  ResolvedAt timestamptz
  ResolvedByUserId uuid
  RiskLevel varchar(20) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    StudentId [name: 'IX_StudentRiskAlerts_StudentId']
    (ClassId, IsResolved) [name: 'IX_StudentRiskAlerts_ClassId_IsResolved']
  }
}

Table TuitionInvoices [headercolor: #475569] {
  InvoiceId uuid [pk, not null]
  ClassId uuid [not null]
  StudentId uuid [not null]
  Amount numeric(12,2) [not null]
  AdjustedAmount numeric(12,2) [note: 'Effective payable amount; original Amount is retained']
  ReviewDeadline timestamptz
  PublishedAt timestamptz
  DueDate timestamptz [not null]
  Month integer [not null]
  PeriodMonths integer [not null, default: 1]
  PeriodStart timestamptz [not null]
  PeriodEnd timestamptz [not null]
  PeriodNumber integer [not null, default: 1]
  CycleSessions integer [not null, default: 0]
  FeeType varchar(30) [not null]
  UnitAmount numeric(12,2) [not null]
  Units integer [not null]
  Status varchar(30) [not null, note: 'Draft, Review, Unpaid, Pending, Paid; only published debt can be overdue']
  Year integer [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (StudentId, ClassId, Month, Year)
    (ClassId, StudentId, PeriodStart) [name: 'UX_TuitionInvoices_ClassId_StudentId_PeriodStart', unique, note: 'Partial: IsDeleted = false']
  }
}

Table TuitionPayments [headercolor: #475569] {
  PaymentId uuid [pk, not null]
  InvoiceId uuid [not null]
  Amount numeric(12,2) [not null]
  Note text
  PaidAt timestamptz [not null]
  PaymentMethod varchar(50) [not null]
  Status varchar(30) [not null, note: 'Pending, Confirmed, Rejected']
  ReportedByUserId uuid [not null, note: 'Business audit, not a database FK']
  ReviewedByUserId uuid [note: 'Business audit, not a database FK']
  ReviewedAt timestamptz
  BankBin varchar(6)
  BankAccountNumber varchar(50)
  BankAccountHolderName varchar(255)
  TransferContent varchar(25)
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    InvoiceId [name: 'IX_TuitionPayments_InvoiceId', unique, note: 'Partial index: IsDeleted = false AND Status IN (Pending, Confirmed); DBML cannot enforce this predicate']
  }
}

Table ChatConversations [headercolor: #475569] {
  ConversationId uuid [pk, not null]
  ClassId uuid [not null]
  StudentUserId uuid
  TeacherUserId uuid
  Kind varchar(20) [not null]
  LastSequence bigint [not null]
  Status varchar(30) [not null]

  indexes {
    ClassId [name: 'UX_ChatConversations_Class_ClassId', unique]
    (StudentUserId, TeacherUserId, ClassId, Kind)
    (TeacherUserId, ClassId, Kind)
    (ClassId, Kind) [name: 'IX_ChatConversations_ClassId_Kind']
    (ClassId, TeacherUserId, StudentUserId) [name: 'UX_ChatConversations_Direct_Pair', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatMembershipPeriods [headercolor: #475569] {
  MembershipPeriodId uuid [pk, not null]
  ClassStudentId uuid
  ConversationId uuid [not null]
  UserId uuid [not null]
  EndSequence bigint
  ExitReason varchar(30)
  ExitedAt timestamptz
  HistoryRevokedAt timestamptz
  JoinedAt timestamptz [not null]
  StartSequence bigint [not null]

  indexes {
    (ClassStudentId, UserId, ConversationId)
    (UserId, ConversationId)
    (ConversationId, UserId) [name: 'UX_ChatMembershipPeriods_Open', unique]
    (ConversationId, UserId, StartSequence) [name: 'IX_ChatMembershipPeriods_ConversationId_UserId_StartSequence']
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatReadStates [headercolor: #475569] {
  ReadStateId uuid [pk, not null]
  ConversationId uuid [not null]
  UserId uuid [not null]
  LastReadSequence bigint [not null]

  indexes {
    (UserId, ConversationId)
    (ConversationId, UserId) [name: 'UX_ChatReadStates_ConversationId_UserId', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatUserPreferences [headercolor: #475569] {
  UserPreferenceId uuid [pk, not null]
  UserId uuid [not null]
  DoNotDisturb boolean [not null]
  SoundEnabled boolean [not null]

  indexes {
    UserId [name: 'UX_ChatUserPreferences_UserId', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatOutbox [headercolor: #475569] {
  ChatOutboxId uuid [pk, not null]
  ConversationId uuid [not null]
  AttemptCount integer [not null]
  EventId uuid [not null]
  EventType varchar(80) [not null]
  NextAttemptAt timestamptz
  OccurredAt timestamptz [not null]
  Status varchar(30) [not null]

  indexes {
    (ConversationId, EventId)
    EventId [name: 'UX_ChatOutbox_EventId', unique]
    // Hidden index (uses omitted fields): OperationKey [name: 'UX_ChatOutbox_OperationKey', unique]
    (Status, NextAttemptAt, OccurredAt) [name: 'IX_ChatOutbox_Claim']
  }

  // Hidden for review: ClaimId uuid
  // Hidden for review: ErrorCode varchar(80)
  // Hidden for review: LeaseExpiresAt timestamptz
  // Hidden for review: OperationKey varchar(200) [not null]
  // Hidden for review: PayloadJson text [not null]
  // Hidden for review: RecipientUserIdsJson text [not null]
  // Hidden for review: SchemaVersion integer [not null]
  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: UpdatedAt timestamptz
}

Table ChatMessages [headercolor: #475569] {
  MessageId uuid [pk, not null]
  ConversationId uuid [not null]
  ReplyToMessageId uuid
  RetractedByUserId uuid
  SenderUserId uuid [not null]
  Kind varchar(20) [not null]
  RetractedAt timestamptz
  SentAt timestamptz [not null]
  Sequence bigint [not null]
  Text varchar(4000)

  indexes {
    ReplyToMessageId [name: 'IX_ChatMessages_ReplyToMessageId']
    (RetractedByUserId, SenderUserId, ConversationId, Sequence)
    (SenderUserId, ConversationId, Sequence)
    (ConversationId, Sequence) [name: 'UX_ChatMessages_ConversationId_Sequence', unique]
    // Hidden index (uses omitted fields): (ConversationId, SenderUserId, ClientMessageId) [name: 'UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId', unique]
  }

  // Hidden for review: ClientMessageId uuid [not null]
  // Hidden for review: ContentParts jsonb
  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatAttachments [headercolor: #475569] {
  AttachmentId uuid [pk, not null]
  ConversationId uuid [not null]
  MessageId uuid
  UploadedByUserId uuid [not null]
  ContentType varchar(120) [not null]
  ExpiresAt timestamptz
  MediaKind varchar(20) [not null]
  OriginalFileName varchar(255) [not null]
  SizeBytes bigint [not null]
  Status varchar(20) [not null]

  indexes {
    (UploadedByUserId, MessageId, AttachmentId)
    (MessageId, AttachmentId) [name: 'UX_ChatAttachments_MessageId_AttachmentId', unique]
    (Status, ExpiresAt) [name: 'IX_ChatAttachments_Status_ExpiresAt']
    (ConversationId, UploadedByUserId, Status) [name: 'IX_ChatAttachments_Conversation_Uploader_Status']
  }

  // Hidden for review: BucketName varchar(120) [not null]
  // Hidden for review: DurationMs integer
  // Hidden for review: Height integer
  // Hidden for review: ObjectKey varchar(400) [not null]
  // Hidden for review: S3VersionId varchar(200)
  // Hidden for review: Sha256 varchar(64) [not null]
  // Hidden for review: StorageRegion varchar(40) [not null]
  // Hidden for review: Width integer
  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatMessageLinks [headercolor: #475569] {
  MessageLinkId uuid [pk, not null]
  ConversationId uuid [not null]
  MessageId uuid [not null]
  Host varchar(253) [not null]
  Title varchar(256) [not null]
  Url varchar(2048) [not null]

  indexes {
    (ConversationId, MessageId) [name: 'IX_ChatMessageLinks_ConversationId_MessageId']
    (MessageId, Url) [name: 'UX_ChatMessageLinks_MessageId_Url', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatMessageMentions [headercolor: #475569] {
  MessageMentionId uuid [pk, not null]
  MentionedUserId uuid [not null]
  MessageId uuid [not null]

  indexes {
    MentionedUserId [name: 'IX_ChatMessageMentions_MentionedUserId']
    (MessageId, MentionedUserId) [name: 'UX_ChatMessageMentions_MessageId_MentionedUserId', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatMessagePins [headercolor: #475569] {
  MessagePinId uuid [pk, not null]
  ConversationId uuid [not null]
  MessageId uuid [not null]
  PinnedByUserId uuid [not null]
  UnpinnedByUserId uuid
  PinnedAt timestamptz [not null]
  Slot integer [not null]
  UnpinnedAt timestamptz

  indexes {
    (MessageId, PinnedByUserId, UnpinnedByUserId, ConversationId)
    (PinnedByUserId, UnpinnedByUserId, ConversationId, MessageId)
    (UnpinnedByUserId, ConversationId, MessageId)
    (ConversationId, MessageId) [name: 'UX_ChatMessagePins_ConversationId_MessageId', unique]
    (ConversationId, PinnedAt) [name: 'IX_ChatMessagePins_ConversationId_PinnedAt']
    (ConversationId, Slot) [name: 'UX_ChatMessagePins_ConversationId_Slot', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatReactions [headercolor: #475569] {
  ReactionId uuid [pk, not null]
  MessageId uuid [not null]
  UserId uuid [not null]
  EmojiCode varchar(16) [not null]

  indexes {
    (UserId, MessageId)
    (MessageId, UserId) [name: 'UX_ChatReactions_MessageId_UserId', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ChatMessageUserStates [headercolor: #475569] {
  MessageUserStateId uuid [pk, not null]
  MessageId uuid [not null]
  UserId uuid [not null]
  HiddenAt timestamptz [not null]

  indexes {
    UserId [name: 'IX_ChatMessageUserStates_UserId']
    (MessageId, UserId) [name: 'UX_ChatMessageUserStates_MessageId_UserId', unique]
  }

  // Hidden for review: CreatedAt timestamptz [not null]
  // Hidden for review: CreatedByUserId uuid
  // Hidden for review: DeletedAt timestamptz
  // Hidden for review: DeletedByUserId uuid
  // Hidden for review: IsDeleted boolean [not null]
  // Hidden for review: UpdatedAt timestamptz
  // Hidden for review: UpdatedByUserId uuid
}

Table ExamImportJobs [headercolor: #475569] {
  JobId uuid [pk, not null]
  AssignmentId uuid
  SessionId uuid [not null]
  SubjectId uuid [not null]
  TeacherId uuid [not null]
  CompletedAt timestamptz
  ConcurrencyToken uuid [not null]
  CurrentStage varchar(100)
  DocumentId uuid [not null]
  ErrorCode varchar(100)
  ErrorMessage varchar(1000)
  ExamName varchar(255) [not null]
  GradeId varchar(50) [not null]
  OriginalBucket varchar(100)
  OriginalFileName varchar(255) [not null]
  OriginalKey varchar(500)
  PreviewBucket varchar(100)
  PreviewKey varchar(500)
  Progress integer [not null]
  ResultBucket varchar(100)
  ResultKey varchar(500)
  Status varchar(30) [not null]
  TextbookSeriesId uuid
  QuestionPlanJson text
  TaggingWarning varchar(500)
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    AssignmentId [name: 'UX_ExamImportJobs_AssignmentId', unique]
    CreatedAt [name: 'IX_ExamImportJobs_CreatedAt']
    (SessionId, Status)
    Status [name: 'IX_ExamImportJobs_Status']
    (SubjectId, TeacherId)
    TeacherId [name: 'IX_ExamImportJobs_TeacherId']
    (TeacherId, CreatedAt) [name: 'IX_ExamImportJobs_TeacherId_CreatedAt']
    TextbookSeriesId [name: 'IX_ExamImportJobs_TextbookSeriesId']
  }
}

Table ExamImportQuestionCorrections [headercolor: #475569] {
  CorrectionId uuid [pk, not null]
  JobId uuid [not null]
  ChoicesJson text [not null]
  Content text [not null]
  Explanation text
  OrderIndex integer [not null]
  QuestionId uuid [not null]
  QuestionType varchar(30) [not null]
  Score numeric(5,2) [not null]
  CurriculumNodeId uuid
  CognitiveLevel varchar(20)
  TagSource varchar(20)
  TagConfidence numeric(4,3)
  TagConfirmed boolean [not null, default: false]
  CreatedAt timestamptz [not null]
  CreatedByUserId uuid
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz
  UpdatedByUserId uuid

  indexes {
    (JobId, QuestionId) [name: 'IX_ExamImportQuestionCorrections_JobId_QuestionId', unique]
    CurriculumNodeId [name: 'IX_ExamImportQuestionCorrections_CurriculumNodeId']
  }
}

Table Notifications [headercolor: #475569] {
  NotificationId uuid [pk, not null]
  UserId uuid [not null]
  Category varchar(30) [not null]
  ClassId uuid
  Content text [not null]
  EventId uuid
  IsRead boolean [not null]
  ReadAt timestamptz
  RelatedEntityId uuid
  RelatedEntityType varchar(50)
  RelatedName varchar(255)
  Summary varchar(500) [not null]
  Title varchar(255) [not null]
  Type varchar(50) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    UserId [name: 'IX_Notifications_UserId_Unread']
    (EventId, UserId) [name: 'UX_Notifications_EventId_UserId', unique]
    (UserId, IsRead) [name: 'IX_Notifications_UserId_IsRead']
    (UserId, CreatedAt, NotificationId) [name: 'IX_Notifications_UserId_CreatedAt_NotificationId']
  }
}

Table NotificationTemplates [headercolor: #475569] {
  TemplateId uuid [pk, not null]
  Content text [not null]
  Name varchar(100) [not null]
  Subject varchar(255) [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    Name [name: 'UX_NotificationTemplates_Name', unique]
  }
}

Table NotificationOutbox [headercolor: #475569] {
  NotificationOutboxId uuid [pk, not null]
  AttemptCount integer [not null]
  ClaimId uuid
  ClassId uuid
  EntityVersion varchar(100)
  ErrorCode varchar(80)
  EventId uuid [not null]
  EventType varchar(80) [not null]
  LeaseExpiresAt timestamptz
  NextAttemptAt timestamptz
  OccurredAt timestamptz [not null]
  OperationKey varchar(200) [not null]
  PayloadJson text [not null]
  RecipientUserIdsJson text [not null]
  RelatedEntityId uuid
  SchemaVersion integer [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]
  UpdatedAt timestamptz

  indexes {
    EventId [name: 'UX_NotificationOutbox_EventId', unique]
    OperationKey [name: 'UX_NotificationOutbox_OperationKey', unique]
    (Status, NextAttemptAt, OccurredAt) [name: 'IX_NotificationOutbox_Claim']
  }
}

Table AIRequests [headercolor: #475569] {
  AIRequestId uuid [pk, not null]
  UserId uuid [not null]
  Cost numeric(10,4)
  FeatureType varchar(50) [not null]
  Prompt text [not null]
  Response text
  TokenUsed integer [not null]
  CreatedAt timestamptz [not null]

  indexes {
    (UserId, CreatedAt) [name: 'IX_AIRequests_UserId_CreatedAt']
  }
}

Table AIUsageLimits [headercolor: #475569] {
  LimitId uuid [pk, not null]
  UserId uuid [not null]
  Month integer [not null]
  MonthlyTokenLimit integer [not null]
  UsedTokens integer [not null]
  Year integer [not null]
  CreatedAt timestamptz [not null]
  DeletedAt timestamptz
  DeletedByUserId uuid
  IsDeleted boolean [not null]
  UpdatedAt timestamptz

  indexes {
    (UserId, Month, Year) [name: 'UX_AIUsageLimits_UserId_Month_Year', unique]
  }
}

Table OutboxMessages [headercolor: #475569] {
  Id uuid [pk, not null]
  AggregateId varchar(100) [not null]
  ClaimExpiresAt timestamptz
  ClaimId uuid
  ConcurrencyToken uuid [not null]
  EventType varchar(150) [not null]
  LastError varchar(2000)
  NextRetryAt timestamptz
  Payload text [not null]
  PublishedAt timestamptz
  RetryCount integer [not null]
  Status varchar(30) [not null]
  CreatedAt timestamptz [not null]

  indexes {
    CreatedAt [name: 'IX_OutboxMessages_CreatedAt']
    (Status, ClaimExpiresAt) [name: 'IX_OutboxMessages_Status_ClaimExpiresAt']
    (Status, NextRetryAt) [name: 'IX_OutboxMessages_Status_NextRetryAt']
  }
}

Table ProcessedEvents [headercolor: #475569] {
  EventId varchar(150) [pk]
  EventType varchar(100) [not null]
  JobId uuid [not null]
  ProcessedAt timestamptz [not null]

  indexes {
    JobId [name: 'IX_ProcessedEvents_JobId']
    ProcessedAt [name: 'IX_ProcessedEvents_ProcessedAt']
  }
}

Table ActivityLogs [headercolor: #475569] {
  LogId uuid [pk, not null]
  UserId uuid
  Action varchar(100) [not null]
  Description text
  EntityId uuid
  EntityName varchar(100) [not null]
  CreatedAt timestamptz [not null]

  indexes {
    (EntityName, EntityId) [name: 'IX_ActivityLogs_EntityName_EntityId']
    (UserId, CreatedAt) [name: 'IX_ActivityLogs_UserId_CreatedAt']
  }
}

Table __SeedHistory [headercolor: #475569] {
  Id integer [pk, not null]
  AppliedAtUtc timestamptz [not null]
  Version varchar(50) [not null]
}

Ref: ActivityLogs.UserId > Users.UserId [color: #64748B]
Ref: AIRequests.UserId > Users.UserId [color: #64748B]
Ref: AIUsageLimits.UserId > Users.UserId [color: #64748B]
Ref: AssignmentAttachments.AssignmentId > Assignments.AssignmentId [color: #64748B]
Ref: AssignmentAttempts.AssignmentId > Assignments.AssignmentId [color: #64748B]
Ref: AssignmentAttempts.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: AssignmentQuestionOptions.QuestionId > AssignmentQuestions.QuestionId [color: #64748B]
Ref: AssignmentQuestions.AssignmentId > Assignments.AssignmentId [color: #64748B]
Ref: Assignments.ClassId > Classes.ClassId [color: #64748B]
Ref: Assignments.CreatedByTeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: Assignments.LessonId > Lessons.LessonId [color: #64748B]
Ref: Assignments.SessionId > ClassSessions.SessionId [color: #64748B]
Ref: Assignments.SourceBankItemId > QuestionBankItems.BankItemId [color: #64748B]
Ref: AssignmentSubmissions.AssignmentId > Assignments.AssignmentId [color: #64748B]
Ref: AssignmentSubmissions.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: Attendance.LessonId > Lessons.LessonId [color: #64748B]
Ref: Attendance.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: ChatAttachments.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatAttachments.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatAttachments.UploadedByUserId > Users.UserId [color: #64748B]
Ref: ChatConversations.ClassId > Classes.ClassId [color: #64748B]
Ref: ChatConversations.StudentUserId > Users.UserId [color: #64748B]
Ref: ChatConversations.TeacherUserId > Users.UserId [color: #64748B]
Ref: ChatMembershipPeriods.ClassStudentId > ClassStudents.ClassStudentId [color: #64748B]
Ref: ChatMembershipPeriods.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatMembershipPeriods.UserId > Users.UserId [color: #64748B]
Ref: ChatMessageLinks.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatMessageLinks.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatMessageMentions.MentionedUserId > Users.UserId [color: #64748B]
Ref: ChatMessageMentions.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatMessagePins.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatMessagePins.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatMessagePins.PinnedByUserId > Users.UserId [color: #64748B]
Ref: ChatMessagePins.UnpinnedByUserId > Users.UserId [color: #64748B]
Ref: ChatMessages.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatMessages.ReplyToMessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatMessages.RetractedByUserId > Users.UserId [color: #64748B]
Ref: ChatMessages.SenderUserId > Users.UserId [color: #64748B]
Ref: ChatMessageUserStates.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatMessageUserStates.UserId > Users.UserId [color: #64748B]
Ref: ChatOutbox.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatReactions.MessageId > ChatMessages.MessageId [color: #64748B]
Ref: ChatReactions.UserId > Users.UserId [color: #64748B]
Ref: ChatReadStates.ConversationId > ChatConversations.ConversationId [color: #64748B]
Ref: ChatReadStates.UserId > Users.UserId [color: #64748B]
Ref: ChatUserPreferences.UserId > Users.UserId [color: #64748B]
Ref: Classes.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: Classes.TeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: ClassInvitations.ClassId > Classes.ClassId [color: #64748B]
Ref: ClassInvitations.CreatedByUserId > Users.UserId [color: #64748B]
Ref: ClassNotes.ClassId > Classes.ClassId [color: #64748B]
Ref: ClassNotes.CreatedByUserId > Users.UserId [color: #64748B]
Ref: ClassSessions.ClassId > Classes.ClassId [color: #64748B]
Ref: ClassSessions.PatternId > SchedulePatterns.PatternId [color: #64748B]
Ref: Classes.ClassId - ClassSettings.ClassId [color: #64748B]
Ref: ClassStudents.ClassId > Classes.ClassId [color: #64748B]
Ref: ClassStudents.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: ClassTodos.ClassId > Classes.ClassId [color: #64748B]
Ref: ClassTodos.OwnerUserId > Users.UserId [color: #64748B]
Ref: Comments.AssignmentId > Assignments.AssignmentId [color: #64748B]
Ref: Comments.LessonId > Lessons.LessonId [color: #64748B]
Ref: Comments.ParentCommentId > Comments.CommentId [color: #64748B]
Ref: Comments.UserId > Users.UserId [color: #64748B]
Ref: Assignments.AssignmentId - ExamImportJobs.AssignmentId [color: #64748B]
Ref: ExamImportJobs.SessionId > ClassSessions.SessionId [color: #64748B]
Ref: ExamImportJobs.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: ExamImportJobs.TeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: ExamImportQuestionCorrections.JobId > ExamImportJobs.JobId [color: #64748B]
Ref: Grades.GradedByTeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: AssignmentSubmissions.SubmissionId - Grades.SubmissionId [color: #64748B]
Ref: LearningMaterials.ClassId > Classes.ClassId [color: #64748B]
Ref: LearningMaterials.LessonId > Lessons.LessonId [color: #64748B]
Ref: LearningMaterials.UploadedByUserId > Users.UserId [color: #64748B]
Ref: ClassSessions.SessionId - Lessons.SessionId [color: #64748B]
Ref: Notifications.UserId > Users.UserId [color: #64748B]
Ref: QuestionBankAttachments.BankItemId > QuestionBankItems.BankItemId [color: #64748B]
Ref: QuestionBankItems.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: QuestionBankItems.TeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: QuestionBankQuestionOptions.BankQuestionId > QuestionBankQuestions.BankQuestionId [color: #64748B]
Ref: QuestionBankQuestions.BankItemId > QuestionBankItems.BankItemId [color: #64748B]
Ref: QuestionTopics.QuestionId > AssignmentQuestions.QuestionId [color: #64748B]
Ref: QuestionTopics.TopicId > Topics.TopicId [color: #64748B]
Ref: RefreshTokens.UserId > Users.UserId [color: #64748B]
Ref: SchedulePatterns.ClassId > Classes.ClassId [color: #64748B]
Ref: StudentAnswers.AttemptId > AssignmentAttempts.AttemptId [color: #64748B]
Ref: StudentAnswers.QuestionId > AssignmentQuestions.QuestionId [color: #64748B]
Ref: StudentAnswers.SelectedOptionId > AssignmentQuestionOptions.OptionId [color: #64748B]
Ref: Users.UserId - StudentProfiles.UserId [color: #64748B]
Ref: StudentRiskAlerts.ClassId > Classes.ClassId [color: #64748B]
Ref: StudentRiskAlerts.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: StudentTopicPerformances.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: StudentTopicPerformances.TopicId > Topics.TopicId [color: #64748B]
Ref: StudentAssessmentComments.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: StudentAssessmentComments.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: SubjectRequests.ApprovedSubjectId > Subjects.SubjectId [color: #64748B]
Ref: SubjectRequests.RequestedByTeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: SubjectRequests.ReviewedByAdminId > Users.UserId [color: #64748B]
Ref: Users.UserId - TeacherProfiles.UserId [color: #64748B]
Ref: TeacherSubjects.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: TeacherSubjects.TeacherId > TeacherProfiles.TeacherId [color: #64748B]
Ref: Topics.SubjectId > Subjects.SubjectId [color: #64748B]
Ref: TuitionInvoices.ClassId > Classes.ClassId [color: #64748B]
Ref: TuitionInvoices.StudentId > StudentProfiles.StudentId [color: #64748B]
Ref: TuitionPayments.InvoiceId > TuitionInvoices.InvoiceId [color: #64748B]
Ref: Users.RoleId > Roles.RoleId [color: #64748B]
Ref: UserTokens.UserId > Users.UserId [color: #64748B]





// Tuition changes 2026-10-11; snapshot migration AddPerStudentTuitionReviewCycles.
Table TuitionInvoiceSessions {
  InvoiceId uuid [not null]
  SessionId uuid [not null, note: 'Snapshot identifier; no FK to mutable/deletable session']
  StartDateTime timestamptz [not null]
  UnitAmount numeric(12,2) [not null]
  indexes { (InvoiceId, SessionId) [pk] }
}
Ref: TuitionInvoiceSessions.InvoiceId > TuitionInvoices.InvoiceId [delete: cascade]

Table TuitionDateChanges {
  ChangeId uuid [pk, not null]
  ClassId uuid [not null]
  StudentId uuid [not null]
  ChangedByUserId uuid [not null]
  ChangedAt timestamptz [not null]
  Reason varchar(1000) [not null]
  PreviousStartDate date [not null]
  PreviousEndDate date
  StartDate date [not null]
  EndDate date
  InvoiceChangesJson jsonb [not null, note: 'Before/after amounts and session identifiers; immutable history']
  indexes { (ClassId, StudentId, ChangedAt) }
}
