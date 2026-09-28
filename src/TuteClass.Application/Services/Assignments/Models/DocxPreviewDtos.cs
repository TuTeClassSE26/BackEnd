namespace TuteClass.Application.Services.Assignments.Models;

public sealed record DocxPreviewInlineDto(
    string Type,
    string? Text = null,
    string? Latex = null,
    bool Bold = false,
    bool Italic = false);

public sealed record DocxPreviewImageDto(
    string ContentType,
    string DataUrl,
    string Sha256,
    string? AltText = null);

public sealed record DocxPreviewTableCellDto(
    string Text,
    IReadOnlyList<DocxPreviewInlineDto>? Inlines = null,
    DocxPreviewImageDto? Image = null);

public sealed record DocxPreviewTableRowDto(IReadOnlyList<DocxPreviewTableCellDto> Cells);

public sealed record DocxPreviewBlockDto(
    string Type,
    IReadOnlyList<DocxPreviewInlineDto>? Inlines = null,
    IReadOnlyList<DocxPreviewTableRowDto>? Rows = null,
    DocxPreviewImageDto? Image = null,
    string? Latex = null);

public sealed record DocxPreviewStatsDto(
    int Paragraphs,
    int Tables,
    int TableDataRows,
    int Images,
    int Equations,
    int ProcessingMilliseconds,
    string SourceSha256);

public sealed record DocxStructuredPreviewDto(
    string FileName,
    IReadOnlyList<DocxPreviewBlockDto> Blocks,
    DocxPreviewStatsDto Stats,
    IReadOnlyList<string> Warnings);
