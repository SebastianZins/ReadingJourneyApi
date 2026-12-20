namespace ReadingJourneyApi.Models.Google
{
    public class GoogleResultItem
    {
        public required string kind { get; set; }
        public required string id { get; set; }
        public required string etag { get; set; }
        public required GoogleResultVolumeInfo volumeInfo { get; set; }
    }
}
