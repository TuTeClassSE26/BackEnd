namespace TuteClass.Domain.Entities.Curriculum;

public class TextbookSeries
{
    public Guid TextbookSeriesId { get; set; }

    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int SortOrder { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
