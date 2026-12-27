namespace ReadingJourneyApi.Models.Google;

public class GoogleResultItem
{
    public string? kind { get; set; }
    public required string id { get; set; }
    public string? etag { get; set; }
    public GoogleResultVolumeInfo volumeInfo { get; set; } = new();
}
