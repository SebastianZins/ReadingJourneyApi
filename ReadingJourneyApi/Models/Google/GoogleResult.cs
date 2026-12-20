using System.Diagnostics.CodeAnalysis;

namespace ReadingJourneyApi.Models.Google
{
    public class GoogleResult
    {
        public required int totalItems { get; set; } = 0;
        public required List<GoogleResultItem> items { get; set; } = new List<GoogleResultItem>();

        [SetsRequiredMembers]
        public GoogleResult(int totalItems, List<GoogleResultItem> items)
        {
            this.totalItems = totalItems;
            this.items = items;
        }
    }
}
