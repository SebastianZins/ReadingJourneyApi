namespace ReadingJourneyApi.Models.Google
{
    public class GoogleResultVolumeInfo
    {
        public string? title { get; set; }
        public string? subtitle { get; set; }
        public List<string>? authors { get; set; }
        public string? publisher { get; set; }
        public string? publishedDate { get; set; }
        public string? description { get; set; }
        public List<GoogleIResultndustryInfo>? industryIdentifiers { get; set; }
        public int? pageCount { get; set; }
        public string? printType { get; set; }
        public List<string>? categories { get; set; }
        public string? maturityRating { get; set; }
        public GoogleResultImageLinks? imageLinks { get; set; }
        public string? language { get; set; }
    }
}
